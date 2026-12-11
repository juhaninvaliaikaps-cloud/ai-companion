using System;
using AICompanion.Core;
using UnityEngine;

namespace AICompanion.Audio
{
    /// <summary>
    /// JUH-301: thin scene component for the plain <see cref="AmbiencePlayback"/>. It owns
    /// two fixed layer channels for the crossfade, a small pool of one-shot voices, and one
    /// door source. Place changes may allocate, but Update only loops over pre-created sources.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AmbienceManager : MonoBehaviour
    {
        public const int MaxLayers = 8;
        public const int OneShotVoices = 8;
        public const string FireplaceCondition = "fireplace";

        readonly AmbiencePlayback _playback = new AmbiencePlayback();
        PlaceAmbience[] _places = Array.Empty<PlaceAmbience>();
        Channel _current;
        Channel _previous;
        OneShotVoice[] _shots = Array.Empty<OneShotVoice>();
        AudioSource _door;
        GameObject _doorRoot;
        string _placeId = string.Empty;
        string _heardWeather;
        Vector2? _yardFeet;
        float _yardWindGain = 1f;

        public string PlaceId => _placeId;
        public AmbiencePlayback Playback => _playback;

        void Awake()
        {
            _places = Resources.LoadAll<PlaceAmbience>("Ambience");
            _current = new Channel(transform, "Ambience A");
            _previous = new Channel(transform, "Ambience B");
            _shots = new OneShotVoice[OneShotVoices];
            for (var i = 0; i < _shots.Length; i++)
                _shots[i] = new OneShotVoice(transform, "Ambience one-shot " + i);
            _doorRoot = new GameObject("Ambience door");
            _doorRoot.transform.SetParent(transform, false);
            _door = _doorRoot.AddComponent<AudioSource>();
            _door.playOnAwake = false;
            _door.loop = false;
            _door.spatialBlend = 0f;
            _door.dopplerLevel = 0f;
        }

        void OnDestroy()
        {
            _current?.Destroy();
            _previous?.Destroy();
            if (_shots != null)
            {
                for (var i = 0; i < _shots.Length; i++)
                    _shots[i]?.Destroy();
            }

            if (_doorRoot != null)
                Destroy(_doorRoot);
        }

        /// <summary>Called by the place view. An unknown/empty id fades out cleanly.</summary>
        public void SetPlace(string id)
        {
            var clean = (id ?? string.Empty).Trim();
            if (string.Equals(clean, _placeId, StringComparison.Ordinal))
                return;
            _placeId = clean;
            var place = Find(clean);
            var now = Time.unscaledTime;

            // Reuse the still-playing channel when the same place is reopened before its
            // fade-out finishes. Do not restart the loop from the beginning.
            if (place != null && _previous != null && ReferenceEquals(_previous.Place, place) && _previous.IsPlaying)
            {
                var oldCurrent = _current;
                _current = _previous;
                _previous = oldCurrent;
                _playback.SetPlace(place, now);
                FadeOtherOneShots(now, place);
                return;
            }

            var next = _previous;
            _previous = _current;
            _current = next;
            _current?.Fill(place);
            _playback.SetPlace(place, now);
            FadeOneShots(now);
        }

        /// <summary>Fireplace, or a pack weather id. The weight fades over two seconds. No effect when unchanged.</summary>
        public void SetCondition(string id, bool on)
        {
            if (string.IsNullOrEmpty(id))
                return;
            var now = Time.unscaledTime;
            var was = _playback.IsOn(id);
            if (was == on)
                return;
            _playback.SetCondition(id, on, now);
            if (was && !on)
                FadeConditionShots(id, now);
        }

        /// <summary>One door sound, on the Ambience group. The clip is the current place's, or the cabin's.</summary>
        public void PlayDoor()
        {
            if (_door == null)
                return;
            var place = _current != null && _current.Place != null ? _current.Place : Find("main-room");
            var clips = place != null ? place.door : null;
            if (clips == null || clips.Length == 0)
                return;
            var start = UnityEngine.Random.Range(0, clips.Length);
            for (var n = 0; n < clips.Length; n++)
            {
                var clip = clips[(start + n) % clips.Length];
                if (clip == null)
                    continue;
                _door.clip = clip;
                _door.pitch = 1f;
                _door.loop = false;
                _door.volume = 1f;
                AudioRouting.Route(_door, AudioBus.Ambience);
                _door.Play();
                return;
            }
        }

        void Update()
        {
            if (_current == null)
                return;
            PollWeather();
            var now = Time.unscaledTime;
            _playback.Tick(now);
            var currentWeight = _playback.CurrentWeight(now);
            var previousWeight = _playback.PreviousWeight(now);
            _current.Apply(currentWeight, _playback, now, _yardWindGain);
            _previous?.Apply(previousWeight, _playback, now, _yardWindGain);
            if (previousWeight <= 0f)
                _previous?.Stop();

            ApplyOneShots(now);

            PlaceAmbience.OneShot shot;
            float volume;
            float pitch;
            if (!_playback.TryTakeOneShot(now, out shot, out volume, out pitch))
                return;
            StartOneShot(shot, volume, pitch, _playback.Current);
        }

        /// <summary>The active pack event, already decided by home life. This only listens.</summary>
        void PollWeather()
        {
            var id = HomeNow.ActiveEvent ?? string.Empty;
            if (_heardWeather != null && string.Equals(_heardWeather, id, StringComparison.Ordinal))
                return;
            if (!string.IsNullOrEmpty(_heardWeather))
                SetCondition(_heardWeather, false);
            _heardWeather = id;
            if (id.Length > 0)
                SetCondition(id, true);
        }

        public static void SetPlaceOn(GameObject host, string id)
        {
            if (host == null)
                return;
            var manager = host.GetComponent<AmbienceManager>();
            if (manager == null)
                manager = host.AddComponent<AmbienceManager>();
            manager.SetPlace(id);
        }

        /// <summary>Updates the active yard using player feet in top-left normalized map coordinates and a 0–1 gust.</summary>
        public static void SetYardPerspectiveOn(GameObject host, Vector2 feet, float gust)
        {
            if (host == null || !host.TryGetComponent<AmbienceManager>(out var manager)
                || !string.Equals(manager.PlaceId, "yard", StringComparison.OrdinalIgnoreCase))
                return;
            manager._yardFeet = feet;
            manager._yardWindGain = YardSpatialAudio.WindGain(gust);
        }

        public static void SetConditionOn(GameObject host, string id, bool on)
        {
            if (host == null)
                return;
            var manager = host.GetComponent<AmbienceManager>();
            if (manager == null)
                manager = host.AddComponent<AmbienceManager>();
            manager.SetCondition(id, on);
        }

        /// <summary>The door glyph, and any later place switch, calls this. It does not change the door.</summary>
        public static void PlayDoorOn(GameObject host)
        {
            if (host == null)
                return;
            var manager = host.GetComponent<AmbienceManager>();
            if (manager == null)
                manager = host.AddComponent<AmbienceManager>();
            manager.PlayDoor();
        }

        PlaceAmbience Find(string id)
        {
            if (string.IsNullOrEmpty(id) || _places == null)
                return null;
            for (var i = 0; i < _places.Length; i++)
            {
                var place = _places[i];
                if (place != null && string.Equals(place.placeId, id, StringComparison.OrdinalIgnoreCase))
                    return place;
            }

            return null;
        }

        void FadeOneShots(float now)
        {
            if (_shots == null)
                return;
            for (var i = 0; i < _shots.Length; i++)
                _shots[i]?.Fade(now);
        }

        void FadeOtherOneShots(float now, PlaceAmbience keep)
        {
            if (_shots == null)
                return;
            for (var i = 0; i < _shots.Length; i++)
            {
                var voice = _shots[i];
                if (voice != null && !ReferenceEquals(voice.Place, keep))
                    voice.Fade(now);
            }
        }

        void FadeConditionShots(string id, float now)
        {
            if (_shots == null)
                return;
            for (var i = 0; i < _shots.Length; i++)
            {
                var voice = _shots[i];
                if (voice != null && voice.Active && string.Equals(voice.Condition, id, StringComparison.Ordinal))
                    voice.Fade(now);
            }
        }

        void ApplyOneShots(float now)
        {
            if (_shots == null)
                return;
            for (var i = 0; i < _shots.Length; i++)
                _shots[i]?.Tick(now, _yardFeet);
        }

        /// <summary>Plays an authored source on cue in the isolated yard route capture.</summary>
        public bool PlayYardEmitterForCapture(YardSpatialAudio.Emitter emitter)
        {
            if (_placeId != "yard" || _current?.Place == null || !_yardFeet.HasValue)
                return false;
            var place = _current.Place;
            foreach (var shot in place.oneShots)
            {
                if (shot?.clip == null || shot.yardEmitter != emitter)
                    continue;
                YardSpatialAudio.Mix(emitter, _yardFeet.Value, out var pan, out var gain);
                Debug.Log($"Yard route audio: {emitter}, pan {pan:F2}, gain {gain:F2}, clip {shot.clip.name}.");
                StartOneShot(shot, (shot.minVolume + shot.maxVolume) * 0.5f, 1f, place);
                return true;
            }

            return false;
        }

        void StartOneShot(PlaceAmbience.OneShot shot, float volume, float pitch, PlaceAmbience place)
        {
            if (shot == null || shot.clip == null || _shots == null)
                return;
            for (var i = 0; i < _shots.Length; i++)
            {
                var voice = _shots[i];
                if (voice == null || voice.Active)
                    continue;
                voice.Start(shot, volume, pitch, place, _yardFeet);
                return;
            }
        }

        sealed class Channel
        {
            readonly AudioSource[] _sources = new AudioSource[MaxLayers];
            PlaceAmbience.LoopLayer[] _layers = Array.Empty<PlaceAmbience.LoopLayer>();
            PlaceAmbience.ConditionalLoop[] _groups = Array.Empty<PlaceAmbience.ConditionalLoop>();
            int _loopCount;
            GameObject _root;

            public PlaceAmbience Place { get; private set; }

            public Channel(Transform parent, string name)
            {
                _root = new GameObject(name);
                _root.transform.SetParent(parent, false);
                for (var i = 0; i < _sources.Length; i++)
                {
                    _sources[i] = _root.AddComponent<AudioSource>();
                    _sources[i].playOnAwake = false;
                    _sources[i].loop = true;
                    _sources[i].spatialBlend = 0f;
                    _sources[i].dopplerLevel = 0f;
                }
            }

            public bool IsPlaying
            {
                get
                {
                    for (var i = 0; i < _sources.Length; i++)
                        if (_sources[i] != null && _sources[i].isPlaying)
                            return true;
                    return false;
                }
            }

            public void Fill(PlaceAmbience place)
            {
                Stop();
                Place = place;
                _layers = place == null || place.loops == null ? Array.Empty<PlaceAmbience.LoopLayer>() : place.loops;
                _groups = place == null || place.conditionalLoops == null
                    ? Array.Empty<PlaceAmbience.ConditionalLoop>()
                    : place.conditionalLoops;
                _loopCount = _layers.Length < _sources.Length ? _layers.Length : _sources.Length;
                for (var i = 0; i < _loopCount; i++)
                {
                    var layer = _layers[i];
                    if (layer == null || layer.clip == null)
                        continue;
                    var source = _sources[i];
                    source.clip = layer.clip;
                    source.volume = 0f;
                    source.loop = true;
                    source.pitch = 1f;
                    AudioRouting.Route(source, layer.nature ? AudioBus.Nature : AudioBus.Ambience);
                    source.Play();
                }

                for (var i = _loopCount; i < _sources.Length; i++)
                {
                    var source = _sources[i];
                    if (source == null)
                        continue;
                    source.Stop();
                    source.clip = null;
                }
            }

            public void Apply(float weight, AmbiencePlayback playback, float now, float yardWindGain)
            {
                var placeWeight = Mathf.Clamp01(weight);
                for (var i = 0; i < _loopCount; i++)
                {
                    var source = _sources[i];
                    if (source == null || source.clip == null)
                        continue;
                    var layer = i < _layers.Length ? _layers[i] : null;
                    if (layer == null || layer.clip != source.clip)
                        continue;
                    var gain = layer.yardWind ? yardWindGain : 1f;
                    source.volume = Mathf.Clamp01(layer.volume * placeWeight * gain);
                }

                for (var g = 0; g < _groups.Length && _loopCount + g < _sources.Length; g++)
                {
                    var source = _sources[_loopCount + g];
                    var group = _groups[g];
                    if (source == null || group == null || playback == null)
                        continue;
                    var count = group.clips != null ? group.clips.Length : 0;
                    var clipIndex = playback.ClipIndex(group.condition, count);
                    var clip = clipIndex >= 0 ? group.clips[clipIndex] : null;
                    var gain = playback.ConditionWeight(group.condition, now) * placeWeight;
                    if (clip == null || gain <= 0.0001f)
                    {
                        source.volume = 0f;
                        if (source.isPlaying)
                            source.Stop();
                        continue;
                    }

                    if (source.clip != clip || !source.isPlaying)
                    {
                        source.clip = clip;
                        source.loop = true;
                        source.pitch = 1f;
                        AudioRouting.Route(source, group.nature ? AudioBus.Nature : AudioBus.Ambience);
                        source.Play();
                    }

                    source.volume = Mathf.Clamp01(group.volume * gain);
                }
            }

            public void Stop()
            {
                for (var i = 0; i < _sources.Length; i++)
                {
                    var source = _sources[i];
                    if (source != null)
                        source.Stop();
                }

                Place = null;
            }

            public void Destroy()
            {
                if (_root != null)
                    UnityEngine.Object.Destroy(_root);
                _root = null;
            }
        }

        sealed class OneShotVoice
        {
            readonly AudioSource _source;
            GameObject _root;
            float _fadeStart;
            float _fadeFrom;
            bool _fading;
            float _scheduledVolume;
            YardSpatialAudio.Emitter _yardEmitter;

            public PlaceAmbience Place { get; private set; }
            public string Condition { get; private set; } = string.Empty;
            public bool Active { get; private set; }

            public OneShotVoice(Transform parent, string name)
            {
                _root = new GameObject(name);
                _root.transform.SetParent(parent, false);
                _source = _root.AddComponent<AudioSource>();
                _source.playOnAwake = false;
                _source.loop = false;
                _source.spatialBlend = 0f;
                _source.dopplerLevel = 0f;
            }

            public void Start(PlaceAmbience.OneShot shot, float volume, float pitch, PlaceAmbience place, Vector2? yardFeet)
            {
                Place = place;
                Condition = shot.condition ?? string.Empty;
                Active = true;
                _fading = false;
                _source.clip = shot.clip;
                _source.pitch = pitch;
                _scheduledVolume = volume;
                _yardEmitter = shot.yardEmitter;
                ApplyMix(yardFeet);
                AudioRouting.Route(_source, shot.nature ? AudioBus.Nature : AudioBus.Ambience);
                _source.Play();
            }

            public void Fade(float now)
            {
                if (!Active || _fading)
                    return;
                _fading = true;
                _fadeStart = now;
                _fadeFrom = _source != null ? _source.volume : 0f;
            }

            public void Tick(float now, Vector2? yardFeet)
            {
                if (!Active)
                    return;
                if (_source == null || !_source.isPlaying)
                {
                    Release();
                    return;
                }

                if (!_fading)
                {
                    if (yardFeet.HasValue && _yardEmitter != YardSpatialAudio.Emitter.None)
                        ApplyMix(yardFeet);
                    return;
                }
                var t = (now - _fadeStart) / AmbiencePlayback.CrossfadeSeconds;
                if (t >= 1f)
                {
                    Release();
                    return;
                }

                _source.volume = _fadeFrom * Mathf.Clamp01(1f - t);
            }

            void ApplyMix(Vector2? yardFeet)
            {
                var pan = 0f;
                var gain = 1f;
                if (yardFeet.HasValue)
                    YardSpatialAudio.Mix(_yardEmitter, yardFeet.Value, out pan, out gain);
                _source.panStereo = pan;
                _source.volume = Mathf.Clamp01(_scheduledVolume * gain);
            }

            void Release()
            {
                Active = false;
                _fading = false;
                Place = null;
                Condition = string.Empty;
                if (_source != null)
                {
                    _source.Stop();
                    _source.clip = null;
                }
            }

            public void Destroy()
            {
                if (_root != null)
                    UnityEngine.Object.Destroy(_root);
                _root = null;
            }
        }
    }
}
