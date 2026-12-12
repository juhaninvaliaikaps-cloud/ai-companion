using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using AICompanion.Core;
using AICompanion.Memory;
using NUnit.Framework;
using UnityEngine;

namespace AICompanion.Tests.EditMode
{
    /// <summary>
    /// JUH-279 phase 3: life in the home. The facts code knows, the daily event roll, gentle needs, the "Now at home"
    /// lines and their Light trim, away moments, the shared house file, the validator and the home's memories.
    /// Tested against a synthetic pack, so the engine is checked with words it has never seen.
    /// </summary>
    public sealed class HomeLifeTests
    {
        string _dir;

        // Lapland-like coordinates on a synthetic pack: 68.4 N is inside the Arctic Circle.
        const double Lat = 68.4;
        const double Lon = 25.6;
        static readonly TimeSpan Offset = TimeSpan.FromHours(2);

        /// <summary>10:00 UTC on Dec 21, 12:00 local: winter, polar night, day.</summary>
        static readonly DateTime T0 = new DateTime(2026, 12, 21, 10, 0, 0, DateTimeKind.Utc);

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "juh279-life-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            HomeNow.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            HomeNow.Reset();
            if (Directory.Exists(_dir))
                Directory.Delete(_dir, true);
        }

        // ---- a synthetic pack ----------------------------------------------------------------------

