using System;
using UnityEngine;
using UnityEngine.Audio;

namespace AICompanion.Audio
{
    /// <summary>
    /// JUH-301: thin scene component for the plain <see cref="AmbiencePlayback"/>. It owns
    /// two fixed layer channels for the crossfade and two one-shot sources. Place changes may
    /// allocate, but Update only loops over pre-created sources.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AmbienceManager : MonoBehaviour
    {
        public const int MaxLayers = 8;

        readonly AmbiencePlayback _playback = new AmbiencePlayback();
        PlaceAmbience[] _places = Array.Empty<PlaceAmbience>();
        Channel _current;
        Channel _previous;
        AudioSource _ambienceOneShot;
        AudioSource _natureOneShot;
        string _placeId = string.Empty;

        public string PlaceId => _placeId;
        public AmbiencePlayback Playback => _playback;

        void Awake()
        {
            _places = Resources.LoadAll<PlaceAmbience>("Ambience");
            _current = new Channel(transform, "Ambience A");
            _previous = new Channel(transform, "Ambience B");
            _ambienceOneShot = NewSource("Ambience one-shots", AudioBus.Ambience);
            _natureOneShot = NewSource("Nature one-shots", AudioBus.Nature);
        }

        void OnDestroy()
        {
            _current?.Destroy();
            _previous?.Destroy();
        }

        /// <summary>Called by the place view. An unknown/empty id fades out cleanly.</summary>
        public void SetPlace(string id)
        {
            var clean = (id ?? string.Empty).Trim();
            if (string.Equals(clean, _placeId, StringComparison.Ordinal))
                return;
            _placeId = clean;
            var place = Find(clean);
            var next = _previous;
            _previous = _current;
            _current = next;
            // The old current becomes the previous channel and keeps playing for the fade.
            // Fill stops only the recycled channel, which is no longer audible.
            _current?.Fill(place);
            _playback.SetPlace(place, Time.unscaledTime);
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

            PlaceAmbience.OneShot shot;
            float volume;
            float pitch;
            if (!_playback.TryTakeOneShot(now, out shot, out volume, out pitch))
                return;
            var source = shot.nature ? _natureOneShot : _ambienceOneShot;
            if (source == null || source.gameObject == null)
                return;
            source.pitch = pitch;
            source.PlayOneShot(shot.clip, volume);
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

        AudioSource NewSource(string name, AudioBus bus)
        {
            var host = new GameObject(name);
            host.transform.SetParent(transform, false);
            var source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 0f;
            source.dopplerLevel = 0f;
            AudioRouting.Route(source, bus);
            return source;
        }

        sealed class Channel
        {
            readonly AudioSource[] _sources = new AudioSource[MaxLayers];
            PlaceAmbience.LoopLayer[] _layers = Array.Empty<PlaceAmbience.LoopLayer>();
            GameObject _root;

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

            public void Fill(PlaceAmbience place)
            {
                Stop();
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

