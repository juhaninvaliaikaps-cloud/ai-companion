using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace AICompanion.Core
{
    /// <summary>
    /// JUH-279: the three framings every home pack words for itself. The user picks one before she
    /// moves in; <see cref="MovedIn"/> is preselected.
    /// </summary>
    public static class HomeFramings
    {
        public const string MovedIn = "moved-in";
        public const string Always = "always";
        public const string Visiting = "visiting";
        public const string Default = MovedIn;

        public static readonly string[] All = { MovedIn, Always, Visiting };

        public static bool IsKnown(string id)
        {
            return Array.IndexOf(All, id ?? string.Empty) >= 0;
        }
    }

    /// <summary>JUH-279: <c>pack.json</c> as written (JsonUtility fields). <see cref="HomePacks.Load"/> checks it.</summary>
    [Serializable]
    public sealed class HomePackManifest
    {
        public int format;
        public string id = string.Empty;
        public string name = string.Empty;
        public string version = string.Empty;

        /// <summary>The card text on her profile: a sentence or two about the home.</summary>
        public string description = string.Empty;

        /// <summary>The home as a phrase after "at": "the cabin in Lapland" ("Living with you at the cabin in Lapland").</summary>
        public string home = string.Empty;

        /// <summary>The "where you live" lines in the chat prompt, in the second person.</summary>
        public string[] where = new string[0];

        public HomePlace[] places = new HomePlace[0];

        /// <summary>JUH-300: doors between places. Empty for a home that is still one room.</summary>
        public HomeDoor[] doors = new HomeDoor[0];

        public HomeRhythmLine[] rhythm = new HomeRhythmLine[0];
        public HomeRoom room = new HomeRoom();
        public HomeFraming[] framings = new HomeFraming[0];

        /// <summary>Her memory once she moves back to her own world: placeholders {from}, {to}, {when}, {season}.</summary>
        public string pastMemory = string.Empty;

        /// <summary>Her memory when she moves in again: placeholders {first}, {day}.</summary>
        public string returnMemory = string.Empty;

        // ---- JUH-279 phase 3: life in the home (all optional; HomeLife.cs) ----

        /// <summary>Optional [latitude, longitude] of the home, for polar night and day; without it, the room's latitude setting.</summary>
        public float[] coordinates = new float[0];

        public HomeSeasonLines seasons = new HomeSeasonLines();
        public HomeDaylightLines daylight = new HomeDaylightLines();
        public HomeEvent[] events = new HomeEvent[0];
        public HomeNeed[] needs = new HomeNeed[0];
        public HomeAwayMoment[] away = new HomeAwayMoment[0];
    }

    /// <summary>
    /// One place in a home. <see cref="art"/> is a Resources path without the extension.
    /// Empty, or the same as the pack's room layout, means this place is that room.
    /// Any other path is a picture: swapping the final art is a change to this path.
    /// </summary>
    [Serializable]
    public sealed class HomePlace
    {
        public string id = string.Empty;
        public string name = string.Empty;
        public string art = string.Empty;

        /// <summary>
        /// Optional picture used only while the 18+ gate is open. Empty means there is none, and
        /// <see cref="art"/> is used either way. The picture stays off the shared pack.
        /// </summary>
        public string adultArt = string.Empty;

        /// <summary>
        /// Optional dawn, day, dusk and night pictures. When all four are set, the place shows
        /// the one for the current part of the day and is not tinted again: the pictures already
        /// have their light. Empty means <see cref="art"/> is used and the clock tint applies.
        /// </summary>
        public HomeDayPictures dayPictures;

        // The bundled Lapland yard uses four tiles and a following camera.
        public bool walkableYard;
    }

    /// <summary>Four pictures of one place, one for each part of the day. Paths are Resources paths without the extension.</summary>
    [Serializable]
    public sealed class HomeDayPictures
    {
        public string dawn = string.Empty;
        public string day = string.Empty;
        public string dusk = string.Empty;
        public string night = string.Empty;
    }

    /// <summary>
    /// JUH-300: a door between two places. Each spot is <c>x, y, width, height</c> as fractions of
    /// that place's picture, x to the right and y down from the top left.
    /// </summary>
    [Serializable]
    public sealed class HomeDoor
    {
        public string id = string.Empty;
        public string from = string.Empty;
        public string to = string.Empty;
        public float[] fromSpot = new float[0];
        public float[] toSpot = new float[0];
    }

    /// <summary>One stretch of the home's day: "07:00"–"09:00", what happens. Read from phase 3 (life in the home).</summary>
    [Serializable]
    public sealed class HomeRhythmLine
    {
        public string from = string.Empty;
        public string to = string.Empty;
        public string text = string.Empty;
    }

    /// <summary>Which room layout and catalogue the home uses (Resources paths, without the extension).</summary>
    [Serializable]
    public sealed class HomeRoom
    {
        public string layout = string.Empty;
        public string catalog = string.Empty;
    }

    /// <summary>One framing's words, from the pack.</summary>
    [Serializable]
    public sealed class HomeFraming
    {
        /// <summary><see cref="HomeFramings.MovedIn"/>, <see cref="HomeFramings.Always"/> or <see cref="HomeFramings.Visiting"/>.</summary>
        public string id = string.Empty;

        /// <summary>The picker's button: "Moved in", "Joined your crew".</summary>
        public string label = string.Empty;

        /// <summary>The picker's line under the buttons.</summary>
        public string description = string.Empty;

        /// <summary>Her present, in the prompt: "You moved in with the user here."</summary>
        public string now = string.Empty;

        /// <summary>Her own world as her past, in the prompt.</summary>
        public string past = string.Empty;

        /// <summary>Her move-in memory: placeholder {day}.</summary>
        public string memory = string.Empty;
    }

    /// <summary>JUH-279: a home pack that passed its checks, with the folder it came from.</summary>
    public sealed class HomePack
    {
        public readonly HomePackManifest Manifest;
        public readonly string Folder;

        public HomePack(HomePackManifest manifest, string folder)
        {
            Manifest = manifest;
            Folder = folder ?? string.Empty;
        }

        public string Id => Manifest.id;
        public string Name => Manifest.name;
        public string Description => Manifest.description;
        public string Home => Manifest.home;

        /// <summary>"Living with you at the cabin in Lapland".</summary>
        public string LivingLabel => "Living with you at " + Manifest.home;

        /// <summary>The framing by id, or the default one when the id is unknown.</summary>
        public HomeFraming Framing(string id)
        {
            HomeFraming fallback = null;
            foreach (var framing in Manifest.framings)
            {
                if (framing == null)
                    continue;
                if (framing.id == id)
                    return framing;
                if (framing.id == HomeFramings.Default)
                    fallback = framing;
            }

            return fallback;
        }

        /// <summary>The move-in memory for <paramref name="framingId"/>.</summary>
        public string MovedInMemory(string framingId, DateTime day)
        {
            var framing = Framing(framingId);
            return framing == null ? string.Empty : HomeText.Fill(framing.memory, "day", HomeText.Day(day));
        }

        /// <summary>The memory once she has moved back to her own world.</summary>
        public string PastMemory(DateTime from, DateTime to)
        {
            return HomeText.Fill(Manifest.pastMemory, "from", HomeText.Day(from), "to", HomeText.Day(to), "when", HomeText.Span(from, to),
                "season", HomeText.Season(from));
        }

        /// <summary>The memory when she moves in again.</summary>
        public string ReturnMemory(DateTime first, DateTime day)
        {
            return HomeText.Fill(Manifest.returnMemory, "first", HomeText.Day(first), "day", HomeText.Day(day));
        }
    }

    /// <summary>JUH-279: placeholders in pack texts, dates and seasons. Code fills them; the model never writes them.</summary>
    public static class HomeText
    {
        /// <summary>"Dec 5", in English, without the year (the same as room memories).</summary>
        public static string Day(DateTime when)
        {
            return when.ToString("MMM d", CultureInfo.InvariantCulture);
        }

        /// <summary>"from Dec 5 to Jan 20", or "on Dec 6" when it was one day.</summary>
        public static string Span(DateTime from, DateTime to)
        {
            return from.Date == to.Date ? "on " + Day(to) : "from " + Day(from) + " to " + Day(to);
        }

        /// <summary>The season of a date, northern hemisphere: winter is December to February.</summary>
        public static string Season(DateTime when)
        {
            switch (when.Month)
            {
                case 12:
                case 1:
                case 2:
                    return "winter";
                case 3:
                case 4:
                case 5:
                    return "spring";
                case 6:
                case 7:
                case 8:
                    return "summer";
                default:
                    return "autumn";
            }
        }

        /// <summary>Replaces {name} with its value for each name/value pair.</summary>
        public static string Fill(string template, params string[] pairs)
        {
            if (string.IsNullOrEmpty(template))
                return string.Empty;
            var text = template;
            for (var i = 0; i + 1 < pairs.Length; i += 2)
                text = text.Replace("{" + pairs[i] + "}", pairs[i + 1]);
            return text.Trim();
        }

        /// <summary>The {placeholders} in a text, in order.</summary>
        public static List<string> Placeholders(string text)
        {
            var found = new List<string>();
            if (string.IsNullOrEmpty(text))
                return found;
            var start = text.IndexOf('{');
            while (start >= 0)
            {
                var end = text.IndexOf('}', start + 1);
                if (end < 0)
                {
                    found.Add(text.Substring(start + 1));
                    break;
                }

                found.Add(text.Substring(start + 1, end - start - 1));
                start = text.IndexOf('{', end + 1);
            }

            return found;
        }
    }

    /// <summary>The result of loading one pack folder: the pack, or the reasons it was refused.</summary>
    public sealed class HomePackLoad
    {
        public HomePack Pack;
        public readonly List<string> Problems = new List<string>();
        public bool Ok => Pack != null && Problems.Count == 0;
    }

    /// <summary>
    /// JUH-279: home packs. A pack is a folder holding <c>pack.json</c> (<see cref="HomePackManifest"/>). The
    /// engine knows nothing about any home: the cabin is pack #1, and a pirate ship would be another folder.
    /// <see cref="Validate"/> refuses a broken pack with plain messages ("pack.json: framing 'visiting' has no
    /// text") so packs can be written without a programmer. docs/PACKS.md describes the format.
    /// </summary>
    public static class HomePacks
    {
        public const string ManifestName = "pack.json";
        public const int Format = 1;

        /// <summary>Where the "where you live" lines must stay within, so the block fits the 4096-token local context.</summary>
        public const int MaxWhereWords = 90;
        public const int MaxLineChars = 240;
        public const int MaxDescriptionChars = 400;

        static readonly string[] FramingMemoryNames = { "day" };
        static readonly string[] PastMemoryNames = { "from", "to", "when", "season" };
        static readonly string[] ReturnMemoryNames = { "first", "day" };

        /// <summary>Every pack folder under <paramref name="root"/>, sorted by folder name. A missing root gives none.</summary>
        public static List<HomePackLoad> LoadAll(string root, Func<string, bool> resourceExists = null)
        {
            var loads = new List<HomePackLoad>();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                return loads;
            var folders = Directory.GetDirectories(root);
            Array.Sort(folders, StringComparer.OrdinalIgnoreCase);
            foreach (var folder in folders)
                loads.Add(Load(folder, resourceExists));
            return loads;
        }

        /// <summary>One pack folder. <paramref name="resourceExists"/> checks the room paths when given.</summary>
        public static HomePackLoad Load(string folder, Func<string, bool> resourceExists = null)
        {
            var load = new HomePackLoad();
            var path = string.IsNullOrEmpty(folder) ? string.Empty : Path.Combine(folder, ManifestName);
            if (path.Length == 0 || !File.Exists(path))
            {
                load.Problems.Add(ManifestName + ": missing in " + FolderName(folder));
                return load;
            }

            string json;
            try
            {
                json = File.ReadAllText(path, Encoding.UTF8);
            }
            catch (Exception e)
            {
                load.Problems.Add(ManifestName + ": can't be read (" + e.GetType().Name + ")");
                return load;
            }

            return Parse(json, FolderName(folder), folder, resourceExists);
        }

        /// <summary>A manifest's text, checked. <paramref name="folderName"/> must match its id.</summary>
        public static HomePackLoad Parse(string json, string folderName, string folder = null, Func<string, bool> resourceExists = null)
        {
            var load = new HomePackLoad();
            if (string.IsNullOrWhiteSpace(json))
            {
                load.Problems.Add(ManifestName + ": is empty");
                return load;
            }

            HomePackManifest manifest;
            try
            {
                manifest = JsonUtility.FromJson<HomePackManifest>(json);
            }
            catch (ArgumentException)
            {
                load.Problems.Add(ManifestName + ": isn't valid JSON (check commas, quotes and brackets)");
                return load;
            }

            if (manifest == null)
            {
                load.Problems.Add(ManifestName + ": isn't valid JSON (check commas, quotes and brackets)");
                return load;
            }

            load.Problems.AddRange(Validate(manifest, folderName, resourceExists));
            if (load.Problems.Count == 0)
                load.Pack = new HomePack(manifest, folder);
            return load;
        }

        /// <summary>Every problem with a manifest, each as one plain sentence starting "pack.json:". Empty when it's fine.</summary>
        public static List<string> Validate(HomePackManifest m, string folderName = null, Func<string, bool> resourceExists = null)
        {
            var problems = new List<string>();
            void Problem(string text) => problems.Add(ManifestName + ": " + text);

            if (m.format != Format)
                Problem(m.format > Format
                    ? "format " + m.format + " is newer than this version of Happi reads (" + Format + ")"
                    : "format is missing; write \"format\": " + Format);

            if (string.IsNullOrWhiteSpace(m.id))
                Problem("id is missing");
            else if (!IsId(m.id))
                Problem("id '" + m.id + "' may only use lowercase letters, digits and dashes");
            else if (!string.IsNullOrEmpty(folderName) && !string.Equals(m.id, folderName, StringComparison.OrdinalIgnoreCase))
                Problem("id '" + m.id + "' doesn't match its folder '" + folderName + "'");

            Required(m.name, "name", Problem);
            if (string.IsNullOrWhiteSpace(m.version))
                Problem("version is missing");
            else if (!IsVersion(m.version))
                Problem("version '" + m.version + "' should look like 1.0.0");
            Required(m.description, "description", Problem);
            if (m.description != null && m.description.Length > MaxDescriptionChars)
                Problem("description is longer than " + MaxDescriptionChars + " characters");
            Required(m.home, "home", Problem);

            var whereWords = 0;
            var whereLines = 0;
            if (m.where != null)
            {
                for (var i = 0; i < m.where.Length; i++)
                {
                    if (string.IsNullOrWhiteSpace(m.where[i]))
                    {
                        Problem("where line " + (i + 1) + " is empty");
                        continue;
                    }

                    whereLines++;
                    whereWords += Words(m.where[i]);
                    LineLength(m.where[i], "where line " + (i + 1), Problem);
                }
            }

            if (whereLines == 0)
                Problem("where has no lines (say where she lives, in the second person)");
            else if (whereWords > MaxWhereWords)
                Problem("where has " + whereWords + " words; keep it to " + MaxWhereWords + " so it fits the local model");

            CheckPlaces(m, resourceExists, Problem);
            CheckDoors(m, Problem);
            CheckRhythm(m.rhythm, Problem);
            CheckRoom(m.room, resourceExists, Problem);
            CheckFramings(m.framings, Problem);

            Required(m.pastMemory, "pastMemory", Problem);
            UnknownPlaceholders(m.pastMemory, "pastMemory", PastMemoryNames, Problem);
            Required(m.returnMemory, "returnMemory", Problem);
            UnknownPlaceholders(m.returnMemory, "returnMemory", ReturnMemoryNames, Problem);
            CheckLife(m, Problem);
            return problems;
        }

        static void CheckPlaces(HomePackManifest m, Func<string, bool> resourceExists, Action<string> problem)
        {
            var places = m.places;
            if (places == null || places.Length == 0)
            {
                problem("places has none (a home needs at least one place)");
                return;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            string roomPlace = null;
            var roomLayout = m.room != null ? m.room.layout : null;
            for (var i = 0; i < places.Length; i++)
            {
                var place = places[i];
                if (place == null || string.IsNullOrWhiteSpace(place.id))
                {
                    problem("place " + (i + 1) + " has no id");
                    continue;
                }

                if (!IsId(place.id))
                    problem("place '" + place.id + "' id may only use lowercase letters, digits and dashes");
                if (!seen.Add(place.id))
                    problem("place '" + place.id + "' is listed twice");
                if (string.IsNullOrWhiteSpace(place.name))
                    problem("place '" + place.id + "' has no name");

                var art = place.art != null ? place.art.Trim() : string.Empty;
                var adult = place.adultArt != null ? place.adultArt.Trim() : string.Empty;
                var usesRoom = art.Length == 0 || (!string.IsNullOrEmpty(roomLayout) && art == roomLayout);
                if (usesRoom)
                {
                    if (roomPlace != null)
                        problem("place '" + place.id + "' also uses the room picture; only '" + roomPlace + "' can");
                    else
                        roomPlace = place.id;
                    if (adult.Length > 0)
                        problem("place '" + place.id + "' is the room, so it has no adultArt");
                }
                else if (resourceExists != null && !resourceExists(art))
                    problem("place '" + place.id + "' art '" + art + "' wasn't found");

                if (!usesRoom && adult.Length > 0 && resourceExists != null && !resourceExists(adult))
                    problem("place '" + place.id + "' adultArt '" + adult + "' wasn't found");

                CheckDayPictures(place, usesRoom, resourceExists, problem);
            }
        }

        static void CheckDayPictures(HomePlace place, bool usesRoom, Func<string, bool> resourceExists, Action<string> problem)
        {
            var pictures = place.dayPictures;
            if (pictures == null)
                return;
            var dawn = pictures.dawn != null ? pictures.dawn.Trim() : string.Empty;
            var day = pictures.day != null ? pictures.day.Trim() : string.Empty;
            var dusk = pictures.dusk != null ? pictures.dusk.Trim() : string.Empty;
            var night = pictures.night != null ? pictures.night.Trim() : string.Empty;
            if (dawn.Length == 0 && day.Length == 0 && dusk.Length == 0 && night.Length == 0)
                return;
            if (usesRoom)
            {
                problem("place '" + place.id + "' is the room, so it has no dayPictures");
                return;
            }

            if (dawn.Length == 0 || day.Length == 0 || dusk.Length == 0 || night.Length == 0)
            {
                problem("place '" + place.id + "' dayPictures needs dawn, day, dusk and night");
                return;
            }

            CheckDayPicture(place.id, "dawn", dawn, resourceExists, problem);
            CheckDayPicture(place.id, "day", day, resourceExists, problem);
            CheckDayPicture(place.id, "dusk", dusk, resourceExists, problem);
            CheckDayPicture(place.id, "night", night, resourceExists, problem);
        }

        static void CheckDayPicture(string placeId, string part, string path, Func<string, bool> resourceExists, Action<string> problem)
        {
            if (resourceExists != null && !resourceExists(path))
                problem("place '" + placeId + "' " + part + " '" + path + "' wasn't found");
        }

        static void CheckDoors(HomePackManifest m, Action<string> problem)
        {
            if (m.doors == null || m.doors.Length == 0)
                return;

            var placeIds = new HashSet<string>(StringComparer.Ordinal);
            if (m.places != null)
            {
                foreach (var place in m.places)
                {
                    if (place != null && !string.IsNullOrWhiteSpace(place.id))
                        placeIds.Add(place.id);
                }
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < m.doors.Length; i++)
            {
                var door = m.doors[i];
                var name = door == null || string.IsNullOrWhiteSpace(door.id) ? "door " + (i + 1) : "door '" + door.id + "'";
                if (door == null || string.IsNullOrWhiteSpace(door.id))
                {
                    problem(name + " has no id");
                    continue;
                }

                if (!IsId(door.id))
                    problem(name + " id may only use lowercase letters, digits and dashes");
                if (!seen.Add(door.id))
                {
                    problem(name + " is listed twice");
                    continue;
                }

                if (string.IsNullOrWhiteSpace(door.from))
                    problem(name + " has no from");
                else if (!placeIds.Contains(door.from))
                    problem(name + " goes from '" + door.from + "', which isn't a place");

                if (string.IsNullOrWhiteSpace(door.to))
                    problem(name + " has no to");
                else if (!placeIds.Contains(door.to))
                    problem(name + " goes to '" + door.to + "', which isn't a place");
                else if (door.from == door.to)
                    problem(name + " starts and ends at '" + door.from + "'");

                if (!HomeSpots.TryRect(door.fromSpot, out _))
                    problem(name + " fromSpot should be x, y, width and height inside the picture (each from 0 to 1)");
                if (!HomeSpots.TryRect(door.toSpot, out _))
                    problem(name + " toSpot should be x, y, width and height inside the picture (each from 0 to 1)");
            }
        }

        static void CheckRhythm(HomeRhythmLine[] rhythm, Action<string> problem)
        {
            if (rhythm == null)
                return;
            for (var i = 0; i < rhythm.Length; i++)
            {
                var line = rhythm[i];
                var name = "rhythm line " + (i + 1);
                if (line == null)
                {
                    problem(name + " is empty");
                    continue;
                }

                if (!TryTime(line.from, out _))
                    problem(name + " 'from' should be a time like 07:00");
                if (!TryTime(line.to, out _))
                    problem(name + " 'to' should be a time like 09:00");
                if (string.IsNullOrWhiteSpace(line.text))
                    problem(name + " has no text");
                else
                    LineLength(line.text, name, problem);
            }
        }

        static void CheckRoom(HomeRoom room, Func<string, bool> resourceExists, Action<string> problem)
        {
            if (room == null)
            {
                problem("room is missing (give its layout and catalog)");
                return;
            }

            if (string.IsNullOrWhiteSpace(room.layout))
                problem("room has no layout");
            else if (resourceExists != null && !resourceExists(room.layout))
                problem("room layout '" + room.layout + "' wasn't found");
            if (string.IsNullOrWhiteSpace(room.catalog))
                problem("room has no catalog");
            else if (resourceExists != null && !resourceExists(room.catalog))
                problem("room catalog '" + room.catalog + "' wasn't found");
        }

        static void CheckFramings(HomeFraming[] framings, Action<string> problem)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            if (framings != null)
            {
                for (var i = 0; i < framings.Length; i++)
                {
                    var framing = framings[i];
                    if (framing == null || string.IsNullOrWhiteSpace(framing.id))
                    {
                        problem("framing " + (i + 1) + " has no id");
                        continue;
                    }

                    if (!HomeFramings.IsKnown(framing.id))
                    {
                        problem("framing '" + framing.id + "' isn't one of " + string.Join(", ", HomeFramings.All));
                        continue;
                    }

                    if (!seen.Add(framing.id))
                    {
                        problem("framing '" + framing.id + "' is listed twice");
                        continue;
                    }

                    var name = "framing '" + framing.id + "'";
                    if (string.IsNullOrWhiteSpace(framing.label) && string.IsNullOrWhiteSpace(framing.now)
                        && string.IsNullOrWhiteSpace(framing.past) && string.IsNullOrWhiteSpace(framing.memory))
                    {
                        problem(name + " has no text");
                        continue;
                    }

                    FramingField(framing.label, name, "label", problem);
                    FramingField(framing.description, name, "description", problem);
                    FramingField(framing.now, name, "now", problem);
                    FramingField(framing.past, name, "past", problem);
                    FramingField(framing.memory, name, "memory", problem);
                    UnknownPlaceholders(framing.label, name + " label", new string[0], problem);
                    UnknownPlaceholders(framing.now, name + " now", new string[0], problem);
                    UnknownPlaceholders(framing.past, name + " past", new string[0], problem);
                    UnknownPlaceholders(framing.memory, name + " memory", FramingMemoryNames, problem);
                }
            }

            foreach (var id in HomeFramings.All)
            {
                if (!seen.Contains(id))
                    problem("framing '" + id + "' is missing (every pack words all three: " + string.Join(", ", HomeFramings.All) + ")");
            }
        }

        static readonly string[] EventMemoryNames = { "day" };

        /// <summary>JUH-279 phase 3: the optional life-in-the-home fields. Each is checked only when it is there.</summary>
        static void CheckLife(HomePackManifest m, Action<string> problem)
        {
            if (m.coordinates != null && m.coordinates.Length != 0)
            {
                if (m.coordinates.Length != 2)
                    problem("coordinates should be [latitude, longitude]");
                else if (m.coordinates[0] < -90f || m.coordinates[0] > 90f || m.coordinates[1] < -180f || m.coordinates[1] > 180f)
                    problem("coordinates are out of range (latitude -90 to 90, longitude -180 to 180)");
            }

            if (m.seasons != null)
            {
                OptionalLine(m.seasons.winter, "seasons winter", problem);
                OptionalLine(m.seasons.spring, "seasons spring", problem);
                OptionalLine(m.seasons.summer, "seasons summer", problem);
                OptionalLine(m.seasons.autumn, "seasons autumn", problem);
            }

            if (m.daylight != null)
            {
                OptionalLine(m.daylight.polarNight, "daylight polarNight", problem);
                OptionalLine(m.daylight.polarDay, "daylight polarDay", problem);
            }

            var ids = new HashSet<string>(StringComparer.Ordinal);
            if (m.events != null)
            {
                for (var i = 0; i < m.events.Length; i++)
                {
                    var e = m.events[i];
                    var name = e == null || string.IsNullOrWhiteSpace(e.id) ? "event " + (i + 1) : "event '" + e.id + "'";
                    if (!LifeId(e != null ? e.id : null, name, ids, problem))
                        continue;
                    Names(e.seasons, HomeLife.SeasonNames, name + " seasons", problem);
                    Names(e.partOfDay, HomeLife.PartOfDayNames, name + " partOfDay", problem);
                    Names(e.daylight, HomeLife.DaylightNames, name + " daylight", problem);
                    if (e.chance <= 0f || e.chance > 1f)
                        problem(name + " chance should be more than 0 and at most 1");
                    if (e.minHours < 1 || e.maxHours < e.minHours)
                        problem(name + " hours should be minHours 1 or more, and maxHours at least minHours");
                    if (e.gapDays < 0)
                        problem(name + " gapDays can't be negative");
                    if (string.IsNullOrWhiteSpace(e.line))
                        problem(name + " has no line");
                    else
                        LineLength(e.line, name + " line", problem);
                    OptionalLine(e.memory, name + " memory", problem);
                    UnknownPlaceholders(e.line, name + " line", new string[0], problem);
                    UnknownPlaceholders(e.memory, name + " memory", EventMemoryNames, problem);
                    if (!string.IsNullOrEmpty(e.effect) && !IsId(e.effect))
                        problem(name + " effect '" + e.effect + "' may only use lowercase letters, digits and dashes");
                }
            }

            ids.Clear();
            if (m.needs != null)
            {
                for (var i = 0; i < m.needs.Length; i++)
                {
                    var need = m.needs[i];
                    var name = need == null || string.IsNullOrWhiteSpace(need.id) ? "need " + (i + 1) : "need '" + need.id + "'";
                    if (!LifeId(need != null ? need.id : null, name, ids, problem))
                        continue;
                    Required(need.name, name + " name", problem);
                    var rates = need.perDay ?? new HomeSeasonRates();
                    if (rates.winter < 0f || rates.spring < 0f || rates.summer < 0f || rates.autumn < 0f
                        || rates.winter > 1f || rates.spring > 1f || rates.summer > 1f || rates.autumn > 1f)
                        problem(name + " perDay should be from 0 to 1 for each season");
                    if (need.low <= 0f || need.low >= 1f)
                        problem(name + " low should be more than 0 and less than 1");
                    if (string.IsNullOrWhiteSpace(need.lowLine))
                        problem(name + " has no lowLine");
                    else
                        LineLength(need.lowLine, name + " lowLine", problem);
                    UnknownPlaceholders(need.lowLine, name + " lowLine", new string[0], problem);
                    var action = need.action;
                    var hasLabel = action != null && !string.IsNullOrWhiteSpace(action.label);
                    var hasLine = action != null && !string.IsNullOrWhiteSpace(action.line);
                    if (hasLabel != hasLine)
                        problem(name + " action needs both a label and a line");
                    if (hasLine)
                        LineLength(action.line, name + " action line", problem);
                }
            }

            ids.Clear();
            if (m.away != null)
            {
                for (var i = 0; i < m.away.Length; i++)
                {
                    var moment = m.away[i];
                    var name = moment == null || string.IsNullOrWhiteSpace(moment.id) ? "away moment " + (i + 1) : "away moment '" + moment.id + "'";
                    if (!LifeId(moment != null ? moment.id : null, name, ids, problem))
                        continue;
                    Names(moment.seasons, HomeLife.SeasonNames, name + " seasons", problem);
                    if (string.IsNullOrWhiteSpace(moment.text))
                        problem(name + " has no text");
                    else
                        LineLength(moment.text, name + " text", problem);
                    UnknownPlaceholders(moment.text, name + " text", new string[0], problem);
                }
            }
        }

        static bool LifeId(string id, string name, HashSet<string> seen, Action<string> problem)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                problem(name + " has no id");
                return false;
            }

            if (!IsId(id))
                problem(name + " id may only use lowercase letters, digits and dashes");
            if (!seen.Add(id))
            {
                problem(name + " is listed twice");
                return false;
            }

            return true;
        }

        static void Names(string[] values, string[] known, string name, Action<string> problem)
        {
            if (values == null)
                return;
            foreach (var value in values)
            {
                if (Array.IndexOf(known, value) < 0)
                    problem(name + " has '" + value + "', which isn't one of " + string.Join(", ", known));
            }
        }

        static void OptionalLine(string value, string name, Action<string> problem)
        {
            if (!string.IsNullOrEmpty(value))
                LineLength(value, name, problem);
        }

        static void FramingField(string value, string framing, string field, Action<string> problem)
        {
            if (string.IsNullOrWhiteSpace(value))
                problem(framing + " has no " + field);
            else
                LineLength(value, framing + " " + field, problem);
        }

        static void Required(string value, string field, Action<string> problem)
        {
            if (string.IsNullOrWhiteSpace(value))
                problem(field + " is missing");
        }

        static void LineLength(string value, string name, Action<string> problem)
        {
            if (value.Length > MaxLineChars)
                problem(name + " is longer than " + MaxLineChars + " characters");
        }

        static void UnknownPlaceholders(string text, string name, string[] known, Action<string> problem)
        {
            foreach (var placeholder in HomeText.Placeholders(text))
            {
                if (Array.IndexOf(known, placeholder) >= 0)
                    continue;
                problem(name + " uses {" + placeholder + "}, which isn't known"
                    + (known.Length == 0 ? " (it takes no placeholders)" : "; use " + Braced(known)));
            }
        }

        static string Braced(string[] names)
        {
            var parts = new string[names.Length];
            for (var i = 0; i < names.Length; i++)
                parts[i] = "{" + names[i] + "}";
            return string.Join(", ", parts);
        }

        public static bool IsId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > 64 || id[0] == '-' || id[id.Length - 1] == '-')
                return false;
            foreach (var c in id)
            {
                if (!(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9') && c != '-')
                    return false;
            }

            return true;
        }

        static bool IsVersion(string version)
        {
            var parts = version.Split('.');
            if (parts.Length < 2 || parts.Length > 4)
                return false;
            foreach (var part in parts)
            {
                if (part.Length == 0)
                    return false;
                foreach (var c in part)
                {
                    if (c < '0' || c > '9')
                        return false;
                }
            }

            return true;
        }

        public static bool TryTime(string text, out TimeSpan time)
        {
            time = TimeSpan.Zero;
            if (string.IsNullOrWhiteSpace(text))
                return false;
            return TimeSpan.TryParseExact(text.Trim(), @"hh\:mm", CultureInfo.InvariantCulture, out time) && time < TimeSpan.FromDays(1);
        }

        public static int Words(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return 0;
            return text.Split(new[] { ' ', '\n', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries).Length;
        }

        static string FolderName(string folder)
        {
            if (string.IsNullOrEmpty(folder))
                return string.Empty;
            return Path.GetFileName(folder.TrimEnd('/', '\\'));
        }
    }
}
