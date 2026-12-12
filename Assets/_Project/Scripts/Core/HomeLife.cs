using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace AICompanion.Core
{
    // ---- pack data (pack.json, all optional) ---------------------------------------------------------

    /// <summary>JUH-279 phase 3: one "Now at home" line per season, from the pack. An empty one says nothing.</summary>
    [Serializable]
    public sealed class HomeSeasonLines
    {
        public string winter = string.Empty;
        public string spring = string.Empty;
        public string summer = string.Empty;
        public string autumn = string.Empty;

        public string For(RoomSeason season)
        {
            switch (season)
            {
                case RoomSeason.Winter: return winter ?? string.Empty;
                case RoomSeason.Spring: return spring ?? string.Empty;
                case RoomSeason.Summer: return summer ?? string.Empty;
                default: return autumn ?? string.Empty;
            }
        }
    }

    /// <summary>JUH-279 phase 3: the lines for polar night and polar day, from the pack.</summary>
    [Serializable]
    public sealed class HomeDaylightLines
    {
        public string polarNight = string.Empty;
        public string polarDay = string.Empty;

        public string For(HomeDaylight daylight)
        {
            switch (daylight)
            {
                case HomeDaylight.PolarNight: return polarNight ?? string.Empty;
                case HomeDaylight.PolarDay: return polarDay ?? string.Empty;
                default: return string.Empty;
            }
        }
    }

    /// <summary>JUH-279 phase 3: how much of a need goes per day, by season (0 to 1; 0 means it doesn't drain).</summary>
    [Serializable]
    public sealed class HomeSeasonRates
    {
        public float winter;
        public float spring;
        public float summer;
        public float autumn;

        public float For(RoomSeason season)
        {
            switch (season)
            {
                case RoomSeason.Winter: return winter;
                case RoomSeason.Spring: return spring;
                case RoomSeason.Summer: return summer;
                default: return autumn;
            }
        }
    }

    /// <summary>
    /// JUH-279 phase 3: something that happens at the home on its own, such as a snowstorm. Code rolls it once a day
    /// (<see cref="HomeLife.Advance"/>) when its conditions hold; the pack only gives data.
    /// </summary>
    [Serializable]
    public sealed class HomeEvent
    {
        public string id = string.Empty;

        /// <summary>The seasons it can happen in ("winter"…); none means any season.</summary>
        public string[] seasons = new string[0];

        /// <summary>The parts of the day it can start in ("night", "morning", "day", "evening"); none means any.</summary>
        public string[] partOfDay = new string[0];

        /// <summary>"polarNight", "polarDay" or "normal"; none means any.</summary>
        public string[] daylight = new string[0];

        /// <summary>The chance it starts on a day its conditions hold, 0 to 1.</summary>
        public float chance;

        /// <summary>How long it lasts, in hours: somewhere from <see cref="minHours"/> to <see cref="maxHours"/>.</summary>
        public int minHours = 1;

        public int maxHours = 1;

        /// <summary>Days after it ends before it can happen again.</summary>
        public int gapDays;

        /// <summary>The "Now at home" line while it lasts, in the second person.</summary>
        public string line = string.Empty;

        /// <summary>Optional: her memory of it, written the first time she is there for it. Placeholder {day}.</summary>
        public string memory = string.Empty;

        /// <summary>Optional, for later art (a window or yard effect). Phase 3 is text only and ignores it.</summary>
        public string effect = string.Empty;
    }

    /// <summary>JUH-279 phase 3: what the user can do about a need (a button on the Home card).</summary>
    [Serializable]
    public sealed class HomeNeedAction
    {
        /// <summary>The button: "Chop firewood".</summary>
        public string label = string.Empty;

        /// <summary>What she is told in chat, as an event line: "The user chopped a fresh stack of firewood."</summary>
        public string line = string.Empty;
    }

    /// <summary>
    /// JUH-279 phase 3: something the home slowly runs out of, such as firewood. Atmosphere only: a low need changes one
    /// line, and nothing bad ever happens (<see cref="HomeLife"/>).
    /// </summary>
    [Serializable]
    public sealed class HomeNeed
    {
        public string id = string.Empty;
        public string name = string.Empty;
        public HomeSeasonRates perDay = new HomeSeasonRates();

        /// <summary>Below this level (0 to 1) the <see cref="lowLine"/> shows.</summary>
        public float low = 0.3f;

        public string lowLine = string.Empty;
        public HomeNeedAction action = new HomeNeedAction();
    }

    /// <summary>JUH-279 phase 3: a small thing she did at the home while the user was away.</summary>
    [Serializable]
    public sealed class HomeAwayMoment
    {
        public string id = string.Empty;

        /// <summary>The seasons it fits; none means any season.</summary>
        public string[] seasons = new string[0];

        /// <summary>What she did, in the second person: "You filled the bird feeder."</summary>
        public string text = string.Empty;
    }

    // ---- the facts code knows ------------------------------------------------------------------------

    public enum HomeDaylight
    {
        Normal = 0,
        PolarNight = 1,
        PolarDay = 2,
    }

    public enum HomePartOfDay
    {
        Night = 0,
        Morning = 1,
        Day = 2,
        Evening = 3,
    }

    /// <summary>
    /// JUH-279 phase 3: the only facts a pack's conditions can use. Built by code from the local time and the home's
    /// place on Earth (the pack's <c>coordinates</c>, or the room's latitude setting).
    /// </summary>
    public struct HomeFacts
    {
        public DateTime LocalNow;
        public RoomSeason Season;
        public HomeDaylight Daylight;
        public HomePartOfDay PartOfDay;

        public static HomeFacts For(DateTime localNow, double latitude, double longitude, TimeSpan utcOffset)
        {
            var sun = RoomDaylight.ForDate(localNow.Date, latitude, longitude, utcOffset);
            return new HomeFacts
            {
                LocalNow = localNow,
                Season = RoomSeasons.ForDate(localNow, latitude),
                Daylight = sun.PolarNight ? HomeDaylight.PolarNight : sun.PolarDay ? HomeDaylight.PolarDay : HomeDaylight.Normal,
                PartOfDay = PartOf(localNow.Hour),
            };
        }

        /// <summary>Night 22–6, morning 6–10, day 10–18, evening 18–22.</summary>
        public static HomePartOfDay PartOf(int hour)
        {
            if (hour >= 22 || hour < 6)
                return HomePartOfDay.Night;
            if (hour < 10)
                return HomePartOfDay.Morning;
            return hour < 18 ? HomePartOfDay.Day : HomePartOfDay.Evening;
        }

        public string DayKey => LocalNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    // ---- the house's shared state --------------------------------------------------------------------

    /// <summary>One event's marks: the day it last rolled and when it last ended (for its gap).</summary>
    [Serializable]
    public sealed class HomeEventMark
    {
        public string id = string.Empty;
        public string lastRollDay = string.Empty;
        public string endedUtc = string.Empty;
    }

    /// <summary>One need's level (1 full, 0 empty) and when its low line last showed.</summary>
    [Serializable]
    public sealed class HomeNeedState
    {
        public string id = string.Empty;
        public float level = 1f;
        public string updatedUtc = string.Empty;
        public string shownDay = string.Empty;
        public string shownUtc = string.Empty;
    }

    /// <summary>
    /// JUH-279 phase 3: the house's own life, shared by every persona who lives there (Jussi, 2026-12-06: weather is
    /// shared): the active event, each event's marks, the needs and the last away moment. Stored encrypted per pack.
    /// Nothing in it is about her.
    /// </summary>
    [Serializable]
    public sealed class HomeWorld
    {
        public const int CurrentVersion = 1;

        public int version = CurrentVersion;
        public string packId = string.Empty;
        public string activeEvent = string.Empty;
        public string activeSinceUtc = string.Empty;
        public string activeUntilUtc = string.Empty;
        public List<HomeEventMark> events = new List<HomeEventMark>();
        public List<HomeNeedState> needs = new List<HomeNeedState>();
        public bool needsPaused;
        public string lastAway = string.Empty;

        public string ToJson()
        {
            return JsonUtility.ToJson(this, true);
        }

        public static HomeWorld FromJson(string json, string packId)
        {
            HomeWorld world = null;
            if (!string.IsNullOrWhiteSpace(json))
            {
                try
                {
                    world = JsonUtility.FromJson<HomeWorld>(json);
                }
                catch (ArgumentException)
                {
                    world = null;
                }
            }

            if (world == null || world.packId != packId)
                world = new HomeWorld { packId = packId ?? string.Empty };
            world.events = world.events ?? new List<HomeEventMark>();
            world.needs = world.needs ?? new List<HomeNeedState>();
            world.events.RemoveAll(e => e == null);
            world.needs.RemoveAll(n => n == null);
            world.activeEvent = world.activeEvent ?? string.Empty;
            world.lastAway = world.lastAway ?? string.Empty;
            return world;
        }

        public HomeEventMark Mark(string id)
        {
            foreach (var mark in events)
            {
                if (mark.id == id)
                    return mark;
            }

            var added = new HomeEventMark { id = id };
            events.Add(added);
            return added;
        }

        public HomeNeedState Need(string id)
        {
            foreach (var need in needs)
            {
                if (need.id == id)
                    return need;
            }

            var added = new HomeNeedState { id = id };
            needs.Add(added);
            return added;
        }
    }

    /// <summary>
    /// JUH-279 phase 3: the house's shared life on disk, one encrypted file per pack (<c>homeworld-&lt;pack&gt;.json</c>), in
    /// wipe and export (<see cref="LocalDataInventory.IsHomeName"/>). Its own prefix, so no persona id can collide with it.
    /// </summary>
    public static class HomeWorldStore
    {
        public const string Prefix = "homeworld-";

        public static string FileFor(string folder, string packId)
        {
            if (string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(packId) || !HomePacks.IsId(packId))
                return null;
            return Path.Combine(folder, Prefix + packId + ".json");
        }

        public static HomeWorld Load(string path, string packId)
        {
            if (string.IsNullOrEmpty(path))
                return HomeWorld.FromJson(null, packId);
            var read = ProtectedLocalFile.Read(path);
            return HomeWorld.FromJson(read.Status == LocalReadStatus.Ready ? read.Text : null, packId);
        }

        public static bool Save(string path, HomeWorld world)
        {
            if (string.IsNullOrEmpty(path) || world == null)
                return false;
            return ProtectedLocalFile.Write(path, world.ToJson());
        }
    }

    /// <summary>What <see cref="HomeLife.Advance"/> changed, for saving and the log (ids only).</summary>
    public struct HomeLifeChange
    {
        public bool Changed;
        public string Started;
        public string Ended;
    }

    // ---- the rules -----------------------------------------------------------------------------------

    /// <summary>
    /// JUH-279 phase 3: life in the home, plain C#. Everything it says comes from the pack; code only checks the facts
    /// (<see cref="HomeFacts"/>), rolls the dice and keeps the needs gentle.
    /// <list type="bullet">
    /// <item><b>Events</b> roll once per local day each, the first time their conditions hold that day, seeded from
    /// the pack, the event and the date, so a restart doesn't roll again. At most one is active; it lasts its hours,
    /// then waits its gap.</item>
    /// <item><b>Needs</b> drain by season. Time away counts for at most <see cref="MaxAwayDays"/> days. A low need
    /// changes one line, nothing else, and that line shows for <see cref="NeedShowHours"/> hours once a day.</item>
    /// <item><b>Away moments</b>: one fitting moment when the user comes back, never the same one twice running.</item>
    /// </list>
    /// </summary>
    public static class HomeLife
    {
        public const string NowHeading = "Now at home:";
        public const string NeedRule = "Mention it only if it fits the moment, and never ask the user to do anything about it.";
        public const double MaxAwayDays = 3d;
        public const double NeedShowHours = 2d;

        /// <summary>Under the Light local profile (JUH-291), at most this many "Now at home" lines: the season and the event.</summary>
        public const int LightLines = 2;

        public static readonly string[] SeasonNames = { "winter", "spring", "summer", "autumn" };
        public static readonly string[] PartOfDayNames = { "night", "morning", "day", "evening" };
        public static readonly string[] DaylightNames = { "normal", "polarNight", "polarDay" };

        public static string Key(HomePartOfDay part)
        {
            return PartOfDayNames[(int)part];
        }

        public static string Key(HomeDaylight daylight)
        {
            return DaylightNames[(int)daylight];
        }

        /// <summary>True when an event's season, part of day and daylight conditions hold now.</summary>
        public static bool Fits(HomeEvent e, HomeFacts facts)
        {
            return e != null
                && Allows(e.seasons, RoomSeasons.Key(facts.Season))
                && Allows(e.partOfDay, Key(facts.PartOfDay))
                && Allows(e.daylight, Key(facts.Daylight));
        }

        public static bool Fits(HomeAwayMoment moment, HomeFacts facts)
        {
            return moment != null && !string.IsNullOrWhiteSpace(moment.text) && Allows(moment.seasons, RoomSeasons.Key(facts.Season));
        }

        static bool Allows(string[] allowed, string value)
        {
            if (allowed == null || allowed.Length == 0)
                return true;
            foreach (var name in allowed)
            {
                if (string.Equals(name, value, StringComparison.Ordinal))
                    return true;
            }

            return false;
        }

        /// <summary>A stable number from 0 to 1 for these words (FNV-1a), the same on every run and machine.</summary>
        public static double Roll(string a, string b, string c, string d)
        {
            unchecked
            {
                var hash = 2166136261u;
                foreach (var part in new[] { a, b, c, d })
                {
                    foreach (var ch in part ?? string.Empty)
                    {
                        hash ^= ch;
                        hash *= 16777619u;
                    }

                    hash ^= '|';
                    hash *= 16777619u;
                }

                // Mix the low bits up, so similar dates don't give similar numbers.
                hash ^= hash >> 15;
                hash *= 2246822519u;
                hash ^= hash >> 13;
                return (hash % 1000000u) / 1000000d;
            }
        }

        /// <summary>
        /// Moves the house's life up to now: ends a finished event, rolls today's events, drains the needs and notes
        /// a need line shown today. With <paramref name="needsOn"/> false (the "Home needs" setting) the needs stand still,
        /// and the time they stood still never counts later.
        /// </summary>
        public static HomeLifeChange Advance(HomeWorld world, HomePack pack, HomeFacts facts, DateTime nowUtc, bool needsOn)
        {
            var change = new HomeLifeChange();
            if (world == null || pack == null)
                return change;
            var m = pack.Manifest;

            // An event that has run its hours ends, and its gap starts.
            if (world.activeEvent.Length > 0)
            {
                var until = Parse(world.activeUntilUtc);
                if (until == null || nowUtc >= until.Value || Find(m.events, world.activeEvent) == null)
                {
                    // The gap runs from when it really ended, not from when the app noticed (it may have been closed).
                    var endedAt = until != null && until.Value < nowUtc ? until.Value : nowUtc;
                    world.Mark(world.activeEvent).endedUtc = Stamp(endedAt);
                    change.Ended = world.activeEvent;
                    world.activeEvent = string.Empty;
                    world.activeSinceUtc = string.Empty;
                    world.activeUntilUtc = string.Empty;
                    change.Changed = true;
                }
            }

            // Each event rolls once a day, the first time its conditions hold that day.
            var day = facts.DayKey;
            if (m.events != null)
            {
                foreach (var e in m.events)
                {
                    if (e == null || string.IsNullOrEmpty(e.id) || !Fits(e, facts))
                        continue;
                    var mark = world.Mark(e.id);
                    if (mark.lastRollDay == day)
                        continue;
                    mark.lastRollDay = day;
                    change.Changed = true;
                    if (world.activeEvent.Length > 0 || InGap(mark, e, nowUtc))
                        continue;
                    if (Roll(m.id, e.id, day, "start") >= e.chance)
                        continue;
                    var low = Math.Max(1, e.minHours);
                    var high = Math.Max(low, e.maxHours);
                    var hours = low + (high - low) * Roll(m.id, e.id, day, "hours");
                    world.activeEvent = e.id;
                    world.activeSinceUtc = Stamp(nowUtc);
                    world.activeUntilUtc = Stamp(nowUtc.AddHours(hours));
                    change.Started = e.id;
                }
            }

            // Persist each transition. A saved pause survives any number of ticks and restarts.
            var paused = !needsOn;
            var resuming = world.needsPaused && needsOn;
            if (world.needsPaused != paused)
            {
                world.needsPaused = paused;
                change.Changed = true;
            }

            if (!needsOn || m.needs == null)
                return change;
            foreach (var need in m.needs)
            {
                if (need == null || string.IsNullOrEmpty(need.id))
                    continue;
                var state = world.Need(need.id);
                var last = resuming ? null : Parse(state.updatedUtc);
                state.updatedUtc = Stamp(nowUtc);

                if (last != null && nowUtc > last.Value)
                {
                    // Time away counts for at most three days: coming back after a week is no crisis.
                    var days = Math.Min(MaxAwayDays, (nowUtc - last.Value).TotalDays);
                    state.level = Mathf.Clamp01(state.level - (float)(days * Math.Max(0f, need.perDay.For(facts.Season))));
                }

                // The drain needs no save of its own: from the saved level and time it comes out the same.
                if (state.level < need.low && !string.IsNullOrWhiteSpace(need.lowLine) && state.shownDay != day)
                {
                    state.shownDay = day;
                    state.shownUtc = Stamp(nowUtc);
                    change.Changed = true;
                }
            }

            return change;
        }

        static bool InGap(HomeEventMark mark, HomeEvent e, DateTime nowUtc)
        {
            var ended = Parse(mark.endedUtc);
            return ended != null && e.gapDays > 0 && nowUtc < ended.Value.AddDays(e.gapDays);
        }

        /// <summary>
        /// The "Now at home" lines, in order: the season, polar night or day, the active event, and at most one low need
        /// (with <see cref="NeedRule"/>) in the hours it shows today. Under the Light profile the need goes first, then
        /// polar night or day, to <see cref="LightLines"/> lines.
        /// </summary>
        public static List<string> NowLines(HomePack pack, HomeWorld world, HomeFacts facts, DateTime nowUtc, bool needsOn, bool light)
        {
            var lines = new List<string>();
            if (pack == null || world == null)
                return lines;
            var m = pack.Manifest;
            var season = m.seasons != null ? m.seasons.For(facts.Season).Trim() : string.Empty;
            var daylight = m.daylight != null ? m.daylight.For(facts.Daylight).Trim() : string.Empty;
            var active = world.activeEvent.Length > 0 ? Find(m.events, world.activeEvent) : null;
            var eventLine = active != null && !string.IsNullOrWhiteSpace(active.line) ? active.line.Trim() : string.Empty;
            var needLine = needsOn ? NeedLine(m.needs, world, nowUtc) : string.Empty;

            if (light)
            {
                needLine = string.Empty;
                var count = (season.Length > 0 ? 1 : 0) + (eventLine.Length > 0 ? 1 : 0) + (daylight.Length > 0 ? 1 : 0);
                if (count > LightLines)
                    daylight = string.Empty;
            }

            Add(lines, season);
            Add(lines, daylight);
            Add(lines, eventLine);
            if (needLine.Length > 0)
                lines.Add(needLine + " " + NeedRule);
            return lines;
        }

        /// <summary>The "Now at home: …" line for the block, or empty.</summary>
        public static string NowBlockLine(List<string> lines)
        {
            return lines == null || lines.Count == 0 ? string.Empty : NowHeading + " " + string.Join(" ", lines);
        }

        static string NeedLine(HomeNeed[] needs, HomeWorld world, DateTime nowUtc)
        {
            if (needs == null)
                return string.Empty;
            foreach (var need in needs)
            {
                if (need == null || string.IsNullOrWhiteSpace(need.lowLine))
                    continue;
                HomeNeedState state = null;
                foreach (var s in world.needs)
                {
                    if (s.id == need.id)
                        state = s;
                }

                if (state == null || state.level >= need.low)
                    continue;
                var shown = Parse(state.shownUtc);
                if (shown != null && nowUtc >= shown.Value && nowUtc < shown.Value.AddHours(NeedShowHours))
                    return need.lowLine.Trim();
            }

            return string.Empty;
        }

        static void Add(List<string> lines, string line)
        {
            if (!string.IsNullOrWhiteSpace(line))
                lines.Add(line);
        }

        /// <summary>The user did the need's action: it is full again, and its low line won't show today.</summary>
        public static bool Refill(HomeWorld world, HomePack pack, string needId, DateTime nowUtc)
        {
            if (world == null || pack == null || FindNeed(pack.Manifest.needs, needId) == null)
                return false;
            var state = world.Need(needId);
            state.level = 1f;
            state.updatedUtc = Stamp(nowUtc);
            state.shownDay = string.Empty;
            state.shownUtc = string.Empty;
            return true;
        }

        /// <summary>The needs the Home card offers an action for, in pack order.</summary>
        public static List<HomeNeed> Actions(HomePack pack)
        {
            var actions = new List<HomeNeed>();
            if (pack == null || pack.Manifest.needs == null)
                return actions;
            foreach (var need in pack.Manifest.needs)
            {
                if (need != null && need.action != null && !string.IsNullOrWhiteSpace(need.action.label) && !string.IsNullOrWhiteSpace(need.action.line))
                    actions.Add(need);
            }

            return actions;
        }

        /// <summary>
        /// One away moment that fits now, never the same as <paramref name="last"/> when another fits.
        /// <paramref name="roll"/> is 0 to 1. Null when the pack has none for this season.
        /// </summary>
        public static HomeAwayMoment PickAway(HomePack pack, HomeFacts facts, string last, double roll)
        {
            if (pack == null || pack.Manifest.away == null)
                return null;
            var fits = new List<HomeAwayMoment>();
            foreach (var moment in pack.Manifest.away)
            {
                if (Fits(moment, facts) && moment.id != last)
                    fits.Add(moment);
            }

            if (fits.Count == 0)
            {
                foreach (var moment in pack.Manifest.away)
                {
                    if (Fits(moment, facts))
                        fits.Add(moment);
                }
            }

            if (fits.Count == 0)
                return null;
            var index = (int)Math.Floor(Mathf.Clamp01((float)roll) * fits.Count);
            return fits[Math.Min(fits.Count - 1, index)];
        }

        public static HomeEvent Find(HomeEvent[] events, string id)
        {
            if (events == null || string.IsNullOrEmpty(id))
                return null;
            foreach (var e in events)
            {
                if (e != null && e.id == id)
                    return e;
            }

            return null;
        }

        public static HomeNeed FindNeed(HomeNeed[] needs, string id)
        {
            if (needs == null || string.IsNullOrEmpty(id))
                return null;
            foreach (var need in needs)
            {
                if (need != null && need.id == id)
                    return need;
            }

            return null;
        }

        /// <summary>An event's memory line with {day} filled in, or empty.</summary>
        public static string EventMemory(HomeEvent e, DateTime localDay)
        {
            if (e == null || string.IsNullOrWhiteSpace(e.memory))
                return string.Empty;
            return e.memory.Trim().Replace("{day}", localDay.ToString("MMM d", CultureInfo.InvariantCulture));
        }

        /// <summary>Counts and ids for Player.log; never a line.</summary>
        public static string LogLine(HomeWorld world)
        {
            if (world == null)
                return "no world";
            var needs = new List<string>();
            foreach (var need in world.needs)
                needs.Add(need.id + " " + need.level.ToString("0.00", CultureInfo.InvariantCulture));
            return "event " + (world.activeEvent.Length > 0 ? world.activeEvent : "none") + ", needs " + (needs.Count > 0 ? string.Join(", ", needs) : "none");
        }

        static string Stamp(DateTime utc)
        {
            return utc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);
        }

        static DateTime? Parse(string utc)
        {
            DateTime parsed;
            if (string.IsNullOrEmpty(utc) || !DateTime.TryParse(utc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsed))
                return null;
            return parsed.ToUniversalTime();
        }
    }
}
