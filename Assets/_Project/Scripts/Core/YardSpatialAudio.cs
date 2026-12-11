using UnityEngine;

namespace AICompanion.Core
{
    /// <summary>Listener-relative stereo mix for the Lapland yard's fixed sound emitters.</summary>
    public static class YardSpatialAudio
    {
        public enum Emitter
        {
            None = 0,
            WestGrove = 1,
            EastGrove = 2,
            Lake = 3
        }

        // The same top-left normalized map as YardWalk.Feet.
        static readonly Vector2 WestGrove = new Vector2(0.08f, 0.42f);
        static readonly Vector2 EastGrove = new Vector2(0.82f, 0.32f);
        static readonly Vector2 Lake = new Vector2(0.29f, 0.23f);

        public static void Mix(Emitter emitter, Vector2 feet, out float pan, out float gain)
        {
            Vector2 point;
            switch (emitter)
            {
                case Emitter.WestGrove: point = WestGrove; break;
                case Emitter.EastGrove: point = EastGrove; break;
                case Emitter.Lake: point = Lake; break;
                default:
                    pan = 0f;
                    gain = 1f;
                    return;
            }

            var offset = point - feet;
            pan = Mathf.Clamp(offset.x / 0.45f, -1f, 1f) * 0.8f;

            // Measure distance in map widths so a tall offset counts in proportion to the map.
            offset.y *= (float)YardWalk.TileHeight / YardWalk.TileWidth;
            var distance = Mathf.InverseLerp(0.08f, 0.75f, offset.magnitude);
            gain = Mathf.Lerp(1f, 0.35f, distance);
        }

        /// <summary>A shared gust of 0 keeps the authored wind level, and 1 adds 20 percent.</summary>
        public static float WindGain(float gust) => 1f + 0.2f * Mathf.Clamp01(gust);
    }
}
