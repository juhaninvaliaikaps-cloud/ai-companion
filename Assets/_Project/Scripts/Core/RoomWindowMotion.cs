using UnityEngine;

namespace AICompanion.Core
{
    /// <summary>Timing for the winter window prototype. Darkness comes from the solar sky colour.</summary>
    public static class RoomWindowMotion
    {
        public static float Darkness(Color sky)
        {
            return 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.09f, 0.32f, sky.r));
        }

        public static float Aurora(float darkness, float seconds)
        {
            // One soft arrival and fade per preview cycle. Start near the first curtain.
            var time = Mathf.Repeat(seconds + 7f, 100f);
            return darkness * Mathf.SmoothStep(0f, 1f, time / 8f)
                * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(23f, 33f, time)));
        }
    }
}
