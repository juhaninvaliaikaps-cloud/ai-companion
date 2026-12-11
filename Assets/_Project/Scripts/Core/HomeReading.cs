using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace AICompanion.Core
{
    /// <summary>The parts of a move-in reading the user can correct.</summary>
    public enum HomeReadingSection
    {
        Past = 0,
        Present = 1,
        Brought = 2,
        Ties = 3,
        Threads = 4,
        Story = 5,
    }

    /// <summary>
    /// JUH-279 phase 2: the move-in reading. A reading of her description against one home rewrites the
    /// world part of her life for that home: her past kept as past, her present at the home, what she brought,
    /// her ties to her old world, a thread or two going on there, and a short move-in story (her first memory
    /// there). Her persona, temperament and voice are not part of it and never change.
    /// <para>
    /// Saved inside the home's chapter (<see cref="HomeChapter.reading"/>), so it is per persona, per home,
    /// encrypted, and in wipe and export with the home file. Every line is in the second person ("You ..."),
    /// like the rest of the "where you live" block. <see cref="Parse"/> is tolerant of prose and fences around
    /// the JSON, and <see cref="Normalize"/> trims, caps and drops empty lines, so a reading from here is safe.
    /// </para>
    /// </summary>
    [Serializable]
    public sealed class HomeReading
    {
        public const int CurrentVersion = 1;
        public const int MaxPast = 4;
        public const int MaxPresent = 5;
        public const int MaxBrought = 3;
        public const int MaxTies = 3;
        public const int MaxThreads = 2;
        public const int MaxLineLength = 200;
        public const int MaxStoryLength = 700;

        public int version = CurrentVersion;

        /// <summary>Set by code: the framing it was read for (<see cref="HomeFramings"/>).</summary>
        public string framing = string.Empty;

        public List<string> past = new List<string>();
        public List<string> present = new List<string>();
        public List<string> brought = new List<string>();
        public List<string> ties = new List<string>();
        public List<SheetThread> threads = new List<SheetThread>();
        public string story = string.Empty;

        /// <summary>Set by code: <see cref="CharacterSheet.HashPrompt"/> of the description it was read from.</summary>
        public string personaHash = string.Empty;

        /// <summary>Set by code: when it was read, ISO 8601 UTC.</summary>
        public string readAtUtc = string.Empty;

        /// <summary>Set by code: the model that read it, such as "gemma3:12b (chat)".</summary>
        public string readBy = string.Empty;

        /// <summary>
        /// Set by code: it was read, or corrected, in private mode or with the 18+ gate open. Such a reading goes
        /// only into local prompts, and its story is a private memory (like a Pisara sheet read locally, JUH-126).
        /// </summary>
        public bool keepsLocal;

        /// <summary>Set by code: the user corrected it before saving.</summary>
        public bool corrected;

        /// <summary>
        /// Set by code (JUH-279 phase 3): the numbers (1-based) of the "Going on here" threads that already turned out
        /// while the user was away. They leave the home block and aren't seeded again when she moves in again.
        /// </summary>
        public List<int> resolvedThreads = new List<int>();

        /// <summary>True while thread <paramref name="number"/> (1-based) hasn't turned out yet.</summary>
        public bool ThreadOpen(int number)
        {
            return resolvedThreads == null || !resolvedThreads.Contains(number);
        }

        /// <summary>Marks thread <paramref name="number"/> (1-based) as turned out. False when there is no such thread or it already was.</summary>
        public bool ResolveThread(int number)
        {
            if (threads == null || number < 1 || number > threads.Count || !ThreadOpen(number))
                return false;
            if (resolvedThreads == null)
                resolvedThreads = new List<int>();
            resolvedThreads.Add(number);
            return true;
        }

        /// <summary>The threads still going on, numbered as stored; a turned-out one is null, so the numbers stay put.</summary>
        public List<SheetThread> OpenThreads()
        {
            var open = new List<SheetThread>();
            if (threads == null)
                return open;
            for (var i = 0; i < threads.Count; i++)
                open.Add(ThreadOpen(i + 1) ? threads[i] : null);
            return open;
        }

        /// <summary>True when there is anything to use: a line of her life here, or the story.</summary>
        public bool HasText
        {
            get
            {
                return (present != null && present.Count > 0) || (past != null && past.Count > 0)
                    || !string.IsNullOrWhiteSpace(story);
            }
        }

        /// <summary>True when it was read for this framing and has text: moving in again reuses it.</summary>
        public bool UsableFor(string framingId)
        {
            return HasText && string.Equals(framing ?? string.Empty, framingId ?? string.Empty, StringComparison.Ordinal);
        }

        public List<string> Lines(HomeReadingSection section)
        {
            switch (section)
            {
                case HomeReadingSection.Past: return past ?? (past = new List<string>());
                case HomeReadingSection.Present: return present ?? (present = new List<string>());
                case HomeReadingSection.Brought: return brought ?? (brought = new List<string>());
                case HomeReadingSection.Ties: return ties ?? (ties = new List<string>());
                default: return null;
            }
        }

        public static int Max(HomeReadingSection section)
        {
            switch (section)
            {
                case HomeReadingSection.Past: return MaxPast;
                case HomeReadingSection.Present: return MaxPresent;
                case HomeReadingSection.Brought: return MaxBrought;
                case HomeReadingSection.Ties: return MaxTies;
                case HomeReadingSection.Threads: return MaxThreads;
                default: return 1;
            }
        }

        /// <summary>A deep copy, so a preview can be corrected without touching the saved reading.</summary>
        public HomeReading Copy()
        {
            var copy = JsonUtility.FromJson<HomeReading>(JsonUtility.ToJson(this)) ?? new HomeReading();
            copy.Normalize();
            return copy;
        }

        /// <summary>Trims every line, drops empty ones, cuts long ones at a word and caps every list.</summary>
        public void Normalize()
        {
            version = CurrentVersion;
            framing = framing ?? string.Empty;
            past = Clean(past, MaxPast);
            present = Clean(present, MaxPresent);
            brought = Clean(brought, MaxBrought);
            ties = Clean(ties, MaxTies);
            var keptThreads = new List<SheetThread>();
            if (threads != null)
            {
                foreach (var thread in threads)
                {
                    if (thread == null || keptThreads.Count >= MaxThreads)
                        continue;
                    var text = Cut(thread.text, MaxLineLength);
                    if (text.Length == 0)
                        continue;
                    keptThreads.Add(new SheetThread
                    {
                        text = text,
                        goodOutcome = Cut(thread.goodOutcome, MaxLineLength),
                        badOutcome = Cut(thread.badOutcome, MaxLineLength),
                    });
                }
            }

            threads = keptThreads;
            story = Cut(story, MaxStoryLength);
            personaHash = personaHash ?? string.Empty;
            readAtUtc = readAtUtc ?? string.Empty;
            readBy = readBy ?? string.Empty;
            var resolved = new List<int>();
            if (resolvedThreads != null)
            {
                foreach (var number in resolvedThreads)
                {
                    if (number >= 1 && number <= threads.Count && !resolved.Contains(number))
                        resolved.Add(number);
                }
            }

            resolvedThreads = resolved;
        }

        static List<string> Clean(List<string> lines, int max)
        {
            var kept = new List<string>();
            if (lines == null)
                return kept;
            foreach (var line in lines)
            {
                var text = Cut(line, MaxLineLength);
                if (text.Length > 0 && kept.Count < max && !kept.Contains(text))
                    kept.Add(text);
            }

            return kept;
        }

        /// <summary>One line: whitespace folded, quotes and list marks off the ends, cut at a word when too long.</summary>
        public static string Cut(string text, int max)
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;
            var sb = new StringBuilder(text.Length);
            var space = false;
            foreach (var c in text)
            {
                if (char.IsWhiteSpace(c) || char.IsControl(c))
                {
                    space = sb.Length > 0;
                    continue;
                }

                if (space)
                    sb.Append(' ');
                space = false;
                sb.Append(c);
            }

            var clean = sb.ToString().Trim().TrimStart('-', '*', '•').Trim().Trim('"').Trim();
            if (clean.Length <= max)
                return clean;
            var cut = clean.LastIndexOf(' ', max - 1);
            return (cut > max / 2 ? clean.Substring(0, cut) : clean.Substring(0, max)).TrimEnd(',', ';', ':', ' ') + "…";
        }

        /// <summary>
        /// Reads a reading out of a model reply. Prose, a code fence or a trailing comma around the JSON object is
        /// fine. Null when there is no object or nothing usable in it. The framing, hash, time, reader and privacy
        /// are left for the caller to set.
        /// </summary>
        public static HomeReading Parse(string modelReply)
        {
            var json = CharacterSheet.ExtractObject(modelReply);
            if (json == null)
                return null;
            HomeReading reading;
            try
            {
                reading = JsonUtility.FromJson<HomeReading>(json);
            }
            catch (Exception)
            {
                return null;
            }

            if (reading == null)
                return null;
            // Fields only code may set never come from the model.
            reading.framing = string.Empty;
            reading.personaHash = string.Empty;
            reading.readAtUtc = string.Empty;
            reading.readBy = string.Empty;
            reading.keepsLocal = false;
            reading.corrected = false;
            reading.resolvedThreads = new List<int>();
            reading.Normalize();
            return reading.HasText ? reading : null;
        }

        public string ToJson()
        {
            return JsonUtility.ToJson(this);
        }

        /// <summary>The Player.log line: counts and flags only, never her text.</summary>
        public static string LogLine(HomeReading reading)
        {
            if (reading == null || !reading.HasText)
                return "no reading";
            return string.Format(CultureInfo.InvariantCulture,
                "framing {0}, past {1}, present {2}, brought {3}, ties {4}, threads {5}, story {6} characters{7}{8}",
                reading.framing, reading.past.Count, reading.present.Count, reading.brought.Count, reading.ties.Count,
                reading.threads.Count, reading.story.Length, reading.keepsLocal ? ", local only" : string.Empty,
                reading.corrected ? ", corrected" : string.Empty);
        }
    }

    /// <summary>
    /// JUH-279 phase 2: the user's corrections to a move-in reading before it is saved, like Pisara's. An empty
    /// line removes it. A correction made in private mode or with the 18+ gate open makes the whole reading
    /// local-only (<see cref="HomeReading.keepsLocal"/>): what the user writes there never reaches the cloud.
    /// </summary>
    public static class HomeReadingCorrections
    {
        /// <summary>Sets line <paramref name="index"/> of a list section; an empty text removes it.</summary>
        public static bool SetLine(HomeReading reading, HomeReadingSection section, int index, string text, bool keepsLocalNow)
        {
            if (reading == null)
                return false;
            var clean = HomeReading.Cut(text, HomeReading.MaxLineLength);
            if (section == HomeReadingSection.Threads)
            {
                if (reading.threads == null || index < 0 || index >= reading.threads.Count)
                    return false;
                if (clean.Length == 0)
                    reading.threads.RemoveAt(index);
                else if (reading.threads[index].text == clean)
                    return false;
                else
                    reading.threads[index].text = clean;
                return Mark(reading, keepsLocalNow);
            }

            var lines = reading.Lines(section);
            if (lines == null || index < 0 || index >= lines.Count)
                return false;
            if (clean.Length == 0)
                lines.RemoveAt(index);
            else if (lines[index] == clean)
                return false;
            else
                lines[index] = clean;
            return Mark(reading, keepsLocalNow);
        }

        /// <summary>Adds a line at the end of a list section, up to its cap.</summary>
        public static bool AddLine(HomeReading reading, HomeReadingSection section, string text, bool keepsLocalNow)
        {
            if (reading == null)
                return false;
            var clean = HomeReading.Cut(text, HomeReading.MaxLineLength);
            if (clean.Length == 0)
                return false;
            if (section == HomeReadingSection.Threads)
            {
                if (reading.threads == null)
                    reading.threads = new List<SheetThread>();
                if (reading.threads.Count >= HomeReading.MaxThreads)
                    return false;
                reading.threads.Add(new SheetThread { text = clean });
                return Mark(reading, keepsLocalNow);
            }

            var lines = reading.Lines(section);
            if (lines == null || lines.Count >= HomeReading.Max(section) || lines.Contains(clean))
                return false;
            lines.Add(clean);
            return Mark(reading, keepsLocalNow);
        }

        public static bool SetStory(HomeReading reading, string text, bool keepsLocalNow)
        {
            if (reading == null)
                return false;
            var clean = HomeReading.Cut(text, HomeReading.MaxStoryLength);
            if (clean == (reading.story ?? string.Empty))
                return false;
            reading.story = clean;
            return Mark(reading, keepsLocalNow);
        }

        static bool Mark(HomeReading reading, bool keepsLocalNow)
        {
            reading.corrected = true;
            if (keepsLocalNow)
                reading.keepsLocal = true;
            return true;
        }
    }

    /// <summary>JUH-279 phase 2: how the reading reads in the "where you live" block. Code's labels, the reading's lines.</summary>
    public static class HomeReadingBlock
    {
        public const string PastLabel = "Your past:";
        public const string PresentLabel = "Your life here:";
        public const string BroughtLabel = "What you brought with you:";
        public const string TiesLabel = "Your old world:";
        public const string ThreadsLabel = "Going on here:";

        /// <summary>The lines for the block, in order; empty without a reading.</summary>
        public static List<string> Lines(HomeReading reading)
        {
            var lines = new List<string>();
            if (reading == null || !reading.HasText)
                return lines;
            Add(lines, PastLabel, reading.past);
            Add(lines, PresentLabel, reading.present);
            Add(lines, BroughtLabel, reading.brought);
            Add(lines, TiesLabel, reading.ties);
            if (reading.threads != null && reading.threads.Count > 0)
            {
                var texts = new List<string>();
                for (var i = 0; i < reading.threads.Count; i++)
                {
                    // JUH-279 phase 3: a thread that already turned out isn't "going on" any more.
                    var thread = reading.threads[i];
                    if (thread != null && !string.IsNullOrWhiteSpace(thread.text) && reading.ThreadOpen(i + 1))
                        texts.Add(Sentence(thread.text));
                }

                if (texts.Count > 0)
                    lines.Add(ThreadsLabel + " " + string.Join(" ", texts));
            }

            return lines;
        }

        static void Add(List<string> lines, string label, List<string> items)
        {
            if (items == null || items.Count == 0)
                return;
            var texts = new List<string>();
            foreach (var item in items)
            {
                if (!string.IsNullOrWhiteSpace(item))
                    texts.Add(Sentence(item));
            }

            if (texts.Count > 0)
                lines.Add(label + " " + string.Join(" ", texts));
        }

        /// <summary>The line as a sentence: a full stop added when it has no end mark.</summary>
        static string Sentence(string text)
        {
            var t = text.Trim();
            if (t.Length == 0)
                return t;
            var last = t[t.Length - 1];
            return last == '.' || last == '!' || last == '?' || last == '…' || last == '"' ? t : t + ".";
        }
    }

    /// <summary>
    /// JUH-279 phase 2: the words of the move-in reading request. Everything about the home comes from the
    /// pack (its name, where lines, rhythm and the framing's words), so the engine never names a home. Built
    /// gate-closed: the reading is not 18+ and never asks for 18+ content.
    /// </summary>
    public static class HomeReadingPrompt
    {
        public const int MaxBackstoryFacts = 8;
        public const int MaxDescriptionLength = 6000;

        public const string Template =
            "{\n" +
            "  \"past\": [\"\", \"\", \"\"],\n" +
            "  \"present\": [\"\", \"\", \"\", \"\"],\n" +
            "  \"brought\": [\"\", \"\"],\n" +
            "  \"ties\": [\"\", \"\"],\n" +
            "  \"threads\": [ { \"text\": \"\", \"goodOutcome\": \"\", \"badOutcome\": \"\" } ],\n" +
            "  \"story\": \"\"\n" +
            "}";

        public static string System()
        {
            return "You help a companion character start living in a new home with the user. You read who she is and " +
                   "the new home, and write how her life looks now. She stays exactly who she is: the same name, " +
                   "personality, temperament, voice and history. Only where and how she lives changes.\n" +
                   "Reply with only this JSON object, filled in:\n" + Template + "\n" +
                   "Rules:\n" +
                   "- Write every line to her, in the second person (\"You ...\"), as one short plain sentence.\n" +
                   "- past: 3 or 4 lines about the places and life in her description, as her past or her other home, the way \"How she comes to live here\" says. Name the real places from her description.\n" +
                   "- present: 3 to 5 lines about her everyday life in the new home now: her routines, what she does during the day and how she fits into the home's days. Use only the home details given; invent no new rooms or buildings.\n" +
                   "- brought: 2 or 3 things or habits she brought from her own world, taken from her description.\n" +
                   "- ties: 1 to 3 ways she stays connected to her old world, such as letters, calls, visits or someone she misses.\n" +
                   "- threads: 1 or 2 small things she is in the middle of in the new home, each with one line for how it could go well and one for how it could go badly. Ordinary life, not drama.\n" +
                   "- story: 3 to 5 sentences, to her, about how her life in this home began, told as her own memory. It follows \"How she comes to live here\".\n" +
                   "- Call the user \"the user\". Never write the user's words, thoughts or feelings.\n" +
                   "- No headings, lists or line breaks inside the strings.";
        }

        /// <summary>The user message: who she is, the home in the pack's words, and the framing.</summary>
        public static string Input(string name, string description, CharacterSheet sheet, HomePack pack, string framingId)
        {
            var sb = new StringBuilder();
            sb.Append("Her name: ").Append(string.IsNullOrWhiteSpace(name) ? "her" : name.Trim()).Append('\n');
            var text = (description ?? string.Empty).Trim();
            if (text.Length > MaxDescriptionLength)
                text = text.Substring(0, MaxDescriptionLength);
            sb.Append("Her description:\n").Append(text).Append("\n\n");

            var facts = Facts(sheet);
            if (facts.Count > 0)
            {
                sb.Append("Her life so far:\n");
                foreach (var fact in facts)
                    sb.Append("- ").Append(fact).Append('\n');
                sb.Append('\n');
            }

            if (pack != null)
            {
                sb.Append("The new home: ").Append(pack.Name).Append('\n');
                foreach (var line in pack.Manifest.where ?? new string[0])
                {
                    if (!string.IsNullOrWhiteSpace(line))
                        sb.Append(line.Trim()).Append('\n');
                }

                var rhythm = pack.Manifest.rhythm ?? new HomeRhythmLine[0];
                if (rhythm.Length > 0)
                {
                    sb.Append("Its days:\n");
                    foreach (var line in rhythm)
                    {
                        if (line != null && !string.IsNullOrWhiteSpace(line.text))
                            sb.Append("- ").Append(line.text.Trim()).Append('\n');
                    }
                }

                var framing = pack.Framing(framingId);
                if (framing != null)
                {
                    sb.Append("\nHow she comes to live here: ").Append(framing.label.Trim()).Append(". ")
                        .Append(framing.description.Trim()).Append('\n');
                }
            }

            sb.Append('\n').Append("Write the JSON now.");
            return sb.ToString();
        }

        /// <summary>Her backstory facts from the Pisara sheet, so her past here matches the life she already has.</summary>
        static List<string> Facts(CharacterSheet sheet)
        {
            var facts = new List<string>();
            if (sheet == null || sheet.world == null || sheet.world.backstory == null)
                return facts;
            foreach (var fact in sheet.world.backstory)
            {
                if (!string.IsNullOrWhiteSpace(fact) && facts.Count < MaxBackstoryFacts)
                    facts.Add(fact.Trim());
            }

            return facts;
        }
    }
}
