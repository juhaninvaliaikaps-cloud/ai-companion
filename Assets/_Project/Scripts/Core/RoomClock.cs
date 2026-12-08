using System;
using UnityEngine;

namespace AICompanion.Core
{
    /// <summary>
    /// The four parts of the day a place can paint itself. The shoulders match
    /// <see cref="RoomClock"/>: 1.5 hours either side of sunrise is dawn, 1.5 hours
    /// either side of sunset is dusk, the stretch between is day, and the rest is night.
    /// </summary>
    public enum RoomDayPart
    {
        Night,
        Dawn,
        Day,
        Dusk,
    }

    /// <summary>The light in her room at one moment.</summary>
    public struct RoomLight
    {
        /// <summary>Multiplied over the room and the figures.</summary>
        public Color Tint;

        /// <summary>The colour of the sky in the window.</summary>
        public Color Sky;

        /// <summary>0 off to 1 on: the lamp's glow layer.</summary>
        public float Lamp;

        /// <summary>Bedtime: she goes to bed when nothing else is going on.</summary>
        public bool Night;
    }

    /// <summary>
    /// JUH-226: the room follows the computer's clock (Jussi). The tint blends smoothly between
    /// night, morning, day and dusk, the sky in the window follows, and the lamp is on in the
    /// evening and at night. The art is drawn in neutral daylight; this is all the lighting.
    /// </summary>
    public static class RoomClock
    {
        struct Key
        {
            public float Hour;
            public Color Tint;
            public Color Sky;

            public Key(float hour, Color tint, Color sky)
            {
                Hour = hour;
                Tint = tint;
                Sky = sky;
            }
        }

        static readonly Color NightTint = new Color(0.46f, 0.50f, 0.74f);
        static readonly Color MorningTint = new Color(1.00f, 0.93f, 0.86f);
        static readonly Color DayTint = Color.white;
        static readonly Color DuskTint = new Color(1.00f, 0.80f, 0.68f);

        static readonly Color NightSky = new Color(0.07f, 0.09f, 0.21f);
        static readonly Color MorningSky = new Color(0.98f, 0.80f, 0.66f);
        static readonly Color DaySky = new Color(0.56f, 0.78f, 0.98f);
        static readonly Color DuskSky = new Color(0.93f, 0.53f, 0.40f);

        static readonly Key[] Keys =
        {
            new Key(0f, NightTint, NightSky),
            new Key(5.5f, NightTint, NightSky),
            new Key(7f, MorningTint, MorningSky),
            new Key(9f, DayTint, DaySky),
            new Key(17f, DayTint, DaySky),
            new Key(19f, DuskTint, DuskSky),
            new Key(21f, NightTint, NightSky),
            new Key(24f, NightTint, NightSky),
        };

        /// <summary>The lamp is on from this hour…</summary>
        public const float LampOnHour = 18.5f;

        /// <summary>…until this hour.</summary>
        public const float LampOffHour = 7f;

        /// <summary>Bedtime starts…</summary>
        public const float NightStartHour = 22.5f;

        /// <summary>…and ends.</summary>
        public const float NightEndHour = 6.5f;

        public static RoomLight At(DateTime localTime)
        {
            return AtHour((float)localTime.TimeOfDay.TotalHours);
        }

        /// <summary>
        /// JUH-262: the same colour keys, placed relative to the day's sunrise and sunset. The
        /// lamp comes on half an hour before sunset; bedtime stays on the fixed routine hours.
        /// </summary>
        public static RoomLight At(DateTime localTime, RoomSun sun)
        {
            return AtHour((float)localTime.TimeOfDay.TotalHours, sun);
        }

        /// <summary>
        /// Which picture matches this moment, on the same solar interval as <see cref="At(DateTime, RoomSun)"/>.
        /// Polar day is day. Polar night is night.
        /// </summary>
        public static RoomDayPart Part(DateTime localTime, RoomSun sun)
        {
            return PartHour((float)localTime.TimeOfDay.TotalHours, sun);
        }

