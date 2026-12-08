using System;
using UnityEngine;
using UnityEngine.Audio;

namespace AICompanion.Audio
{
    /// <summary>
    /// JUH-301: thin scene component for the plain <see cref="AmbiencePlayback"/>. It owns
    /// two fixed layer channels for the crossfade and a small pool of one-shot voices. Place
    /// changes may allocate, but Update only loops over pre-created sources.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AmbienceManager : MonoBehaviour
    {
        public const int MaxLayers = 8;
        public const int OneShotVoices = 8;

        readonly AmbiencePlayback _playback = new AmbiencePlayback();
        PlaceAmbience[] _places = Array.Empty<PlaceAmbience>();
        Channel _current;
        Channel _previous;
        OneShotVoice[] _shots = Array.Empty<OneShotVoice>();
        string _placeId = string.Empty;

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
        }

        void OnDestroy()
        {
            _current?.Destroy();
            _previous?.Destroy();
            if (_shots == null)
                return;
            for (var i = 0; i < _shots.Length; i++)
                _shots[i]?.Destroy();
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

        void Update()
        {
            if (_current == null)
                return;
            var now = Time.unscaledTime;
            _playback.Tick(now);
            var currentWeight = _playback.CurrentWeight(now);
            var previousWeight = _playback.PreviousWeight(now);
            _current.Apply(currentWeight);
            _previous?.Apply(previousWeight);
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

        public static void SetPlaceOn(GameObject host, string id)
        {
            if (host == null)
                return;
            var manager = host.GetComponent<AmbienceManager>();
            if (manager == null)
                manager = host.AddComponent<AmbienceManager>();
            manager.SetPlace(id);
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

        void ApplyOneShots(float now)
        {
            if (_shots == null)
                return;
            for (var i = 0; i < _shots.Length; i++)
                _shots[i]?.Tick(now);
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
                voice.Start(shot, volume, pitch, place);
                return;
            }
        }

        sealed class Channel
        {
            readonly AudioSource[] _sources = new AudioSource[MaxLayers];
            PlaceAmbience.LoopLayer[] _layers = Array.Empty<PlaceAmbience.LoopLayer>();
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
                for (var i = 0; i < _layers.Length && i < _sources.Length; i++)
                {
                    var layer = _layers[i];
                    if (layer == null || layer.clip == null)
                        continue;
                    var source = _sources[i];
                    source.clip = layer.clip;
                    source.volume = 0f;
                    source.loop = true;
                    AudioRouting.Route(source, layer.nature ? AudioBus.Nature : AudioBus.Ambience);
                    source.Play();
                }
            }

            public void Apply(float weight)
            {
                for (var i = 0; i < _sources.Length; i++)
                {
                    var source = _sources[i];
                    if (source == null || source.clip == null)
                        continue;
                    var layer = i < _layers.Length ? _layers[i] : null;
                    if (layer == null || layer.clip != source.clip)
                        continue;
                    source.volume = Mathf.Clamp01(layer.volume * Mathf.Clamp01(weight));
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

            public PlaceAmbience Place { get; private set; }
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

            public void Start(PlaceAmbience.OneShot shot, float volume, float pitch, PlaceAmbience place)
            {
                Place = place;
                Active = true;
                _fading = false;
                _source.clip = shot.clip;
                _source.pitch = pitch;
                _source.volume = Mathf.Clamp01(volume);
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

            public void Tick(float now)
            {
                if (!Active)
                    return;
                if (_source == null || !_source.isPlaying)
                {
                    Release();
                    return;
                }
                if (!_fading)
                    return;
                var t = (now - _fadeStart) / AmbiencePlayback.CrossfadeSeconds;
                if (t >= 1f)
                {
                    Release();
                    return;
                }
                _source.volume = _fadeFrom * Mathf.Clamp01(1f - t);
            }

            void Release()
            {
                Active = false;
                _fading = false;
                Place = null;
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
