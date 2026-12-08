using System;

namespace AICompanion.Audio
{
    /// <summary>Injectable random source so one-shot timing is deterministic in tests.</summary>
    public interface IAmbienceRandom
    {
        double NextDouble();
        int Next(int max);
    }

    public sealed class SystemAmbienceRandom : IAmbienceRandom
    {
        readonly Random _random = new Random();

        public double NextDouble() { return _random.NextDouble(); }
        public int Next(int max) { return max <= 0 ? 0 : _random.Next(max); }
    }

    /// <summary>
    /// JUH-301: plain state for place ambience. It owns the crossfade weights and the next
    /// one-shot time; a MonoBehaviour only applies the values to AudioSources.
    /// </summary>
    public sealed class AmbiencePlayback
    {
        public const float CrossfadeSeconds = 2f;

        readonly IAmbienceRandom _random;
        PlaceAmbience _current;
        PlaceAmbience _previous;
        float _fadeStart;
        bool _fading;
        float _nextShot = float.PositiveInfinity;

        public AmbiencePlayback(IAmbienceRandom random = null)
        {
            _random = random ?? new SystemAmbienceRandom();
        }

        public PlaceAmbience Current => _current;
        public PlaceAmbience Previous => _previous;
        public float NextShotAt => _nextShot;

        public void SetPlace(PlaceAmbience place, float now)
        {
            if (ReferenceEquals(place, _current))
                return;

            // Reopening the place that is still fading out reverses the crossfade instead
            // of snapping it back to full volume or restarting its loop.
            if (place != null && ReferenceEquals(place, _previous))
            {
                var oldWeight = PreviousWeight(now);
                var oldCurrent = _current;
                _current = _previous;
                _previous = oldCurrent;
                _fading = oldWeight < 1f;
                _fadeStart = _fading ? now - oldWeight * CrossfadeSeconds : now;
                if (oldCurrent == null)
                    ScheduleNext(now, null);
                return;
            }

            _previous = _current;
            _current = place;
            _fadeStart = now;
            _fading = true;
            ScheduleNext(now, null);
        }

        public void Tick(float now)
        {
            if (_fading && now - _fadeStart >= CrossfadeSeconds)
            {
                _fading = false;
                _previous = null;
            }
        }

        public float CurrentWeight(float now)
        {
            if (_current == null)
                return 0f;
            if (!_fading)
                return 1f;
            var t = (now - _fadeStart) / CrossfadeSeconds;
            return t <= 0f ? 0f : t >= 1f ? 1f : t;
        }

        public float PreviousWeight(float now)
        {
            if (_previous == null || !_fading)
                return 0f;
            var t = (now - _fadeStart) / CrossfadeSeconds;
            return t <= 0f ? 1f : t >= 1f ? 0f : 1f - t;
        }

        /// <summary>
        /// When a shot is due, choose one, schedule the next interval from that same entry
        /// and return its random volume/pitch. Entries with no clip are skipped.
        /// </summary>
        public bool TryTakeOneShot(float now, out PlaceAmbience.OneShot shot, out float volume, out float pitch)
        {
            shot = null;
            volume = 1f;
            pitch = 1f;
            if (_current == null || now < _nextShot)
                return false;

            var candidate = PickShot();
            if (candidate == null)
            {
                _nextShot = float.PositiveInfinity;
                return false;
            }

            shot = candidate;
            volume = Range(candidate.minVolume, candidate.maxVolume);
            pitch = Range(candidate.minPitch, candidate.maxPitch);
            ScheduleNext(now, candidate);
            return true;
        }

        void ScheduleNext(float now, PlaceAmbience.OneShot chosen)
        {
            if (_current == null || _current.oneShots == null || _current.oneShots.Length == 0)
            {
                _nextShot = float.PositiveInfinity;
                return;
            }

            var candidate = chosen ?? PickShot();
            if (candidate == null)
            {
                _nextShot = float.PositiveInfinity;
                return;
            }

            var min = Math.Max(0f, candidate.minSeconds);
            var max = Math.Max(min, candidate.maxSeconds);
            _nextShot = now + min + (float)_random.NextDouble() * (max - min);
        }

        PlaceAmbience.OneShot PickShot()
        {
            var shots = _current != null ? _current.oneShots : null;
            if (shots == null || shots.Length == 0)
                return null;
            var start = _random.Next(shots.Length);
            for (var n = 0; n < shots.Length; n++)
            {
                var candidate = shots[(start + n) % shots.Length];
                if (candidate != null && candidate.clip != null)
                    return candidate;
            }
            return null;
        }

        float Range(float min, float max)
        {
            if (min > max)
                return min;
            return min + (float)_random.NextDouble() * (max - min);
        }
    }
}