        const string LighthouseJson = @"{
  ""format"": 1,
  ""id"": ""test-lighthouse"",
  ""name"": ""The test lighthouse"",
  ""version"": ""1.0.0"",
  ""description"": ""A lighthouse on a rocky test coast."",
  ""home"": ""the test lighthouse"",
  ""where"": [""The user's home is a lighthouse on a rocky coast.""],
  ""places"": [{ ""id"": ""lamp-room"", ""name"": ""the lamp room"" }],
  ""rhythm"": [{ ""from"": ""06:00"", ""to"": ""08:00"", ""text"": ""Mornings watching the ships go by."" }],
  ""room"": { ""layout"": ""Test/LighthouseLayout"", ""catalog"": ""Test/LighthouseCatalog"" },
  ""framings"": [
    { ""id"": ""moved-in"", ""label"": ""Came aboard"", ""description"": ""She leaves her world."", ""now"": ""You live here with the user now."", ""past"": ""Your description is your past."", ""memory"": ""You came to the lighthouse on {day}."" },
    { ""id"": ""always"", ""label"": ""Always the keeper"", ""description"": ""She has always kept this lamp."", ""now"": ""You have always lived here."", ""past"": ""Your description is long ago."", ""memory"": ""You live at the lighthouse."" },
    { ""id"": ""visiting"", ""label"": ""Passing ship"", ""description"": ""She stays a while."", ""now"": ""You are a guest here."", ""past"": ""Your description is still your home."", ""memory"": ""You came to stay on {day}."" }
  ],
  ""pastMemory"": ""You lived at the lighthouse {when}."",
  ""returnMemory"": ""You came back to the lighthouse on {day}."",
  ""coordinates"": [68.4, 25.6],
  ""seasons"": { ""winter"": ""Ice grows on the rocks below the tower."", ""spring"": ""The gulls are back."", ""summer"": ""The sea is calm and warm."", ""autumn"": ""The gales have started."" },
  ""daylight"": { ""polarNight"": ""The sun doesn't rise; the lamp burns all day."", ""polarDay"": ""The sun never sets; the lamp sleeps."" },
  ""events"": [
    { ""id"": ""gale"", ""seasons"": [""winter""], ""chance"": 1, ""minHours"": 2, ""maxHours"": 2, ""gapDays"": 2,
      ""line"": ""A gale is shaking the tower."", ""memory"": ""You rode out a gale in the tower with the user on {day}."", ""effect"": ""gale-overlay"" },
    { ""id"": ""fog"", ""seasons"": [""winter""], ""chance"": 1, ""minHours"": 1, ""maxHours"": 1,
      ""line"": ""Thick fog hides the sea."" },
    { ""id"": ""green-flash"", ""partOfDay"": [""evening""], ""daylight"": [""normal""], ""chance"": 1, ""line"": ""The sun set with a green flash."" }
  ],
  ""needs"": [
    { ""id"": ""lamp-oil"", ""name"": ""lamp oil"", ""perDay"": { ""winter"": 0.15, ""spring"": 0.05, ""summer"": 0, ""autumn"": 0.1 }, ""low"": 0.3,
      ""lowLine"": ""The oil drum is nearly empty."", ""action"": { ""label"": ""Carry up oil"", ""line"": ""*User carries a can of lamp oil up the stairs.*"" } }
  ],
  ""away"": [
    { ""id"": ""polish"", ""seasons"": [""winter""], ""text"": ""You polished the big lens until it shone."" },
    { ""id"": ""log"", ""seasons"": [""winter""], ""text"": ""You wrote up the ship log by the stove."" },
    { ""id"": ""swim"", ""seasons"": [""summer""], ""text"": ""You swam off the rocks."" },
    { ""id"": ""shells"", ""text"": ""You sorted your shell collection."" }
  ]
}";

        static HomePack Lighthouse()
        {
            var load = HomePacks.Parse(LighthouseJson, "test-lighthouse");
            Assert.IsTrue(load.Ok, string.Join("\n", load.Problems));
            return load.Pack;
        }

        static HomePack Only(params string[] eventIds)
        {
            var pack = Lighthouse();
            pack.Manifest.events = Array.FindAll(pack.Manifest.events, e => Array.IndexOf(eventIds, e.id) >= 0);
            return pack;
        }

        static HomeFacts Facts(DateTime utc)
        {
            return HomeFacts.For(utc + Offset, Lat, Lon, Offset);
        }

        static HomeWorld World()
        {
            return HomeWorld.FromJson(null, "test-lighthouse");
        }

        static DateTime Utc(string stamp)
        {
            return DateTime.Parse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUniversalTime();
        }

        static string Stamp(DateTime utc)
        {
            return utc.ToString("o", CultureInfo.InvariantCulture);
        }

        // ---- the facts -------------------------------------------------------------------------------

        [Test]
        public void Facts_AtSixtyEightNorth_DecemberIsPolarNightWinter_JuneIsPolarDaySummer()
        {
            var december = Facts(T0);
            Assert.AreEqual(RoomSeason.Winter, december.Season);
            Assert.AreEqual(HomeDaylight.PolarNight, december.Daylight);
            Assert.AreEqual(HomePartOfDay.Day, december.PartOfDay);
            Assert.AreEqual("2026-12-21", december.DayKey);

            var june = Facts(new DateTime(2027, 6, 21, 10, 0, 0, DateTimeKind.Utc));
            Assert.AreEqual(RoomSeason.Summer, june.Season);
            Assert.AreEqual(HomeDaylight.PolarDay, june.Daylight);

            var helsinki = HomeFacts.For(T0 + Offset, 60.2, 24.9, Offset);
            Assert.AreEqual(HomeDaylight.Normal, helsinki.Daylight, "the south has a short day, not polar night");
        }

        [Test]
        public void Facts_PartsOfTheDay()
        {
            Assert.AreEqual(HomePartOfDay.Night, HomeFacts.PartOf(23));
            Assert.AreEqual(HomePartOfDay.Night, HomeFacts.PartOf(5));
            Assert.AreEqual(HomePartOfDay.Morning, HomeFacts.PartOf(6));
            Assert.AreEqual(HomePartOfDay.Day, HomeFacts.PartOf(10));
            Assert.AreEqual(HomePartOfDay.Evening, HomeFacts.PartOf(18));
            Assert.AreEqual(HomePartOfDay.Night, HomeFacts.PartOf(22));
        }

        // ---- events ----------------------------------------------------------------------------------

        [Test]
        public void Roll_IsStableAndInRange()
        {
            var a = HomeLife.Roll("test-lighthouse", "gale", "2026-12-21", "start");
            Assert.AreEqual(a, HomeLife.Roll("test-lighthouse", "gale", "2026-12-21", "start"), "the same words roll the same on every run");
            Assert.That(a, Is.GreaterThanOrEqualTo(0d).And.LessThan(1d));
            var differ = false;
            for (var day = 1; day <= 10; day++)
            {
                var other = HomeLife.Roll("test-lighthouse", "gale", "2026-12-" + day.ToString("00"), "start");
                Assert.That(other, Is.GreaterThanOrEqualTo(0d).And.LessThan(1d));
                differ |= other != a;
            }

            Assert.IsTrue(differ, "other days roll other numbers");
        }

        [Test]
        public void Event_StartsLastsItsHoursThenWaitsItsGap()
        {
            var pack = Only("gale");
            var world = World();

            var change = HomeLife.Advance(world, pack, Facts(T0), T0, true);
            Assert.AreEqual("gale", change.Started);
            Assert.IsTrue(change.Changed);
            Assert.AreEqual("gale", world.activeEvent);
            Assert.AreEqual(T0.AddHours(2), Utc(world.activeUntilUtc));
            CollectionAssert.Contains(HomeLife.NowLines(pack, world, Facts(T0), T0, true, false), "A gale is shaking the tower.");

            var later = HomeLife.Advance(world, pack, Facts(T0.AddHours(1)), T0.AddHours(1), true);
            Assert.IsFalse(later.Changed, "nothing new within the hour: no save");
            Assert.AreEqual("gale", world.activeEvent);

            var over = HomeLife.Advance(world, pack, Facts(T0.AddHours(3)), T0.AddHours(3), true);
            Assert.AreEqual("gale", over.Ended);
            Assert.AreEqual(string.Empty, world.activeEvent);
            CollectionAssert.DoesNotContain(HomeLife.NowLines(pack, world, Facts(T0.AddHours(3)), T0.AddHours(3), true, false), "A gale is shaking the tower.");

            var nextDay = T0.AddDays(1);
            Assert.IsNull(HomeLife.Advance(world, pack, Facts(nextDay), nextDay, true).Started, "two gap days after it ended");
            var dayAfterGap = T0.AddDays(3);
            Assert.AreEqual("gale", HomeLife.Advance(world, pack, Facts(dayAfterGap), dayAfterGap, true).Started);
        }

        [Test]
        public void Event_GapRunsFromItsRealEnd_NotFromWhenTheAppNoticed()
        {
            var pack = Only("gale");
            var world = World();
            HomeLife.Advance(world, pack, Facts(T0), T0, true);
            Assert.AreEqual("gale", world.activeEvent);

            // The app was closed when it ended (T0 + 2 h) and noticed it the next afternoon.
            var noticed = T0.AddHours(30);
            Assert.AreEqual("gale", HomeLife.Advance(world, pack, Facts(noticed), noticed, true).Ended);
            Assert.AreEqual(T0.AddHours(2), Utc(world.Mark("gale").endedUtc));

            // Two gap days from the real end: free again on the 23rd at 12:00 UTC.
            var afterGap = T0.AddDays(2).AddHours(3);
            Assert.AreEqual("gale", HomeLife.Advance(world, pack, Facts(afterGap), afterGap, true).Started);
        }

        [Test]
        public void Event_RollsOnceADay_SoARestartDoesNotRollAgain()
        {
            var pack = Only("fog");
            var world = World();
            HomeLife.Advance(world, pack, Facts(T0), T0, true);
            var over = T0.AddHours(2);
            HomeLife.Advance(world, pack, Facts(over), over, true);
            Assert.AreEqual(string.Empty, world.activeEvent);

            var restarted = HomeWorld.FromJson(world.ToJson(), "test-lighthouse");
            var change = HomeLife.Advance(restarted, pack, Facts(T0.AddHours(4)), T0.AddHours(4), true);
            Assert.IsNull(change.Started, "today's roll is spent, even after a restart");
            Assert.IsFalse(change.Changed);
        }

        [Test]
        public void Event_DurationAndStartAreTheSameForTheSameDay()
        {
            var pack = Lighthouse();
            pack.Manifest.events = new[]
            {
                new HomeEvent { id = "rain", chance = 1f, minHours = 2, maxHours = 6, line = "It is raining." },
            };
            var a = World();
            var b = World();
            HomeLife.Advance(a, pack, Facts(T0), T0, true);
            HomeLife.Advance(b, pack, Facts(T0), T0, true);
            Assert.AreEqual(a.activeUntilUtc, b.activeUntilUtc, "seeded from the pack, the event and the date");
            var hours = (Utc(a.activeUntilUtc) - Utc(a.activeSinceUtc)).TotalHours;
            Assert.That(hours, Is.InRange(2d, 6d));
        }

        [Test]
        public void Event_AtMostOneIsActive()
        {
            var pack = Only("gale", "fog");
            var world = World();
            var change = HomeLife.Advance(world, pack, Facts(T0), T0, true);
            Assert.AreEqual("gale", change.Started, "the first that rolls wins");
            var lines = HomeLife.NowLines(pack, world, Facts(T0), T0, true, false);
            CollectionAssert.DoesNotContain(lines, "Thick fog hides the sea.");
        }

        [Test]
        public void Event_WaitsForItsPartOfDayAndDaylight()
        {
            var pack = Only("green-flash");
            var world = World();
            var june = new DateTime(2027, 6, 21, 10, 0, 0, DateTimeKind.Utc);
            Assert.IsNull(HomeLife.Advance(world, pack, Facts(june), june, true).Started, "midday: not evening");
            var evening = june.AddHours(9);
            Assert.IsNull(HomeLife.Advance(world, pack, Facts(evening), evening, true).Started, "the midnight sun has no sunset");

            var south = new DateTime(2027, 9, 10, 17, 0, 0, DateTimeKind.Utc);
            var facts = HomeFacts.For(south + Offset, 60.2, 24.9, Offset);
            Assert.AreEqual(HomePartOfDay.Evening, facts.PartOfDay);
            Assert.AreEqual("green-flash", HomeLife.Advance(world, pack, facts, south, true).Started);
        }

        [Test]
        public void Event_RemovedFromThePack_EndsQuietly()
        {
            var world = World();
            HomeLife.Advance(world, Only("gale"), Facts(T0), T0, true);
            var change = HomeLife.Advance(world, Only(), Facts(T0.AddMinutes(5)), T0.AddMinutes(5), true);
            Assert.AreEqual("gale", change.Ended);
            Assert.AreEqual(string.Empty, world.activeEvent);
        }

        [Test]
        public void EventMemory_FillsTheDay()
        {
            var gale = HomeLife.Find(Lighthouse().Manifest.events, "gale");
            Assert.AreEqual("You rode out a gale in the tower with the user on Dec 21.", HomeLife.EventMemory(gale, new DateTime(2026, 12, 21)));
            Assert.AreEqual(string.Empty, HomeLife.EventMemory(HomeLife.Find(Lighthouse().Manifest.events, "fog"), new DateTime(2026, 12, 21)));
        }

        // ---- needs -----------------------------------------------------------------------------------

        [Test]
        public void Need_DrainsBySeason_AndAwayCountsForAtMostThreeDays()
        {
            var pack = Only();
            var world = World();
            HomeLife.Advance(world, pack, Facts(T0), T0, true);
            Assert.AreEqual(1f, world.Need("lamp-oil").level, 1e-4);

            var twoDays = T0.AddDays(2);
            HomeLife.Advance(world, pack, Facts(twoDays), twoDays, true);
            Assert.AreEqual(0.7f, world.Need("lamp-oil").level, 1e-4, "winter drains 0.15 a day");

            var aWeekLater = twoDays.AddDays(7);
            var change = HomeLife.Advance(world, pack, Facts(aWeekLater), aWeekLater, true);
            Assert.AreEqual(0.25f, world.Need("lamp-oil").level, 1e-4, "a week away counts as three days");
            Assert.IsTrue(change.Changed, "the low line shows today: saved");
        }

        [Test]
        public void Need_LowLineShowsForTwoHoursOnceADay_WithTheGentleRule()
        {
            var pack = Only();
            var world = World();
            world.Need("lamp-oil").level = 0.2f;
            world.Need("lamp-oil").updatedUtc = Stamp(T0);

            HomeLife.Advance(world, pack, Facts(T0), T0, true);
            var lines = HomeLife.NowLines(pack, world, Facts(T0), T0, true, false);
            Assert.AreEqual("The oil drum is nearly empty. " + HomeLife.NeedRule, lines[lines.Count - 1]);

            var later = T0.AddHours(3);
            HomeLife.Advance(world, pack, Facts(later), later, true);
            foreach (var line in HomeLife.NowLines(pack, world, Facts(later), later, true, false))
                StringAssert.DoesNotContain("oil drum", line, "two hours, then quiet for the rest of the day");

            var tomorrow = T0.AddDays(1);
            HomeLife.Advance(world, pack, Facts(tomorrow), tomorrow, true);
            StringAssert.StartsWith("The oil drum", HomeLife.NowLines(pack, world, Facts(tomorrow), tomorrow, true, false)[2]);
        }

        [Test]
        public void Need_WithHomeNeedsOff_StandsStillAndSaysNothing()
        {
            var pack = Only();
            var world = World();
            world.Need("lamp-oil").level = 0.2f;
            world.Need("lamp-oil").updatedUtc = Stamp(T0);
            var later = T0.AddDays(2);
            var change = HomeLife.Advance(world, pack, Facts(later), later, false);
            Assert.IsTrue(change.Changed, "entering a pause is saved immediately");
            Assert.IsFalse(HomeLife.Advance(world, pack, Facts(later.AddMinutes(1)), later.AddMinutes(1), false).Changed);
            Assert.AreEqual(0.2f, world.Need("lamp-oil").level, 1e-4);
            Assert.AreEqual(string.Empty, world.Need("lamp-oil").shownDay);
            foreach (var line in HomeLife.NowLines(pack, world, Facts(later), later, false, false))
                StringAssert.DoesNotContain("oil drum", line);
        }

        [Test]
        public void Need_TurnedBackOn_DoesNotCountTheTimeItWasOff()
        {
            var pack = Only();
            var world = World();
            world.Need("lamp-oil").level = 0.9f;
            world.Need("lamp-oil").updatedUtc = Stamp(T0);
            var off = T0.AddDays(5);
            HomeLife.Advance(world, pack, Facts(off), off, false);
            var on = off.AddMinutes(1);
            HomeLife.Advance(world, pack, Facts(on), on, true);
            Assert.AreEqual(0.9f, world.Need("lamp-oil").level, 1e-3, "five days off never drain");
            Assert.AreEqual(string.Empty, world.Need("lamp-oil").shownDay);
        }

        [Test]
        public void Need_PauseAndResumeSurviveMinuteTicksAndRestarts()
        {
            var pack = Only();
            var world = World();
            HomeLife.Advance(world, pack, Facts(T0), T0, true);
            world.Need("lamp-oil").level = 0.8f;
            Assert.IsTrue(HomeLife.Advance(world, pack, Facts(T0), T0, false).Changed);
            var path = HomeWorldStore.FileFor(_dir, world.packId);
            Assert.IsTrue(HomeWorldStore.Save(path, world));
            for (var minute = 1; minute <= 240; minute++)
            {
                var now = T0.AddMinutes(minute);
                Assert.IsFalse(HomeLife.Advance(world, pack, Facts(now), now, false).Changed);
            }

            world = HomeWorldStore.Load(path, pack.Id);
            Assert.IsTrue(world.needsPaused);
            var resume = T0.AddDays(5);
            Assert.IsTrue(HomeLife.Advance(world, pack, Facts(resume), resume, true).Changed);
            Assert.AreEqual(0.8f, world.Need("lamp-oil").level, 1e-5);
            Assert.AreEqual(resume, Utc(world.Need("lamp-oil").updatedUtc));
            Assert.IsTrue(HomeWorldStore.Save(path, world));

            world = HomeWorldStore.Load(path, pack.Id);
            Assert.IsFalse(world.needsPaused);
            var later = resume.AddDays(1);
            HomeLife.Advance(world, pack, Facts(later), later, true);
            Assert.AreEqual(0.65f, world.Need("lamp-oil").level, 1e-5, "only the active day drains");
        }

        [Test]
        public void Need_ActionRefillsIt_AndTheLineGoes()
        {
            var pack = Only();
            var world = World();
            world.Need("lamp-oil").level = 0.2f;
            world.Need("lamp-oil").updatedUtc = Stamp(T0);
            HomeLife.Advance(world, pack, Facts(T0), T0, true);

            var actions = HomeLife.Actions(pack);
            Assert.AreEqual(1, actions.Count);
            Assert.AreEqual("Carry up oil", actions[0].action.label);
            Assert.IsTrue(HomeLife.Refill(world, pack, "lamp-oil", T0.AddMinutes(1)));
            Assert.AreEqual(1f, world.Need("lamp-oil").level);
            foreach (var line in HomeLife.NowLines(pack, world, Facts(T0), T0.AddMinutes(1), true, false))
                StringAssert.DoesNotContain("oil drum", line);
            Assert.IsFalse(HomeLife.Refill(world, pack, "no-such-need", T0));
        }

        // ---- the "Now at home" lines -----------------------------------------------------------------

        static HomeWorld Busy(HomePack pack)
        {
            var world = World();
            world.Need("lamp-oil").level = 0.1f;
            world.Need("lamp-oil").updatedUtc = Stamp(T0);
            HomeLife.Advance(world, pack, Facts(T0), T0, true);
            Assert.AreEqual("gale", world.activeEvent);
            return world;
        }

        [Test]
        public void NowLines_SeasonDaylightEventNeed_InThatOrder()
        {
            var pack = Only("gale");
            var lines = HomeLife.NowLines(pack, Busy(pack), Facts(T0), T0, true, false);
            CollectionAssert.AreEqual(new[]
            {
                "Ice grows on the rocks below the tower.",
                "The sun doesn't rise; the lamp burns all day.",
                "A gale is shaking the tower.",
                "The oil drum is nearly empty. " + HomeLife.NeedRule,
            }, lines);
            StringAssert.StartsWith(HomeLife.NowHeading + " Ice grows", HomeLife.NowBlockLine(lines));
            Assert.AreEqual(string.Empty, HomeLife.NowBlockLine(new List<string>()));
        }

        [Test]
        public void NowLines_Light_TrimsTheNeedFirst_ThenDaylight()
        {
            var pack = Only("gale");
            var world = Busy(pack);
            CollectionAssert.AreEqual(new[] { "Ice grows on the rocks below the tower.", "A gale is shaking the tower." },
                HomeLife.NowLines(pack, world, Facts(T0), T0, true, true));

            var calm = Only();
            var quiet = World();
            quiet.Need("lamp-oil").level = 0.1f;
            quiet.Need("lamp-oil").updatedUtc = Stamp(T0);
            HomeLife.Advance(quiet, calm, Facts(T0), T0, true);
            CollectionAssert.AreEqual(new[] { "Ice grows on the rocks below the tower.", "The sun doesn't rise; the lamp burns all day." },
                HomeLife.NowLines(calm, quiet, Facts(T0), T0, true, true), "with no event, the daylight line fits");
        }

        [Test]
        public void Block_PutsNowAtHomeAfterTheReadingLines_AndBeforeTheRule()
        {
            var pack = Only("gale");
            var reading = new HomeReading { framing = HomeFramings.MovedIn };
            reading.present.Add("You climb the stairs each dawn to clean the lamp.");
            var now = HomeLife.NowBlockLine(HomeLife.NowLines(pack, Busy(pack), Facts(T0), T0, true, false));
            var block = HomePrompt.Block(pack, HomeFramings.MovedIn, reading, now);

            var readingAt = block.IndexOf("You climb the stairs", StringComparison.Ordinal);
            var nowAt = block.IndexOf(HomeLife.NowHeading, StringComparison.Ordinal);
            var ruleAt = block.IndexOf(HomePrompt.Rule, StringComparison.Ordinal);
            Assert.That(readingAt, Is.GreaterThan(0));
            Assert.That(nowAt, Is.GreaterThan(readingAt), "after the reading, so a tight budget trims it first");
            Assert.That(ruleAt, Is.GreaterThan(nowAt));
            Assert.AreEqual(HomePrompt.Block(pack, HomeFramings.MovedIn, reading), HomePrompt.Block(pack, HomeFramings.MovedIn, reading, null));
        }

        [Test]
        public void HomeNow_LightRoutes_PickTheirOwnBlock()
        {
            HomeNow.Set("shared", "local", "shared light", "local light", "test-lighthouse", HomeFramings.MovedIn);
            Assert.AreEqual("p\n\nshared", HomeNow.Append("p", false, false));
            Assert.AreEqual("p\n\nlocal", HomeNow.Append("p", true, false));
            Assert.AreEqual("p\n\nshared light", HomeNow.Append("p", false, true));
            Assert.AreEqual("p\n\nlocal light", HomeNow.Append("p", true, true));

            HomeNow.Set("shared", "local", "test-lighthouse", HomeFramings.MovedIn);
            Assert.AreEqual("p\n\nlocal", HomeNow.Append("p", true, true), "without a Light block, the full one");

            Assert.IsTrue(HomeNow.IsLight(4096));
            Assert.IsTrue(HomeNow.IsLight(2048));
            Assert.IsFalse(HomeNow.IsLight(8192));
            Assert.IsFalse(HomeNow.IsLight(0), "unknown context: not light");
        }

        // ---- away moments ----------------------------------------------------------------------------

        [Test]
        public void PickAway_FitsTheSeason_AndNeverRepeatsTheLastOne()
        {
            var pack = Lighthouse();
            var winter = Facts(T0);
            var seen = new HashSet<string>();
            for (var i = 0; i < 10; i++)
            {
                var moment = HomeLife.PickAway(pack, winter, null, i / 10d);
                Assert.AreNotEqual("swim", moment.id, "no swimming in winter");
                seen.Add(moment.id);
            }

            CollectionAssert.AreEquivalent(new[] { "polish", "log", "shells" }, seen, "any-season moments fit too");
            for (var i = 0; i < 10; i++)
                Assert.AreNotEqual("polish", HomeLife.PickAway(pack, winter, "polish", i / 10d).id);

            pack.Manifest.away = new[] { new HomeAwayMoment { id = "only", text = "You read a book." } };
            Assert.AreEqual("only", HomeLife.PickAway(pack, winter, "only", 0.5).id, "the only one may repeat");
            pack.Manifest.away = new HomeAwayMoment[0];
            Assert.IsNull(HomeLife.PickAway(pack, winter, null, 0.5));
        }

        // ---- the shared house file -------------------------------------------------------------------

        [Test]
        public void World_RoundTrips_AndAnotherPacksFileStartsFresh()
        {
            var pack = Only("gale");
            var world = Busy(pack);
            world.lastAway = "polish";
            var back = HomeWorld.FromJson(world.ToJson(), "test-lighthouse");
            Assert.AreEqual("gale", back.activeEvent);
            Assert.AreEqual("polish", back.lastAway);
            Assert.AreEqual(0.1f, back.Need("lamp-oil").level, 1e-4);

            var other = HomeWorld.FromJson(world.ToJson(), "test-mill");
            Assert.AreEqual("test-mill", other.packId);
            Assert.AreEqual(string.Empty, other.activeEvent);
            Assert.IsEmpty(other.needs);
            Assert.AreEqual(string.Empty, HomeWorld.FromJson("{ not json", "test-lighthouse").activeEvent);
        }

        [Test]
        public void WorldStore_IsOneEncryptedFilePerPack_InWipeAndExport()
        {
            var path = HomeWorldStore.FileFor(_dir, "test-lighthouse");
            Assert.AreEqual(Path.Combine(_dir, "homeworld-test-lighthouse.json"), path);
            Assert.IsNull(HomeWorldStore.FileFor(_dir, "Bad Id"));
            Assert.IsNull(HomeWorldStore.FileFor(_dir, string.Empty));

            var pack = Only("gale");
            Assert.IsTrue(HomeWorldStore.Save(path, Busy(pack)));
            StringAssert.DoesNotContain("gale", File.ReadAllText(path), "encrypted on disk");
            Assert.AreEqual("gale", HomeWorldStore.Load(path, "test-lighthouse").activeEvent);
            Assert.IsTrue(LocalDataInventory.IsHomeName("homeworld-test-lighthouse.json"));
        }

        [Test]
        public void LogLine_HasIdsAndLevels_NeverALine()
        {
            var pack = Only("gale");
            var log = HomeLife.LogLine(Busy(pack));
            Assert.AreEqual("event gale, needs lamp-oil 0.10", log);
            StringAssert.DoesNotContain("tower", log);
        }

        // ---- the validator ---------------------------------------------------------------------------

        static HomePackManifest Manifest()
        {
            return JsonUtility.FromJson<HomePackManifest>(LighthouseJson);
        }

        static void AssertRefused(HomePackManifest m, string expected)
        {
            var problems = HomePacks.Validate(m, "test-lighthouse");
            CollectionAssert.Contains(problems, "pack.json: " + expected, "got:\n" + string.Join("\n", problems));
        }

        [Test]
        public void Validate_TheSyntheticLifeFields_HaveNoProblems()
        {
            CollectionAssert.IsEmpty(HomePacks.Validate(Manifest(), "test-lighthouse"));
        }

        [Test]
        public void Validate_BrokenEvents_AreRefusedByName()
        {
            var m = Manifest();
            m.events[0].chance = 0f;
            AssertRefused(m, "event 'gale' chance should be more than 0 and at most 1");

            m = Manifest();
            m.events[0].minHours = 4;
            m.events[0].maxHours = 2;
            AssertRefused(m, "event 'gale' hours should be minHours 1 or more, and maxHours at least minHours");

            m = Manifest();
            m.events[0].seasons = new[] { "monsoon" };
            AssertRefused(m, "event 'gale' seasons has 'monsoon', which isn't one of winter, spring, summer, autumn");

            m = Manifest();
            m.events[0].partOfDay = new[] { "noon" };
            AssertRefused(m, "event 'gale' partOfDay has 'noon', which isn't one of night, morning, day, evening");

            m = Manifest();
            m.events[0].line = string.Empty;
            AssertRefused(m, "event 'gale' has no line");

            m = Manifest();
            m.events[1].id = "gale";
            AssertRefused(m, "event 'gale' is listed twice");

            m = Manifest();
            m.events[0].effect = "Gale Overlay";
            AssertRefused(m, "event 'gale' effect 'Gale Overlay' may only use lowercase letters, digits and dashes");
        }

        [Test]
        public void Validate_BrokenNeedsAwayAndCoordinates_AreRefusedByName()
        {
            var m = Manifest();
            m.needs[0].low = 1f;
            AssertRefused(m, "need 'lamp-oil' low should be more than 0 and less than 1");

            m = Manifest();
            m.needs[0].perDay.winter = 2f;
            AssertRefused(m, "need 'lamp-oil' perDay should be from 0 to 1 for each season");

            m = Manifest();
            m.needs[0].action.line = string.Empty;
            AssertRefused(m, "need 'lamp-oil' action needs both a label and a line");

            m = Manifest();
            m.needs[0].lowLine = string.Empty;
            AssertRefused(m, "need 'lamp-oil' has no lowLine");

            m = Manifest();
            m.away[0].text = string.Empty;
            AssertRefused(m, "away moment 'polish' has no text");

            m = Manifest();
            m.away[1].id = string.Empty;
            AssertRefused(m, "away moment 2 has no id");

            m = Manifest();
            m.coordinates = new[] { 95f, 25f };
            AssertRefused(m, "coordinates are out of range (latitude -90 to 90, longitude -180 to 180)");

            m = Manifest();
            m.coordinates = new[] { 68f };
            AssertRefused(m, "coordinates should be [latitude, longitude]");
        }

        [Test]
        public void Validate_APackWithNoLifeFields_IsStillValid()
        {
            var m = Manifest();
            m.coordinates = new float[0];
            m.seasons = null;
            m.daylight = null;
            m.events = null;
            m.needs = null;
            m.away = null;
            CollectionAssert.IsEmpty(HomePacks.Validate(m, "test-lighthouse"), "phase 1 and 2 packs stay valid");
        }

        [Test]
        public void Cabin_HasItsLife_AndDecemberIsItsPolarNight()
        {
            var folder = Path.Combine(Application.streamingAssetsPath, "Packs", "lapland-cabin");
            var load = HomePacks.Load(folder, path => Resources.Load(path) != null);
            Assert.IsTrue(load.Ok, string.Join("\n", load.Problems));
            var m = load.Pack.Manifest;
            Assert.AreEqual(2, m.coordinates.Length);
            Assert.That(m.events.Length, Is.GreaterThanOrEqualTo(5));
            Assert.AreEqual(1, HomeLife.Actions(load.Pack).Count);
            Assert.That(m.away.Length, Is.GreaterThanOrEqualTo(8));
            foreach (var season in HomeLife.SeasonNames)
                Assert.IsTrue(Array.Exists(m.away, a => Array.IndexOf(a.seasons, season) >= 0), "an away moment for " + season);

            var facts = HomeFacts.For(T0 + Offset, m.coordinates[0], m.coordinates[1], Offset);
            Assert.AreEqual(HomeDaylight.PolarNight, facts.Daylight);
            var lines = HomeLife.NowLines(load.Pack, HomeWorld.FromJson(null, load.Pack.Id), facts, T0, true, false);
            CollectionAssert.Contains(lines, m.daylight.polarNight.Trim());
        }

        // ---- her memories of the home ----------------------------------------------------------------

        MemoryStore Store()
        {
            return MemoryStore.Load(Path.Combine(_dir, "memory-friend.json"));
        }

        static MemoryEntry Find(MemoryStore store, string id)
        {
            foreach (var entry in store.Entries)
            {
                if (entry != null && entry.id == id)
                    return entry;
            }

            return null;
        }

        [Test]
        public void EventMemory_IsWrittenTheFirstTimeOnly_PrivateInAPrivateSession()
        {
            var store = Store();
            var first = RoomMemories.RecordHomeEvent(store, "test-lighthouse", "gale", "You rode out a gale on Dec 21.", false, T0);
            Assert.AreEqual(RoomMemoryChange.Added, first.Change);
            Assert.IsNotNull(Find(store, "room-home-test-lighthouse-event-gale"));
            var again = RoomMemories.RecordHomeEvent(store, "test-lighthouse", "gale", "You rode out a gale on Jan 4.", false, T0.AddDays(14));
            Assert.AreEqual(RoomMemoryChange.Unchanged, again.Change);
            Assert.AreEqual("You rode out a gale on Dec 21.", Find(store, "room-home-test-lighthouse-event-gale").text);

            var hidden = RoomMemories.RecordHomeEvent(store, "test-lighthouse", "fog", "You watched the fog.", true, T0);
            Assert.IsTrue(hidden.Private);
            Assert.IsTrue(Find(store, "room-home-test-lighthouse-event-fog-private").isPrivate);
        }

        [Test]
        public void ReadingThreads_BecomeWorldThreads_ThatResolveAndCloseOnMoveOut()
        {
            var store = Store();
            var threads = new List<SheetThread>
            {
                new SheetThread { text = "You are waiting for a new lens.", goodOutcome = "It arrived safely.", badOutcome = "It arrived cracked." },
                new SheetThread { text = "You have no outcome yet." },
                new SheetThread { text = "You asked the harbour for a boat.", goodOutcome = "They lent you one." },
            };
            Assert.AreEqual(2, RoomMemories.RecordHomeThreads(store, "test-lighthouse", threads, false, T0), "a thread needs an outcome");
            var lens = Find(store, "room-home-test-lighthouse-thread-1");
            Assert.IsTrue(lens.isThread);
            Assert.AreEqual("It arrived safely.", lens.goodOutcome);

            var away = WorldMemory.ResolveThread(store, WorldMemory.MinAwaySeconds + 60, 0.01, T0, false);
            Assert.IsTrue(away.Happened);
            Assert.AreEqual("You are waiting for a new lens. It arrived safely.", away.Text);
            Assert.IsNull(Find(store, "room-home-test-lighthouse-thread-1"));

            Assert.AreEqual(1, RoomMemories.ClearHomeThreads(store, "test-lighthouse"));
            Assert.IsNull(Find(store, "room-home-test-lighthouse-thread-3"));
            Assert.AreEqual(0, RoomMemories.ClearHomeThreads(store, "test-lighthouse"));
        }

        [Test]
        public void ResolvedHomeThread_LeavesTheBlock_AndIsNotSeededAgain()
        {
            var store = Store();
            var reading = new HomeReading { framing = HomeFramings.MovedIn };
            reading.present.Add("You climb the stairs each dawn.");
            reading.threads.Add(new SheetThread { text = "You are waiting for a new lens.", goodOutcome = "It arrived safely." });
            reading.threads.Add(new SheetThread { text = "You asked the harbour for a boat.", goodOutcome = "They lent you one." });
            RoomMemories.RecordHomeThreads(store, "test-lighthouse", reading.OpenThreads(), false, T0);

            var away = WorldMemory.ResolveThread(store, WorldMemory.MinAwaySeconds + 60, 0.01, T0, false);
            Assert.AreEqual("room-home-test-lighthouse-thread-1", away.ThreadId);
            var number = RoomMemories.HomeThreadNumber(away.ThreadId, "test-lighthouse");
            Assert.AreEqual(1, number);
            Assert.IsTrue(reading.ResolveThread(number));
            Assert.IsFalse(reading.ResolveThread(number), "once");

            var block = HomePrompt.Block(Lighthouse(), HomeFramings.MovedIn, reading);
            StringAssert.DoesNotContain("new lens", block, "it turned out: no longer going on");
            StringAssert.Contains("harbour for a boat", block);

            // Moving in again with the kept reading seeds only the open one, under its own number.
            var kept = reading.Copy();
            CollectionAssert.AreEqual(new[] { 1 }, kept.resolvedThreads);
            Assert.AreEqual(1, RoomMemories.RecordHomeThreads(store, "test-lighthouse", kept.OpenThreads(), false, T0));
            Assert.IsNull(Find(store, "room-home-test-lighthouse-thread-1"));
            Assert.IsNotNull(Find(store, "room-home-test-lighthouse-thread-2"));
        }

        [Test]
        public void HomeThreadNumber_ReadsOnlyThisHomesThreads()
        {
            Assert.AreEqual(2, RoomMemories.HomeThreadNumber("room-home-test-lighthouse-thread-2", "test-lighthouse"));
            Assert.AreEqual(1, RoomMemories.HomeThreadNumber("room-home-test-lighthouse-thread-1-private", "test-lighthouse"));
            Assert.AreEqual(0, RoomMemories.HomeThreadNumber("room-home-test-mill-thread-1", "test-lighthouse"));
            Assert.AreEqual(0, RoomMemories.HomeThreadNumber("room-home-test-lighthouse-story", "test-lighthouse"));
            Assert.AreEqual(0, RoomMemories.HomeThreadNumber("some-other-thread", "test-lighthouse"));
            Assert.AreEqual(0, RoomMemories.HomeThreadNumber(null, "test-lighthouse"));
        }

        [Test]
        public void ResolvedThreads_AreCodeOnly_AndKeptInRange()
        {
            var parsed = HomeReading.Parse("{\"present\": [\"You live here.\"], \"threads\": [{\"text\": \"A thing.\", \"goodOutcome\": \"Fine.\"}], \"resolvedThreads\": [1]}");
            Assert.IsNotNull(parsed);
            Assert.IsEmpty(parsed.resolvedThreads, "the model can't mark a thread as turned out");
            Assert.IsTrue(parsed.ThreadOpen(1));

            parsed.resolvedThreads = new List<int> { 1, 1, 5, 0 };
            parsed.Normalize();
            CollectionAssert.AreEqual(new[] { 1 }, parsed.resolvedThreads);
            Assert.IsFalse(parsed.ResolveThread(2), "no second thread");
        }

        [Test]
        public void ReadingThreads_ReplaceEarlierOnes_AndALocalReadingsStayPrivate()
        {
            var store = Store();
            RoomMemories.RecordHomeThreads(store, "test-lighthouse",
                new List<SheetThread> { new SheetThread { text = "Old thread.", goodOutcome = "Done." } }, false, T0);
            RoomMemories.RecordHomeThreads(store, "test-lighthouse",
                new List<SheetThread> { new SheetThread { text = "New thread.", goodOutcome = "Done too." } }, true, T0);
            Assert.IsNull(Find(store, "room-home-test-lighthouse-thread-1"), "replaced");
            var kept = Find(store, "room-home-test-lighthouse-thread-1-private");
            Assert.IsTrue(kept.isPrivate);
            Assert.IsFalse(WorldMemory.ResolveThread(store, WorldMemory.MinAwaySeconds + 60, 0.01, T0, false).Happened,
                "a private thread never turns out on a cloud route");
        }

        [Test]
        public void HomeMoment_IsAShortAwayMemory_WithAHomeLine()
        {
            var store = Store();
            var away = WorldMemory.HomeMoment(store, "You polished the big lens until it shone.", T0, true);
            Assert.IsTrue(away.Happened);
            StringAssert.StartsWith("While the user was away, this happened to you at home: You polished the big lens", away.PromptLine);
            MemoryEntry stored = null;
            foreach (var entry in store.Entries)
            {
                if (entry.text == "You polished the big lens until it shone.")
                    stored = entry;
            }

            Assert.IsNotNull(stored);
            Assert.AreEqual(MemoryOrigins.Away, stored.origin);
            Assert.AreEqual(MemoryHorizons.Short, stored.horizon);
            Assert.IsTrue(stored.isPrivate, "private in a private session");
            Assert.IsFalse(WorldMemory.HomeMoment(store, " ", T0, false).Happened);
        }
    }
}
