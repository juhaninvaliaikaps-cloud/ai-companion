using UnityEngine;

namespace AICompanion.P2lGpu
{
    /// <summary>Page pixels, prepared once at load.</summary>
    public static class P2lPages
    {
        /// <summary>
        /// Straight RGBA to premultiplied, in place (rounded). Sampling premultiplied texels keeps a
        /// transparent neighbour's colour out of soft edges, so bilinear and mipmap filtering give
        /// no dark fringe.
        /// </summary>
        public static void Premultiply(Color32[] pixels)
        {
            if (pixels == null)
                return;
            for (var i = 0; i < pixels.Length; i++)
            {
                var p = pixels[i];
                var a = p.a;
                if (a == 255)
                    continue;
                p.r = Scale(p.r, a);
                p.g = Scale(p.g, a);
                p.b = Scale(p.b, a);
                pixels[i] = p;
            }
        }

        static byte Scale(byte c, byte a)
        {
            // Rounded c * a / 255 without division.
            var t = c * a + 128;
            return (byte)((t + (t >> 8)) >> 8);
        }
    }

    /// <summary>
    /// Splits one frame's time into physics steps. The overlay can run at 15 fps; one 67 ms
    /// step makes hair and cloth springs overshoot, and a long hitch would throw them.
    /// </summary>
    public static class P2lUpdateSteps
    {
        /// <summary>No step is longer than this (30 Hz).</summary>
        public const float MaxStep = 1f / 30f;

        /// <summary>At most this many steps a frame; longer frames are clamped to MaxSteps * MaxStep.</summary>
        public const int MaxSteps = 4;

        /// <summary>How many steps, and how long each, for a frame of <paramref name="deltaTime"/> seconds. Always at least one step.</summary>
        public static int Plan(float deltaTime, out float step)
        {
            if (!(deltaTime > 0f))
            {
                step = 0f;
                return 1;
            }

            var total = deltaTime > MaxSteps * MaxStep ? MaxSteps * MaxStep : deltaTime;
            var count = (int)System.Math.Ceiling(total / MaxStep - 1e-4f);
            if (count < 1)
                count = 1;
            if (count > MaxSteps)
                count = MaxSteps;
            step = total / count;
            return count;
        }
    }
}
