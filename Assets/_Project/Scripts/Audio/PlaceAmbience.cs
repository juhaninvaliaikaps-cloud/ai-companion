using System;
using UnityEngine;

namespace AICompanion.Audio
{
    /// <summary>JUH-301: one drop-in place. Empty clip slots are skipped silently.</summary>
    [CreateAssetMenu(menuName = "Happi/Place Ambience", fileName = "PlaceAmbience")]
    public sealed class PlaceAmbience : ScriptableObject
    {
        [Serializable]
        public sealed class LoopLayer
        {
            public AudioClip clip;
            [Range(0f, 1f)] public float volume = 1f;
            public bool nature;
        }

        [Serializable]
        public sealed class OneShot
        {
            public AudioClip clip;
            [Min(0f)] public float minSeconds = 8f;
            [Min(0f)] public float maxSeconds = 20f;
            [Range(0f, 1f)] public float minVolume = 0.6f;
            [Range(0f, 1f)] public float maxVolume = 1f;
            [Range(0.5f, 2f)] public float minPitch = 0.9f;
            [Range(0.5f, 2f)] public float maxPitch = 1.1f;
            public bool nature = true;
        }

        public string placeId = string.Empty;
        public LoopLayer[] loops = Array.Empty<LoopLayer>();
        public OneShot[] oneShots = Array.Empty<OneShot>();

        public bool HasLoops
        {
            get
            {
                if (loops == null)
                    return false;
                for (var i = 0; i < loops.Length; i++)
                    if (loops[i] != null && loops[i].clip != null)
                        return true;
                return false;
            }
        }

        public bool HasOneShots
        {
            get
            {
                if (oneShots == null)
                    return false;
                for (var i = 0; i < oneShots.Length; i++)
                    if (oneShots[i] != null && oneShots[i].clip != null)
                        return true;
                return false;
            }
        }
    }
}
