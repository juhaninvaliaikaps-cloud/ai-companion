using UnityEngine;

namespace AICompanion.Core
{
    /// <summary>One wind drives yard audio, trees and ground-level snow. Phase is continuous when strength changes.</summary>
    public sealed class YardWind
    {
        public float Gust { get; private set; }
        public float Travel { get; private set; }

        public void Advance(float time, float delta, bool snowstorm, float previewGust = 0f)
        {
            var swell = Mathf.Sin(0.39f * time) * 0.30f + Mathf.Sin(0.91f * time + 1.2f) * 0.18f;
            var target = Mathf.Clamp01((snowstorm ? 0.64f : 0.24f) + swell + previewGust);
            // Recover from a suspended window without moving the snow a screenful in one frame.
            delta = Mathf.Clamp(delta, 0f, 0.1f);
            Gust = Mathf.MoveTowards(Gust, target, 0.60f * delta);
            Travel += (0.25f + 1.35f * Gust) * delta;
        }
    }
}