using System;

namespace AICompanion.Core
{
    /// <summary>JUH-262: the four Finnish-style seasons used by Her Room.</summary>
    public enum RoomSeason
    {
        Winter = 0,
        Spring = 1,
        Summer = 2,
        Autumn = 3,
    }

    public static class RoomSeasons
    {
        /// <summary>
        /// December–February winter, March–May spring, June–August summer, September–November
        /// autumn. The southern hemisphere is shifted by six months.
        /// </summary>
        public static RoomSeason ForDate(DateTime date, double latitude)
        {
            var month = date.Month;
            if (latitude < 0d)
            {
                month += 6;
                if (month > 12)
                    month -= 12;
            }

            if (month == 12 || month <= 2)
                return RoomSeason.Winter;
            if (month <= 5)
                return RoomSeason.Spring;
            if (month <= 8)
                return RoomSeason.Summer;
            return RoomSeason.Autumn;
        }

        public static string Key(RoomSeason season)
        {
            switch (season)
            {
                case RoomSeason.Winter: return "winter";
                case RoomSeason.Spring: return "spring";
                case RoomSeason.Summer: return "summer";
                default: return "autumn";
            }
        }

        public static string DisplayName(RoomSeason season)
        {
            switch (season)
            {
                case RoomSeason.Winter: return "Winter";
                case RoomSeason.Spring: return "Spring";
                case RoomSeason.Summer: return "Summer";
                default: return "Autumn";
            }
        }
    }
}
