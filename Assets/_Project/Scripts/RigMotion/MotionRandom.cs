using System;

namespace AICompanion.RigMotion
{
    /// <summary>
    /// Small seeded random source (xorshift32). A struct, so it never allocates, and the
    /// same seed always gives the same motion.
    /// </summary>
    public struct MotionRandom
    {
        uint _state;

        public MotionRandom(int seed)
        {
            _state = Hash(unchecked((uint)seed) ^ 0x9E3779B9u);
            if (_state == 0u)
                _state = 0x6C8E9CF5u;
        }

        public uint NextUInt()
        {
            if (_state == 0u)
                _state = 0x6C8E9CF5u;
            var x = _state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _state = x;
            return x;
        }

        /// <summary>0 inclusive to 1 exclusive.</summary>
        public float NextFloat()
        {
            return (NextUInt() >> 8) * (1f / 16777216f);
        }

        public float Range(float min, float max)
        {
            return min + (max - min) * NextFloat();
        }

        /// <summary>Integer hash with good bit mixing (lowbias32).</summary>
        public static uint Hash(uint x)
        {
            unchecked
            {
                x ^= x >> 16;
                x *= 0x7FEB352Du;
                x ^= x >> 15;
                x *= 0x846CA68Bu;
                x ^= x >> 16;
                return x;
            }
        }
    }

    /// <summary>
    /// Smooth 1D value noise in -1..1: random values on whole numbers, blended with a
    /// quintic fade, so the curve and its slope are continuous. Used for idle motion
    /// instead of sine waves, which read as mechanical.
    /// </summary>
    public readonly struct MotionNoise
    {
        readonly uint _seed;

        public MotionNoise(uint seed)
        {
            _seed = MotionRandom.Hash(seed ^ 0xA511E9B3u);
        }

        public float Sample(double t)
        {
            if (double.IsNaN(t) || double.IsInfinity(t))
                return 0f;

            var floor = Math.Floor(t);
            var f = (float)(t - floor);
            var i = unchecked((int)(long)floor);
            var a = Lattice(i);
            var b = Lattice(unchecked(i + 1));
            var u = f * f * f * (f * (f * 6f - 15f) + 10f);
            return a + (b - a) * u;
        }

        /// <summary>Two octaves, still in -1..1.</summary>
        public float Fractal(double t)
        {
            return (Sample(t) + 0.5f * Sample(t * 2.17 + 31.7)) * (1f / 1.5f);
        }

        float Lattice(int i)
        {
            var h = MotionRandom.Hash(unchecked((uint)i * 0x9E3779B1u) ^ _seed);
            return (h >> 8) * (2f / 16777215f) - 1f;
        }
    }

    /// <summary>
    /// Critically damped spring, solved exactly, so it is stable for any frame time and,
    /// starting at rest, reaches the target without overshooting it.
    /// <c>smoothTime</c> is roughly the time to cover two thirds of the way.
    /// </summary>
    public struct CriticalSpring
    {
        public float Value;
        public float Velocity;

        public void Reset(float value)
        {
            Value = value;
            Velocity = 0f;
        }

        public void Step(float target, float smoothTime, float deltaTime)
        {
            if (float.IsNaN(Value) || float.IsInfinity(Value))
                Reset(0f);
            if (float.IsNaN(Velocity) || float.IsInfinity(Velocity))
                Velocity = 0f;
            if (float.IsNaN(target) || float.IsInfinity(target))
                target = Value;
            if (deltaTime <= 0f || float.IsNaN(deltaTime))
                return;
            if (smoothTime <= 0.0001f)
            {
                Reset(target);
                return;
            }

            var omega = 2f / smoothTime;
            var x = Value - target;
            var exp = (float)Math.Exp(-omega * deltaTime);
            var temp = (Velocity + omega * x) * deltaTime;
            Velocity = (Velocity - omega * temp) * exp;
            Value = target + (x + temp) * exp;
        }
    }

    static class MotionMath
    {
        public static float Clamp(float value, float min, float max)
        {
            if (float.IsNaN(value))
                return min > 0f ? min : (max < 0f ? max : 0f);
            if (value < min)
                return min;
            if (value > max)
                return max;
            return value;
        }

        public static float Clamp01(float value)
        {
            return Clamp(value, 0f, 1f);
        }

        public static float SmoothStep(float t)
        {
            t = Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        /// <summary>Frame-rate independent exponential approach.</summary>
        public static float Approach(float current, float target, float seconds, float deltaTime)
        {
            if (deltaTime <= 0f)
                return current;
            if (seconds <= 0.0001f)
                return target;
            var k = 1f - (float)Math.Exp(-deltaTime / seconds);
            return current + (target - current) * k;
        }
    }
}
