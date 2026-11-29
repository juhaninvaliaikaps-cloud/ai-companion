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
        public void LaplandMidnight_StaysInTheSameSolarDusk()
        {
            var sun = RoomDaylight.ForDate(Summer, 65.5, 25.7, HelsinkiSummer);
            Assert.Greater(sun.SunsetHour, 24d, "the June sun sets after midnight");

            var before = RoomClock.AtHour(23.99f, sun);
            var after = RoomClock.AtHour(0.01f, sun);
            Assert.Less(Math.Abs(before.Sky.r - after.Sky.r), 0.1f, "no sky jump at midnight");
            Assert.Less(Math.Abs(before.Tint.r - after.Tint.r), 0.1f, "no tint jump at midnight");
            Assert.Greater(before.Sky.r, 0.1f, "the midnight sky is still dusk, not night");
            Assert.Greater(RoomLighting.Sun(sun, 0.01f), 0f, "the sun beam crosses midnight");
        }

        [Test]
        public void PolarNightAndAfterSunset_HaveNoDirectSun()
        {
            var polar = RoomDaylight.ForDate(Winter, 78, 15, TimeSpan.FromHours(1));
            Assert.IsTrue(polar.PolarNight);
            Assert.AreEqual(0f, RoomLighting.Sun(polar, 12f), 0.001f, "no noon beam in polar night");
            Assert.Less(RoomClock.AtHour(12f, polar).Sky.r, 0.2f, "the polar-night sky is dark");

            var winter = RoomDaylight.ForDate(Winter, 60.17, 24.94, HelsinkiWinter);
            Assert.AreEqual(0f, RoomLighting.Sun(winter, 20f), 0.001f, "no beam after sunset");
        }

        [Test]
        public void ManualLongitude_UsesTheZoneBaseOffset()
        {
            var summer = RoomLatitude.ManualGeo(60f, TimeSpan.FromHours(2));
            Assert.AreEqual(30d, summer.Longitude, 0.001d, "Finland's standard meridian stays 30E in summer");
            Assert.AreEqual(60d, summer.Latitude, 0.001d);

            var east = RoomDaylight.ForDate(Summer, 60.17, 30d, HelsinkiSummer);
            Assert.IsTrue(east.HasSunrise);
            Assert.AreEqual(3.5, east.SunriseHour, 0.35, "date-specific UTC+3 is still applied to the sun");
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
        public void GeographicHome_BeatsAnEnglishUnitedStatesCulture()
        {
            Assert.AreEqual("FI", RoomLatitude.CountryFromSources("FI", "US"));
            Assert.AreEqual("US", RoomLatitude.CountryFromSources(null, "US"));
            Assert.IsNull(RoomLatitude.CountryFromSources("XX", "YY"));
        }

        [Test]
        public void SunriseAndSunsetTwilight_HasNoColourStep()
        {
            var winter = RoomDaylight.ForDate(Winter, 60.17, 24.94, HelsinkiWinter);
            var sunrise = (float)winter.SunriseHour;
            var sunset = (float)winter.SunsetHour;
            var beforeSunrise = RoomClock.AtHour(sunrise - 0.02f, winter);
            var afterSunrise = RoomClock.AtHour(sunrise + 0.02f, winter);
            var beforeSunset = RoomClock.AtHour(sunset - 0.02f, winter);
            var afterSunset = RoomClock.AtHour(sunset + 0.02f, winter);
            Assert.Less(Math.Abs(beforeSunrise.Sky.r - afterSunrise.Sky.r), 0.1f, "no sunrise step");
            Assert.Less(Math.Abs(beforeSunrise.Tint.r - afterSunrise.Tint.r), 0.1f, "no sunrise tint step");
            Assert.Less(Math.Abs(beforeSunset.Sky.r - afterSunset.Sky.r), 0.1f, "no sunset step");
            Assert.Less(Math.Abs(beforeSunset.Tint.r - afterSunset.Tint.r), 0.1f, "no sunset tint step");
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
        public void ShortDaylight_RampsOverlapWithoutALampStep()
        {
            var shortDay = RoomDaylight.ForDate(Winter, 67.3, 25.7, HelsinkiWinter);
            Assert.Less(shortDay.SunsetHour - shortDay.SunriseHour, 1d, "under an hour of daylight");
            var edge = (float)(shortDay.SunriseHour + 0.5d);
            var before = RoomClock.AtHour(edge - 0.001f, shortDay);
            var after = RoomClock.AtHour(edge + 0.001f, shortDay);
            Assert.Less(Math.Abs(before.Lamp - after.Lamp), 0.05f,
                "morning and sunset ramps overlap without a step");

            var veryShort = RoomDaylight.ForDate(Winter, 67.36, 25.7, HelsinkiWinter);
            Assert.Less(veryShort.SunsetHour - veryShort.SunriseHour, 0.5d, "under half an hour of daylight");
            var shortEdge = (float)(veryShort.SunriseHour + 0.5d);
            var shortBefore = RoomClock.AtHour(shortEdge - 0.001f, veryShort);
            var shortAfter = RoomClock.AtHour(shortEdge + 0.001f, veryShort);
            Assert.Less(Math.Abs(shortBefore.Lamp - shortAfter.Lamp), 0.05f,
                "the half-hour ramp handover is continuous");
        }

        [Test]
        public void DawnKeepsTheLampOnUntilTheSkyIsBright()
        {
            var winter = RoomDaylight.ForDate(Winter, 60.17, 24.94, HelsinkiWinter);
            var beforeDawn = RoomClock.AtHour(7.88f, winter);
            var atDawn = RoomClock.AtHour(7.92f, winter);
            var morning = RoomClock.AtHour(8f, winter);
            var later = RoomClock.AtHour(9f, winter);
            var afterSunrise = RoomClock.AtHour(10f, winter);
            Assert.Greater(beforeDawn.Lamp, 0.9f, "the lamp is still on before dawn");
            Assert.Less(beforeDawn.Sky.r, 0.2f, "the sky is still dark before dawn");
            Assert.Less(Math.Abs(beforeDawn.Lamp - atDawn.Lamp), 0.05f,
                "no lamp step at the start of the dawn shoulder");
            Assert.Greater(atDawn.Lamp, 0.9f, "the lamp stays full as dawn starts");
            Assert.Less(morning.Lamp, atDawn.Lamp, "the lamp fades during dawn");
            Assert.Less(later.Lamp, morning.Lamp, "the lamp keeps fading");
            Assert.AreEqual(0f, afterSunrise.Lamp, 0.001f, "the lamp is off once the sky is bright");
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
