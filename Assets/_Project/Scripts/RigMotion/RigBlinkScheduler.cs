namespace AICompanion.RigMotion
{
    public enum BlinkPhase
    {
        Open = 0,
        Closing,
        Closed,
        Opening
    }

    /// <summary>
    /// The only blink clock for a live 2D rig. Waits a random 2–6 s, sometimes blinks
    /// twice, and blinks on a big gaze shift. A blink closes fast, holds briefly and
    /// opens more slowly. A new blink only starts once the last one is fully open, so
    /// blinks never overlap. The rig runtime's own auto-blink must stay off.
    /// </summary>
    public sealed class RigBlinkScheduler
    {
        public const float MinIntervalSeconds = 2f;
        public const float MaxIntervalSeconds = 6f;
        public const float CloseSeconds = 0.075f;
        public const float HoldSeconds = 0.04f;
        public const float OpenSeconds = 0.17f;
        public const float DoubleBlinkChance = 0.15f;
        public const float DoubleGapMinSeconds = 0.06f;
        public const float DoubleGapMaxSeconds = 0.14f;
        public const float GazeBlinkRefractorySeconds = 0.6f;

        MotionRandom _random;
        float _phaseSeconds;
        float _waitSeconds;
        float _sinceBlinkEnd;
        bool _nextIsDouble;
        bool _currentIsDouble;

        public RigBlinkScheduler(int seed)
        {
            _random = new MotionRandom(seed ^ 0x0B1E1C);
            Phase = BlinkPhase.Open;
            Openness = 1f;
            _sinceBlinkEnd = 100f;
            _waitSeconds = SampleInterval(ref _random);
            LastInterval = _waitSeconds;
        }

        public BlinkPhase Phase { get; private set; }

        /// <summary>1 is fully open, 0 is shut.</summary>
        public float Openness { get; private set; }

        public bool StartedThisFrame { get; private set; }
        public bool StartedDoubleThisFrame { get; private set; }
        public bool StartedFromGazeThisFrame { get; private set; }
        public int BlinkCount { get; private set; }
        public int DoubleBlinkCount { get; private set; }
        public int GazeBlinkCount { get; private set; }

        /// <summary>The last random wait chosen between two blinks, in seconds.</summary>
        public float LastInterval { get; private set; }

        public static float BlinkSeconds => CloseSeconds + HoldSeconds + OpenSeconds;

        /// <summary>
        /// 2–6 s, peaking near 4 s (the mean of two uniform draws), so very short and very
        /// long gaps are rarer than middle ones.
        /// </summary>
        public static float SampleInterval(ref MotionRandom random)
        {
            var t = 0.5f * (random.NextFloat() + random.NextFloat());
            return MinIntervalSeconds + (MaxIntervalSeconds - MinIntervalSeconds) * t;
        }

        /// <summary>
        /// Called on a big gaze shift. Starts a blink now unless one is running, a double
        /// blink is due, or the last blink ended less than the refractory time ago.
        /// </summary>
        public bool RequestGazeShiftBlink()
        {
            if (Phase != BlinkPhase.Open || _nextIsDouble || _sinceBlinkEnd < GazeBlinkRefractorySeconds)
                return false;

            Start(false);
            StartedFromGazeThisFrame = true;
            GazeBlinkCount++;
            Openness = Curve();
            return true;
        }

        public void Advance(float deltaTime)
        {
            StartedThisFrame = false;
            StartedDoubleThisFrame = false;
            StartedFromGazeThisFrame = false;
            if (float.IsNaN(deltaTime) || deltaTime < 0f)
                deltaTime = 0f;

            var remaining = deltaTime;
            for (var guard = 0; guard < 16 && remaining > 0f; guard++)
            {
                switch (Phase)
                {
                    case BlinkPhase.Open:
                        if (_waitSeconds > remaining)
                        {
                            _waitSeconds -= remaining;
                            _sinceBlinkEnd += remaining;
                            remaining = 0f;
                        }
                        else
                        {
                            remaining -= _waitSeconds;
                            _sinceBlinkEnd += _waitSeconds;
                            _waitSeconds = 0f;
                            Start(_nextIsDouble);
                        }

                        break;
                    case BlinkPhase.Closing:
                        remaining = Consume(remaining, CloseSeconds, BlinkPhase.Closed);
                        break;
                    case BlinkPhase.Closed:
                        remaining = Consume(remaining, HoldSeconds, BlinkPhase.Opening);
                        break;
                    case BlinkPhase.Opening:
                        remaining = Consume(remaining, OpenSeconds, BlinkPhase.Open);
                        if (Phase == BlinkPhase.Open)
                            Finish();
                        break;
                }
            }

            Openness = Curve();
        }

        void Start(bool isDouble)
        {
            Phase = BlinkPhase.Closing;
            _phaseSeconds = 0f;
            _currentIsDouble = isDouble;
            _nextIsDouble = false;
            BlinkCount++;
            if (isDouble)
                DoubleBlinkCount++;
            StartedThisFrame = true;
            StartedDoubleThisFrame = isDouble;
        }

        void Finish()
        {
            _sinceBlinkEnd = 0f;
            if (!_currentIsDouble && _random.NextFloat() < DoubleBlinkChance)
            {
                _nextIsDouble = true;
                _waitSeconds = _random.Range(DoubleGapMinSeconds, DoubleGapMaxSeconds);
                return;
            }

            _nextIsDouble = false;
            _waitSeconds = SampleInterval(ref _random);
            LastInterval = _waitSeconds;
        }

        float Consume(float remaining, float length, BlinkPhase next)
        {
            var left = length - _phaseSeconds;
            if (remaining < left)
            {
                _phaseSeconds += remaining;
                return 0f;
            }

            Phase = next;
            _phaseSeconds = 0f;
            return remaining - left;
        }

        float Curve()
        {
            switch (Phase)
            {
                case BlinkPhase.Closing:
                    // The lid accelerates down and lands softly.
                    return 1f - MotionMath.SmoothStep(_phaseSeconds / CloseSeconds);
                case BlinkPhase.Closed:
                    return 0f;
                case BlinkPhase.Opening:
                {
                    // Lifts quickly off the cheek, then eases the last part.
                    var t = 1f - MotionMath.Clamp01(_phaseSeconds / OpenSeconds);
                    return 1f - t * t * t;
                }
                default:
                    return 1f;
            }
        }
    }
}
