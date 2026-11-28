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
        readonly List<(ChatMemoryLink Target, string Text)> _items = new List<(ChatMemoryLink, string)>();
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
        {
            if (string.IsNullOrEmpty(_store) || string.IsNullOrEmpty(id) || string.IsNullOrWhiteSpace(text))
                return string.Empty;
            _items.Add((new ChatMemoryLink { store = _store, id = id, timeline = timeline, privateEntry = privateEntry }, text));
            return "[r" + _items.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + "] ";
        }

        public ChatMemoryLink[] Verify(string reply, string first, string second)
            => Verify(reply, first, second, null);

        public ChatMemoryLink[] Verify(string reply, string first, string second, string userText)
            => Verify(reply, first, second, userText, null);

        public ChatMemoryLink[] Verify(string reply, string first, string second, string userText, Action<string> trace)
        {
            if (trace != null)
            {
                for (var i = 0; i < _items.Count; i++)
                {
                    var target = _items[i].Target;
                    trace($"offered r{i + 1}, {(target.timeline ? "timeline" : "fact")}, token {TraceId(target.id)}");
                }
            }
            if (string.IsNullOrWhiteSpace(reply))
            {
                trace?.Invoke("empty reply");
                return null;
            }
            var a = VerifyOne(reply, first, "first", trace);
            var b = VerifyOne(reply, second, "second", trace);
            if (a == null)
                return b == null ? FindUnmarkedLink(reply, userText, trace) : new[] { b };
            if (b == null || (a.id == b.id && a.timeline == b.timeline))
                return new[] { a };
            var aStart = ChatMemoryLink.UniquePosition(reply, a.phrase);
            var bStart = ChatMemoryLink.UniquePosition(reply, b.phrase);
            if (aStart < bStart + b.phrase.Length && bStart < aStart + a.phrase.Length)
                return new[] { a };
            return new[] { a, b };
        }

        ChatMemoryLink VerifyOne(string reply, string marker, string slot, Action<string> trace)
        {
            if (string.IsNullOrEmpty(marker))
            {
                trace?.Invoke(slot + " marker absent");
                return null;
            }
            if (marker[0] != 'r' || marker.Length > ChatMemoryLink.MaxPhraseLength + 5)
            {
                trace?.Invoke(slot + " marker syntax or length rejected");
                return null;
            }
            var split = marker.IndexOf('|');
            if (split < 2 || !int.TryParse(marker.Substring(1, split - 1),
                System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var index)
                || index < 1 || index > _items.Count)
            {
                trace?.Invoke(slot + " marker alias invalid for this turn");
                return null;
            }
            var phrase = marker.Substring(split + 1).Trim();
            var source = _items[index - 1];
            var inReply = ChatMemoryLink.UniquePosition(reply, phrase) >= 0;
            var inSource = inReply && SharesDetail(source.Text, phrase);
            if (!inSource)
            {
                phrase = FindSharedPhrase(reply, source.Text, null);
                trace?.Invoke($"{slot} marker r{index}: {(inReply ? "no grounded detail" : "phrase absent, invalid or repeated")}, recovery {(phrase == null ? "failed" : "accepted")}");
            }
            else
                trace?.Invoke($"{slot} marker r{index} accepted");
            return phrase == null ? null : CreateLink(source.Target, phrase);
        }

        ChatMemoryLink[] FindUnmarkedLink(string reply, string userText, Action<string> trace)
        {
            ChatMemoryLink match = null;
            var firstMatch = 0;
            for (var i = 0; i < _items.Count; i++)
            {
                var source = _items[i];
                var phrase = FindSharedPhrase(reply, source.Text, userText);
                if (phrase == null)
                    continue;
                if (match != null)
                {
                    trace?.Invoke($"fallback ambiguous: at least r{firstMatch} and r{i + 1}");
                    return null;
                }
                match = CreateLink(source.Target, phrase);
                firstMatch = i + 1;
            }
            trace?.Invoke(match == null ? "fallback found no distinctive match" : $"fallback accepted r{firstMatch}");
            return match == null ? null : new[] { match };
        }

        // Require two different substantive words inside one short, verbatim span.
        static string FindSharedPhrase(string reply, string source, string userText)
        {
            var words = Words.Matches(reply);
            string best = null;
            for (var start = 0; start < words.Count; start++)
            {
                var first = words[start];
                string detail = null;
                var hasTwoDetails = false;
                for (var end = start; end < words.Count && end < start + 5; end++)
                {
                    var word = words[end];
                    if (end > start)
                    {
                        var previous = words[end - 1];
                        var separator = previous.Index + previous.Length;
                        if (word.Index != separator + 1 || reply[separator] != ' ')
                            break;
                    }
                    if (word.Length >= 4 && !Common.Contains(word.Value) && !GenericRecallWords.Contains(word.Value))
                    {
                        if (detail == null)
                            detail = word.Value;
                        else if (!string.Equals(detail, word.Value, StringComparison.OrdinalIgnoreCase))
                            hasTwoDetails = true;
                    }
                    var length = word.Index + word.Length - first.Index;
                    if (length > ChatMemoryLink.MaxPhraseLength)
                        break;
                    if (!hasTwoDetails || (best != null && length <= best.Length))
                        continue;
                    var phrase = reply.Substring(first.Index, length);
                    if (ChatMemoryLink.UniquePosition(reply, phrase) >= 0 &&
                        ContainsWholePhrase(source, phrase) && !ContainsWholePhrase(userText, phrase))
                        best = phrase;
                }
            }
            return best;
        }

        static bool ContainsWholePhrase(string text, string phrase)
        {
            if (string.IsNullOrEmpty(text))
                return false;
            var start = 0;
            while (start < text.Length)
            {
                var index = text.IndexOf(phrase, start, StringComparison.OrdinalIgnoreCase);
                if (index < 0)
                    return false;
                var end = index + phrase.Length;
                if ((index == 0 || !char.IsLetterOrDigit(text[index - 1])) &&
                    (end == text.Length || !char.IsLetterOrDigit(text[end])))
                    return true;
                start = index + 1;
            }
            return false;
        }

        static ChatMemoryLink CreateLink(ChatMemoryLink target, string phrase)
        {
            return new ChatMemoryLink
            {
                store = target.store, id = target.id, timeline = target.timeline,
                privateEntry = target.privateEntry, phrase = phrase
            };
        }

        static bool SharesDetail(string source, string phrase)
        {
            var tokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match match in Words.Matches(source))
                tokens.Add(match.Value);
            foreach (Match match in Words.Matches(phrase))
                if (match.Length >= 3 && !Common.Contains(match.Value) && tokens.Contains(match.Value))
                    return true;
            return false;
        }
    }
}