        public static RoomDayPart PartHour(float hour, RoomSun sun)
        {
            hour = Mathf.Repeat(hour, 24f);
            if (sun.PolarDay)
                return RoomDayPart.Day;
            if (sun.PolarNight)
                return RoomDayPart.Night;

            for (var offset = -1; offset <= 1; offset++)
            {
                var span = SpanFor(sun, offset);
                if (!span.HasSunrise)
                    continue;
                if (hour < span.Rise || hour > span.Set)
                    continue;
                return PartInSpan(hour, (float)span.Rise, (float)span.Set);
            }

            var bestDistance = float.MaxValue;
            var best = RoomDayPart.Night;
            for (var offset = -1; offset <= 1; offset++)
            {
                var span = SpanFor(sun, offset);
                if (!span.HasSunrise)
                    continue;
                var dawn = span.Rise - 1.5d;
                var night = span.Set + 1.5d;
                if (hour < dawn || hour > night)
                    continue;
                var distance = (float)Math.Min(Math.Abs(hour - span.Rise), Math.Abs(hour - span.Set));
                if (distance >= bestDistance)
                    continue;
                bestDistance = distance;
                best = PartInSpan(hour, (float)span.Rise, (float)span.Set);
            }

            return best;
        }

        static RoomDayPart PartInSpan(float hour, float sunrise, float sunset)
        {
            var dayStart = sunrise + 1.5f;
            var dayEnd = Mathf.Max(dayStart, sunset - 1.5f);
            var night = sunset + 1.5f;
            if (hour < sunrise - 1.5f)
                return RoomDayPart.Night;
            if (hour < dayStart)
                return RoomDayPart.Dawn;
            if (hour < dayEnd)
                return RoomDayPart.Day;
            if (hour < night)
                return RoomDayPart.Dusk;
            return RoomDayPart.Night;
        }

        public static RoomLight AtHour(float hour, RoomSun sun)
        {
            hour = Mathf.Repeat(hour, 24f);
            var light = new RoomLight();
            light.Night = hour >= NightStartHour || hour < NightEndHour;
            if (sun.PolarDay)
            {
                light.Tint = DayTint;
                light.Sky = DaySky;
                light.Lamp = 0f;
                return light;
            }

            if (sun.PolarNight)
            {
                light.Tint = NightTint;
                light.Sky = NightSky;
                light.Lamp = 1f;
                return light;
            }

            // A solar interval can cross midnight (a Lapland June sunset is after midnight).
            // First prefer an interval where the sun is actually up; then allow its twilight
            // shoulders, choosing the nearest event when adjacent intervals overlap.
            for (var offset = -1; offset <= 1; offset++)
            {
                var span = SpanFor(sun, offset);
                if (!span.HasSunrise)
                    continue;
                if (hour < span.Rise || hour > span.Set)
                    continue;
                var phase = Phase((float)hour, (float)span.Rise, (float)span.Set);
                phase.Lamp = LampFor((float)hour, sun);
                phase.Night = light.Night;
                return phase;
            }

            var bestDistance = float.MaxValue;
            RoomLight twilight = default(RoomLight);
            for (var offset = -1; offset <= 1; offset++)
            {
                var span = SpanFor(sun, offset);
                if (!span.HasSunrise)
                    continue;
                var dawn = span.Rise - 1.5d;
                var night = span.Set + 1.5d;
                if (hour < dawn || hour > night)
                    continue;
                var distance = (float)Math.Min(Math.Abs(hour - span.Rise), Math.Abs(hour - span.Set));
                if (distance >= bestDistance)
                    continue;
                bestDistance = distance;
                twilight = Phase((float)hour, (float)span.Rise, (float)span.Set);
                twilight.Lamp = LampFor((float)hour, sun);
                twilight.Night = light.Night;
            }

            if (bestDistance < float.MaxValue)
                return twilight;

            light.Tint = NightTint;
            light.Sky = NightSky;
            light.Lamp = 1f;
            return light;
        }

        struct SunSpan
        {
            public bool HasSunrise;
            public double Rise;
            public double Set;
        }

        static SunSpan SpanFor(RoomSun sun, int offset)
        {
            var day = RoomDaylight.ForDate(sun.Date.AddDays(offset), sun.Latitude, sun.Longitude,
                TimeSpan.FromHours(sun.UtcOffsetHours));
            return new SunSpan
            {
                HasSunrise = day.HasSunrise,
                Rise = day.SunriseHour + offset * 24d,
                Set = day.SunsetHour + offset * 24d,
            };
        }

