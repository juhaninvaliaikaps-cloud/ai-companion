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
            _previous = _current;
            _current = place;
            _fadeStart = now;
            ScheduleNext(now);
        }

        public void Tick(float now)
        {
            if (_previous != null && now - _fadeStart >= CrossfadeSeconds)
                _previous = null;
        }

        public float CurrentWeight(float now)
        {
            if (_current == null)
                return 0f;
            if (_previous == null)
                return 1f;
            var t = (now - _fadeStart) / CrossfadeSeconds;
            return t <= 0f ? 0f : t >= 1f ? 1f : t;
        }

        public float PreviousWeight(float now)
        {
            if (_previous == null)
                return 0f;
            return 1f - CurrentWeight(now);
        }

        /// <summary>
        /// When a shot is due, choose one, schedule the next interval and return its random
        /// volume/pitch. A shot with no clip is skipped without throwing.
        /// </summary>
        public bool TryTakeOneShot(float now, out PlaceAmbience.OneShot shot, out float volume, out float pitch)
        {
            shot = null;
            volume = 1f;
            pitch = 1f;
            if (_current == null || now < _nextShot)
                return false;

            var shots = _current.oneShots;
            if (shots != null && shots.Length > 0)
            {
                var start = _random.Next(shots.Length);
                for (var n = 0; n < shots.Length; n++)
                {
                    var candidate = shots[(start + n) % shots.Length];
                    if (candidate == null || candidate.clip == null)
                        continue;
                    shot = candidate;
                    volume = Range(candidate.minVolume, candidate.maxVolume);
                    pitch = Range(candidate.minPitch, candidate.maxPitch);
                    ScheduleNext(now);
                    return true;
                }
            }

            ScheduleNext(now);
            return false;
        }

        void ScheduleNext(float now)
        {
            if (_current == null || _current.oneShots == null || _current.oneShots.Length == 0)
            {
                _nextShot = float.PositiveInfinity;
                return;
            }

            var candidate = _current.oneShots[_random.Next(_current.oneShots.Length)];
            var min = candidate == null ? 8f : Math.Max(0f, candidate.minSeconds);
            var max = candidate == null ? min : Math.Max(min, candidate.maxSeconds);
            _nextShot = now + min + (float)_random.NextDouble() * (max - min);
        }

        float Range(float min, float max)
        {
            if (min > max)
                return min;
            return min + (float)_random.NextDouble() * (max - min);
        }
    }
}
