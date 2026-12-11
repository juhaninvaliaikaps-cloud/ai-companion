using System;
using AICompanion.Avatar;

namespace AICompanion.LivePortrait
{
    /// <summary>One blink clock, bounded head motion and a speech-only mouth control.</summary>
    public sealed class PortraitMotion
    {
        const float BlinkDuration = 0.17f;
        LipSyncFrame _speech;
        float _time;
        float _blinkAge = BlinkDuration;
        float _nextBlink = 2.5f;
        bool _shortInterval;

        public float Blink { get; private set; }
        public float MouthOpen { get; private set; }
        public float HeadTurn { get; private set; }

        public void BlinkNow() => _blinkAge = 0f;

        public void Advance(float delta, float rms, float? turnOverride = null)
        {
            delta = Math.Max(0, delta);
            _time += delta;
            _blinkAge += delta;
            if (_time >= _nextBlink)
            {
                _shortInterval = !_shortInterval;
                _nextBlink = _time + (_shortInterval ? 3.2f : 4.1f);
                BlinkNow();
            }

            // Close quickly, hold just long enough to read, then open a little more slowly.
            Blink = _blinkAge < 0.055f ? Smooth(_blinkAge / 0.055f)
                : _blinkAge < 0.075f ? 1f
                : 1f - Smooth((_blinkAge - 0.075f) / (BlinkDuration - 0.075f));
            var tuning = LipSyncTuning.Default;
            tuning.SilenceThreshold = 0.008f;
            tuning.Sensitivity = 12f;
            tuning.AttackSeconds = 0.038f;
            tuning.ReleaseSeconds = 0.09f;
            _speech = LipSyncMath.Advance(_speech, rms, MouthViseme.A, delta, tuning);
            MouthOpen = Smooth(_speech.Level * 1.65f);

            var turn = turnOverride ?? (0.73f * (float)Math.Sin(_time * 0.85f));
            turn = Math.Max(-1f, Math.Min(1f, turn));
            HeadTurn += (turn - HeadTurn) * (1f - (float)Math.Exp(-delta * 9f));
        }

        static float Smooth(float value)
        {
            value = Math.Max(0f, Math.Min(1f, value));
            return value * value * (3f - 2f * value);
        }
    }
}
