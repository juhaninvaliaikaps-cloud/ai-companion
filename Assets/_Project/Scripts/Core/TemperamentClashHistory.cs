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

        /// <summary>
        /// Removes every clash marker fragment and returns the first well-formed, approved
        /// marker as the gold link. Missing, repeated, unclosed or malformed markers never
        /// survive in the visible text.
        /// </summary>
        public static string Strip(string text, out ChatMemoryLink link)
        {
            link = null;
            var body = text ?? string.Empty;
            if (body.IndexOf(Open, StringComparison.Ordinal) < 0 &&
                body.IndexOf(Close, StringComparison.Ordinal) < 0)
                return body;

            var visible = new StringBuilder(body.Length);
            var i = 0;
            while (i < body.Length)
            {
                if (Starts(body, i, Open))
                {
                    var idStart = i + Open.Length;
                    var headerEnd = body.IndexOf("]]", idStart, StringComparison.Ordinal);
                    if (headerEnd < 0)
                    {
                        // An unclosed header is removed, and there is no gold.
                        break;
                    }

                    var id = body.Substring(idStart, headerEnd - idStart).Trim();
                    var phraseStart = headerEnd + 2;
                    var phraseEnd = body.IndexOf(Close, phraseStart, StringComparison.Ordinal);
                    if (phraseEnd < 0)
                    {
                        // Missing close tag: remove the header and keep the words, no gold.
                        visible.Append(body.Substring(phraseStart));
                        break;
                    }

                    var phrase = body.Substring(phraseStart, phraseEnd - phraseStart).Trim();
                    visible.Append(phrase);
                    if (link == null)
                    {
                        var clash = TemperamentClashes.ById(id);
                        if (clash != null && phrase.Length > 0 && phrase.Length <= ChatMemoryLink.MaxPhraseLength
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

                    i = phraseEnd + Close.Length;
                    continue;
                }

                if (Starts(body, i, Close))
                {
                    i += Close.Length;
                    continue;
                }

                visible.Append(body[i]);
                i++;
            }

            return visible.ToString();
        }

        static readonly char[] BadPhrase = { '\r', '\n', '<', '>' };

        static bool Starts(string text, int index, string value)
        {
            return index + value.Length <= text.Length &&
                string.CompareOrdinal(text, index, value, 0, value.Length) == 0;
        }
    }

    /// <summary>
    /// JUH-246: keeps partial clash markers out of streaming chat and speech. A suffix that can
    /// still grow into a marker is held back; complete markers are removed immediately.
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

            var hold = PendingStart(_raw);
            var ready = hold >= 0 ? _raw.Substring(0, hold) : _raw;
            var visible = TemperamentClashMarkup.Strip(ready, out var link);
            if (link != null)
                Link = link;
            return TakeNew(visible);
        }

        public string Flush()
        {
            var visible = TemperamentClashMarkup.Strip(_raw, out var link);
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

        static int PendingStart(string text)
        {
            var start = text.LastIndexOf("[[", StringComparison.Ordinal);
            if (start < 0)
                return -1;
            var tail = text.Substring(start);
            if (tail.Length < TemperamentClashMarkup.Open.Length &&
                TemperamentClashMarkup.Open.StartsWith(tail, StringComparison.Ordinal))
                return start;
            if (tail.Length < TemperamentClashMarkup.Close.Length &&
                TemperamentClashMarkup.Close.StartsWith(tail, StringComparison.Ordinal))
                return start;
            if (Starts(tail, TemperamentClashMarkup.Open))
            {
                var headerEnd = tail.IndexOf("]]", TemperamentClashMarkup.Open.Length, StringComparison.Ordinal);
                if (headerEnd < 0)
                    return start;
                return tail.IndexOf(TemperamentClashMarkup.Close, headerEnd + 2, StringComparison.Ordinal) < 0
                    ? start
                    : -1;
            }

            return -1;
        }

        static bool Starts(string text, string value)
        {
            return text.Length >= value.Length &&
                string.CompareOrdinal(text, 0, value, 0, value.Length) == 0;
        }
    }
}
