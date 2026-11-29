using System;
using UnityEngine;

namespace AICompanion.Core
{
    /// <summary>Timing for the winter window prototype. Darkness comes from the solar sky colour.</summary>
    public static class RoomWindowMotion
    {
        /// <summary>
        /// About one winter night in three has northern lights (a proposed default; Jussi can tune it).
        /// </summary>
        public const float AuroraNightChance = 0.33f;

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

        /// <summary>
        /// The night a moment belongs to, named by its evening's date: a night runs from noon to
        /// the next noon, so 21:00 and 03:00 are the same night.
        /// </summary>
        public static DateTime NightOf(DateTime local)
        {
            var date = local.Date;
            return local.Hour < 12 ? date.AddDays(-1) : date;
        }

        /// <summary>
        /// Whether this night has northern lights: winter only, and picked at random per night
        /// (<see cref="AuroraNightChance"/>), but from the night's date, so the answer stays the
        /// same all night, when the room is reopened and after a restart.
        /// </summary>
        public static bool AuroraTonight(DateTime local, RoomSeason season)
        {
            return season == RoomSeason.Winter && NightRoll(NightOf(local)) < AuroraNightChance;
        }

        /// <summary>A stable pseudo-random number in [0, 1) for a night's date (a 32-bit integer hash).</summary>
        public static float NightRoll(DateTime night)
        {
            unchecked
            {
                var x = (uint)(night.Year * 10000 + night.Month * 100 + night.Day) ^ 0x9E3779B9u;
                x ^= x >> 16;
                x *= 0x85EBCA6Bu;
                x ^= x >> 13;
                x *= 0xC2B2AE35u;
                x ^= x >> 16;
                return (x >> 8) / 16777216f;
            }
        }
    }
}
