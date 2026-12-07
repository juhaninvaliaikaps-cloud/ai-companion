using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace AICompanion.Core
{
    /// <summary>
    /// JUH-246: the per-persona memory of shown clash lines. The cooldown is 17 messages per
    /// pair (within the approved 15–20) and the discovered ids survive a restart in UserPrefs.
    /// </summary>
    public static class TemperamentClashHistory
    {
        public const int CooldownMessages = 17;
        const string KeyPrefix = "happi.temperament.clash.";

        [Serializable]
        public sealed class File
        {
            public int turn;
            public string[] discovered;
            public string[] ids;
            public int[] last;
        }

        sealed class State
        {
            public int Turn;
            public readonly List<string> Discovered = new List<string>();
            public readonly Dictionary<string, int> Last = new Dictionary<string, int>(StringComparer.Ordinal);
        }

        static readonly Dictionary<string, State> Cache = new Dictionary<string, State>(StringComparer.Ordinal);

        public static int NextTurn(string personaId)
        {
            var state = Load(personaId);
            state.Turn++;
            Save(personaId, state);
            return state.Turn;
        }

        public static bool CanShow(string personaId, string clashId, int turn)
        {
            if (string.IsNullOrEmpty(clashId))
                return false;
            var state = Load(personaId);
            if (!state.Last.TryGetValue(clashId, out var last))
                return true;
            return turn - last >= CooldownMessages;
        }

        public static void MarkShown(string personaId, string clashId, int turn)
        {
            if (string.IsNullOrEmpty(clashId))
                return;
            var state = Load(personaId);
            state.Last[clashId] = turn;
            if (TemperamentClashes.CountsAsDiscovery(clashId) && !state.Discovered.Contains(clashId))
                state.Discovered.Add(clashId);
            Save(personaId, state);
        }

        /// <summary>Discovered clash ids, oldest first.</summary>
        public static IReadOnlyList<string> Discovered(string personaId)
        {
            return new List<string>(Load(personaId).Discovered);
        }

        /// <summary>Test seam; production never calls this.</summary>
        public static void ClearForTests()
        {
            foreach (var key in Cache.Keys)
                UserPrefs.DeleteKey(KeyPrefix + key);
            Cache.Clear();
        }

        static State Load(string personaId)
        {
            var key = Key(personaId);
            State state;
            if (Cache.TryGetValue(key, out state))
                return state;
            state = new State();
            var json = UserPrefs.GetString(KeyPrefix + key, string.Empty);
            if (!string.IsNullOrEmpty(json))
            {
                try
                {
                    var file = JsonUtility.FromJson<File>(json);
                    if (file != null)
                    {
                        state.Turn = Math.Max(0, file.turn);
                        if (file.discovered != null)
                        {
                            for (var i = 0; i < file.discovered.Length; i++)
                            {
                                if (!string.IsNullOrEmpty(file.discovered[i]) && !state.Discovered.Contains(file.discovered[i]))
                                    state.Discovered.Add(file.discovered[i]);
                            }
                        }

                        if (file.ids != null && file.last != null)
                        {
                            var count = Math.Min(file.ids.Length, file.last.Length);
                            for (var i = 0; i < count; i++)
                            {
                                if (!string.IsNullOrEmpty(file.ids[i]))
                                    state.Last[file.ids[i]] = file.last[i];
                            }
                        }
                    }
                }
                catch (ArgumentException)
                {
                }
            }

            Cache[key] = state;
            return state;
        }

        static void Save(string personaId, State state)
        {
            var ids = new List<string>(state.Last.Keys);
            var last = new int[ids.Count];
            for (var i = 0; i < ids.Count; i++)
                last[i] = state.Last[ids[i]];
            var file = new File
            {
                turn = state.Turn,
                discovered = state.Discovered.ToArray(),
                ids = ids.ToArray(),
                last = last,
            };
            UserPrefs.SetString(KeyPrefix + Key(personaId), JsonUtility.ToJson(file));
            UserPrefs.Save();
        }

        static string Key(string personaId)
        {
            var value = string.IsNullOrWhiteSpace(personaId) ? "happi" : personaId.Trim().ToLowerInvariant();
            var safe = new System.Text.StringBuilder(value.Length);
            for (var i = 0; i < value.Length && safe.Length < 60; i++)
            {
                var c = value[i];
                safe.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
            }

            return safe.Length == 0 ? "happi" : safe.ToString();
        }
    }

    /// <summary>
    /// JUH-246: one allowed clash for this turn. The caller increments the persona's turn once,
    /// then asks for a clash that is not cooling down.
    /// </summary>
    public static class TemperamentClashTurn
    {
        public static TemperamentClash Choose(TemperamentAxes axes, string personaId, int turn)
        {
            var active = TemperamentClashes.Active(axes);
            for (var i = 0; i < active.Count; i++)
            {
                if (TemperamentClashHistory.CanShow(personaId, active[i].Id, turn))
                    return active[i];
            }

            return null;
        }

        public static string Instruction(string clashId)
        {
            if (string.IsNullOrWhiteSpace(clashId))
                return string.Empty;
            return "If you let this temperament clash show, wrap only that one sentence in "
                + "[[clash:" + clashId.Trim() + "]]...[[/clash]]; otherwise use no marker.";
        }
    }

    /// <summary>
    /// JUH-246: strips the optional gold-line marker and returns the phrase and the code-written
    /// hover text. No valid marker means no gold, never a guess.
    /// </summary>
    public static class TemperamentClashMarkup
    {
        public const string Open = "[[clash:";
        public const string Close = "[[/clash]]";

        const string Keyword = "clash";

        // An id longer than this, or one that crosses a bracket or a line break, is not a header.
        const int MaxHeader = 64;

        // A clash can wrap a full sentence, which is often longer than a memory phrase.
        const int MaxClashPhraseLength = 600;

        // How far past a well-formed header the close tag may be and still make a gold line.
        const int PhraseWindow = MaxClashPhraseLength + 16;

        /// <summary>
        /// Removes every clash marker fragment and returns the first well-formed, approved
        /// marker as the gold link. Missing, repeated, unclosed or malformed markers never
        /// survive in the visible text. Malformed markers (single brackets, a missing bracket,
        /// spaces inside, any letter case) are removed and never become gold.
        /// </summary>
        public static string Strip(string text, out ChatMemoryLink link)
        {
            return Strip(text, true, out link);
        }

        /// <summary>
        /// With <paramref name="final"/> false the text may still grow: the result stops at the
        /// first spot that could still become a marker, so a streamed prefix never shows a
        /// fragment and never has to be taken back.
        /// </summary>
        internal static string Strip(string text, bool final, out ChatMemoryLink link)
        {
            link = null;
            var body = text ?? string.Empty;
            if (body.IndexOf('[') < 0 && body.IndexOf('/') < 0)
                return body;
            if (final && body.IndexOf(Keyword, StringComparison.OrdinalIgnoreCase) < 0)
                return body;

            var visible = new StringBuilder(body.Length);
            var i = 0;
            while (i < body.Length)
            {
                if (Starts(body, i, Open))
                {
                    var result = WellFormed(body, i, final, visible, ref link, out var next);
                    if (result == Marker.Stop)
                        break;
                    if (result == Marker.Done)
                    {
                        i = next;
                        continue;
                    }
                }

                if (Starts(body, i, Close))
                {
                    i += Close.Length;
                    continue;
                }

                var c = body[i];
                if (c == '[' || c == '/')
                {
                    var length = MalformedLength(body, i, final, out var partial, out var named);
                    if (length > 0)
                    {
                        if (partial && !final)
                            break;
                        if (!partial || named)
                        {
                            i += length;
                            if (visible.Length == 0 || IsSpace(visible[visible.Length - 1]))
                            {
                                while (i < body.Length && IsSpace(body[i]))
                                    i++;
                            }

                            continue;
                        }
                    }
                }

                visible.Append(c);
                i++;
            }

            return visible.ToString();
        }

        enum Marker
        {
            NotWellFormed,
            Done,
            Stop,
        }

        /// <summary>
        /// A well-formed <c>[[clash:id]]phrase[[/clash]]</c> at <paramref name="i"/>. Only this
        /// exact form can be gold. A header whose close tag is missing, too far away, or comes
        /// after a broken marker is removed and its words are kept, with no gold.
        /// </summary>
        static Marker WellFormed(string body, int i, bool final, StringBuilder visible,
            ref ChatMemoryLink link, out int next)
        {
            next = i;
            var idStart = i + Open.Length;
            var headerEnd = body.IndexOf("]]", idStart, StringComparison.Ordinal);
            if (headerEnd < 0 || headerEnd - idStart > MaxHeader)
                return Marker.NotWellFormed;
            for (var k = idStart; k < headerEnd; k++)
            {
                if (IsHeaderStop(body[k]))
                    return Marker.NotWellFormed;
            }

            var phraseStart = headerEnd + 2;
            var phraseEnd = -1;
            var limit = Math.Min(body.Length, phraseStart + PhraseWindow);
            var j = phraseStart;
            for (; j < limit; j++)
            {
                if (Starts(body, j, Close))
                {
                    phraseEnd = j;
                    break;
                }

                var c = body[j];
                if (c == '\r' || c == '\n')
                    break;
                if (c != '[' && c != '/')
                    continue;
                var length = MalformedLength(body, j, final, out var partial, out var named);
                if (length == 0)
                    continue;
                if (partial && !final)
                    return Marker.Stop;
                if (!partial || named)
                    break;
            }

            if (phraseEnd < 0)
            {
                // Still streaming and the close tag may yet arrive within the window.
                if (!final && j >= body.Length && j < phraseStart + PhraseWindow)
                    return Marker.Stop;

                // Missing close tag: remove the header and keep the words, no gold.
                next = phraseStart;
                return Marker.Done;
            }

            var phrase = body.Substring(phraseStart, phraseEnd - phraseStart).Trim();
            visible.Append(phrase);
            if (link == null)
            {
                var clash = TemperamentClashes.ById(body.Substring(idStart, headerEnd - idStart).Trim());
                if (clash != null && phrase.Length > 0 && phrase.Length <= MaxClashPhraseLength
                    && phrase.IndexOfAny(BadPhrase) < 0)
                {
                    link = new ChatMemoryLink
                    {
                        clash = true,
                        clashId = clash.Id,
                        hover = clash.Hover,
                        phrase = phrase,
                    };
                }
            }

            next = phraseEnd + Close.Length;
            return Marker.Done;
        }

        /// <summary>
        /// Length of a malformed clash marker starting at <paramref name="i"/>, or 0. Matches,
        /// ignoring case and spaces inside: <c>[/clash]</c>, <c>[[/clash]</c>, <c>[[ /clash]]</c>,
        /// a bare <c>/clash]</c>, <c>[clash]</c>, <c>[clash:id]</c> and an unclosed
        /// <c>[clash:id</c>. <paramref name="partial"/> means the text ended while the marker
        /// could still grow (a finished reply, <paramref name="final"/>, ends an open header there);
        /// <paramref name="named"/> means the whole word "clash" was seen.
        /// </summary>
        internal static int MalformedLength(string s, int i, bool final, out bool partial, out bool named)
        {
            partial = false;
            named = false;
            var n = s.Length;
            if (i >= n)
                return 0;

            var p = i;
            var bracket = false;
            if (s[p] == '[')
            {
                bracket = true;
                p++;
                if (p < n && s[p] == '[')
                    p++;
                p = SkipSpaces(s, p);
                if (p >= n)
                    return Partial(n, i, out partial);
            }

            var close = false;
            if (s[p] == '/')
            {
                close = true;
                p = SkipSpaces(s, p + 1);
                if (p >= n)
                    return Partial(n, i, out partial);
            }
            else if (!bracket)
            {
                return 0;
            }

            for (var k = 0; k < Keyword.Length; k++, p++)
            {
                if (p >= n)
                    return Partial(n, i, out partial);
                if (char.ToLowerInvariant(s[p]) != Keyword[k])
                    return 0;
            }

            named = true;
            if (p < n && char.IsLetterOrDigit(s[p]))
                return 0;
            p = SkipSpaces(s, p);

            if (close)
            {
                var closers = SkipClosers(s, ref p);
                if (closers == 0 && !bracket)
                {
                    // A bare "/clash" needs its "]" to count.
                    if (p >= n)
                        return Partial(n, i, out partial);
                    return 0;
                }

                partial = p >= n && closers < 2;
                return p - i;
            }

            if (p >= n)
                return Partial(n, i, out partial);
            if (s[p] == ']')
            {
                var closers = SkipClosers(s, ref p);
                partial = p >= n && closers < 2;
                return p - i;
            }

            if (s[p] != ':')
                return 0;

            var afterColon = p + 1;
            var q = afterColon;
            while (q < n && q - afterColon < MaxHeader && !IsHeaderStop(s[q]))
                q++;
            if (q < n && s[q] == ']')
            {
                var closers = SkipClosers(s, ref q);
                partial = q >= n && closers < 2;
                return q - i;
            }

            if (!final && q >= n && q - afterColon < MaxHeader)
                return Partial(n, i, out partial);

            // Unclosed header: drop "[clash:" and an id-like run (approved ids contain '-').
            var r = SkipSpaces(s, afterColon);
            var start = r;
            var dash = false;
            while (r < n && (char.IsLetterOrDigit(s[r]) || s[r] == '-' || s[r] == '_'))
            {
                if (s[r] == '-')
                    dash = true;
                r++;
            }

            return (dash && r > start ? r : afterColon) - i;
        }

        static int Partial(int n, int i, out bool partial)
        {
            partial = true;
            return n - i;
        }

        static int SkipClosers(string s, ref int p)
        {
            var count = 0;
            while (count < 2 && p < s.Length && s[p] == ']')
            {
                count++;
                p++;
            }

            return count;
        }

        static int SkipSpaces(string s, int p)
        {
            while (p < s.Length && IsSpace(s[p]))
                p++;
            return p;
        }

        static bool IsSpace(char c)
        {
            return c == ' ' || c == '\t';
        }

        static bool IsHeaderStop(char c)
        {
            return c == '[' || c == ']' || c == '\r' || c == '\n';
        }

        static readonly char[] BadPhrase = { '\r', '\n', '<', '>', '[', ']' };

        static bool Starts(string text, int index, string value)
        {
            return index + value.Length <= text.Length &&
                string.CompareOrdinal(text, index, value, 0, value.Length) == 0;
        }
    }

    /// <summary>
    /// JUH-246: keeps partial clash markers out of streaming chat and speech. A suffix that can
    /// still grow into a marker, well-formed or malformed, is held back; complete markers are
    /// removed immediately.
    /// </summary>
    public sealed class TemperamentClashStreamFilter
    {
        string _raw = string.Empty;
        string _shown = string.Empty;

        public ChatMemoryLink Link { get; private set; }

        public string Push(string piece)
        {
            if (!string.IsNullOrEmpty(piece))
                _raw += piece;

            var visible = TemperamentClashMarkup.Strip(_raw, false, out var link);
            if (link != null)
                Link = link;
            return TakeNew(visible);
        }

        public string Flush()
        {
            var visible = TemperamentClashMarkup.Strip(_raw, true, out var link);
            if (link != null)
                Link = link;
            return TakeNew(visible);
        }

        string TakeNew(string visible)
        {
            if (visible.StartsWith(_shown, StringComparison.Ordinal))
            {
                var delta = visible.Substring(_shown.Length);
                _shown = visible;
                return delta;
            }

            _shown = visible;
            return string.Empty;
        }
    }
}
