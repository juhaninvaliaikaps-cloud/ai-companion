using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace AICompanion.Core
{
    /// <summary>
    /// JUH-279: one home in her life. Each home is a chapter: moving back to her own world closes it
    /// (<see cref="leftUtc"/>), and moving in again continues the same chapter instead of starting over.
    /// </summary>
    [Serializable]
    public sealed class HomeChapter
    {
        public string packId = string.Empty;
        public string framing = string.Empty;

        /// <summary>When she first moved in (UTC, round-trip format).</summary>
        public string firstUtc = string.Empty;

        /// <summary>When this stay began.</summary>
        public string sinceUtc = string.Empty;

        /// <summary>When she last moved back to her own world; empty while she lives there.</summary>
        public string leftUtc = string.Empty;

        /// <summary>How many times she has moved in.</summary>
        public int stays;

        /// <summary>
        /// JUH-279 phase 2: the move-in reading for this home, as the user saved it. Empty until one is saved.
        /// It stays when she moves back to her own world, as her past, and moving in again with the same framing
        /// reuses it.
        /// </summary>
        public HomeReading reading = new HomeReading();

        public DateTime First => HomeState.Parse(firstUtc);
        public DateTime Since => HomeState.Parse(sinceUtc);
        public DateTime Left => HomeState.Parse(leftUtc);
    }

    /// <summary>What a move did.</summary>
    public enum HomeMoveKind
    {
        None = 0,

        /// <summary>She moved in for the first time.</summary>
        MovedIn = 1,

        /// <summary>She moved in again: the chapter continues.</summary>
        MovedInAgain = 2,

        /// <summary>She moved back to her own world: the chapter is her past now.</summary>
        MovedOut = 3,
    }

    public struct HomeMove
    {
        public HomeMoveKind Kind;
        public HomeChapter Chapter;
    }

    /// <summary>
    /// JUH-279: where one persona lives, saved per persona (<see cref="HomeStore"/>). Empty
    /// <see cref="packId"/> is "Her own world" (the default, today's behaviour). The house is shared between
    /// personas; this file is hers alone, so personas never know about each other.
    /// </summary>
    [Serializable]
    public sealed class HomeState
    {
        public int version = 1;
        public string packId = string.Empty;
        public string framing = string.Empty;
        public List<HomeChapter> chapters = new List<HomeChapter>();

        public bool LivesAtHome => !string.IsNullOrEmpty(packId);

        public HomeChapter Chapter(string pack)
        {
            if (chapters == null)
                return null;
            foreach (var chapter in chapters)
            {
                if (chapter != null && chapter.packId == pack)
                    return chapter;
            }

            return null;
        }

        /// <summary>
        /// She moves in at <paramref name="pack"/> with <paramref name="framingId"/>. Already living there
        /// changes nothing (move her out first to change the framing). Living at another home: call
        /// <see cref="MoveOut"/> first.
        /// </summary>
        public HomeMove MoveIn(string pack, string framingId, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(pack) || packId == pack || LivesAtHome)
                return new HomeMove { Kind = HomeMoveKind.None, Chapter = Chapter(pack) };
            if (chapters == null)
                chapters = new List<HomeChapter>();

            var framingNow = HomeFramings.IsKnown(framingId) ? framingId : HomeFramings.Default;
            var stamp = Stamp(nowUtc);
            var chapter = Chapter(pack);
            var kind = HomeMoveKind.MovedInAgain;
            if (chapter == null)
            {
                chapter = new HomeChapter { packId = pack, firstUtc = stamp };
                chapters.Add(chapter);
                kind = HomeMoveKind.MovedIn;
            }

            chapter.framing = framingNow;
            chapter.sinceUtc = stamp;
            chapter.leftUtc = string.Empty;
            chapter.stays++;
            packId = pack;
            framing = framingNow;
            return new HomeMove { Kind = kind, Chapter = chapter };
        }

        /// <summary>She moves back to her own world. The chapter stays, as her past.</summary>
        public HomeMove MoveOut(DateTime nowUtc)
        {
            if (!LivesAtHome)
                return new HomeMove { Kind = HomeMoveKind.None };
            var chapter = Chapter(packId);
            if (chapter != null)
                chapter.leftUtc = Stamp(nowUtc);
            packId = string.Empty;
            framing = string.Empty;
            return new HomeMove { Kind = HomeMoveKind.MovedOut, Chapter = chapter };
        }

        public static string Stamp(DateTime utc)
        {
            return utc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);
        }

        /// <summary>A stamp back as local time; DateTime.MinValue when empty or unreadable.</summary>
        public static DateTime Parse(string utc)
        {
            DateTime parsed;
            if (string.IsNullOrEmpty(utc) || !DateTime.TryParse(utc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsed))
                return DateTime.MinValue;
            return parsed.ToLocalTime();
        }

        public string ToJson()
        {
            return JsonUtility.ToJson(this);
        }

        public static HomeState FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return new HomeState();
            try
            {
                var state = JsonUtility.FromJson<HomeState>(json) ?? new HomeState();
                if (state.chapters == null)
                    state.chapters = new List<HomeChapter>();
                if (state.packId == null)
                    state.packId = string.Empty;
                if (state.framing == null)
                    state.framing = string.Empty;
                foreach (var chapter in state.chapters)
                {
                    if (chapter == null)
                        continue;
                    if (chapter.reading == null)
                        chapter.reading = new HomeReading();
                    chapter.reading.Normalize();
                }

                return state;
            }
            catch (ArgumentException)
            {
                return new HomeState();
            }
        }
    }

    /// <summary>JUH-279: her memory line for a move, from the pack's words. Code writes it; no model text.</summary>
    public static class HomeMemoryLine
    {
        public static string For(HomeMove move, HomePack pack)
        {
            if (pack == null || move.Chapter == null)
                return string.Empty;
            switch (move.Kind)
            {
                case HomeMoveKind.MovedIn:
                    return pack.MovedInMemory(move.Chapter.framing, move.Chapter.Since);
                case HomeMoveKind.MovedInAgain:
                    return pack.ReturnMemory(move.Chapter.First, move.Chapter.Since);
                case HomeMoveKind.MovedOut:
                    return pack.PastMemory(move.Chapter.First, move.Chapter.Left);
                default:
                    return string.Empty;
            }
        }
    }

    /// <summary>
    /// JUH-279: the "where you live" block in the chat prompt while she lives at a home. Code puts it
    /// together from the pack's words: where she lives, the framing's present and her own world as her past.
    /// It sits after her description and wins over its location without rewriting it (the rewrite is the
    /// move-in reading, phase 2).
    /// </summary>
    public static class HomePrompt
    {
        public const string Heading = "Where you live now:";
        public const string Rule = "This is true now, even where your description says you live somewhere else.";

        public static string Block(HomePack pack, string framingId)
        {
            return Block(pack, framingId, null);
        }

        /// <summary>
        /// JUH-279 phase 2: the block with her move-in reading (past, life here, what she brought, her old world,
        /// what is going on) after the framing line. Without a reading for this framing, the phase 1 block.
        /// </summary>
        public static string Block(HomePack pack, string framingId, HomeReading reading)
        {
            if (pack == null)
                return string.Empty;
            var lines = new List<string> { Heading };
            var where = new List<string>();
            foreach (var line in pack.Manifest.where)
            {
                if (!string.IsNullOrWhiteSpace(line))
                    where.Add(line.Trim());
            }

            if (where.Count > 0)
                lines.Add(string.Join(" ", where));
            var framing = pack.Framing(framingId);
            if (framing != null)
                lines.Add((framing.now.Trim() + " " + framing.past.Trim()).Trim());
            if (reading != null && reading.UsableFor(framingId))
                lines.AddRange(HomeReadingBlock.Lines(reading));
            lines.Add(Rule);
            return string.Join("\n", lines);
        }
    }

    /// <summary>
    /// JUH-279: the home block between the home keeper (settings side) and the chat, which can't see each
    /// other (the same hand-off as <see cref="RelationshipNow"/>). Empty while she lives in her own world.
    /// It carries no private text, so it goes on both routes like her other persona settings.
    /// Main thread only.
    /// </summary>
    public static class HomeNow
    {
        static string _block = string.Empty;
        static string _localBlock = string.Empty;
        static string _packId = string.Empty;
        static string _framing = string.Empty;

        /// <summary>The block for every route: no local-only reading in it.</summary>
        public static string Block => _block;

        /// <summary>
        /// JUH-279 phase 2: the block for the local route. The same as <see cref="Block"/> unless her move-in reading
        /// is local-only (read or corrected in private mode or with the 18+ gate open), which only this one carries.
        /// </summary>
        public static string LocalBlock => _localBlock;

        public static string PackId => _packId;
        public static string Framing => _framing;
        public static bool LivesAtHome => _block.Length > 0;

        public static void Set(string block, string packId, string framing)
        {
            Set(block, block, packId, framing);
        }

        public static void Set(string block, string localBlock, string packId, string framing)
        {
            _block = string.IsNullOrWhiteSpace(block) ? string.Empty : block.Trim();
            _localBlock = _block.Length == 0 || string.IsNullOrWhiteSpace(localBlock) ? _block : localBlock.Trim();
            _packId = _block.Length == 0 ? string.Empty : packId ?? string.Empty;
            _framing = _block.Length == 0 ? string.Empty : framing ?? string.Empty;
        }

        public static void Reset()
        {
            Set(null, null, null, null);
        }

        /// <summary>
        /// JUH-279 phase 2: a prompt built with <see cref="Append"/>, for the route it goes on. On the local route the
        /// block at its end becomes <see cref="LocalBlock"/>; on any other route, or when they are the same, it is unchanged.
        /// </summary>
        public static string ForRoute(string prompt, bool localRoute)
        {
            if (prompt == null || !localRoute || _block.Length == 0 || _localBlock == _block)
                return prompt;
            return prompt.EndsWith(_block, StringComparison.Ordinal)
                ? prompt.Substring(0, prompt.Length - _block.Length) + _localBlock
                : prompt;
        }

        /// <summary>The prompt with the home block after it, or unchanged in her own world.</summary>
        public static string Append(string prompt)
        {
            var body = prompt == null ? string.Empty : prompt.TrimEnd();
            if (_block.Length == 0)
                return body;
            return body.Length == 0 ? _block : body + "\n\n" + _block;
        }
    }

    /// <summary>
    /// JUH-279: her home choice on disk, one encrypted file per persona (<c>home.json</c> or
    /// <c>home-&lt;persona&gt;.json</c>) through <see cref="ProtectedLocalFile"/>. Wipe and export include
    /// it (<see cref="LocalDataInventory.IsHomeName"/>).
    /// </summary>
    public static class HomeStore
    {
        public const string FileName = "home.json";

        public static string FileFor(string folder, string personaId)
        {
            if (string.IsNullOrEmpty(folder))
                return null;
            var id = CompanionMoodStore.PersonaFileId(personaId);
            return Path.Combine(folder, id.Length == 0 ? FileName : "home-" + id + ".json");
        }

        public static HomeState Load(string path)
        {
            if (string.IsNullOrEmpty(path))
                return new HomeState();
            var read = ProtectedLocalFile.Read(path);
            return read.Status == LocalReadStatus.Ready ? HomeState.FromJson(read.Text) : new HomeState();
        }

        public static bool Save(string path, HomeState state)
        {
            if (string.IsNullOrEmpty(path) || state == null)
                return false;
            return ProtectedLocalFile.Write(path, state.ToJson());
        }
    }
}
