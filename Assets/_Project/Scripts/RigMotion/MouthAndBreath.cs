using System;
using AICompanion.Avatar;

namespace AICompanion.RigMotion
{
    /// <summary>
    /// Owns ParamMouthOpenY and ParamMouthForm. Reads the lip-sync output
    /// (<see cref="LipSyncMath.Advance"/>): the jaw weight A, normalised by
    /// <see cref="LipSyncTuning.MaxJawOpen"/>, sets how open, and the viseme sets the
    /// shape. Opens fast, closes a little slower, and snaps fully shut in silence.
    /// </summary>
    public sealed class MouthMotion
    {
        public const float OpenAttackSeconds = 0.03f;
        public const float OpenReleaseSeconds = 0.07f;
        public const float FormSeconds = 0.08f;
        public const float ClosedEpsilon = 0.01f;

        public float Open { get; private set; }
        public float Form { get; private set; }

        /// <summary>
        /// How much of the jaw level reaches the mouth for each viseme. The jaw opens on every
        /// vowel, as on the 3D face; the rounded ones open a little less. I is already
        /// narrowed by LipSyncMath.Shape.
        /// </summary>
        public static float OpenScale(MouthViseme viseme)
        {
            switch (viseme)
            {
                case MouthViseme.A: return 1f;
                case MouthViseme.I: return 1f;
                case MouthViseme.U: return 0.75f;
                case MouthViseme.E: return 0.9f;
                case MouthViseme.O: return 0.9f;
                default: return 0f;
            }
        }

        /// <summary>Mouth shape for each viseme: -1 round, 1 wide.</summary>
        public static float FormFor(MouthViseme viseme)
        {
            switch (viseme)
            {
                case MouthViseme.A: return 0.1f;
                case MouthViseme.I: return 0.8f;
                case MouthViseme.U: return -0.5f;
                case MouthViseme.E: return 0.5f;
                case MouthViseme.O: return -0.35f;
                default: return 0f;
            }
        }

        public const float VowelEpsilon = 0.02f;

        /// <summary>
        /// Reads the viseme back from <see cref="LipSyncMath.Shape"/> weights: the jaw (A) is open on
        /// every vowel, and U, O or E adds its own channel. No vowel channel means A. I has no channel
        /// of its own in speech, so it reads as A. A shut jaw is Rest.
        /// </summary>
        public static MouthViseme VisemeFrom(MouthWeights weights)
        {
            if (!(weights.A > 0.0001f))
                return MouthViseme.Rest;

            var viseme = MouthViseme.A;
            var best = VowelEpsilon;
            if (weights.U > best)
            {
                best = weights.U;
                viseme = MouthViseme.U;
            }

            if (weights.O > best)
            {
                best = weights.O;
                viseme = MouthViseme.O;
            }

            if (weights.E > best)
                viseme = MouthViseme.E;
            return viseme;
        }

        public void Advance(bool talking, MouthWeights weights, MouthViseme viseme, float maxJawOpen, float deltaTime)
        {
            if (!(maxJawOpen > 0.0001f))
                maxJawOpen = LipSyncTuning.DefaultMaxJawOpen;

            var level = 0f;
            if (talking && viseme != MouthViseme.Rest)
                level = MotionMath.Clamp01(weights.A / maxJawOpen);

            var openTarget = level * OpenScale(viseme);
            var formTarget = level > 0f ? FormFor(viseme) * MotionMath.Clamp01(level * 2f) : 0f;

            var openSeconds = openTarget > Open ? OpenAttackSeconds : OpenReleaseSeconds;
            Open = MotionMath.Approach(Open, openTarget, openSeconds, deltaTime);
            Form = MotionMath.Approach(Form, formTarget, FormSeconds, deltaTime);

            if (openTarget <= 0f && Open < ClosedEpsilon)
                Open = 0f;
            if (formTarget == 0f && Math.Abs(Form) < ClosedEpsilon)
                Form = 0f;

            Open = MotionMath.Clamp01(Open);
            Form = MotionMath.Clamp(Form, -1f, 1f);
        }
    }

    /// <summary>
    /// Owns ParamBreath: a slow 0–1 cycle, a shorter breath in and a longer breath out.
    /// About 13 breaths a minute when calm and 27 when excited. The rate eases, so a
    /// change in excitement never makes the cycle jump.
    /// </summary>
    public sealed class RigBreath
    {
        public const float CalmHz = 13f / 60f;
        public const float ExcitedHz = 27f / 60f;
        public const float RateSeconds = 1.2f;
        public const float InhaleShare = 0.4f;

        double _phase;

        public RigBreath(int seed)
        {
            var random = new MotionRandom(seed ^ 0x0B4EA7);
            _phase = random.NextFloat();
            Rate = CalmHz;
            Value = Curve((float)_phase);
        }

        public float Value { get; private set; }

        /// <summary>Breaths per second right now.</summary>
        public float Rate { get; private set; }

        public int Cycles { get; private set; }

        public static float TargetRate(float excitement)
        {
            excitement = MotionMath.Clamp01(excitement);
            return CalmHz + (ExcitedHz - CalmHz) * excitement;
        }

        public void Advance(float excitement, float deltaTime)
        {
            if (deltaTime <= 0f)
                return;

            Rate = MotionMath.Approach(Rate, TargetRate(excitement), RateSeconds, deltaTime);
            _phase += Rate * deltaTime;
            while (_phase >= 1.0)
            {
                _phase -= 1.0;
                Cycles++;
            }

            Value = Curve((float)_phase);
        }

        public static float Curve(float phase)
        {
            if (phase < InhaleShare)
                return MotionMath.SmoothStep(phase / InhaleShare);
            return 1f - MotionMath.SmoothStep((phase - InhaleShare) / (1f - InhaleShare));
        }
    }
}
