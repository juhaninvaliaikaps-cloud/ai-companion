using System;

namespace AICompanion.Core
{
    /// <summary>
    /// Crossfade from one yard plate to the next. Blend is the weight of To,
    /// and Daylight is the matching light level for the player and effects.
    /// </summary>
    public readonly struct YardLightingSample
    {
        public readonly RoomDayPart From;
        public readonly RoomDayPart To;
        public readonly float Blend;
        public readonly float Daylight;

        internal YardLightingSample(RoomDayPart from, RoomDayPart to, float blend, float daylight)
        {
            From = from;
            To = to;
            Blend = blend;
            Daylight = daylight;
        }
    }

    /// <summary>JUH-314: samples the yard's four aligned lighting plates on a repeating local solar day.</summary>
    public static class YardLighting
    {
        const double HoursPerDay = 24d;
        const double TwilightHours = 1.5d;
        const float TwilightDaylight = 0.5f;

        /// <summary>
        /// Dawn is keyed at sunrise and Dusk at sunset. Each fade lasts up to 90 minutes,
        /// capped at half the time between solar events. Day holds between the inner fades
        /// and Night between the outer fades. In short intervals the fades meet at a single
        /// Day or Night key. Daylight uses the same smoothstep as the plates, with levels
        /// 0 at Night, 0.5 at Dawn and Dusk, and 1 at Day. With the same sun sample the curve
        /// repeats across midnight.
        /// </summary>
        public static YardLightingSample Sample(float hour, RoomSun sun)
        {
            if (sun.PolarDay)
                return Hold(RoomDayPart.Day, 1f);
            if (sun.PolarNight || float.IsNaN(hour) || float.IsInfinity(hour))
                return Hold(RoomDayPart.Night, 0f);

            var dayHours = sun.SunsetHour - sun.SunriseHour;
            // Accept both RoomDaylight's unwrapped sunset and a sunset wrapped past midnight.
            if (dayHours < 0d)
                dayHours += HoursPerDay;
            if (!(dayHours > 0d) || double.IsInfinity(dayHours))
                return Hold(RoomDayPart.Night, 0f);
            if (dayHours >= HoursPerDay)
                return Hold(RoomDayPart.Day, 1f);

            var sinceSunrise = (hour - sun.SunriseHour) % HoursPerDay;
            if (sinceSunrise < 0d)
                sinceSunrise += HoursPerDay;

            if (sinceSunrise < dayHours)
            {
                var dayShoulder = Math.Min(TwilightHours, dayHours / 2d);
                if (sinceSunrise < dayShoulder)
                    return Fade(RoomDayPart.Dawn, RoomDayPart.Day, sinceSunrise / dayShoulder, TwilightDaylight, 1f);

                var untilSunset = dayHours - sinceSunrise;
                if (untilSunset < dayShoulder)
                    return Fade(RoomDayPart.Day, RoomDayPart.Dusk, 1d - untilSunset / dayShoulder, 1f, TwilightDaylight);

                return Hold(RoomDayPart.Day, 1f);
            }

            var nightShoulder = Math.Min(TwilightHours, (HoursPerDay - dayHours) / 2d);
            var sinceSunset = sinceSunrise - dayHours;
            if (sinceSunset < nightShoulder)
                return Fade(RoomDayPart.Dusk, RoomDayPart.Night, sinceSunset / nightShoulder, TwilightDaylight, 0f);

            var untilSunrise = HoursPerDay - sinceSunrise;
            if (untilSunrise < nightShoulder)
                return Fade(RoomDayPart.Night, RoomDayPart.Dawn, 1d - untilSunrise / nightShoulder, 0f, TwilightDaylight);

            return Hold(RoomDayPart.Night, 0f);
        }

        static YardLightingSample Hold(RoomDayPart part, float daylight)
        {
            return new YardLightingSample(part, part, 0f, daylight);
        }

        static YardLightingSample Fade(RoomDayPart from, RoomDayPart to, double progress, float fromLight, float toLight)
        {
            var blend = (float)(progress * progress * (3d - 2d * progress));
            return new YardLightingSample(from, to, blend, fromLight + (toLight - fromLight) * blend);
        }
    }
}