        /// <summary>
        /// The lamp stays on through the dark morning and fades across the dawn shoulder. Both
        /// bounded ramps are evaluated and the greater one is used, so a very short daylight
        /// period cannot make the sunset ramp take over with a step when the morning ramp ends.
        /// </summary>
        static float LampFor(float hour, RoomSun sun)
        {
            var lamp = 0f;
            var any = false;
            for (var offset = -1; offset <= 1; offset++)
            {
                var span = SpanFor(sun, offset);
                if (!span.HasSunrise)
                    continue;
                var next = SpanFor(sun, offset + 1);
                var rise = (float)span.Rise;
                var set = (float)span.Set;
                var nextRise = next.HasSunrise ? (float)next.Rise : set + 24f;
                if (hour >= rise && hour <= set)
                    any = true;

                if (hour >= rise - 1.5f && hour <= rise + 0.5f)
                {
                    any = true;
                    var t = Mathf.Clamp01((hour - (rise - 1.5f)) / 2f);
                    lamp = Mathf.Max(lamp, 1f - Smooth(0f, 1f, t));
                }

                var nightEnd = Mathf.Max(set, nextRise - 1.5f);
                if (hour >= set - 0.5f && hour <= nightEnd)
                {
                    any = true;
                    var t = Mathf.Clamp01((hour - (set - 0.5f)) / 0.5f);
                    lamp = Mathf.Max(lamp, t);
                }
            }

            return any ? lamp : 1f;
        }

        static RoomLight Phase(float hour, float sunrise, float sunset)
        {
            var light = new RoomLight();
            var dawn = sunrise - 1.5f;
            var morning = sunrise;
            var dayStart = sunrise + 1.5f;
            var dayEnd = Mathf.Max(dayStart, sunset - 1.5f);
            var dusk = Mathf.Max(dayEnd, sunset);
            var night = sunset + 1.5f;

            if (hour < dawn)
                Set(ref light, NightTint, NightSky);
            else if (hour < morning)
                Set(ref light, Blend(NightTint, MorningTint, Smooth(dawn, morning, hour)),
                    Blend(NightSky, MorningSky, Smooth(dawn, morning, hour)));
            else if (hour < dayStart)
                Set(ref light, Blend(MorningTint, DayTint, Smooth(morning, dayStart, hour)),
                    Blend(MorningSky, DaySky, Smooth(morning, dayStart, hour)));
            else if (hour < dayEnd)
                Set(ref light, DayTint, DaySky);
            else if (hour < dusk)
                Set(ref light, Blend(DayTint, DuskTint, Smooth(dayEnd, dusk, hour)),
                    Blend(DaySky, DuskSky, Smooth(dayEnd, dusk, hour)));
            else if (hour < night)
                Set(ref light, Blend(DuskTint, NightTint, Smooth(dusk, night, hour)),
                    Blend(DuskSky, NightSky, Smooth(dusk, night, hour)));
            else
                Set(ref light, NightTint, NightSky);

            // The lamp starts half an hour before this solar sunset.
            light.Lamp = hour >= sunset - 0.5f
                ? Mathf.Clamp01((hour - (sunset - 0.5f)) / 0.5f)
                : 0f;
            return light;
        }

        static void Set(ref RoomLight light, Color tint, Color sky)
        {
            light.Tint = tint;
            light.Sky = sky;
        }

        static Color Blend(Color a, Color b, float t) => Color.Lerp(a, b, t);

        static float Smooth(float from, float to, float hour)
        {
            if (to <= from)
                return 0f;
            var t = Mathf.Clamp01((hour - from) / (to - from));
            return t * t * (3f - 2f * t);
        }

        static float LampLevel(float hour, float on, float off)
        {
            const float fade = 0.5f;
            if (on > off)
            {
                if (hour >= on)
                    return Mathf.Clamp01((hour - on) / fade);
                if (hour < off)
                    return Mathf.Clamp01((off - hour) / fade);
                return 0f;
            }

            if (hour >= on && hour < off)
                return Mathf.Clamp01(Mathf.Min(hour - on, off - hour) / fade);
            return 0f;
        }

        public static RoomLight AtHour(float hour)
        {
            hour = Mathf.Repeat(hour, 24f);
            var light = new RoomLight();
            for (var i = 0; i < Keys.Length - 1; i++)
            {
                var a = Keys[i];
                var b = Keys[i + 1];
                if (hour < a.Hour || hour > b.Hour)
                    continue;
                var t = b.Hour > a.Hour ? (hour - a.Hour) / (b.Hour - a.Hour) : 0f;
                t = t * t * (3f - 2f * t);
                light.Tint = Color.Lerp(a.Tint, b.Tint, t);
                light.Sky = Color.Lerp(a.Sky, b.Sky, t);
                break;
            }

            light.Lamp = LampLevel(hour);
            light.Night = hour >= NightStartHour || hour < NightEndHour;
            return light;
        }

        /// <summary>The lamp fades in over half an hour at the start, and out over half an hour at the end.</summary>
        static float LampLevel(float hour)
        {
            const float fade = 0.5f;
            if (hour >= LampOnHour)
                return Mathf.Clamp01((hour - LampOnHour) / fade);
            if (hour < LampOffHour)
                return Mathf.Clamp01((LampOffHour - hour) / fade);
            return 0f;
        }
    }
}
