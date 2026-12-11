using System;
using AICompanion.Core;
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
            public bool yardWind;
        }

        /// <summary>
        /// A loop that plays only while <see cref="condition"/> is on (the fire, a storm).
        /// One clip is chosen at random each time the condition turns on.
        /// </summary>
        [Serializable]
        public sealed class ConditionalLoop
        {
            public string condition = string.Empty;
            public AudioClip[] clips = Array.Empty<AudioClip>();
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

            /// <summary>Empty plays whenever the place is current. Otherwise only while that condition is on.</summary>
            public string condition = string.Empty;

            /// <summary>Music is never pitch-shifted, whatever the pitch range says.</summary>
            public bool music;

            public YardSpatialAudio.Emitter yardEmitter;
        }

        public string placeId = string.Empty;
        public LoopLayer[] loops = Array.Empty<LoopLayer>();
        public ConditionalLoop[] conditionalLoops = Array.Empty<ConditionalLoop>();
        public OneShot[] oneShots = Array.Empty<OneShot>();

        /// <summary>Played once when the door of this place opens or closes. Not a loop.</summary>
        public AudioClip[] door = Array.Empty<AudioClip>();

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
