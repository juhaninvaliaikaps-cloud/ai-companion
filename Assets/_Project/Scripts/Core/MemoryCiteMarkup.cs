using System;
using System.Collections.Generic;
using System.Text;

namespace AICompanion.Core
{
    /// <summary>One inline citation: the turn alias (r1 is 1) and the words it wrapped, as shown.</summary>
    public struct MemoryCiteSpan
    {
        public int Alias;
        public string Phrase;
    }

    /// <summary>
    /// JUH-221: inline memory citations, <c>[[mem:r1]]your sister's Vespa[[/mem]]</c>. The model
    /// marks the words as it writes them, so it never has to predict a phrase in the opening tag.
    /// Markers never reach the transcript, speech or later prompts.
    /// JUH-287: local models drift to single brackets (<c>[mem:r5]significant</c>, <c>[/mem]</c>) or
    /// lose one bracket. Those slips are stripped too, and a slipped opening with a closing marker
    /// after it still makes a span; an opening that is never closed is only removed.
    /// </summary>
    public static class MemoryCiteMarkup
    {
        public const string Open = "[[mem:";
        public const string Close = "[[/mem]]";

        /// <summary>The longest header body accepted between <see cref="Open"/> and "]]".</summary>
        public const int MaxHeader = 8;

        /// <summary>The marker words after the brackets: <c>mem:</c> opens, <c>/mem</c> closes.</summary>
        const string OpenWord = "mem:";
        const string CloseWord = "/mem";

        /// <summary>
        /// Removes every marker and returns the visible text. Spans are added to
        /// <paramref name="spans"/> when it is not null. A header that is not closed within
        /// <see cref="MaxHeader"/> characters stays as text. One or two brackets on either side are
        /// accepted (JUH-287).
        /// </summary>
        public static string Strip(string text, List<MemoryCiteSpan> spans)
        {
            var body = text ?? string.Empty;
            if (body.IndexOf("[" + OpenWord, StringComparison.Ordinal) < 0 && body.IndexOf("[" + CloseWord, StringComparison.Ordinal) < 0)
                return body;

            var visible = new StringBuilder(body.Length);
            var openAt = -1;
            var openAlias = 0;
            var i = 0;
            while (i < body.Length)
            {
                if (body[i] == '[')
                {
                    if (TryOpen(body, i, out var header, out var next))
                    {
                        // A second opening before a close drops the first span.
                        openAt = visible.Length;
                        openAlias = ParseAlias(header);
                        i = next;
                        continue;
                    }

                    if (TryClose(body, i, out next))
                    {
                        if (openAt >= 0 && spans != null && openAlias > 0)
                            spans.Add(new MemoryCiteSpan { Alias = openAlias, Phrase = visible.ToString(openAt, visible.Length - openAt).Trim() });
                        openAt = -1;
                        i = next;
                        continue;
                    }
                }

                visible.Append(body[i]);
                i++;
            }

            return visible.ToString();
        }

        /// <summary>
        /// An opening marker at <paramref name="start"/>: one or two '[', "mem:", a header of at most
        /// <see cref="MaxHeader"/> characters, then one or two ']'.
        /// </summary>
        internal static bool TryOpen(string text, int start, out string header, out int next)
        {
            header = null;
            next = start;
            var i = SkipBrackets(text, start, '[');
            if (i == start || !Starts(text, i, OpenWord))
                return false;
            var from = i + OpenWord.Length;
            var end = text.IndexOf(']', from);
            if (end < 0 || end - from > MaxHeader || text.IndexOf('[', from, end - from) >= 0)
                return false;
            header = text.Substring(from, end - from).Trim();
            next = end + 1 < text.Length && text[end + 1] == ']' ? end + 2 : end + 1;
            return true;
        }

