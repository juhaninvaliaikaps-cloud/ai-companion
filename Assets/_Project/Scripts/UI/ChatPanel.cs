using System;
using System.Globalization;
using System.Threading;
using AICompanion.AI;
using AICompanion.AnimationDirector;
using AICompanion.Core;
using AICompanion.Memory;
using AICompanion.UI.Presenters;
using Director = AICompanion.AnimationDirector.AnimationDirector;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AICompanion.UI
{
    /// <summary>
    /// Session chat panel. It talks to <see cref="IChatProvider"/> only through the
    /// registry and <see cref="ChatSettings"/>. F10 shows and hides it.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-200)]
    public sealed partial class ChatPanel : MonoBehaviour, ICompanionStartup, IDebugPanel, IOverlayKeepAwake, IAvatarDoubleClick, ISpeechNotes, IChatSubmitter, IChatWindow
    {
        const string OpenPref = "ai-companion.chat-open";

        [SerializeField] ChatSettings settings;
        [SerializeField] float sideGap = ChatPanelPlacement.DefaultGap;

        ChatConversation _conversation;
        ChatExchange _exchange;
        bool _condensingPersona;
        ChatProviderRegistry _registry;
        CancellationTokenSource _cancel;
        Canvas _canvas;
        bool _retryAvailable;
        bool _retryIsOrdinary;
        string _retryText = string.Empty;
        bool _retryPrivate;
        bool _retryAdult;
        GameObject _canvasObject;
        GameObject _panel;
        RectTransform _panelRect;
        ScrollRect _scroll;
        RectTransform _content;
        // JUH-111: one Text per shown message, reused. See ChatTranscriptView.
        readonly ChatTranscriptView _view = new ChatTranscriptView();
        readonly System.Collections.Generic.List<Text> _messageTexts = new System.Collections.Generic.List<Text>();
        readonly System.Collections.Generic.List<float> _messageHeights = new System.Collections.Generic.List<float>();
        Font _transcriptFont;
        float _laidOutWidth = -1f;
        const float MessageSpacing = 8f;
        Text _actionLabel;
        Text _lookLabel;
        Button _lookButton;
        Text _muteLabel;
        Text _modelBadge;
        string _badgeProvider = string.Empty;
        string _badgeGrok = string.Empty;
        string _badgeLocal = string.Empty;
        string _badgePrivateModel = string.Empty;
        bool _badgePrivate;
        Text _micLabel;
        Image _micImage;
        ISpeechOutput _speech;
        IPushToTalk _talk;
        bool _wasRecording;
        bool _forceStrip;
        string _webSearchContext;
        bool _webSearchRunning;
        InputField _input;
        InputField _keyInput;
        Sprite _white;
        Texture2D _whiteTexture;
        Rect _guiRect;
        Transform _placeholder;
        IAvatarAnchor _anchor;
        IDesktopWindow _desktop;
        float _anchorX;
        bool _anchorReady;
        bool? _panelOnLeft;
        int _anchorSource = -1;
        bool _placementLogged;
        float _placementLogAt;
        int _logX;
        int _logY;
        int _logW;
        int _logH;
        int _logScreenW;
        int _logScreenH;
        int _logVisibleX;
        int _logVisibleY;
        int _logVisibleW;
        int _logVisibleH;
        int _shownRevision = -1;
        bool _visible = true;
        bool _started;
        bool _alive = true;

        public Rect InteractiveRect => _visible && !_legacyHidden ? _guiRect : new Rect(0f, 0f, 0f, 0f);

        public ChatSettings RuntimeChat
        {
            get
            {
                if (!_started)
                    StartCompanion();
                return settings;
            }
        }

        public int TranscriptRevision => _conversation != null ? _conversation.Revision : 0;

        public bool TranscriptBusy => _conversation != null && _conversation.IsBusy;

        public void ClearTranscript()
        {
            if (!_started)
                StartCompanion();
            if (_conversation != null && _conversation.IsBusy)
                CancelReply();
            if (_conversation == null)
                return;
            _conversation.ClearTranscript();
            _shownWorldScene = string.Empty;
            _shownAwayText = string.Empty;
            DropSession();
            // JUH-286: a cleared chat has no private chapter left to mention.
            _privateChapter.Reset();
            RefreshTranscript(true);
        }

        public ChatHistoryReadResult LoadTranscript(string json)
        {
            if (!_started)
                StartCompanion();
            if (_conversation == null)
                return ChatHistoryReadResult.Empty;
            _conversation.ClearTranscript();
            _shownWorldScene = string.Empty;
            _shownAwayText = string.Empty;
            var result = ChatHistoryCodec.ReadInto(json, _conversation);
            _sessionStartLine = 0;
            // JUH-286: a chapter carried from the transcript before (another persona's) ends here.
            _privateChapter.Reset();
            // The saved adult lines are part of this session. A later session-end request stays local.
            if (SessionLineFilter.AnyLocalOnly(_conversation.Lines, 0))
                NoteSessionPrivacy(true);
            RefreshTranscript(true);
            return result;
        }

        public string ExportTranscript()
        {
            if (_conversation == null)
                return ChatHistoryCodec.Write(null);
            return ChatHistoryCodec.Write(_conversation.Lines);
        }

        public bool KeepFrameRateActive
        {
            get
            {
                if (_conversation != null && _conversation.IsBusy)
                    return true;
                BindTalk();
                if (_talk != null && (_talk.IsRecording || _talk.IsTranscribing))
                    return true;
                BindSpeech();
                if (_speech != null && _speech.IsSpeaking)
                    return true;
                var look = GetComponent<IScreenLook>();
                if (look != null && look.IsBusy)
                    return true;
                if (_input != null && _input.isFocused)
                    return true;
                return _keyInput != null && _keyInput.isFocused;
            }
        }

        public void StartCompanion()
        {
            if (_started)
                return;

            _started = true;
            settings = settings != null ? settings.RuntimeCopy() : ScriptableObject.CreateInstance<ChatSettings>();

            _conversation = new ChatConversation();
            _exchange = new ChatExchange(_conversation);
            _exchange.SpokenDelta = ForwardSpeech;
            _exchange.TurnReminder = AnimationCueParser.TurnReminder;
            var transport = new UnityChatTransport(this);
            _registry = ChatProviderFactory.Create(settings, new EnvironmentApiKeySource(), transport, MemoryRuntime.Decorator);
            // JUH-141: the smarter memory search asks the same local Ollama; it is used only while it is switched on.
            MemoryEmbeddings.UseEmbedder(new OllamaEmbedder(transport, () => settings != null ? settings.localBaseUrl : ChatDefaults.LocalBaseUrl));
            _visible = UserPrefs.GetInt(OpenPref, 1) != 0;
            BuildUi();
            SetVisible(_visible, false);
            // SettingsApplicator may start after ChatPanel. Give it the first few seconds
            // before reading the handoff, otherwise the local provider still has the default model.
            Invoke(nameof(ResumePendingSession), 5f);
        }

        void Start()
        {
            StartCompanion();
        }

        void OnDisable()
        {
            DebugInputGuard.SetTextFieldFocused(false);
            SetMicHeld(false);
        }

        void OnDestroy()
        {
            _alive = false;
            UnhookSession();
            DebugInputGuard.SetTextFieldFocused(false);
            if (_cancel != null)
            {
                _cancel.Cancel();
                _cancel.Dispose();
                _cancel = null;
            }

            BindSpeech();
            if (_speech != null)
                _speech.Cancel();
            SetTalking(false);
            if (_white != null)
                Destroy(_white);
            if (_whiteTexture != null)
                Destroy(_whiteTexture);
            if (_canvasObject != null)
                Destroy(_canvasObject);
        }

        void Update()
        {
            var fieldFocused = (_input != null && _input.isFocused) || (_keyInput != null && _keyInput.isFocused);
            DebugInputGuard.SetTextFieldFocused(fieldFocused);
            if (!_started)
                return;
            TickSession();
            SyncWorldLines();
            SyncPrivacy();

            EnsureCamera();
            if (Input.GetKeyDown(KeyCode.F10))
                SetVisible(!_visible, !_visible);

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                Presenter.Escape();

                if (_input != null && _input.isFocused)
                    _input.DeactivateInputField();
                if (_keyInput != null && _keyInput.isFocused)
                    _keyInput.DeactivateInputField();
            }

            RefreshPlacement();
            RefreshTranscript(false);
            BindSpeech();
            var busy = _conversation != null && _conversation.IsBusy;
            var speaking = _speech != null && _speech.IsSpeaking;
            if (_actionLabel != null)
                _actionLabel.text = ChatPresenter.ActionLabelFor(busy, speaking);
            if (_lookLabel != null)
            {
                var look = GetComponent<IScreenLook>();
                _lookLabel.text = ChatPresenter.LookLabelFor(look != null && look.IsBusy);
                if (_lookButton != null)
                {
                    var interactable = look == null || look.LookButtonInteractable;
                    if (_lookButton.interactable != interactable)
                        _lookButton.interactable = interactable;
                }
            }
            RefreshMuteLabel();
            RefreshMic();
            RefreshModelBadge();
            if (_input != null && _conversation != null)
                _input.interactable = !busy;

            fieldFocused = (_input != null && _input.isFocused) || (_keyInput != null && _keyInput.isFocused);
            DebugInputGuard.SetTextFieldFocused(fieldFocused);
        }

        public void OnAvatarDoubleClick()
        {
            OpenChat();
        }

        public void OpenChat()
        {
            if (!_started)
                StartCompanion();
            SetVisible(true, true);
        }

        void SubmitDraft(string text)
        {
            if (!TrySend(text))
                return;
            if (_input != null)
            {
                _input.text = string.Empty;
                _input.ActivateInputField();
            }
        }

        public bool SubmitUserText(string text)
        {
            if (!_alive)
                return false;
            if (!_started)
                StartCompanion();
            if (!_visible)
                SetVisible(true, false);
            return TrySend(text, false, false);
        }

        /// <summary>
        /// An interaction event line. It is not the user's speech, so it does not move the
        /// user-mood face. An adult line is sent on the local provider.
        /// </summary>
        public bool SubmitInteractionLine(string text, bool adult)
        {
            if (!_alive)
                return false;
            if (!_started)
                StartCompanion();
            if (!_visible)
                SetVisible(true, false);
            return TrySend(text, true, adult);
        }

        public void CancelActiveReply()
        {
            CancelReply();
        }

        public bool SubmitObservation(ChatImageAttachment image, string windowTitle)
        {
            if (!_alive || image == null)
            {
                if (image != null)
                    image.Wipe();
                return false;
            }

            if (!_started)
                StartCompanion();
            if (!_visible)
                SetVisible(true, false);
            if (_conversation == null || _conversation.IsBusy)
            {
                image.Wipe();
                return false;
            }

            var privacy = GetComponent<IPrivacyMode>();
            var privateMode = IntimateExpressions.KeepsLocal(privacy != null && privacy.PrivateMode);
            NoteSessionPrivacy(privateMode);
            var providerId = settings != null
                ? PrivateChatRouting.ProviderId(privateMode, settings.providerId, settings.privateEndpointType)
                : (privateMode ? ChatDefaults.LocalId : string.Empty);
            var model = settings != null ? settings.model : string.Empty;
            if (privateMode || !OutboundAllowsVision(privateMode))
            {
                _conversation.AddSystem(VisionCapability.PrivateRefusal);
                image.Wipe();
                RefreshTranscript(true);
                return false;
            }

            if (ActiveChatLabel.IsLocal(providerId))
            {
                _conversation.AddSystem(VisionCapability.LocalRefusal);
                image.Wipe();
                RefreshTranscript(true);
                return false;
            }

            if (!VisionCapability.CloudModelAcceptsImages(model) || !VisionCapability.AcceptsPayload(image))
            {
                _conversation.AddSystem(!VisionCapability.CloudModelAcceptsImages(model) ? VisionCapability.ModelRefusal : VisionCapability.PayloadRefusal);
                image.Wipe();
                RefreshTranscript(true);
                return false;
            }

            if (_registry == null || settings == null || !_registry.TryGet(providerId, out var provider))
            {
                var message = ChatErrors.UnknownProvider(providerId);
                _conversation.AddSystem(message);
                image.Wipe();
                RefreshTranscript(true);
                return false;
            }

            if (_cancel != null)
                _cancel.Dispose();
            _cancel = new CancellationTokenSource();
            BeginSpeech(privateMode, providerId);
            // The picture goes to a cloud model: the shared home block.
            var prompt = VisionPrompt.Append(DirectorPrompt.Append(PersonaPromptFor(false, false, false, false), DirectorSuffix()));
            var options = new ChatTurnOptions
            {
                Image = image,
                SingleTurn = true,
                Ephemeral = true,
                BlockCloud = privateMode
            };
            Dispatch(provider, VisionPrompt.UserLine(windowTitle), prompt, settings.temperature, settings.maxTokens, _cancel.Token, options, false);
            return true;
        }

        /// <summary>
        /// Text-only follow-up after a local vision model has already described the window.
        /// The image is not attached. The turn stays out of history and memory.
        /// </summary>
        public bool SubmitTextObservation(string observation)
        {
            if (!_alive || !VisionPrompt.HasObservation(observation))
                return false;
            if (!_started)
                StartCompanion();
            if (!_visible)
                SetVisible(true, false);
            if (_conversation == null || _conversation.IsBusy)
                return false;

            var privacy = GetComponent<IPrivacyMode>();
            var privateMode = IntimateExpressions.KeepsLocal(privacy != null && privacy.PrivateMode);
            NoteSessionPrivacy(privateMode);
            var providerId = settings != null
                ? PrivateChatRouting.ObservationProviderId(privateMode, settings.privateEndpointType)
                : ChatDefaults.LocalId;
            if (_registry == null || settings == null || !_registry.TryGet(providerId, out var provider))
            {
                _conversation.AddSystem(ChatErrors.UnknownProvider(providerId));
                RefreshTranscript(true);
                return false;
            }

            if (_cancel != null)
                _cancel.Dispose();
            _cancel = new CancellationTokenSource();
            BeginSpeech(true, providerId);
            var prompt = VisionPrompt.AppendLocalChat(DirectorPrompt.Append(PersonaPromptFor(false, false, !PrivateChatRouting.IsCloud(providerId),
                HomeNow.IsLight(ProviderContextTokens(provider))), DirectorSuffix()));
            var options = new ChatTurnOptions
            {
                SingleTurn = true,
                Ephemeral = true,
                BlockCloud = true
            };
            Dispatch(provider, VisionPrompt.LocalObservationTurn(observation), prompt, settings.temperature, settings.maxTokens, _cancel.Token, options, false);
            return true;
        }

        /// <summary>
        /// A screen remark written by the vision model in fast mode. The observation is kept
        /// in session context so later replies can remember what she saw.
        /// </summary>
        public bool SubmitFastObservation(string observation, string reply)
        {
            if (!_alive || _conversation == null)
                return false;

            var text = ScreenLookCue.Strip(reply);
            if (string.IsNullOrWhiteSpace(text) || ScreenLookCue.IsSilent(text))
                return false;

            BeginSpeech(true, ChatDefaults.LocalId);
            _conversation.AddAssistant(text);
            ApplyCue();
            BindSpeech();
            if (_speech != null)
                _speech.CompleteUtterance();
            RefreshTranscript(true);
            return true;
        }
        /// <summary>
        /// A look she asked for herself. The observation is answered only when it is worth
        /// saying: the local model may reply SILENT, and then nothing is shown or spoken.
        /// </summary>
        public bool SubmitAutoObservation(string observation)
        {
            if (!_alive || !VisionPrompt.HasObservation(observation))
                return false;
            if (_conversation == null || _conversation.IsBusy)
                return false;

            var privacy = GetComponent<IPrivacyMode>();
            var privateMode = IntimateExpressions.KeepsLocal(privacy != null && privacy.PrivateMode);
            NoteSessionPrivacy(privateMode);
            var providerId = settings != null
                ? PrivateChatRouting.ObservationProviderId(privateMode, settings.privateEndpointType)
                : ChatDefaults.LocalId;
            if (_registry == null || settings == null || !_registry.TryGet(providerId, out var provider))
                return false;

            if (_cancel != null)
                _cancel.Dispose();
            _cancel = new CancellationTokenSource();
            var prompt = VisionPrompt.AppendAutoLook(DirectorPrompt.Append(PersonaPromptFor(false, false, !PrivateChatRouting.IsCloud(providerId),
                HomeNow.IsLight(ProviderContextTokens(provider))), DirectorSuffix()));
            var text = VisionPrompt.AutoObservationTurn(observation);
            var options = new ChatTurnOptions
            {
                SingleTurn = true,
                Ephemeral = true,
                BlockCloud = true
            };
            RunAutoObservation(provider, text, prompt, privateMode, providerId, options, observation, _cancel.Token);
            return true;
        }

        async void RunAutoObservation(IChatProvider provider, string text, string prompt, bool privateMode, string providerId, ChatTurnOptions options, string observation, CancellationToken token)
        {
            var result = await _exchange.Run(provider, text, prompt, settings.temperature, settings.maxTokens, token, options);
            if (!_alive || !result.Ok)
                return;

            var reply = ScreenLookCue.Strip(result.Text);
            if (ScreenLookCue.IsSilent(reply))
                return;

            BeginSpeech(privateMode, providerId);
            _conversation.AddAssistant(reply);
            ScreenObservationMemory.Remember(observation);
            ApplyCue();
            BindSpeech();
            if (_speech != null)
                _speech.CompleteUtterance();
            RefreshTranscript(true);
            Debug.Log("Screen look: automatic look produced a remark");
        }

        static bool OutboundAllowsVision(bool privateMode)
        {
            return !privateMode;
        }

        bool TrySend(string text)
        {
            return TrySend(text, false, false);
        }

        bool TrySend(string text, bool interactionLine, bool adultLine, bool retryExistingUser = false)
        {
            if (_conversation == null || _conversation.IsBusy || string.IsNullOrWhiteSpace(text))
                return false;
            var look = GetComponent<IScreenLook>();
            if (look != null && look.IsBusy)
                return false;

            if (!interactionLine && text.StartsWith("/search ", StringComparison.OrdinalIgnoreCase))
                return TryWebSearch(text.Substring("/search ".Length));

            if (!interactionLine && (text.Equals("/describe", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("/describe ", StringComparison.OrdinalIgnoreCase)))
                return TryDescribe(text.Length > "/describe".Length ? text.Substring("/describe".Length).Trim() : string.Empty);

            if (!interactionLine && !retryExistingUser)
                AdultSceneIntent.Trigger(text);

            var privacy = GetComponent<IPrivacyMode>();
            var privateMode = IntimateExpressions.KeepsLocal(privacy != null && privacy.PrivateMode);
            // Adult interaction text stays on the local model even if the privacy flag is stale.
            if (adultLine)
                privateMode = true;
            var providerId = settings != null
                ? PrivateChatRouting.ProviderId(privateMode, settings.providerId, settings.privateEndpointType)
                : (privateMode ? ChatDefaults.LocalId : string.Empty);
            if (_registry == null || settings == null || !_registry.TryGet(providerId, out var provider))
            {
                var message = ChatErrors.UnknownProvider(providerId);
                _conversation.AddSystem(message);
                Debug.Log("Chat error: " + message);
                RefreshTranscript(true);
                return false;
            }

            if (_cancel != null)
                _cancel.Dispose();
            _cancel = new CancellationTokenSource();
            // JUH-134 review (Jussi): only arms the check. Her reply decides (ApplyForcedStrip).
            _forceStrip = !interactionLine
                && IntimateExpressions.Active
                && !IntimateExpressions.Undressed;
            if (!retryExistingUser)
                RememberExplicit(text, privateMode);
            BindSpeech();
            if (_speech != null)
            {
                _speech.Cancel();
                _speech.BeginUtterance(SpeechOriginFor(privateMode, providerId));
            }

            var localRoute = !PrivateChatRouting.IsCloud(providerId);
            // JUH-291: the size profile only shapes a local request; the cloud keeps today's prompt.
            var profile = localRoute ? LocalPromptProfile.For(ProviderContextTokens(provider)) : LocalPromptProfile.Normal;
            var suffix = string.Empty;
            var director = GetComponent<Director>();
            if (director != null)
            {
                director.Profile = profile;
                suffix = director.SystemPromptSuffixFor(localRoute);
            }
            // JUH-118: her mood line, then her own life: the first scene on the first message, the away line once.
            // JUH-279 phase 2: a local-only move-in reading goes only into a local request.
            // JUH-279 phase 3 / JUH-291: a Light local turn trims the home block and uses the condensed persona.
            var personaPrompt = PersonaPromptForCondensed(true, interactionLine, localRoute,
                localRoute && HomeNow.IsLight(ProviderContextTokens(provider)),
                localRoute && profile.CondensedPersona);
            var prompt = DirectorPrompt.Append(personaPrompt, suffix);
            // JUH-288: if the full situation set alone is too large, drop its mood and location extras.
            if (localRoute && director != null &&
                prompt.Length > AnimationPromptBudget.MaxCharacters(ProviderContextTokens(provider),
                    settings != null ? settings.maxTokens : ChatDefaults.MaxTokens))
            {
                suffix = director.SystemPromptSuffixFor(true, false, false);
                prompt = DirectorPrompt.Append(personaPrompt, suffix);
            }
            if (!retryExistingUser)
                SessionBeforeSend(privateMode);
            // JUH-122: local models follow this reminder more than the system prompt, so it also
            // asks for landed="..." while relationship changes are on (otherwise nothing ever lands).
            _exchange.TurnReminder = PisaraSwitches.Relationship ? LandingEvents.TurnReminder : AnimationCueParser.TurnReminder;
            _exchange.IncludeMemoryLinks = Array.IndexOf(Environment.GetCommandLineArgs(), "--ribbon-ui") >= 0 && !interactionLine;
            // JUH-179: while the 18+ gate is open (the chat is local then), the reminder also asks for heat.
            if (IntimateExpressions.Active)
                _exchange.TurnReminder = DesireHeats.WithReminder(_exchange.TurnReminder);
            // JUH-236 / JUH-248: code decides the sliders a model ignores for this turn, per route.
            _exchange.TurnReminder = PersonaTurnRule.Reminder(_exchange.TurnReminder, PersonaMannerNow.LocalTurnRule,
                PersonaMannerNow.CloudTurnRule, !string.Equals(providerId, ChatDefaults.GrokId, StringComparison.OrdinalIgnoreCase),
                interactionLine);
            // JUH-246: offer at most one gold clash, with the per-persona cooldown.
            if (!interactionLine && !retryExistingUser)
            {
                var clashPersona = MemoryRuntime.PersonaId;
                var clashTurn = TemperamentClashHistory.NextTurn(clashPersona);
                var clash = TemperamentClashTurn.Choose(PersonaMannerNow.Axes, clashPersona, clashTurn);
                _exchange.ClashPersonaId = clashPersona;
                _exchange.ClashTurn = clashTurn;
                _exchange.ClashAllowedId = clash != null ? clash.Id : string.Empty;
                if (clash != null)
                    _exchange.TurnReminder += "\n" + TemperamentClashTurn.Instruction(clash.Id);
            }

            // JUH-250: what is happening in Her Room, while it is open. It rides on the turn reminder,
            // so it is never saved in history, and it follows the chat's route: a private send that
            // would reach the cloud carries none. An 18+ turn carries it on its local route (JUH-280: 18+ follows the gate).
            var cloudRoute = !localRoute;
            _roomActionOffered = false;
            // JUH-250: the room hears his line first (a shout wakes her in bed), so this turn's snapshot is current.
            if (!interactionLine && !adultLine && !retryExistingUser)
                HerRoomNow.Hear(text);
            var room = RoomSnapshot.ForTurn(HerRoomNow.IsOpen, HerRoomNow.Scene, Time.unscaledTime, privateMode, cloudRoute,
                adultLine || IntimateExpressions.Active);
            if (room.Length > 0)
            {
                _exchange.TurnReminder += "\n" + room;
                // JUH-250 phase 3: when it could work now, she may choose to come and sit with him.
                // Not on an interaction line: only her answer to something he said.
                _roomActionOffered = !interactionLine && RoomModelActions.Offered(true, HerRoomNow.Scene);
                if (_roomActionOffered)
                    _exchange.TurnReminder += "\n" + RoomModelActions.Offer;
                _roomActionPersona = MemoryRuntime.PersonaId;
                Debug.Log("Her room: snapshot on this turn (" + RoomSnapshot.Words(room) + " words, "
                    + (privateMode ? "private, " : string.Empty) + (cloudRoute ? "cloud" : "local")
                    + (_roomActionOffered ? ", sit_near_you offered" : string.Empty) + ").");
            }

            // JUH-21: read the user's mood on this machine. The face reacts now, before
            // the reply, and the model gets one hint line. The reply cue replaces the face.
            // An interaction event is not the user's speech, so it must not take that path.
            if (!retryExistingUser && InteractionSignalDelivery.ScoreAsUserMood(interactionLine))
            {
                var mood = UserMoodDetector.Detect(text);
                Debug.Log(mood.ToLogString());
                prompt = UserMoodPrompt.Append(prompt, mood);
                // The face reaction is shaded by her mood before the user's mood moves it.
                if (director != null && UserMoodReaction.TryGetCue(mood, out var moodCue))
                    director.Play(moodCue);
                CompanionMoodInputs.ReportUserMood(mood);
            }

            // JUH-129: keep the scene (place, time, clothes, who does what) once it is older than the window.
            prompt = WithScene(prompt, privateMode, provider);
            if (!privateMode)
                prompt = GameContextNow.Append(prompt);
            // JUH-156: her lorebook entries for this message.
            prompt = WithLore(prompt, text);
            // JUH-171: the phrases her last replies kept reusing, so she varies them.
            prompt = WithRepeats(prompt, privateMode);
            if (!string.IsNullOrEmpty(_webSearchContext))
            {
                prompt += "\n\n" + _webSearchContext;
                _webSearchContext = null;
            }

            // JUH-177: a public send leaves the private lines out, and gets one sentence written
            // by code in their place (the user's setting decides how much it says).
            // JUH-286: right after a switch the private lines are already out of the window
            // (JUH-188 cut it), so the chapter's carried flag stands in for them once.
            if (!privateMode && _conversation != null)
            {
                var chapter = _privateChapter.ForPublicSend(PrivateChapterNow.Hint, _conversation.AnyLocalOnlyInWindow);
                if (chapter.Length > 0)
                    prompt = prompt.TrimEnd() + "\n\n" + chapter;
            }

            _lastSendAdult = adultLine;
            if (!interactionLine && !retryExistingUser)
            {
                _retryText = text;
                _retryPrivate = privateMode;
                _retryAdult = adultLine;
                _retryIsOrdinary = true;
                _retryAvailable = false;
            }
            else if (interactionLine)
            {
                _retryIsOrdinary = false;
                _retryAvailable = false;
            }
            var temperature = settings.temperature;
            var maxTokens = settings.maxTokens;
            // JUH-177: everything said in private mode is local-only, not just 18+ interactions.
            var options = new ChatTurnOptions
            {
                LocalOnly = adultLine || privateMode,
                OmitLocalOnly = !privateMode,
                RetryExistingUser = retryExistingUser
            };
            if (localRoute)
            {
                var historyRoom = AnimationPromptBudget.MaxCharacters(ProviderContextTokens(provider),
                    maxTokens) - prompt.Length;
                options.MaxHistoryCharacters = Math.Max(0, historyRoom);
                options.MinHistoryMessages = profile.MinHistoryMessages;
                options.MemoryCount = profile.MemoryCount;
            }

            Dispatch(provider, text, prompt, temperature, maxTokens, _cancel.Token, options, true, privateMode);
            // After the chat request, so the first Light reply is not queued behind the condensing.
            if (profile.CondensedPersona)
                EnsureCondensedPersona(provider);
            return true;
        }

        /// <summary>
        /// Explicit /search command. It asks the permission gate, fetches current public
        /// results, then sends the query to her with that context. No background polling.
        /// </summary>
        bool TryWebSearch(string query)
        {
            var cleaned = (query ?? string.Empty).Trim();
            if (cleaned.Length == 0)
            {
                _conversation.AddSystem("Type a search after /search.");
                RefreshTranscript(true);
                return false;
            }

            if (_webSearchRunning)
                return false;
            var search = GetComponent<IWebSearchContext>();
            if (search == null)
            {
                _conversation.AddSystem("Web search is unavailable on this host.");
                RefreshTranscript(true);
                return false;
            }

            _webSearchRunning = true;
            var privacy = GetComponent<IPrivacyMode>();
            _conversation.AddSystem(WebSearchNotice.Line(IntimateExpressions.KeepsLocal(privacy != null && privacy.PrivateMode)));
            RefreshTranscript(true);
            search.Search(cleaned, result =>
            {
                _webSearchRunning = false;
                if (!_alive || _conversation == null)
                    return;

                if (!result.Ok || result.Count == 0)
                {
                    _conversation.AddSystem(string.IsNullOrEmpty(result.Error) ? "Web search returned nothing." : result.Error);
                    RefreshTranscript(true);
                    return;
                }

                _webSearchContext = result.Text;
                _conversation.AddSystem("Web search: " + result.Count + " result(s).");
                RefreshTranscript(true);
                TrySend(cleaned);
                // A send that stopped early (busy, no key) must not carry the results into the next message.
                _webSearchContext = null;
            });
            return true;
        }

        void BeginSpeech(bool privateMode, string providerId)
        {
            BindSpeech();
            if (_speech == null)
                return;

            _speech.Cancel();
            _speech.BeginUtterance(SpeechOriginFor(privateMode, providerId));
        }

        /// <summary>
        /// The voice follows the effective chat provider. A Custom server is still private,
        /// so the origin names it but the voice route stays local.
        /// </summary>
        SpeechOrigin SpeechOriginFor(bool privateMode, string providerId)
        {
            if (privateMode && string.Equals(providerId, ChatDefaults.CustomId, StringComparison.OrdinalIgnoreCase))
            {
                return new SpeechOrigin
                {
                    ChatProviderId = ChatDefaults.CustomId,
                    Model = settings != null ? settings.privateModel : string.Empty,
                    Private = true,
                    BaseUrl = settings != null ? settings.privateBaseUrl : string.Empty
                };
            }

            var local = privateMode || ActiveChatLabel.IsLocal(providerId);
            return new SpeechOrigin
            {
                ChatProviderId = local ? ChatDefaults.LocalId : providerId,
                Model = local
                    ? (settings != null ? settings.localModel : string.Empty)
                    : (settings != null ? settings.model : string.Empty),
                Private = privateMode,
                BaseUrl = local ? string.Empty : (settings != null ? settings.baseUrl : string.Empty)
            };
        }

        /// <summary>
        /// JUH-291: build the Light persona cache once, on the local route. It runs on the main
        /// thread like every other chat call (the transport needs it); awaiting the reply does not
        /// block the chat. The request is gate-closed and stays on this PC. A failure logs one line
        /// without any persona text, and the next Light message tries again.
        /// </summary>
        async void EnsureCondensedPersona(IChatProvider provider)
        {
            if (_condensingPersona)
                return;
            var folder = PersonaCondensedCache.PersonasFolder(UserDataFolder.ApplicationData);
            var id = MemoryRuntime.PersonaId;
            var description = settings != null ? settings.systemPrompt : string.Empty;

            if (folder == null || string.IsNullOrEmpty(id) || string.IsNullOrWhiteSpace(description) ||
                PersonaCondensedCache.TryRead(folder, id, description, out _))
                return;
            _condensingPersona = true;
            try
            {
                var result = await PersonaCondenser.CondenseAsync(provider, id, description,
                    PersonaCondensedCache.Budget, true, false, CancellationToken.None);
                if (!result.Ok)
                    Debug.LogWarning("Light persona: condensing failed (" + result.Failure + ")");
                else if (!PersonaCondensedCache.Save(folder, id, description, result.Text))
                    Debug.LogWarning("Light persona: the condensed persona could not be saved.");
            }
            catch (Exception e)
            {
                Debug.LogWarning("Light persona: condensing failed (" + e.GetType().Name + ")");
            }
            finally
            {
                _condensingPersona = false;
            }
        }

        /// <summary>JUH-288: the real context of the provider that will answer, or the default.</summary>
        static int ProviderContextTokens(IChatProvider provider)
        {
            var sized = provider as IChatContextSize;
            return sized != null && sized.ContextTokens > 0
                ? sized.ContextTokens
                : AnimationPromptBudget.ContextTokens;
        }
        string DirectorSuffix()
        {
            var director = GetComponent<Director>();
            var suffix = director == null ? string.Empty : director.SystemPromptSuffix;
            var look = GetComponent<IScreenLook>();
            if (look != null)
            {
                if (look.AutoLookEnabled)
                    suffix += ScreenLookCue.PromptLine;
                suffix += ScreenObservationMemory.PromptLine();
            }
            return suffix;
        }

        void OnLookClick()
        {
            if (Presenter.Look() != ChatLookResult.Missing || _conversation == null)
                return;

            _conversation.AddSystem(ChatPresenter.ScreenLookMissing);
            RefreshTranscript(true);
        }

        async void Dispatch(IChatProvider provider, string text, string prompt, float temperature, int maxTokens, CancellationToken token, ChatTurnOptions options, bool remember, bool keepsLocal = false)
        {
            var result = await _exchange.Run(provider, text, prompt, temperature, maxTokens, token, options);
            if (options != null && options.Image != null)
                options.Image.Wipe();
            if (!_alive)
                return;

            if (remember)
                _retryAvailable = _retryIsOrdinary && !result.Ok;

            if (result.Ok)
            {
                ApplyCue();
                if (remember)
                    ApplyRoomAction();
                ApplyForcedStrip(result.Text);
                if (remember)
                {
                    SessionReplyFinished(provider, text, result.Text, keepsLocal);
                    SaveRollingCheckpoint();
                    MaybeUpdateSceneDigest();
                    CaptureMemory(provider, text, result.Text, keepsLocal);
                }
                if (remember && ScreenLookCue.Requests(result.Text))
                {
                    var look = GetComponent<IScreenLook>();
                    if (look != null && look.RequestAutoLook())
                        Debug.Log("Screen look: the reply asked for a look");
                }
            }
            else
            {
                _forceStrip = false;
            }

            BindSpeech();
            if (_speech != null && _cancel != null && _cancel.Token.Equals(token))
            {
                if (result.Ok)
                    _speech.CompleteUtterance();
                else
                    _speech.Cancel();
            }

            // JUH-169: the reply itself stays out of Player.log (private mode and 18+ chats too).
            if (result.Ok && remember)
                Debug.Log("Chat reply: " + (result.Text != null ? result.Text.Length : 0) + " chars");
            else if (result.Ok)
                Debug.Log("Screen look finished");
            else if (!string.IsNullOrEmpty(result.LogMessage))
                Debug.LogWarning(result.LogMessage);
            else if (!string.IsNullOrEmpty(result.UserMessage))
                Debug.Log("Chat error: " + result.UserMessage);

            RefreshTranscript(true);
        }

        /// <summary>True while the last user turn failed and can be sent again.</summary>
        public bool CanRetryLast
        {
            get
            {
                return _retryAvailable && _retryIsOrdinary && _conversation != null && !_conversation.IsBusy &&
                    _retryText.Length > 0 &&
                    string.Equals(_conversation.LastUserText, _retryText, StringComparison.Ordinal);
            }
        }

        /// <summary>
        /// Resend the last failed user turn without adding a second user message. The route
        /// must still match the route that failed, so a private turn is never sent public.
        /// </summary>
        public bool RetryLastTurn()
        {
            if (!CanRetryLast)
                return false;
            var privacy = GetComponent<IPrivacyMode>();
            var privateNow = IntimateExpressions.KeepsLocal(privacy != null && privacy.PrivateMode);
            if (privateNow != _retryPrivate)
            {
                _conversation.AddSystem("Switch back to the same privacy mode to retry this message.");
                RefreshTranscript(true);
                return false;
            }

            if (!_conversation.RemoveLastReply())
                return false;
            _retryAvailable = false;
            if (TrySend(_retryText, false, _retryAdult, true))
                return true;

            // The send stopped before it started; the user line is still there.
            _retryAvailable = true;
            RefreshTranscript(true);
            return false;
        }

        void CancelReply()
        {
            BindSpeech();
            if (_speech != null)
                _speech.Cancel();
            if (_cancel != null)
                _cancel.Cancel();
        }

        void OnActionClick()
        {
            var result = Presenter.PrimaryAction(_input != null ? _input.text : string.Empty);
            if (result == ChatActionResult.Sent && _input != null)
            {
                _input.text = string.Empty;
                _input.ActivateInputField();
            }
        }

        void SaveKey()
        {
            if (_conversation == null)
                return;

            var key = _keyInput != null ? (_keyInput.text ?? string.Empty).Trim() : string.Empty;
            if (key.Length == 0)
            {
                _conversation.AddSystem("Enter an API key first.");
                RefreshTranscript(true);
                return;
            }

            try
            {
                ApiKeyFile.SavePreferred(key);
                if (_keyInput != null)
                    _keyInput.text = string.Empty;
                _conversation.AddSystem("API key saved on this PC.");
            }
            catch (Exception)
            {
                _conversation.AddSystem("Could not save the API key on this PC.");
            }

            RefreshTranscript(true);
        }

        void SetTalking(bool talking)
        {
            if (!_alive)
                return;

            var animator = GetComponent<IAvatarAnimator>();
            if (animator != null)
                animator.SetTalking(talking);
        }

        /// <summary>
        /// Asks the provider for durable facts after a reply, and stores them with the
        /// private flag of the send. Very short messages are skipped because they never
        /// carry a durable fact and every capture is a second request. The flag is the
        /// one from the send, so a gate that closes while the reply is in flight still
        /// stores an adult line as private.
        /// </summary>
        async void CaptureMemory(IChatProvider provider, string userText, string assistantText, bool keepsLocal)
        {
            if (provider == null || string.IsNullOrEmpty(userText) || WordCount(userText) < 3)
                return;

            try
            {
                await MemoryCapture.CaptureAsync(provider, userText, assistantText, keepsLocal, MemoryRuntime.Store);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Memory: capture failed (" + e.GetType().Name + ")");
            }
        }

        static int WordCount(string text)
        {
            var count = 0;
            var inWord = false;
            for (var i = 0; i < text.Length; i++)
            {
                var whitespace = char.IsWhiteSpace(text[i]);
                if (!whitespace && !inWord)
                    count++;
                inWord = !whitespace;
            }

            return count;
        }

        /// <summary>
        /// JUH-250 phase 3: the room action her finished reply chose, if this turn offered one. The
        /// room view checks it against the room as it is now; a closed room drops it here.
        /// </summary>
        bool _roomActionOffered;
        string _roomActionPersona;

        void ApplyRoomAction()
        {
            if (!_roomActionOffered)
                return;
            _roomActionOffered = false;
            var action = RoomModelActions.FromTag(_exchange.LastCueTag);
            if (action == RoomModelAction.None)
            {
                Debug.Log("Her room: her reply chose no room action.");
                return;
            }

            // The reply belongs to the persona it was sent to; after a switch it doesn't move the new one.
            if (!string.Equals(_roomActionPersona, MemoryRuntime.PersonaId, StringComparison.Ordinal))
            {
                Debug.Log("Her room: her reply chose sit_near_you, but the persona changed; dropped.");
                return;
            }

            Debug.Log("Her room: her reply chose sit_near_you" + (HerRoomNow.Request(action) ? "." : ", but the room has closed."));
        }

        /// <summary>
        /// Hands the cue parsed from the finished reply to the director. The tag itself
        /// never reached the transcript or speech, so the avatar reacts to what was said
        /// rather than to markup.
        /// </summary>
        int _moodCueSerial;

        void ApplyCue()
        {
            // What the model really wrote, so a missing or broken cue shows in Player.log.
            Debug.Log(AnimationCueParser.DescribeTag(_exchange.LastCueTag, _exchange.LastCueStatus));
            Debug.Log(EmotionNames.FormatFieldLog(_exchange.LastCue.EmotionField));

            // JUH-134: a hit secret or a landed relationship event keeps the pink feedback
            // look in the transcript. This is display metadata only; it is never sent back
            // to the model or added to the reply text.
            if (_conversation != null
                && (!string.IsNullOrEmpty(_exchange.LastCue.Secret)
                    || _exchange.LastCue.Landed != LandingEvent.Neutral))
                _conversation.MarkLastAssistantFeedback();
            // JUH-177: what kind of private chapter this is, from the cue only (never its text).
            if (_conversation != null && _conversation.MarkLocalNow)
                _privateChapter.Note(_exchange.LastCue.Landed, _exchange.LastCue.Heat, _exchange.LastCue.EmotionField, CompanionMoodNow.Shown, _lastSendAdult);
            // JUH-108: the new chat fires each cue at its own line and reports the mood there.
            if (_replyCuesElsewhere)
            {
                _moodCueSerial = _exchange.CueSerial;
                return;
            }
            // JUH-103 phase 2: the director shades the cue by the mood she had before this
            // reply, so it plays first and the cue moves the mood after.
            var director = GetComponent<Director>();
            if (director != null)
                director.Play(_exchange.LastCue);
            // JUH-103: her own cue moves her lasting mood, once per finished reply. The
            // screen-look remark paths call this without a new reply, and must not push the
            // last cue again.
            if (_exchange.CueSerial != _moodCueSerial)
            {
                _moodCueSerial = _exchange.CueSerial;
                CompanionMoodInputs.ReportCue(_exchange.LastCue);
            }
        }

        /// <summary>
        /// Small models sometimes describe clothes coming off without adding reaction="strip".
        /// When her own reply narrates it (and does not refuse), force only the avatar cue.
        /// The user asking is not enough: she may say no. No text is added to her reply, the
        /// transcript or the prompt.
        /// </summary>
        void ApplyForcedStrip(string reply)
        {
            if (!_forceStrip)
                return;
            _forceStrip = false;
            if (!IntimateExpressions.Active || IntimateExpressions.Undressed)
                return;
            if (!ClothingIntent.ReplyRemovesClothing(reply))
                return;

            var cue = _exchange.LastCue;
            if (string.Equals(cue.Reaction, "strip", System.StringComparison.OrdinalIgnoreCase)
                || IntimateExpressions.IsNakedCue(cue.Reaction))
                return;

            var director = GetComponent<Director>();
            if (director == null)
                return;
            director.Play(new AnimationCue(cue.Emotion, cue.Intensity, cue.Gesture, cue.Direction,
                cue.EmotionField, "strip", cue.Landed, cue.Secret, cue.Heat));
            Debug.Log("Clothing: forced strip because the user removed clothing and the reply had no strip cue");
        }

        /// <summary>
        /// A direct "remember this" is stored immediately. It is a local side effect only:
        /// the reply is not asked to announce it and no extra text is added to the model.
        /// </summary>
        void RememberExplicit(string text, bool privateMode)
        {
            string memory;
            if (!MemoryCommands.TryExtract(text, out memory))
                return;
            try
            {
                var store = MemoryRuntime.Store;
                if (store == null)
                    return;
                // JUH-134 review: kept as the user's words, so "I hate pickles" is never read as hers.
                var stored = MemoryCommands.Stored(memory);
                store.AddFact(stored, privateMode, MemoryFactExtractor.IsCoreFact(memory));
                RelationshipTimeline.ForStore(store).AddExplicit(stored, privateMode, DateTime.UtcNow);
                Debug.Log("Memory: explicit request stored");
            }
            catch (Exception e)
            {
                Debug.LogWarning("Memory: explicit request failed (" + e.GetType().Name + ")");
            }
        }

        public void ShowSpeechNote(string message)
        {
            if (!_alive || _conversation == null || string.IsNullOrWhiteSpace(message))
                return;

            _conversation.AddSystem(message);
            RefreshTranscript(true);
        }

        void ForwardSpeech(string piece)
        {
            BindSpeech();
            if (_speech != null)
                _speech.Append(piece);
        }

        void BindSpeech()
        {
            if (_speech == null)
                _speech = _speechOverride ?? GetComponent<ISpeechOutput>();
        }

        void OnMuteClick()
        {
            Presenter.ToggleMute();
            RefreshMuteLabel();
        }

        void RefreshModelBadge()
        {
            if (_modelBadge == null || settings == null)
                return;

            var privacy = GetComponent<IPrivacyMode>();
            var privateMode = IntimateExpressions.KeepsLocal(privacy != null && privacy.PrivateMode);
            var provider = settings != null
                ? PrivateChatRouting.ProviderId(privateMode, settings.providerId, settings.privateEndpointType)
                : string.Empty;
            var grok = settings != null ? settings.model ?? string.Empty : string.Empty;
            var local = settings != null ? settings.localModel ?? string.Empty : string.Empty;
            var privateModel = settings != null ? settings.privateModel ?? string.Empty : string.Empty;
            if (_modelBadge.text.Length > 0
                && privateMode == _badgePrivate
                && string.Equals(provider, _badgeProvider, StringComparison.Ordinal)
                && string.Equals(grok, _badgeGrok, StringComparison.Ordinal)
                && string.Equals(local, _badgeLocal, StringComparison.Ordinal)
                && string.Equals(privateModel, _badgePrivateModel, StringComparison.Ordinal))
                return;

            _badgePrivate = privateMode;
            _badgeProvider = provider;
            _badgeGrok = grok;
            _badgeLocal = local;
            _badgePrivateModel = privateModel;
            var localNow = privateMode || ActiveChatLabel.IsLocal(provider);
            _modelBadge.color = localNow
                ? new Color(0.72f, 0.90f, 0.78f, 0.96f)
                : new Color(0.98f, 0.86f, 0.62f, 0.96f);
            _modelBadge.text = ActiveChatLabel.Format(provider, privateMode, grok, local, privateModel);
        }

        void RefreshMuteLabel()
        {
            if (_muteLabel == null)
                return;

            BindSpeech();
            _muteLabel.text = ChatPresenter.MuteLabelFor(_speech != null && _speech.IsMuted);
        }

        void RefreshMic()
        {
            BindTalk();
            var recording = _talk != null && _talk.IsRecording;
            var waiting = _talk != null && _talk.IsTranscribing;
            if (recording && !_wasRecording && !_visible)
                SetVisible(true, false);
            _wasRecording = recording;
            if (_micLabel != null)
                _micLabel.text = ChatPresenter.MicLabelFor(recording, waiting);
            if (_micImage != null)
                _micImage.color = recording
                    ? new Color(0.72f, 0.16f, 0.18f, 1f)
                    : new Color(0.36f, 0.28f, 0.46f, 1f);
        }

        void BindTalk()
        {
            if (_talk == null)
                _talk = GetComponent<IPushToTalk>();
        }

        void SetMicHeld(bool held)
        {
            BindTalk();
            if (_talk != null)
                _talk.SetButtonHeld(held);
        }

        void SetVisible(bool visible, bool focusInput)
        {
            _visible = visible;
            if (_panel != null)
                _panel.SetActive(visible);
            UserPrefs.SetInt(OpenPref, visible ? 1 : 0);
            if (!visible)
            {
                if (_input != null)
                    _input.DeactivateInputField();
                if (_keyInput != null)
                    _keyInput.DeactivateInputField();
                DebugInputGuard.SetTextFieldFocused(false);
                _guiRect = new Rect(0f, 0f, 0f, 0f);
                return;
            }

            RefreshPlacement();
            if (focusInput)
                FocusInput();
        }

        void FocusInput()
        {
            var typing = GetComponent<ITypingFocus>();
            if (typing != null)
                typing.FocusForTyping();
            if (_input == null)
                return;

            _input.ActivateInputField();
            _input.Select();
        }

        void EnsureCamera()
        {
            if (_canvas == null)
                return;

            var camera = Camera.main;
            if (camera == null)
            {
                if (_canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                    _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                return;
            }

            if (_canvas.renderMode != RenderMode.ScreenSpaceCamera || _canvas.worldCamera != camera)
            {
                _canvas.renderMode = RenderMode.ScreenSpaceCamera;
                _canvas.worldCamera = camera;
                _canvas.planeDistance = 0.5f;
            }
        }

        void RefreshPlacement()
        {
            if (!_visible)
                return;

            var gap = sideGap;
            if (float.IsNaN(gap) || gap < 0f)
                gap = 0f;

            var screenWidth = Screen.width;
            var screenHeight = Screen.height;
            var visible = VisibleRect(screenWidth, screenHeight);
            var anchorX = ResolveAnchorX(screenWidth);
            var column = ChatPanelPlacement.Column(anchorX, ChatPanelPlacement.BodyWidth, screenWidth, screenHeight);
            var placed = ChatPanelPlacement.Place(screenWidth, screenHeight, column, gap, _panelOnLeft);
            _guiRect = ChatPanelPlacement.ClampInside(placed, visible);
            _panelOnLeft = _guiRect.x + _guiRect.width * 0.5f < anchorX;
            LogPlacement(screenWidth, screenHeight, visible);
            if (_panelRect == null)
                return;

            _panelRect.anchorMin = new Vector2(0f, 1f);
            _panelRect.anchorMax = new Vector2(0f, 1f);
            _panelRect.pivot = new Vector2(0f, 1f);
            var canvasOrigin = Vector2.zero;
            if (_canvas != null)
            {
                var pixel = _canvas.pixelRect;
                if (pixel.width > 1f && pixel.height > 1f)
                {
                    var gui = ChatPanelPlacement.FromBottomLeft(pixel, screenHeight);
                    canvasOrigin = new Vector2(gui.x, gui.y);
                }
            }

            _panelRect.anchoredPosition = new Vector2(_guiRect.x - canvasOrigin.x, -(_guiRect.y - canvasOrigin.y));
            _panelRect.sizeDelta = new Vector2(_guiRect.width, _guiRect.height);
        }

        Rect VisibleRect(float screenWidth, float screenHeight)
        {
            var screen = new Rect(0f, 0f, screenWidth, screenHeight);
            var visible = screen;
            if (_canvas != null)
            {
                var pixel = _canvas.pixelRect;
                if (pixel.width > 1f && pixel.height > 1f)
                    visible = ChatPanelPlacement.Intersect(visible, ChatPanelPlacement.FromBottomLeft(pixel, screenHeight));
            }

            var safe = Screen.safeArea;
            if (safe.width > 1f && safe.height > 1f)
                visible = ChatPanelPlacement.Intersect(visible, ChatPanelPlacement.FromBottomLeft(safe, screenHeight));

            if (_desktop == null)
                _desktop = GetComponent<IDesktopWindow>();
            if (_desktop != null && _desktop.TryGetDesktopWindow(out var window))
            {
                var gui = ChatPanelPlacement.VisibleGui(
                    screenWidth,
                    screenHeight,
                    window.Left,
                    window.Top,
                    window.Right,
                    window.Bottom,
                    window.WorkLeft,
                    window.WorkTop,
                    window.WorkRight,
                    window.WorkBottom);
                visible = ChatPanelPlacement.Intersect(visible, gui);
            }

            if (visible.width < 1f || visible.height < 1f)
                return screen;
            return visible;
        }

        float ResolveAnchorX(float screenWidth)
        {
            if (!TryReadAnchor(out var target, out var source))
            {
                if (_anchorReady)
                    return _anchorX;

                target = screenWidth * 0.5f;
                source = 0;
            }

            if (source != _anchorSource)
            {
                _anchorReady = false;
                _anchorSource = source;
            }

            _anchorX = ChatPanelPlacement.SmoothAnchor(
                _anchorX,
                target,
                Time.unscaledDeltaTime,
                _anchorReady,
                out _anchorReady,
                deadZone: 24f,
                maxSpeed: 420f);
            return _anchorX;
        }

        bool TryReadAnchor(out float screenX, out int source)
        {
            screenX = 0f;
            source = 0;
            var camera = Camera.main;
            if (camera == null)
                return false;

            if (_anchor == null)
                _anchor = GetComponent<IAvatarAnchor>();
            if (_anchor != null && _anchor.TryGetAnchor(out var world))
            {
                var point = camera.WorldToScreenPoint(world);
                if (point.z > 0f)
                {
                    screenX = point.x;
                    source = 1;
                    return true;
                }
            }

            if (_placeholder == null)
            {
                var found = GameObject.Find("Placeholder Avatar");
                if (found != null)
                    _placeholder = found.transform;
            }

            if (_placeholder != null)
            {
                var point = camera.WorldToScreenPoint(_placeholder.position + Vector3.up);
                if (point.z > 0f)
                {
                    screenX = point.x;
                    source = 2;
                    return true;
                }
            }

            return false;
        }

        void LogPlacement(float screenWidth, float screenHeight, Rect visible)
        {
            var x = Mathf.RoundToInt(_guiRect.x);
            var y = Mathf.RoundToInt(_guiRect.y);
            var w = Mathf.RoundToInt(_guiRect.width);
            var h = Mathf.RoundToInt(_guiRect.height);
            var sw = Mathf.RoundToInt(screenWidth);
            var sh = Mathf.RoundToInt(screenHeight);
            var vx = Mathf.RoundToInt(visible.x);
            var vy = Mathf.RoundToInt(visible.y);
            var vw = Mathf.RoundToInt(visible.width);
            var vh = Mathf.RoundToInt(visible.height);
            var changed = !_placementLogged
                || x != _logX || y != _logY || w != _logW || h != _logH
                || sw != _logScreenW || sh != _logScreenH
                || vx != _logVisibleX || vy != _logVisibleY || vw != _logVisibleW || vh != _logVisibleH;
            if (!changed)
                return;
            if (_placementLogged && Time.unscaledTime - _placementLogAt < 1f)
                return;

            _placementLogged = true;
            _placementLogAt = Time.unscaledTime;
            _logX = x;
            _logY = y;
            _logW = w;
            _logH = h;
            _logScreenW = sw;
            _logScreenH = sh;
            _logVisibleX = vx;
            _logVisibleY = vy;
            _logVisibleW = vw;
            _logVisibleH = vh;
            Debug.Log(string.Format(
                CultureInfo.InvariantCulture,
                "ChatPanel: pos {0} {1} size {2}x{3} screen {4}x{5} visible {6} {7} {8}x{9}",
                x, y, w, h, sw, sh, vx, vy, vw, vh));
        }

        /// <summary>
        /// JUH-174: the readable copy of a floating change in the chat box. <paramref name="change"/>
        /// is the piece's kind as a number; an 18+ one shows only while the gate is open.
        /// </summary>
        public void AddChangeLine(string text, int change, bool adult)
        {
            if (_conversation == null)
                return;
            _conversation.AddChange(text, change, adult);
            RefreshTranscript(true);
        }

        // ---- JUH-177: private and public --------------------------------------------------

        readonly PrivateChapter _privateChapter = new PrivateChapter();
        bool _lastSendAdult;
        int _privacyShown = -1;

        /// <summary>
        /// Keeps the transcript's private flag in step with private mode (lines added while it is
        /// on stay local-only), and writes a note when the user switches.
        /// </summary>
        void SyncPrivacy()
        {
            if (_conversation == null)
                return;
            var privacy = GetComponent<IPrivacyMode>();
            var privateNow = IntimateExpressions.KeepsLocal(privacy != null && privacy.PrivateMode);
            _conversation.MarkLocalNow = privateNow;
            var shown = privateNow ? 1 : 0;
            if (shown == _privacyShown)
                return;
            var first = _privacyShown < 0;
            _privacyShown = shown;
            if (first)
                return;

            // JUH-188: a mode switch is a session boundary. Capture the old side before the
            // switch note, so private lines become private memories immediately.
            // JUH-189: the new mode is already on. Close with the chapter's own privacy,
            // not with the gate that just opened.
            // JUH-286: note the private chapter first, because the boundary moves the window
            // past its lines. Only the flag crosses, never the lines.
            _privateChapter.NoteSwitch(privateNow, _conversation.AnyLocalOnlyFrom(_sessionStartLine));
            if (_sessionUserMessages > 0 && !_conversation.IsBusy)
                EndSession("a mode switch", SessionMemories.DefaultTimeoutSeconds, null, true);

            _conversation.AddSystem(PrivateChapterPrompt.SwitchNote(privateNow, PrivateChapterNow.Hint));
            Debug.Log("Chat: switched to " + (privateNow ? "private" : "public") + " mode");
            RefreshTranscript(true);
        }

        /// <summary>The chat box switch: private mode on or off, saved like the setting.</summary>
        public bool PrivateNow
        {
            get
            {
                var privacy = GetComponent<IPrivacyMode>();
                return privacy != null && privacy.PrivateMode;
            }
        }

        void RefreshTranscript(bool force)
        {
            if (_conversation == null || _content == null)
                return;

            // The panel width follows her placement, so a resize re-wraps the messages even
            // when no new message arrived (Bugbot on #64).
            var width = _content.rect.width;
            if (width < 8f)
                width = Mathf.Max(8f, _guiRect.width - 16f);
            var textWidth = Mathf.Max(8f, width - 8f);
            var widthChanged = Mathf.Abs(textWidth - _laidOutWidth) > 0.5f;
            var newContent = force || _shownRevision != _conversation.Revision;
            if (!newContent && !widthChanged)
                return;

            // A reader at the latest message stays there through a resize; one scrolled up
            // keeps their place (Bugbot on #64).
            var atBottom = _scroll == null || _scroll.verticalNormalizedPosition <= 0.01f;
            _shownRevision = _conversation.Revision;
            _view.Update(_conversation.Lines);
            _laidOutWidth = textWidth;

            var count = _view.Count;
            while (_messageTexts.Count < count)
                AddMessageText();

            var measure = false;
            for (var i = 0; i < _messageTexts.Count; i++)
            {
                var text = _messageTexts[i];
                if (i >= count)
                {
                    // Unused: empty and hidden, so it holds no mesh.
                    if (text.gameObject.activeSelf)
                    {
                        text.text = string.Empty;
                        text.gameObject.SetActive(false);
                    }

                    continue;
                }

                if (!text.gameObject.activeSelf)
                    text.gameObject.SetActive(true);
                if (_view.Changed(i) || widthChanged || _messageHeights[i] <= 0f)
                {
                    text.text = _view.Entry(i);
                    text.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, textWidth);
                    _messageHeights[i] = -1f;
                    measure = true;
                }
            }

            if (measure)
            {
                Canvas.ForceUpdateCanvases();
                for (var i = 0; i < count; i++)
                {
                    if (_messageHeights[i] < 0f)
                        _messageHeights[i] = Mathf.Max(8f, _messageTexts[i].preferredHeight);
                }
            }

            var y = 0f;
            for (var i = 0; i < count; i++)
            {
                var rect = _messageTexts[i].rectTransform;
                rect.anchoredPosition = new Vector2(4f, -y);
                rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, _messageHeights[i]);
                y += _messageHeights[i] + MessageSpacing;
            }

            var height = Mathf.Max(8f, y - MessageSpacing);
            _content.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            _content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            // New content jumps to the latest message. A resize keeps a reader at the bottom
            // there, and leaves someone reading older messages where they were.
            if (_scroll != null && (newContent || atBottom))
                _scroll.verticalNormalizedPosition = 0f;
        }

        void AddMessageText()
        {
            var text = CreateText(_content, _transcriptFont, 14, TextAnchor.UpperLeft, string.Empty);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            var rect = text.rectTransform;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(Mathf.Max(8f, _laidOutWidth), 8f);
            _messageTexts.Add(text);
            _messageHeights.Add(-1f);
        }

        void BuildUi()
        {
            var font = BuiltinFont();
            _whiteTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _whiteTexture.hideFlags = HideFlags.HideAndDontSave;
            _whiteTexture.SetPixel(0, 0, Color.white);
            _whiteTexture.Apply();
            _white = Sprite.Create(_whiteTexture, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 1f);
            _white.hideFlags = HideFlags.HideAndDontSave;

            _canvasObject = new GameObject("ChatCanvas");
            _canvasObject.transform.SetParent(transform, false);
            _canvasObject.hideFlags = HideFlags.DontSave;
            _canvas = _canvasObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceCamera;
            _canvas.planeDistance = 0.5f;
            _canvas.sortingOrder = 50;
            var scaler = _canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.scaleFactor = 1f;
            _canvasObject.AddComponent<GraphicRaycaster>();
            EnsureEventSystem();
            EnsureCamera();

            _modelBadge = CreateText(_canvasObject.transform, font, 13, TextAnchor.UpperLeft, string.Empty);
            _modelBadge.rectTransform.anchorMin = new Vector2(0f, 1f);
            _modelBadge.rectTransform.anchorMax = new Vector2(0f, 1f);
            _modelBadge.rectTransform.pivot = new Vector2(0f, 1f);
            _modelBadge.rectTransform.anchoredPosition = new Vector2(12f, -104f);
            _modelBadge.rectTransform.sizeDelta = new Vector2(460f, 36f);
            _modelBadge.horizontalOverflow = HorizontalWrapMode.Wrap;
            _modelBadge.verticalOverflow = VerticalWrapMode.Truncate;
            _modelBadge.raycastTarget = false;
            RefreshModelBadge();

            _panel = new GameObject("ChatPanel");
            _panel.transform.SetParent(_canvasObject.transform, false);
            _panelRect = _panel.AddComponent<RectTransform>();
            var panelImage = _panel.AddComponent<Image>();
            panelImage.sprite = _white;
            panelImage.color = new Color(0.10f, 0.09f, 0.14f, 0.94f);
            panelImage.raycastTarget = true;

            var title = CreateText(_panel.transform, font, 14, TextAnchor.MiddleLeft, "Chat   F10");
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.pivot = new Vector2(0f, 1f);
            title.rectTransform.anchoredPosition = new Vector2(8f, 0f);
            title.rectTransform.sizeDelta = new Vector2(-140f, 28f);
            title.raycastTarget = false;

            var mute = CreateButton(_panel.transform, font, "Mute", OnMuteClick);
            var muteRect = mute.GetComponent<RectTransform>();
            muteRect.anchorMin = new Vector2(1f, 1f);
            muteRect.anchorMax = new Vector2(1f, 1f);
            muteRect.pivot = new Vector2(1f, 1f);
            muteRect.anchoredPosition = new Vector2(-74f, -4f);
            muteRect.sizeDelta = new Vector2(52f, 22f);
            _muteLabel = mute.GetComponentInChildren<Text>();

            var action = CreateButton(_panel.transform, font, "Send", OnActionClick);
            var actionRect = action.GetComponent<RectTransform>();
            actionRect.anchorMin = new Vector2(1f, 1f);
            actionRect.anchorMax = new Vector2(1f, 1f);
            actionRect.pivot = new Vector2(1f, 1f);
            actionRect.anchoredPosition = new Vector2(-6f, -4f);
            actionRect.sizeDelta = new Vector2(64f, 22f);
            _actionLabel = action.GetComponentInChildren<Text>();

            _lookButton = CreateButton(_panel.transform, font, "What do you see?", OnLookClick);
            var look = _lookButton.gameObject;
            var lookRect = look.GetComponent<RectTransform>();
            lookRect.anchorMin = new Vector2(0f, 1f);
            lookRect.anchorMax = new Vector2(1f, 1f);
            lookRect.pivot = new Vector2(0.5f, 1f);
            lookRect.anchoredPosition = new Vector2(0f, -30f);
            lookRect.sizeDelta = new Vector2(-12f, 22f);
            _lookLabel = look.GetComponentInChildren<Text>();

            var scrollObject = new GameObject("History");
            scrollObject.transform.SetParent(_panel.transform, false);
            var scrollRect = scrollObject.AddComponent<RectTransform>();
            Stretch(scrollRect, 6f, 56f, 6f, 64f);
            _scroll = scrollObject.AddComponent<ScrollRect>();
            _scroll.horizontal = false;
            _scroll.vertical = true;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 24f;

            var viewport = new GameObject("Viewport");
            viewport.transform.SetParent(scrollObject.transform, false);
            var viewportRect = viewport.AddComponent<RectTransform>();
            Stretch(viewportRect, 0f, 0f, 0f, 0f);
            var viewportImage = viewport.AddComponent<Image>();
            viewportImage.sprite = _white;
            viewportImage.color = new Color(0.08f, 0.07f, 0.11f, 0.94f);
            viewport.AddComponent<RectMask2D>();
            _scroll.viewport = viewportRect;

            var content = new GameObject("Content");
            content.transform.SetParent(viewport.transform, false);
            _content = content.AddComponent<RectTransform>();
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = new Vector2(1f, 1f);
            _content.pivot = new Vector2(0.5f, 1f);
            _content.anchoredPosition = Vector2.zero;
            _content.sizeDelta = new Vector2(0f, 8f);
            _scroll.content = _content;

            // The messages are Texts created on demand under the content (RefreshTranscript).
            _transcriptFont = font;

            var mic = CreateHoldButton(_panel.transform, font, "Mic");
            var micRect = mic.GetComponent<RectTransform>();
            micRect.anchorMin = new Vector2(0f, 0f);
            micRect.anchorMax = new Vector2(0f, 0f);
            micRect.pivot = new Vector2(0f, 0f);
            micRect.anchoredPosition = new Vector2(6f, 34f);
            micRect.sizeDelta = new Vector2(44f, 26f);
            _micImage = mic.GetComponent<Image>();
            _micLabel = mic.GetComponentInChildren<Text>();

            _input = CreateField(_panel.transform, font, "Message", false);
            var inputRect = _input.GetComponent<RectTransform>();
            inputRect.anchorMin = new Vector2(0f, 0f);
            inputRect.anchorMax = new Vector2(1f, 0f);
            inputRect.pivot = new Vector2(0.5f, 0f);
            inputRect.anchoredPosition = new Vector2(23f, 34f);
            inputRect.sizeDelta = new Vector2(-58f, 26f);
            _input.onSubmit.AddListener(SubmitDraft);

            _keyInput = CreateField(_panel.transform, font, "API key", true);
            var keyRect = _keyInput.GetComponent<RectTransform>();
            keyRect.anchorMin = new Vector2(0f, 0f);
            keyRect.anchorMax = new Vector2(1f, 0f);
            keyRect.pivot = new Vector2(0.5f, 0f);
            keyRect.anchoredPosition = new Vector2(-28f, 4f);
            keyRect.sizeDelta = new Vector2(-68f, 26f);
            _keyInput.onSubmit.AddListener(_ => SaveKey());

            var save = CreateButton(_panel.transform, font, "Save", () => SaveKey());
            var saveRect = save.GetComponent<RectTransform>();
            saveRect.anchorMin = new Vector2(1f, 0f);
            saveRect.anchorMax = new Vector2(1f, 0f);
            saveRect.pivot = new Vector2(1f, 0f);
            saveRect.anchoredPosition = new Vector2(-6f, 4f);
            saveRect.sizeDelta = new Vector2(52f, 26f);
        }

        void EnsureEventSystem()
        {
            if (EventSystem.current != null)
                return;

            var system = new GameObject("EventSystem");
            system.transform.SetParent(transform, false);
            system.hideFlags = HideFlags.DontSave;
            system.AddComponent<EventSystem>();
            system.AddComponent<StandaloneInputModule>();
        }

        InputField CreateField(Transform parent, Font font, string placeholder, bool password)
        {
            var field = new GameObject(password ? "ApiKey" : "Message");
            field.transform.SetParent(parent, false);
            field.AddComponent<RectTransform>();
            var image = field.AddComponent<Image>();
            image.sprite = _white;
            image.color = new Color(0.18f, 0.16f, 0.22f, 1f);
            var input = field.AddComponent<InputField>();
            input.lineType = InputField.LineType.SingleLine;
            input.contentType = password ? InputField.ContentType.Password : InputField.ContentType.Standard;
            input.targetGraphic = image;

            var text = CreateText(field.transform, font, 14, TextAnchor.MiddleLeft, string.Empty);
            Stretch(text.rectTransform, 6f, 2f, 6f, 2f);
            text.supportRichText = false;
            var hint = CreateText(field.transform, font, 14, TextAnchor.MiddleLeft, placeholder);
            Stretch(hint.rectTransform, 6f, 2f, 6f, 2f);
            hint.fontStyle = FontStyle.Italic;
            hint.color = new Color(0.75f, 0.7f, 0.78f, 0.85f);
            hint.supportRichText = false;
            input.textComponent = text;
            input.placeholder = hint;
            return input;
        }

        GameObject CreateHoldButton(Transform parent, Font font, string label)
        {
            var buttonObject = new GameObject(label);
            buttonObject.transform.SetParent(parent, false);
            buttonObject.AddComponent<RectTransform>();
            var image = buttonObject.AddComponent<Image>();
            image.sprite = _white;
            image.color = new Color(0.36f, 0.28f, 0.46f, 1f);
            image.raycastTarget = true;
            var trigger = buttonObject.AddComponent<EventTrigger>();
            AddHold(trigger, EventTriggerType.PointerDown, true);
            AddHold(trigger, EventTriggerType.PointerUp, false);
            AddHold(trigger, EventTriggerType.PointerExit, false);
            var text = CreateText(buttonObject.transform, font, 12, TextAnchor.MiddleCenter, label);
            Stretch(text.rectTransform, 2f, 1f, 2f, 1f);
            text.raycastTarget = false;
            return buttonObject;
        }

        void AddHold(EventTrigger trigger, EventTriggerType type, bool held)
        {
            var entry = new EventTrigger.Entry();
            entry.eventID = type;
            entry.callback.AddListener(_ => SetMicHeld(held));
            trigger.triggers.Add(entry);
        }

        Button CreateButton(Transform parent, Font font, string label, UnityEngine.Events.UnityAction onClick)
        {
            var buttonObject = new GameObject(label);
            buttonObject.transform.SetParent(parent, false);
            buttonObject.AddComponent<RectTransform>();
            var image = buttonObject.AddComponent<Image>();
            image.sprite = _white;
            image.color = new Color(0.36f, 0.28f, 0.46f, 1f);
            var button = buttonObject.AddComponent<Button>();
            button.targetGraphic = image;
            var navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;
            button.onClick.AddListener(onClick);
            var text = CreateText(buttonObject.transform, font, 13, TextAnchor.MiddleCenter, label);
            Stretch(text.rectTransform, 2f, 1f, 2f, 1f);
            text.raycastTarget = false;
            return button;
        }

        static Text CreateText(Transform parent, Font font, int size, TextAnchor anchor, string value)
        {
            var textObject = new GameObject("Text");
            textObject.transform.SetParent(parent, false);
            var rect = textObject.AddComponent<RectTransform>();
            rect.sizeDelta = new Vector2(80f, 20f);
            var text = textObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.alignment = anchor;
            text.color = new Color(0.95f, 0.93f, 0.90f, 1f);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.supportRichText = false;
            text.text = value ?? string.Empty;
            return text;
        }

        static void Stretch(RectTransform rect, float left, float top, float right, float bottom)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        static Font BuiltinFont()
        {
            var font = HappiTypeface.Load() ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null)
                font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            return font;
        }
    }
}


