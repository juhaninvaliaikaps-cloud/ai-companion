using System;
using System.Collections.Generic;
using System.Threading;
using AICompanion.AI;
using AICompanion.Audio;
using AICompanion.Core;
using UnityEngine;

namespace AICompanion.Voice
{
    /// <summary>
    /// Speaks chat replies one sentence at a time and drives the talk animation
    /// from the audio, not from the text stream. F6 mutes. Esc, Stop, and a new
    /// message cancel through <see cref="ISpeechOutput.Cancel"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed partial class VoiceSpeaker : MonoBehaviour, ICompanionStartup, ISpeechOutput, ISpeechSuppression, ISpeechPlaybackHold, ISpeechProgress
    {
        public const string MutePref = "ai-companion.tts-muted";

        [SerializeField] ChatSettings chatSettings;
        [SerializeField] VoiceSettings voiceSettings;

        readonly SpeechTurn _turn = new SpeechTurn();
        readonly SpeechPlayback _playback = new SpeechPlayback();
        readonly Queue<AudioClip> _clips = new Queue<AudioClip>();
        readonly Queue<DecodedClip> _decoded = new Queue<DecodedClip>();
        readonly HashSet<string> _noted = new HashSet<string>();
        AudioSource _source;
        AudioClip _current;
        ITtsProvider _provider;
        SpeechOrigin _origin;
        bool _originSet;
        CancellationTokenSource _ttsCancel;
        int _requestSerial;
        bool _requestInFlight;
        bool _muted;
        bool _suppressed;
        bool _clipPriority;
        bool _started;
        bool _alive = true;
        bool _talkingApplied;
        double _playUntil;
        float _requestStartedAt;

        public bool IsMuted => _muted;

        public ChatSettings RuntimeChat
        {
            get
            {
                if (!_started)
                    StartCompanion();
                return chatSettings;
            }
        }

        public VoiceSettings RuntimeVoice
        {
            get
            {
                if (!_started)
                    StartCompanion();
                return voiceSettings;
            }
        }

        public void ApplyPlaybackVolume()
        {
            if (_source != null && voiceSettings != null)
                _source.volume = Mathf.Clamp01(voiceSettings.volume);
        }

        public bool IsSpeaking => _playback.ShouldTalk || _requestInFlight || _playback.QueuedCount > 0 || _clips.Count > 0 || _decoded.Count > 0;

        /// <summary>The engine that will speak the current reply. Empty before the first route.</summary>
        public string ActiveEngineId
        {
            get { return _provider != null ? _provider.ProviderId : string.Empty; }
        }

        public void StartCompanion()
        {
            if (_started)
                return;

            _started = true;
            chatSettings = chatSettings != null ? chatSettings.RuntimeCopy() : ScriptableObject.CreateInstance<ChatSettings>();
            voiceSettings = voiceSettings != null ? voiceSettings.RuntimeCopy() : ScriptableObject.CreateInstance<VoiceSettings>();
            _muted = UserPrefs.GetInt(MutePref, 0) != 0;
            EnsureSource();
            var timeout = voiceSettings.timeoutSeconds <= 0f ? 20f : voiceSettings.timeoutSeconds;
            _provider = BuildProvider(timeout);
            PrewarmProvider();
        }

        /// <summary>
        /// Rebuilds the provider from the current voice settings. Settings are applied after the
        /// speaker starts, so without this a provider chosen in Settings never took effect and
        /// speech silently used the cloud provider.
        /// </summary>
        public void RefreshProvider()
        {
            if (!_started)
            {
                StartCompanion();
                return;
            }

            var timeout = voiceSettings != null && voiceSettings.timeoutSeconds > 0f
                ? voiceSettings.timeoutSeconds
                : 20f;
            var previous = _provider;
            _provider = BuildProvider(timeout);
            // Rebuilding the provider used to leave the old Chatterbox Python process
            // running; every settings apply orphaned another model-loaded server.
            var disposable = previous as System.IDisposable;
            if (disposable != null && !ReferenceEquals(previous, _provider))
                disposable.Dispose();
            PrewarmProvider();
        }

        void EnsureProvider()
        {
            if (!_originSet)
                _origin = OriginFromSettings();
            ApplyUtterance(_origin, false);
        }

        SpeechOrigin OriginFromSettings()
        {
            return new SpeechOrigin
            {
                ChatProviderId = chatSettings != null ? chatSettings.providerId : null,
                Model = chatSettings != null && VoiceRoute.UsesCloudTts(PrivateMode(), chatSettings.providerId, chatSettings.baseUrl)
                    ? chatSettings.model
                    : chatSettings != null ? chatSettings.localModel : null,
                Private = PrivateMode(),
                BaseUrl = chatSettings != null ? chatSettings.baseUrl : string.Empty
            };
        }

        void ApplyUtterance(SpeechOrigin origin, bool log)
        {
            if (!_started)
                StartCompanion();

            _origin = origin;
            _originSet = true;
            var plan = VoiceUtterance.Decide(origin, voiceSettings, System.IO.File.Exists);
            if (voiceSettings != null)
            {
                voiceSettings.provider = plan.EngineId;
                if (plan.Local)
                {
                    if (string.Equals(plan.EngineId, KokoroTtsProvider.Id, System.StringComparison.OrdinalIgnoreCase))
                    {
                        if (!string.IsNullOrEmpty(plan.Voice))
                            voiceSettings.kokoroVoice = plan.Voice;
                    }
                    else if (!string.IsNullOrEmpty(plan.PiperPath))
                    {
                        voiceSettings.piperVoice = plan.PiperPath;
                    }
                }
                else if (!string.IsNullOrEmpty(plan.Voice))
                {
                    voiceSettings.voiceId = plan.Voice;
                }
            }

            var desired = plan.EngineId;
            if (_provider == null || !string.Equals(_provider.ProviderId, desired, System.StringComparison.OrdinalIgnoreCase))
                RefreshProvider();

            if (log)
                Debug.Log(plan.LogLine());
        }

        void PrewarmProvider()
        {
            // Kokoro loads a 310 MB model on first use, so start it with the app when the
            // user has already chosen it. Other providers load nothing.
            var kokoro = _provider as KokoroTtsProvider;
            if (kokoro != null)
                kokoro.Prewarm();
            var chatterbox = _provider as ChatterboxTtsProvider;
            if (chatterbox != null)
                chatterbox.Prewarm();
        }

        // ---- JUH-168: fewer cores for Kokoro while a game is in front ----------------------------

        /// <summary>Whether a game is in front. Set by the settings applicator from the overlay.</summary>
        public Func<bool> GameInFront;

        KokoroProcessSession _kokoroSession;
        bool _kokoroLimited;
        int _kokoroLimitCores;
        float _kokoroLimitCheckAt;

        /// <summary>Once a second: the limit follows the setting and whether a game is in front.</summary>
        void PumpKokoroLimit()
        {
            var session = _kokoroSession;
            if (session == null || Time.unscaledTime < _kokoroLimitCheckAt)
                return;
            _kokoroLimitCheckAt = Time.unscaledTime + 1f;
            var enabled = voiceSettings != null && voiceSettings.kokoroGameLimit;
            var cores = KokoroCpuLimit.Clean(voiceSettings != null ? voiceSettings.kokoroGameCores : KokoroCpuLimit.DefaultCores);
            var want = KokoroCpuLimit.Want(enabled, GameInFront != null && GameInFront());
            if (want == _kokoroLimited && (!want || cores == _kokoroLimitCores))
                return;
            _kokoroLimited = want;
            _kokoroLimitCores = cores;
            session.Limit(want, cores);
            Debug.Log(KokoroCpuLimit.LogLine(want, cores));
        }

        ITtsProvider BuildProvider(float timeout)
        {
            // A new provider starts a new process with every core; the next check limits it again.
            _kokoroSession = null;
            _kokoroLimited = false;
            _kokoroLimitCheckAt = 0f;
            var mode = voiceSettings != null ? voiceSettings.provider : null;
            if (VoiceRoute.IsOff(mode))
                return null;

            if (string.Equals(mode, PiperTtsProvider.Id, System.StringComparison.OrdinalIgnoreCase))
            {
                return new PiperTtsProvider(
                    voiceSettings.piperExe,
                    voiceSettings.piperVoice,
                    new PiperProcessRunner(),
                    timeout);
            }

            if (string.Equals(mode, KokoroTtsProvider.Id, System.StringComparison.OrdinalIgnoreCase))
            {
                // The first request loads a 310 MB model, which takes about 17 s on this
                // machine. A 20 s voice timeout cut it off, so give the process a floor.
                var kokoroTimeout = Mathf.Max(timeout, 120f);
                var session = new KokoroProcessSession(
                    voiceSettings.kokoroPython,
                    voiceSettings.kokoroScript,
                    voiceSettings.kokoroModel,
                    voiceSettings.kokoroVoices,
                    voiceSettings.kokoroVoice,
                    kokoroTimeout);
                _kokoroSession = session;
                return new KokoroTtsProvider(
                    voiceSettings.kokoroPython,
                    voiceSettings.kokoroScript,
                    voiceSettings.kokoroModel,
                    voiceSettings.kokoroVoices,
                    voiceSettings.kokoroVoice,
                    session,
                    timeout);
            }

            if (string.Equals(mode, ChatterboxTtsProvider.Id, System.StringComparison.OrdinalIgnoreCase))
            {
                var chatterboxTimeout = Mathf.Max(timeout, 180f);
                var session = new ChatterboxProcessSession(
                    voiceSettings.chatterboxPython,
                    voiceSettings.chatterboxScript,
                    voiceSettings.chatterboxVoices,
                    voiceSettings.chatterboxVoice,
                    voiceSettings.chatterboxDevice,
                    chatterboxTimeout);
                return new ChatterboxTtsProvider(
                    voiceSettings.chatterboxPython,
                    voiceSettings.chatterboxScript,
                    voiceSettings.chatterboxVoices,
                    voiceSettings.chatterboxVoice,
                    session,
                    chatterboxTimeout);
            }

            return new XaiTtsProvider(new EnvironmentApiKeySource(), new UnityTtsTransport(this), timeout);
        }

        void Start()
        {
            StartCompanion();
        }

        void OnDestroy()
        {
            var disposable = _provider as System.IDisposable;
            if (disposable != null)
                disposable.Dispose();

            _alive = false;
            _turn.Cancel();
            SilencePlayback();
            InvalidateRequest();
            ApplyTalking();
        }

        void Update()
        {
            try
            {
                if (Input.GetKeyDown(KeyCode.F6) && !DebugInputGuard.IsBlocked(KeyCode.F6))
                    SetMuted(!_muted);

                PumpDecoded();
                StartQueuedPlayback();
                PumpPlayback();
                PumpSynthesis();
                ApplyTalking();
                PumpKokoroLimit();
            }
            catch (Exception ex)
            {
                Note(TtsErrors.Unplayable, "Voice error: " + TtsErrors.Unplayable + ": " + ChatErrors.Scrub(ex.Message));
            }
        }

        public void SetMuted(bool muted)
        {
            var changed = _muted != muted;
            _muted = muted;
            UserPrefs.SetInt(MutePref, muted ? 1 : 0);
            if (!muted || !changed)
                return;

            _turn.Cancel();
            SilencePlayback();
            InvalidateRequest();
            ApplyTalking();
        }

        /// <summary>
        /// JUH-188: an adult clip owns the speakers while it plays. This silences current
        /// speech and blocks new TTS without changing the user's mute preference.
        /// </summary>
        public void SetClipAudioPriority(bool on)
        {
            if (_clipPriority == on)
                return;
            _clipPriority = on;
            if (!on)
                return;
            _turn.Cancel();
            SilencePlayback();
            InvalidateRequest();
            ApplyTalking();
        }

        public void BeginUtterance()
        {
            BeginUtterance(OriginFromSettings());
        }

        public void BeginUtterance(SpeechOrigin origin)
        {
            SilencePlayback();
            InvalidateRequest();
            _noted.Clear();
            ApplyUtterance(origin, true);
            var blocked = !CompanionPause.SpeechAllowed(_muted, _suppressed || _clipPriority);
            var chatId = origin.Private ? ChatDefaults.LocalId : origin.ChatProviderId;
            if (chatSettings != null)
                chatSettings.providerId = string.IsNullOrWhiteSpace(chatId) ? chatSettings.providerId : chatId;
            _turn.Begin(SpeechPolicy.ShouldSpeak(chatSettings, voiceSettings, blocked, origin.Private));
            ApplyTalking();
        }

        public void Append(string text)
        {
            _turn.Append(text);
        }

        public void CompleteUtterance()
        {
            _turn.Complete();
        }

        public void Cancel()
        {
            _turn.Cancel();
            SilencePlayback();
            InvalidateRequest();
            ApplyTalking();
        }

        public void SetSuppressed(bool suppressed)
        {
            if (_suppressed == suppressed)
                return;

            _suppressed = suppressed;
            if (CompanionPause.SpeechAllowed(_muted, _suppressed || _clipPriority))
                return;

            _turn.Cancel();
            SilencePlayback();
            InvalidateRequest();
            ApplyTalking();
        }

        bool PrivateMode()
        {
            var privacy = GetComponent<IPrivacyMode>();
            return IntimateExpressions.KeepsLocal(privacy != null && privacy.PrivateMode);
        }

        void PumpSynthesis()
        {
            if (!SpeechPolicy.ShouldSpeak(chatSettings, voiceSettings, false, PrivateMode()))
            {
                if (_turn.Accepting || _turn.PendingCount > 0 || _requestInFlight)
                {
                    _turn.Cancel();
                    SilencePlayback();
                    InvalidateRequest();
                    ApplyTalking();
                }

                return;
            }

            if (_requestInFlight)
            {
                var limit = voiceSettings != null && voiceSettings.timeoutSeconds > 0f ? voiceSettings.timeoutSeconds : 20f;
                // Kokoro loads its model on the first request, which takes about 17 s here.
                if (voiceSettings != null && string.Equals(voiceSettings.provider, KokoroTtsProvider.Id, System.StringComparison.OrdinalIgnoreCase))
                    limit = Mathf.Max(limit, 150f);
                // Chatterbox loads its model on the first request and then synthesizes;
                // the 20 s default timeout cut off the first reply before its WAV arrived.
                if (voiceSettings != null && string.Equals(voiceSettings.provider, ChatterboxTtsProvider.Id, System.StringComparison.OrdinalIgnoreCase))
                    limit = Mathf.Max(limit, 240f);
                if (Time.realtimeSinceStartup - _requestStartedAt > limit + 1f)
                {
                    var screen = ChatErrors.TimedOut("the voice");
                    Note(screen, "Voice error: " + screen);
                    InvalidateRequest();
                }

                return;
            }

            EnsureProvider();
            if (_provider == null || !CompanionPause.SpeechAllowed(_muted, _suppressed || _clipPriority))
                return;
            if (BlocksCloud(_origin) && !VoiceRoute.IsLocalEngine(_provider.ProviderId))
            {
                Debug.Log(VoiceUtterance.Decide(_origin, voiceSettings, System.IO.File.Exists).LogLine() + " blocked=cloud");
                return;
            }

            if (!_turn.TryTake(out var generation, out var sentence))
                return;

            _requestInFlight = true;
            _requestStartedAt = Time.realtimeSinceStartup;
            _ttsCancel = new CancellationTokenSource();
            var serial = ++_requestSerial;
            RunSynthesis(BuildRequest(sentence), generation, serial, _ttsCancel.Token);
        }

        static bool BlocksCloud(SpeechOrigin origin)
        {
            return !VoiceRoute.UsesCloudTts(origin.Private, origin.ChatProviderId, origin.BaseUrl);
        }

        async void RunSynthesis(TtsRequest request, int generation, int serial, CancellationToken token)
        {
            try
            {
                if (BlocksCloud(_origin) && (_provider == null || !VoiceRoute.IsLocalEngine(_provider.ProviderId)))
                {
                    Debug.Log(VoiceUtterance.Decide(_origin, voiceSettings, System.IO.File.Exists).LogLine() + " blocked=cloud");
                    _requestInFlight = false;
                    return;
                }

                var chars = request != null && request.Text != null ? request.Text.Length : 0;
                Debug.Log(RequestLine(chars));

                TtsResult result;
                try
                {
                    result = await _provider.Synthesize(request, token);
                }
                catch (Exception ex)
                {
                    var screen = ChatErrors.Unreachable("the voice");
                    result = TtsResult.Fail(screen, "Voice error: " + screen + ": " + ChatErrors.Scrub(ex.Message));
                }

                if (!_alive)
                    return;

                if (!result.Quiet || result.StatusCode != 0 || result.ByteCount > 0)
                    Debug.Log(ResponseLine(result));

                if (serial != _requestSerial)
                    return;

                _requestInFlight = false;
                if (!CompanionPause.SpeechAllowed(_muted, _suppressed || _clipPriority) || !_turn.IsCurrent(generation) || result.Quiet)
                    return;

                if (!result.Ok)
                {
                    Note(result.UserMessage, result.LogMessage);
                    if (result.StopQueue)
                        _turn.Abandon();
                    return;
                }

                PlayDecoded(result, request != null ? request.Text : string.Empty);
            }
            catch (Exception ex)
            {
                if (!_alive || serial != _requestSerial)
                    return;

                _requestInFlight = false;
                Note(TtsErrors.Unplayable, "Voice error: " + TtsErrors.Unplayable + ": " + ChatErrors.Scrub(ex.Message));
            }
        }

        void PlayDecoded(TtsResult result, string text)
        {
            var rate = TtsRequestJson.NormalizeSampleRate(voiceSettings != null ? voiceSettings.sampleRate : 24000);
            if (!SpeechAudio.TryDecode(result.Audio, result.ContentType, rate, true, out var samples, out var channels, out var decodedRate, out var reason)
                || samples == null
                || channels <= 0
                || samples.Length == 0
                || samples.Length % channels != 0)
            {
                if (string.IsNullOrEmpty(reason))
                    reason = "decoded samples were empty";
                Reject(result.ContentType, result.ByteCount, reason);
                return;
            }

            _decoded.Enqueue(new DecodedClip
            {
                Samples = samples,
                Channels = channels,
                Rate = decodedRate,
                ContentType = result.ContentType,
                ByteCount = result.ByteCount,
                Text = text
            });
        }

        void PumpDecoded()
        {
            while (_decoded.Count > 0)
            {
                var decoded = _decoded.Dequeue();
                if (!TryBuildClip(decoded, out var clip, out var reason))
                {
                    Reject(decoded.ContentType, decoded.ByteCount, reason);
                    continue;
                }

                var frames = decoded.Samples.Length / decoded.Channels;
                Debug.Log("Voice: playing clip " + frames.ToString() + " frames " + decoded.Rate.ToString() + " Hz " + decoded.Channels.ToString() + " ch");
                EnqueueAudio(clip, decoded.Text);
            }
        }

        static bool TryBuildClip(DecodedClip decoded, out AudioClip clip, out string reason)
        {
            clip = null;
            reason = "AudioClip.Create returned no clip";
            if (decoded.Samples == null || decoded.Channels <= 0 || decoded.Rate <= 0)
            {
                reason = "decoded samples were empty";
                return false;
            }

            var frames = decoded.Samples.Length / decoded.Channels;
            if (frames <= 0)
            {
                reason = "decoded samples were empty";
                return false;
            }

            try
            {
                clip = AudioClip.Create("tts", frames, decoded.Channels, decoded.Rate, false);
                if (clip == null || clip.channels <= 0 || clip.samples <= 0)
                {
                    DestroyClip(clip);
                    clip = null;
                    reason = "AudioClip.Create returned an empty clip. Unity audio is off in Project Settings > Audio";
                    return false;
                }

                if (!clip.SetData(decoded.Samples, 0))
                {
                    DestroyClip(clip);
                    clip = null;
                    reason = "AudioClip.SetData returned false (" + frames.ToString() + " frames, " + decoded.Rate.ToString() + " Hz, " + decoded.Channels.ToString() + " ch)";
                    return false;
                }
            }
            catch (Exception ex)
            {
                DestroyClip(clip);
                clip = null;
                reason = "AudioClip.Create failed: " + ChatErrors.Scrub(ex.Message);
                return false;
            }

            reason = string.Empty;
            return true;
        }

        void Reject(string contentType, int byteCount, string reason)
        {
            Debug.Log("Voice: rejected audio (" + ContentTypeLabel(contentType) + ", " + byteCount.ToString() + " bytes): " + reason);
            Note(TtsErrors.Unplayable, "Voice error: " + TtsErrors.Unplayable + ": " + reason);
        }

        static string ResponseLine(TtsResult result)
        {
            var type = ContentTypeLabel(result.ContentType);
            var head = string.IsNullOrEmpty(result.Head) ? "empty" : result.Head;
            return "Voice: TTS response HTTP " + result.StatusCode.ToString()
                + " " + type
                + " " + result.ByteCount.ToString()
                + " bytes head " + head;
        }

        static string ContentTypeLabel(string contentType)
        {
            if (string.IsNullOrWhiteSpace(contentType))
                return "none";
            var type = contentType.Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (type.Length == 0)
                return "none";
            if (type.Length > 80)
                type = type.Substring(0, 80);
            return type;
        }

        string RequestLine(int chars)
        {
            // JUH-112: the label used to say xAI for every engine that was not Piper, so Kokoro
            // lines looked like cloud requests in Player.log. It now names the real engine.
            var engine = _provider != null ? _provider.ProviderId : string.Empty;
            return VoiceUtterance.RequestLine(engine, voiceSettings, chars);
        }

        TtsRequest BuildRequest(string sentence)
        {
            return new TtsRequest
            {
                Text = sentence,
                VoiceId = voiceSettings != null ? voiceSettings.voiceId : "eve",
                Language = voiceSettings != null ? voiceSettings.language : "en",
                Speed = voiceSettings != null ? voiceSettings.speed : 1f,
                SampleRate = voiceSettings != null ? voiceSettings.sampleRate : 24000
            };
        }

        void EnqueueAudio(AudioClip clip, string text)
        {
            _clips.Enqueue(clip);
            _clipTexts.Enqueue(text ?? string.Empty);
            _playback.EnqueueClip();
            StartQueuedPlayback();
        }

        void PumpPlayback()
        {
            if (_source == null || !_playback.Playing || SourceBusy())
                return;

            _playback.ClipFinished();
            if (_playback.Playing)
                PlayHead();
        }

        void PlayHead()
        {
            if (_source == null || _clips.Count == 0)
            {
                _playback.Stop();
                _playUntil = 0d;
                return;
            }

            DestroyClip(_current);
            _current = _clips.Dequeue();
            _currentText = _clipTexts.Count > 0 ? _clipTexts.Dequeue() : string.Empty;
            _clipSerial++;
            _source.clip = _current;
            _source.volume = Mathf.Clamp01(voiceSettings != null ? voiceSettings.volume : 1f);
            _source.Play();
            _playUntil = AudioSettings.dspTime + _current.length;
        }

        bool SourceBusy()
        {
            if (_source == null || _current == null)
                return false;
            if (_source.isPlaying)
                return true;
            return _playUntil > 0d && AudioSettings.dspTime + 0.03d < _playUntil;
        }

        void SilencePlayback()
        {
            _held = false;
            _decoded.Clear();
            _playback.Stop();
            _playUntil = 0d;
            if (_source != null)
            {
                _source.Stop();
                _source.clip = null;
            }

            while (_clips.Count > 0)
                DestroyClip(_clips.Dequeue());
            _clipTexts.Clear();
            _currentText = string.Empty;
            DestroyClip(_current);
            _current = null;
        }

        void InvalidateRequest()
        {
            _requestSerial++;
            _requestInFlight = false;
            if (_ttsCancel == null)
                return;

            _ttsCancel.Cancel();
            _ttsCancel = null;
        }

        void ApplyTalking()
        {
            var talk = _playback.ShouldTalk && SourceBusy();
            if (talk == _talkingApplied)
                return;

            _talkingApplied = talk;
            var animator = GetComponent<IAvatarAnimator>();
            if (animator != null)
                animator.SetTalking(talk);
        }

        void Note(string userMessage, string logMessage)
        {
            if (string.IsNullOrEmpty(userMessage) || !_noted.Add(userMessage))
                return;

            try
            {
                var notes = GetComponent<ISpeechNotes>();
                if (notes != null)
                    notes.ShowSpeechNote(userMessage);
            }
            catch (Exception)
            {
            }

            if (!string.IsNullOrEmpty(logMessage))
                Debug.LogWarning(logMessage);
            else
                Debug.Log("Voice error: " + userMessage);
        }

        void EnsureSource()
        {
            if (_source != null)
                return;

            _source = GetComponent<AudioSource>();
            if (_source == null)
                _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = false;
            _source.spatialBlend = 0f;
            _source.dopplerLevel = 0f;
            AudioRouting.Route(_source, AudioBus.HappiVoice);
        }

        struct DecodedClip
        {
            public float[] Samples;
            public int Channels;
            public int Rate;
            public string ContentType;
            public int ByteCount;
            public string Text;
        }

        static void DestroyClip(AudioClip clip)
        {
            if (clip == null)
                return;
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(clip);
            else
                UnityEngine.Object.DestroyImmediate(clip);
        }
    }
}