        /// <summary>A closing marker at <paramref name="start"/>: one or two '[', "/mem", then one or two ']'.</summary>
        internal static bool TryClose(string text, int start, out int next)
        {
            next = start;
            var i = SkipBrackets(text, start, '[');
            if (i == start || !Starts(text, i, CloseWord))
                return false;
            var after = i + CloseWord.Length;
            var end = SkipBrackets(text, after, ']');
            if (end == after)
                return false;
            next = end;
            return true;
        }

        /// <summary>Index after at most two <paramref name="bracket"/> characters from <paramref name="start"/>.</summary>
        static int SkipBrackets(string text, int start, char bracket)
        {
            var i = start;
            while (i < text.Length && i - start < 2 && text[i] == bracket)
                i++;
            return i;
        }

        /// <summary>
        /// The start of a suffix of a streaming reply that can still grow into a marker, or -1.
        /// Single-bracket slips count, and a marker ending in one ']' is held for its possible pair.
        /// </summary>
        internal static int PendingStart(string text)
        {
            var start = text.LastIndexOf('[');
            if (start < 0)
                return -1;
            if (start > 0 && text[start - 1] == '[')
                start--;
            var at = SkipBrackets(text, start, '[');
            var core = text.Substring(at);
            if (OpenWord.StartsWith(core, StringComparison.Ordinal) || CloseWord.StartsWith(core, StringComparison.Ordinal))
                return start;
            if (core.StartsWith(OpenWord, StringComparison.Ordinal))
            {
                var close = core.IndexOf(']');
                if (close < 0)
                    return core.Length - OpenWord.Length <= MaxHeader ? start : -1;
                return close == core.Length - 1 ? start : -1;
            }

            if (core.StartsWith(CloseWord, StringComparison.Ordinal))
                return core.Length == CloseWord.Length + 1 && core[core.Length - 1] == ']' ? start : -1;
            return -1;
        }

        /// <summary>"r3" is 3; anything else is 0.</summary>
        public static int ParseAlias(string header)
        {
            if (string.IsNullOrEmpty(header) || header.Length < 2 || header.Length > 3 || (header[0] != 'r' && header[0] != 'R'))
                return 0;
            var value = 0;
            for (var k = 1; k < header.Length; k++)
            {
                if (header[k] < '0' || header[k] > '9')
                    return 0;
                value = value * 10 + (header[k] - '0');
            }
            return value;
        }

        /// <summary>Index of the "]]" that closes the header opened at <paramref name="start"/>, or -1.</summary>
        internal static int HeaderEnd(string text, int start)
        {
            var from = start + Open.Length;
            var end = text.IndexOf("]]", from, StringComparison.Ordinal);
            return end >= 0 && end - from <= MaxHeader ? end : -1;
        }

        internal static bool Starts(string text, int index, string value)
        {
            return index + value.Length <= text.Length && string.CompareOrdinal(text, index, value, 0, value.Length) == 0;
        }
    }

    /// <summary>
    /// JUH-221: keeps memory markers out of streaming chat and speech, like the clash filter
    /// (#242). Only a suffix that can still become a marker is held back; the cited words
    /// stream as usual.
    /// </summary>
    public sealed class MemoryCiteStreamFilter
    {
        readonly StringBuilder _raw = new StringBuilder();
        string _shown = string.Empty;

        public string Raw => _raw.ToString();

        public string Push(string piece)
        {
            if (!string.IsNullOrEmpty(piece))
                _raw.Append(piece);
            var raw = _raw.ToString();
            var hold = MemoryCiteMarkup.PendingStart(raw);
            return TakeNew(MemoryCiteMarkup.Strip(hold >= 0 ? raw.Substring(0, hold) : raw, null));
        }

        public string Flush()
        {
            return TakeNew(MemoryCiteMarkup.Strip(_raw.ToString(), null));
        }

        string TakeNew(string visible)
        {
            if (!visible.StartsWith(_shown, StringComparison.Ordinal))
            {
                _shown = visible;
                return string.Empty;
            }
            var delta = visible.Substring(_shown.Length);
            _shown = visible;
            return delta;
        }
    }
}
