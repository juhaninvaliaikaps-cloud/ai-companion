using System;
using AICompanion.Core;
using AICompanion.Settings;
using NUnit.Framework;

namespace AICompanion.Tests.EditMode
{
    /// <summary>JUH-262: Finnish seasons, real daylight and the room clock's relative keys.</summary>
    public sealed class IndoorSeasonsTests
    {
        static readonly DateTime Summer = new DateTime(2026, 6, 21);
        static readonly DateTime Winter = new DateTime(2026, 12, 21);
        static readonly TimeSpan HelsinkiSummer = TimeSpan.FromHours(3);
        static readonly TimeSpan HelsinkiWinter = TimeSpan.FromHours(2);

        [Test]
        public void Seasons_BoundariesForBothHemispheres()
        {
            Assert.AreEqual(RoomSeason.Winter, RoomSeasons.ForDate(new DateTime(2026, 12, 1), 60));
            Assert.AreEqual(RoomSeason.Winter, RoomSeasons.ForDate(new DateTime(2026, 2, 28), 60));
            Assert.AreEqual(RoomSeason.Spring, RoomSeasons.ForDate(new DateTime(2026, 3, 1), 60));
            Assert.AreEqual(RoomSeason.Spring, RoomSeasons.ForDate(new DateTime(2026, 5, 31), 60));
            Assert.AreEqual(RoomSeason.Summer, RoomSeasons.ForDate(new DateTime(2026, 6, 1), 60));
            Assert.AreEqual(RoomSeason.Summer, RoomSeasons.ForDate(new DateTime(2026, 8, 31), 60));
            Assert.AreEqual(RoomSeason.Autumn, RoomSeasons.ForDate(new DateTime(2026, 9, 1), 60));
            Assert.AreEqual(RoomSeason.Autumn, RoomSeasons.ForDate(new DateTime(2026, 11, 30), 60));

            Assert.AreEqual(RoomSeason.Summer, RoomSeasons.ForDate(new DateTime(2026, 12, 1), -33));
            Assert.AreEqual(RoomSeason.Summer, RoomSeasons.ForDate(new DateTime(2026, 2, 28), -33));
            Assert.AreEqual(RoomSeason.Autumn, RoomSeasons.ForDate(new DateTime(2026, 3, 1), -33));
            Assert.AreEqual(RoomSeason.Autumn, RoomSeasons.ForDate(new DateTime(2026, 5, 31), -33));
            Assert.AreEqual(RoomSeason.Winter, RoomSeasons.ForDate(new DateTime(2026, 6, 1), -33));
            Assert.AreEqual(RoomSeason.Winter, RoomSeasons.ForDate(new DateTime(2026, 8, 31), -33));
            Assert.AreEqual(RoomSeason.Spring, RoomSeasons.ForDate(new DateTime(2026, 9, 1), -33));
            Assert.AreEqual(RoomSeason.Spring, RoomSeasons.ForDate(new DateTime(2026, 11, 30), -33));
        }

        [Test]
        public void Helsinki_HasTheExpectedSunriseAndSunset()
        {
            var summer = RoomDaylight.ForDate(Summer, 60.17, 24.94, HelsinkiSummer);
            Assert.IsTrue(summer.HasSunrise);
            Assert.AreEqual(3.9, summer.SunriseHour, 0.25, "Helsinki June sunrise");
            Assert.AreEqual(22.83, summer.SunsetHour, 0.25, "Helsinki June sunset");

            var winter = RoomDaylight.ForDate(Winter, 60.17, 24.94, HelsinkiWinter);
            Assert.IsTrue(winter.HasSunrise);
            Assert.AreEqual(9.4, winter.SunriseHour, 0.25, "Helsinki December sunrise");
            Assert.AreEqual(15.23, winter.SunsetHour, 0.25, "Helsinki December sunset");
        }

        [Test]
        public void PolarDayAndNight_AreClamped()
        {
            var day = RoomDaylight.ForDate(Summer, 78, 15, TimeSpan.FromHours(1));
            Assert.IsTrue(day.PolarDay);
            Assert.IsFalse(day.HasSunrise);
            Assert.AreEqual(0, day.SunriseHour);
            Assert.AreEqual(24, day.SunsetHour);

            var night = RoomDaylight.ForDate(Winter, 78, 15, TimeSpan.FromHours(1));
            Assert.IsTrue(night.PolarNight);
            Assert.IsFalse(night.HasSunrise);
            Assert.AreEqual(12, night.SunriseHour);
            Assert.AreEqual(12, night.SunsetHour);
        }

        [Test]
        public void Latitude_FallsBackWhenTheRegionIsMissing()
        {
            var fallback = RoomLatitude.ForCountry(null);
            Assert.AreEqual(RoomLatitude.DefaultLatitude, fallback.Latitude);
            Assert.AreEqual(RoomLatitude.DefaultLongitude, fallback.Longitude);
            Assert.AreEqual(RoomLatitude.DefaultLatitude, RoomLatitude.ForCountry("XX").Latitude);
            Assert.AreEqual(60.17, RoomLatitude.ForCountry("FI").Latitude, 0.01);
            Assert.Less(RoomLatitude.ForCountry("AU").Latitude, 0);
        }

        [Test]
        public void Latitude_SettingRoundTrips()
        {
            var settings = CompanionSettings.CreateDefault();
            settings.RoomLatitudeMode = RoomLatitude.Manual;
            settings.RoomLatitude = -33.9f;
            var parsed = CompanionSettingsJson.Parse(CompanionSettingsJson.Write(settings), SettingsLegacyPrefs.None);
            Assert.AreEqual(RoomLatitude.Manual, parsed.RoomLatitudeMode);
            Assert.AreEqual(-33.9f, parsed.RoomLatitude, 0.001f);
        }

        [Test]
        public void Clock_FollowsTheSunAndKeepsBedtimeFixed()
        {
            var sun = RoomDaylight.ForDate(Winter, 60.17, 24.94, HelsinkiWinter);
            var noon = RoomClock.AtHour(12, sun);
            var afternoon = RoomClock.AtHour(14.8f, sun);
            Assert.AreEqual(0f, noon.Lamp, 0.001f);
            Assert.Greater(afternoon.Lamp, 0f, "the lamp is on before the winter sunset");
            Assert.IsFalse(afternoon.Night, "bedtime is still her fixed 22:30");
            Assert.IsTrue(RoomClock.AtHour(23f, sun).Night);
            Assert.AreNotEqual(noon.Sky, afternoon.Sky);
        }
    }
}
