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
    /// JUH-301: plain state for place ambience. It owns the crossfade weights, the condition
    /// fades, and the next one-shot time; a MonoBehaviour only applies the values to AudioSources.
    /// </summary>
    public sealed class AmbiencePlayback
    {
        public const float CrossfadeSeconds = 2f;
        const int MaxGates = 8;

        struct Gate
        {
            public string id;
            public bool requested;
            public bool fading;
            public float fadeFrom;
            public float fadeTo;
            public float fadeStart;
            public int clipIndex;
        }

        struct ShotClock
        {
            public string condition;
            public float nextAt;
        }

        readonly IAmbienceRandom _random;
        readonly Gate[] _gates = new Gate[MaxGates];
        readonly ShotClock[] _clocks = new ShotClock[MaxGates];
        PlaceAmbience _current;
        PlaceAmbience _previous;
        float _fadeStart;
        bool _fading;
        float _nextShot = float.PositiveInfinity;
        int _gateCount;
        int _clockCount;
        bool _musicIntro;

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

            // A new visit should hear the first piano or guitar phrase with the fade-in.
            // The 90-240 s gap is the wait after a phrase, not the wait before any phrase.
            _musicIntro = true;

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
                RebuildClocks(now);
                return;
            }

            _previous = _current;
            _current = place;
            _fadeStart = now;
            _fading = true;
            ScheduleNext(now, null);
            RebuildClocks(now);
        }

        /// <summary>
        /// Turns a named condition on or off (fireplace, thunderstorm, snowstorm, thaw, hard-frost).
        /// The audible weight fades over <see cref="CrossfadeSeconds"/>. Turning it on from silence
        /// forgets the previous clip so the next <see cref="ClipIndex"/> picks again.
        /// </summary>
        public void SetCondition(string id, bool on, float now)
        {
            if (string.IsNullOrEmpty(id))
                return;
            var index = FindGate(id);
            if (!on)
            {
                if (index < 0 || !_gates[index].requested)
                    return;
                var weight = WeightAt(index, now);
                _gates[index].requested = false;
                _gates[index].fadeFrom = weight;
                _gates[index].fadeTo = 0f;
                _gates[index].fadeStart = now;
                _gates[index].fading = weight > 0.0001f;
                SilenceClock(id);
                return;
            }

            if (index >= 0 && _gates[index].requested)
                return;

            if (index < 0)
            {
                if (_gateCount >= MaxGates)
                    return;
                index = _gateCount++;
                _gates[index].id = id;
                _gates[index].clipIndex = -1;
                _gates[index].fadeFrom = 0f;
            }
            else
            {
                var from = WeightAt(index, now);
                if (from <= 0.0001f)
                    _gates[index].clipIndex = -1;
                _gates[index].fadeFrom = from;
            }

            _gates[index].requested = true;
            _gates[index].fadeTo = 1f;
            _gates[index].fadeStart = now;
            _gates[index].fading = _gates[index].fadeFrom < 0.999f;
            ArmClock(id, now);
        }

        public bool IsOn(string id)
        {
            var index = FindGate(id);
            return index >= 0 && _gates[index].requested;
        }

        /// <summary>0 at the moment a condition turns on, 1 after two seconds, and back down when it turns off.</summary>
        public float ConditionWeight(string id, float now)
        {
            var index = FindGate(id);
            return index < 0 ? 0f : WeightAt(index, now);
        }

        /// <summary>
        /// The clip chosen for this condition, or -1 when it is fully off. The choice stays put
        /// until the condition turns on again from silence.
        /// </summary>
        public int ClipIndex(string id, int count)
        {
            if (count <= 0 || string.IsNullOrEmpty(id))
                return -1;
            var index = FindGate(id);
            if (index < 0)
                return -1;
            var chosen = _gates[index].clipIndex;
            if (chosen >= count)
                chosen = -1;
            if (chosen >= 0)
                return chosen;
            if (!_gates[index].requested)
                return -1;
            chosen = _random.Next(count);
            _gates[index].clipIndex = chosen;
            return chosen;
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
        /// and return its random volume/pitch. Entries with no clip are skipped. Music entries
        /// always come back at pitch 1. A conditional entry is only due while its condition is on,
        /// and it keeps its own clock so it cannot delay the other sounds.
        /// </summary>
        public bool TryTakeOneShot(float now, out PlaceAmbience.OneShot shot, out float volume, out float pitch)
        {
            shot = null;
            volume = 1f;
            pitch = 1f;
            if (_current == null)
                return false;

            var clock = -1;
            var best = float.PositiveInfinity;
            if (_nextShot <= now)
                best = _nextShot;
            for (var i = 0; i < _clockCount; i++)
            {
                var at = _clocks[i].nextAt;
                if (at <= now && at < best)
                {
                    best = at;
                    clock = i;
                }
            }

            if (best > now)
                return false;

            if (clock < 0)
            {
                var candidate = PickShot(string.Empty);
                if (candidate == null)
                {
                    _nextShot = float.PositiveInfinity;
                    return false;
                }

                shot = candidate;
                volume = Range(candidate.minVolume, candidate.maxVolume);
                pitch = candidate.music ? 1f : Range(candidate.minPitch, candidate.maxPitch);
                ScheduleNext(now, candidate);
                return true;
            }

            var conditional = PickShot(_clocks[clock].condition);
            if (conditional == null)
            {
                _clocks[clock].nextAt = float.PositiveInfinity;
                return false;
            }

            shot = conditional;
            volume = Range(conditional.minVolume, conditional.maxVolume);
            pitch = conditional.music ? 1f : Range(conditional.minPitch, conditional.maxPitch);
            _clocks[clock].nextAt = now + Interval(conditional);
            return true;
        }

        void ScheduleNext(float now, PlaceAmbience.OneShot chosen)
        {
            if (_current == null || _current.oneShots == null || _current.oneShots.Length == 0)
            {
                _nextShot = float.PositiveInfinity;
                return;
            }

            var candidate = chosen ?? PickShot(string.Empty);
            if (candidate == null)
            {
                _nextShot = float.PositiveInfinity;
                return;
            }

            if (chosen == null && candidate.music && _musicIntro)
            {
                _musicIntro = false;
                _nextShot = now + CrossfadeSeconds;
                return;
            }

            _nextShot = now + Interval(candidate);
        }

        void RebuildClocks(float now)
        {
            _clockCount = 0;
            var shots = _current != null ? _current.oneShots : null;
            if (shots == null)
                return;
            for (var i = 0; i < shots.Length; i++)
            {
                var shot = shots[i];
                if (shot == null)
                    continue;
                var condition = shot.condition ?? string.Empty;
                if (condition.Length == 0 || HasClock(condition))
                    continue;
                if (_clockCount >= MaxGates)
                    break;
                _clocks[_clockCount].condition = condition;
                _clocks[_clockCount].nextAt = float.PositiveInfinity;
                _clockCount++;
                if (IsOn(condition))
                    ArmClock(condition, now);
            }
        }

        bool HasClock(string condition)
        {
            for (var i = 0; i < _clockCount; i++)
                if (string.Equals(_clocks[i].condition, condition, StringComparison.Ordinal))
                    return true;
            return false;
        }

        void ArmClock(string id, float now)
        {
            for (var i = 0; i < _clockCount; i++)
            {
                if (!string.Equals(_clocks[i].condition, id, StringComparison.Ordinal))
                    continue;
                var shot = PickShot(id);
                _clocks[i].nextAt = shot == null ? float.PositiveInfinity : now + Interval(shot);
                return;
            }
        }

        void SilenceClock(string id)
        {
            for (var i = 0; i < _clockCount; i++)
            {
                if (string.Equals(_clocks[i].condition, id, StringComparison.Ordinal))
                    _clocks[i].nextAt = float.PositiveInfinity;
            }
        }

        PlaceAmbience.OneShot PickShot(string condition)
        {
            var shots = _current != null ? _current.oneShots : null;
            if (shots == null || shots.Length == 0)
                return null;
            var want = condition ?? string.Empty;
            if (want.Length > 0 && !IsOn(want))
                return null;
            var start = _random.Next(shots.Length);
            for (var n = 0; n < shots.Length; n++)
            {
                var candidate = shots[(start + n) % shots.Length];
                if (candidate == null || candidate.clip == null)
                    continue;
                var gate = candidate.condition ?? string.Empty;
                if (!string.Equals(gate, want, StringComparison.Ordinal))
                    continue;
                return candidate;
            }

            return null;
        }

        float Interval(PlaceAmbience.OneShot candidate)
        {
            var min = Math.Max(0f, candidate.minSeconds);
            var max = Math.Max(min, candidate.maxSeconds);
            return min + (float)_random.NextDouble() * (max - min);
        }

        float Range(float min, float max)
        {
            if (min > max)
                return min;
            return min + (float)_random.NextDouble() * (max - min);
        }

        int FindGate(string id)
        {
            for (var i = 0; i < _gateCount; i++)
                if (string.Equals(_gates[i].id, id, StringComparison.Ordinal))
                    return i;
            return -1;
        }

        float WeightAt(int index, float now)
        {
            if (!_gates[index].fading)
                return _gates[index].requested ? 1f : 0f;
            var t = (now - _gates[index].fadeStart) / CrossfadeSeconds;
            if (t <= 0f)
                return _gates[index].fadeFrom;
            if (t >= 1f)
                return _gates[index].fadeTo;
            return _gates[index].fadeFrom + (_gates[index].fadeTo - _gates[index].fadeFrom) * t;
        }
    }
}
