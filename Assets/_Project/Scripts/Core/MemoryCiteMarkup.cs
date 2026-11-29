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
    /// </summary>
    public static class MemoryCiteMarkup
    {
        public const string Open = "[[mem:";
        public const string Close = "[[/mem]]";

        /// <summary>The longest header body accepted between <see cref="Open"/> and "]]".</summary>
        public const int MaxHeader = 8;

        /// <summary>
        /// Removes every marker and returns the visible text. Well-formed spans are added to
        /// <paramref name="spans"/> when it is not null. A header that is not closed within
        /// <see cref="MaxHeader"/> characters stays as text.
        /// </summary>
        public static string Strip(string text, List<MemoryCiteSpan> spans)
        {
            var body = text ?? string.Empty;
            if (body.IndexOf(Open, StringComparison.Ordinal) < 0 && body.IndexOf(Close, StringComparison.Ordinal) < 0)
                return body;

            var visible = new StringBuilder(body.Length);
            var openAt = -1;
            var openAlias = 0;
            var i = 0;
            while (i < body.Length)
            {
                if (Starts(body, i, Open))
                {
                    var headerEnd = HeaderEnd(body, i);
                    if (headerEnd >= 0)
                    {
                        var header = body.Substring(i + Open.Length, headerEnd - i - Open.Length).Trim();
                        // A second opening before a close drops the first span.
                        openAt = visible.Length;
                        openAlias = ParseAlias(header);
                        i = headerEnd + 2;
                        continue;
                    }
                }
                else if (Starts(body, i, Close))
                {
                    if (openAt >= 0 && spans != null && openAlias > 0)
                        spans.Add(new MemoryCiteSpan { Alias = openAlias, Phrase = visible.ToString(openAt, visible.Length - openAt).Trim() });
                    openAt = -1;
                    i += Close.Length;
                    continue;
                }

                visible.Append(body[i]);
                i++;
            }

            return visible.ToString();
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
            var hold = PendingStart(raw);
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

        static int PendingStart(string text)
        {
            var start = text.LastIndexOf("[", StringComparison.Ordinal);
            if (start < 0)
                return -1;
            if (start > 0 && text[start - 1] == '[')
                start--;
            var tail = text.Substring(start);
            if (tail.Length < MemoryCiteMarkup.Open.Length && MemoryCiteMarkup.Open.StartsWith(tail, StringComparison.Ordinal))
                return start;
            if (tail.Length < MemoryCiteMarkup.Close.Length && MemoryCiteMarkup.Close.StartsWith(tail, StringComparison.Ordinal))
                return start;
            if (MemoryCiteMarkup.Starts(tail, 0, MemoryCiteMarkup.Open) && MemoryCiteMarkup.HeaderEnd(tail, 0) < 0
                && tail.Length <= MemoryCiteMarkup.Open.Length + MemoryCiteMarkup.MaxHeader + 1)
                return start;
            return -1;
        }
    }
}
