using System;

namespace AICompanion.Core
{
    public struct RoomSun
    {
        public DateTime Date;
        public double Latitude;
        public double Longitude;
        public double UtcOffsetHours;
        public double SunriseHour;
        public double SunsetHour;
        public bool PolarDay;
        public bool PolarNight;

        public bool HasSunrise => !PolarDay && !PolarNight;
    }

    /// <summary>
    /// JUH-262: sunrise and sunset for the room. Uses the standard solar declination and hour-angle
    /// formulas, the local UTC offset and longitude. Polar day/night is clamped to a full-day or
    /// no-day result instead of producing an invalid hour angle.
    /// </summary>
    public static class RoomDaylight
    {
        const double Rad = Math.PI / 180d;

        public static RoomSun ForDate(DateTime date, double latitude, double longitude)
        {
            return ForDate(date, latitude, longitude, TimeZoneInfo.Local.GetUtcOffset(date));
        }

        public static RoomSun ForDate(DateTime date, double latitude, double longitude, TimeSpan utcOffset)
        {
            latitude = Math.Min(90d, Math.Max(-90d, latitude));
            longitude = Math.Min(180d, Math.Max(-180d, longitude));
            var n = date.DayOfYear;
            var declination = 23.44d * Math.Sin(2d * Math.PI * (284d + n) / 365d) * Rad;
            var lat = latitude * Rad;
            var cosHour = (Math.Sin(-0.833d * Rad) - Math.Sin(lat) * Math.Sin(declination))
                / (Math.Cos(lat) * Math.Cos(declination));
            var solarNoon = 12d + utcOffset.TotalHours - longitude / 15d - EquationOfTimeMinutes(n) / 60d;
            var sun = new RoomSun
            {
                Date = date,
                Latitude = latitude,
                Longitude = longitude,
                UtcOffsetHours = utcOffset.TotalHours,
            };

            if (cosHour >= 1d)
            {
                sun.PolarNight = true;
                sun.SunriseHour = 12d;
                sun.SunsetHour = 12d;
                return sun;
            }

            if (cosHour <= -1d)
            {
                sun.PolarDay = true;
                sun.SunriseHour = 0d;
                sun.SunsetHour = 24d;
                return sun;
            }

            var hourAngle = Math.Acos(cosHour) / Rad / 15d;
            sun.SunriseHour = solarNoon - hourAngle;
            sun.SunsetHour = solarNoon + hourAngle;
            return sun;
        }

        /// <summary>The standard approximation, in minutes; positive means the sundial is ahead.</summary>
        static double EquationOfTimeMinutes(int dayOfYear)
        {
            var b = 2d * Math.PI * (dayOfYear - 81d) / 364d;
            return 9.87d * Math.Sin(2d * b) - 7.53d * Math.Cos(b) - 1.5d * Math.Sin(b);
        }
    }
}
