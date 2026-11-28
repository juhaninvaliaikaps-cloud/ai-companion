using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace AICompanion.Core
{
    [Serializable]
    public sealed class ChatMemoryLink
    {
        public string store;
        public string id;
        public bool timeline;
        public bool privateEntry;
        public string phrase;

        /// <summary>JUH-246: a gold temperament-clash line, not a recalled memory.</summary>
        public bool clash;
        public string clashId;
        public string hover;

        public const int MaxPhraseLength = 80;

        public static int UniquePosition(string text, string phrase)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrWhiteSpace(phrase) ||
                phrase.Length > MaxPhraseLength || phrase.IndexOfAny(InvalidPhraseCharacters) >= 0)
                return -1;

            var position = text.IndexOf(phrase, StringComparison.Ordinal);
            if (position < 0 || text.IndexOf(phrase, position + 1, StringComparison.Ordinal) >= 0)
                return -1;
            var end = position + phrase.Length;
            if ((position > 0 && char.IsLetterOrDigit(text[position - 1]) && char.IsLetterOrDigit(phrase[0])) ||
                (end < text.Length && char.IsLetterOrDigit(text[end]) && char.IsLetterOrDigit(phrase[phrase.Length - 1])))
                return -1;
            return position;
        }

        static readonly char[] InvalidPhraseCharacters = { '\r', '\n', '<', '>' };
    }

    // Source text is scoped to one request. Only the target and the displayed phrase are saved.
    public sealed class ChatMemorySources
    {
        static readonly Regex Words = new Regex(@"[\p{L}\p{Nd}]+", RegexOptions.CultureInvariant);
        static readonly HashSet<string> Common = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "about", "after", "again", "also", "because", "been", "before", "could", "earlier", "from",
            "have", "here", "just", "like", "really", "remember", "said", "some", "that", "them", "then",
            "there", "these", "they", "thing", "this", "told", "user", "want", "were", "what", "when",
            "where", "with", "would", "your"
        };
        static readonly HashSet<string> GenericRecallWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "always", "definitely", "friday", "maybe", "monday", "month", "morning", "next", "night", "okay",
            "right", "saturday", "something", "still", "sunday", "sure", "thursday", "time", "today",
            "together", "tomorrow", "tonight", "tuesday", "wednesday", "week", "weekend", "yesterday",
            "ensi", "lauantai", "maanantai", "perjantai", "sunnuntai", "tiistai", "torstai", "keskiviikko"
        };
        readonly List<(ChatMemoryLink Target, string Text, bool SavedThisSession)> _items = new List<(ChatMemoryLink, string, bool)>();
        readonly string _store;

        public ChatMemorySources(string store) => _store = store;
        public int Count => _items.Count;
        public static bool TraceEnabled { get; } = Array.IndexOf(Environment.GetCommandLineArgs(), "--trace-memory-links") >= 0;

        static string TraceId(string id)
        {
            using var sha = System.Security.Cryptography.SHA256.Create();
            var digest = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(id));
            return BitConverter.ToString(digest, 0, 8).Replace("-", "");
        }

        public string Add(string id, string text, bool timeline, bool privateEntry)
            => Add(id, text, timeline, privateEntry, false);

        /// <param name="savedThisSession">The entry was saved or changed since the app started, so it may
        /// hold what the user said in this chat. Only such entries are checked against the user's words.</param>
        public string Add(string id, string text, bool timeline, bool privateEntry, bool savedThisSession)
        {
            if (string.IsNullOrEmpty(_store) || string.IsNullOrEmpty(id) || string.IsNullOrWhiteSpace(text))
                return string.Empty;
            _items.Add((new ChatMemoryLink { store = _store, id = id, timeline = timeline, privateEntry = privateEntry }, text, savedThisSession));
            return "[r" + _items.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + "] ";
        }

        /// <summary>This turn's alias number for a saved link's entry, or 0 when it was not offered.</summary>
        public int AliasOf(ChatMemoryLink link)
        {
            if (link == null)
                return 0;
            for (var i = 0; i < _items.Count; i++)
            {
                var target = _items[i].Target;
                if (target.id == link.id && target.timeline == link.timeline && target.store == link.store)
                    return i + 1;
            }
            return 0;
        }

        static ChatMemoryLink CreateLink(ChatMemoryLink target, string phrase)
        {
            return new ChatMemoryLink
            {
                store = target.store, id = target.id, timeline = target.timeline,
                privateEntry = target.privateEntry, phrase = phrase
            };
        }

        /// <summary>
        /// JUH-221: links for inline [[mem:rN]]phrase[[/mem]] citations. A span counts only when its
        /// phrase is unique in the reply and holds a distinctive word that the cited entry has and
        /// that no other offered entry matches as well. For an entry saved this session, the word
        /// must also not come from the user's messages in this session: that is hearing, not recall.
        /// </summary>
        public ChatMemoryLink[] Verify(string reply, IReadOnlyList<MemoryCiteSpan> spans,
            IReadOnlyList<string> userTexts, Action<string> trace)
        {
            if (trace != null)
            {
                for (var i = 0; i < _items.Count; i++)
                {
                    var target = _items[i].Target;
                    trace($"offered r{i + 1}, {(target.timeline ? "timeline" : "fact")}{(_items[i].SavedThisSession ? ", saved this session" : "")}, token {TraceId(target.id)}");
                }
            }
            if (spans == null || spans.Count == 0)
            {
                trace?.Invoke("inline: no citation span");
                return null;
            }
            var spoken = new HashSet<string>(StringComparer.Ordinal);
            if (userTexts != null)
                foreach (var text in userTexts)
                    AddStems(text, spoken);
            var links = new List<ChatMemoryLink>();
            for (var s = 0; s < spans.Count && links.Count < 2; s++)
            {
                var span = spans[s];
                var slot = "inline span " + (s + 1);
                if (span.Alias < 1 || span.Alias > _items.Count)
                {
                    trace?.Invoke(slot + ": alias invalid for this turn");
                    continue;
                }
                var phrase = span.Phrase == null ? string.Empty : span.Phrase.Trim();
                if (ChatMemoryLink.UniquePosition(reply, phrase) < 0)
                {
                    trace?.Invoke($"{slot} r{span.Alias}: phrase empty, too long or repeated");
                    continue;
                }
                var cited = Stems(_items[span.Alias - 1].Text);
                var savedThisSession = _items[span.Alias - 1].SavedThisSession;
                var details = new List<string>();
                var heard = 0;
                foreach (Match match in Words.Matches(phrase))
                {
                    var stem = Stem(match.Value);
                    if (stem == null || !cited.Contains(stem))
                        continue;
                    if (savedThisSession && spoken.Contains(stem))
                        heard++;
                    else if (!details.Contains(stem))
                        details.Add(stem);
                }
                if (details.Count == 0)
                {
                    trace?.Invoke($"{slot} r{span.Alias}: rejected, " + (heard > 0 ? "shared detail was said by the user this session" : "no shared distinctive detail"));
                    continue;
                }
                var score = details.Count;
                var rival = 0;
                for (var i = 0; i < _items.Count; i++)
                {
                    if (i == span.Alias - 1)
                        continue;
                    var other = Stems(_items[i].Text);
                    var count = 0;
                    foreach (var detail in details)
                        if (other.Contains(detail))
                            count++;
                    if (count >= score)
                    {
                        rival = i + 1;
                        break;
                    }
                }
                if (rival > 0)
                {
                    trace?.Invoke($"{slot} r{span.Alias}: rejected, ambiguous with r{rival}");
                    continue;
                }
                var target = _items[span.Alias - 1].Target;
                var duplicate = false;
                foreach (var link in links)
                    duplicate |= link.id == target.id && link.timeline == target.timeline;
                if (duplicate)
                {
                    trace?.Invoke($"{slot} r{span.Alias}: same entry already linked");
                    continue;
                }
                trace?.Invoke($"{slot} r{span.Alias}: accepted, {details.Count} detail word(s)");
                links.Add(CreateLink(target, phrase));
            }
            return links.Count == 0 ? null : links.ToArray();
        }

        static HashSet<string> Stems(string text)
        {
            var stems = new HashSet<string>(StringComparer.Ordinal);
            AddStems(text, stems);
            return stems;
        }

        static void AddStems(string text, HashSet<string> stems)
        {
            if (string.IsNullOrEmpty(text))
                return;
            foreach (Match match in Words.Matches(text))
            {
                var stem = Stem(match.Value);
                if (stem != null)
                    stems.Add(stem);
            }
        }

        // A distinctive word, lower case, with a plural "s" removed; null for short or generic words.
        static string Stem(string word)
        {
            if (word.Length < 4 || Common.Contains(word) || GenericRecallWords.Contains(word))
                return null;
            var lower = word.ToLowerInvariant();
            return lower.Length > 4 && lower[lower.Length - 1] == 's' && lower[lower.Length - 2] != 's'
                ? lower.Substring(0, lower.Length - 1)
                : lower;
        }
    }
}
