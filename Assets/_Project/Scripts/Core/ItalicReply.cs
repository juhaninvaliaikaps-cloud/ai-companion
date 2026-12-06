using System;
using System.Collections.Generic;
using System.Text;

namespace AICompanion.Core
{
    /// <summary>One sentence of an all-italic reply, and whether it reads as her talking.</summary>
    public struct ItalicPart
    {
        public bool Spoken;
        public string Text;
    }

    /// <summary>
    /// JUH-287 "emote mode": a local model sometimes wraps a whole reply in single *asterisks*,
    /// spoken words included. Speech drops every asterisk span as narration, so such a reply was
    /// shown but never spoken. When a reply has no letters outside asterisks, the sentences in it
    /// that read as her talking are spoken (and shown as speech); third-person narration, thoughts
    /// and short actions such as <c>*nods*</c> stay silent narration. Replies with any spoken text
    /// outside asterisks are never touched. Pure and allocation-light; used by the classic speech
    /// path (<c>SpeechTurn</c>) and the visual-novel parser.
    /// </summary>
    public static class ItalicReply
    {
        /// <summary>Fewer letters than this inside the asterisks is an action (<c>*nods*</c>), never speech.</summary>
        public const int MinLetters = 12;

        static readonly string[] ThirdPersonStarts =
        {
            "she ", "she'", "her ", "hers ", "he ", "he'", "his ", "him ", "they ", "their ", "them ", "the user",
        };

        static readonly string[] FirstPersonWords =
        {
            "i", "i'm", "i've", "i'll", "i'd", "im", "me", "my", "mine", "myself", "we", "we're", "us", "our", "let's", "lets",
        };

        static readonly string[] ThoughtMarkers =
        {
            "thinks", "thought", "wonders", "wondered", "imagines", "imagined", "remembers", "remembered", "to herself", "in her head",
        };

        /// <summary>
        /// True when the reply has at least <see cref="MinLetters"/> letters and every one of them is
        /// inside single-asterisk spans. Cue tags (<c>&lt;animation … /&gt;</c>) are ignored. A run of
        /// asterisks toggles, and a line break ends an unclosed span, as in the visual-novel parser.
        /// </summary>
        public static bool AllInsideAsterisks(string reply)
        {
            if (string.IsNullOrEmpty(reply))
                return false;
            var inside = false;
            var lettersInside = 0;
            var i = 0;
            while (i < reply.Length)
            {
                var c = reply[i];
                if (c == '<')
                {
                    var end = reply.IndexOf('>', i + 1);
                    if (end > i)
                    {
                        i = end + 1;
                        continue;
                    }
                }

                if (c == '*')
                {
                    while (i < reply.Length && reply[i] == '*')
                        i++;
                    inside = !inside;
                    continue;
                }

                if (c == '\n' || c == '\r')
                    inside = false;
                else if (char.IsLetterOrDigit(c))
                {
                    if (!inside)
                        return false;
                    lettersInside++;
                }

                i++;
            }

            return lettersInside >= MinLetters;
        }

        /// <summary>
        /// Splits one narration span (no asterisks) into sentences and marks the ones that read as
        /// her talking. Appends to <paramref name="parts"/>.
        /// </summary>
        public static void Split(string span, List<ItalicPart> parts)
        {
            if (parts == null || string.IsNullOrWhiteSpace(span))
                return;
            var start = 0;
            for (var i = 0; i < span.Length; i++)
            {
                var c = span[i];
                var end = c == '\n'
                    || ((c == '.' || c == '!' || c == '?' || c == '…') && (i + 1 >= span.Length || char.IsWhiteSpace(span[i + 1]) || IsQuote(span[i + 1])));
                if (!end)
                    continue;
                // A closing quote belongs to its sentence.
                var stop = i + 1;
                while (stop < span.Length && IsQuote(span[stop]))
                    stop++;
                Add(span.Substring(start, stop - start), parts);
                start = stop;
                i = stop - 1;
            }

            if (start < span.Length)
                Add(span.Substring(start), parts);
        }

        /// <summary>
        /// True for a sentence that reads as her talking: two or more words, not opening on a
        /// third-person subject or carrying a thought marker, and either in the first person (I, me,
        /// my, we, let's) or ending as a question or exclamation.
        /// </summary>
        public static bool ReadsAsSpeech(string sentence)
        {
            var text = TrimQuotes(sentence ?? string.Empty).Trim();
            if (text.Length == 0)
                return false;
            var lower = text.ToLowerInvariant().Replace('’', '\'');
            for (var i = 0; i < ThirdPersonStarts.Length; i++)
            {
                if (lower.StartsWith(ThirdPersonStarts[i], StringComparison.Ordinal))
                    return false;
            }

            if (lower.IndexOf("aloud", StringComparison.Ordinal) < 0)
            {
                for (var i = 0; i < ThoughtMarkers.Length; i++)
                {
                    if (lower.IndexOf(ThoughtMarkers[i], StringComparison.Ordinal) >= 0)
                        return false;
                }
            }

            var words = 0;
            var firstPerson = false;
            var w = 0;
            while (w < lower.Length)
            {
                while (w < lower.Length && !IsWordChar(lower[w]))
                    w++;
                if (w >= lower.Length)
                    break;
                var from = w;
                while (w < lower.Length && IsWordChar(lower[w]))
                    w++;
                words++;
                if (!firstPerson && IsFirstPerson(lower, from, w - from))
                    firstPerson = true;
            }

            if (words < 2)
                return false;
            if (firstPerson)
                return true;
            var last = text[text.Length - 1];
            return last == '?' || last == '!';
        }

        /// <summary>
        /// The words to speak for a reply with nothing outside asterisks, or empty when the reply
        /// has spoken text of its own or none of its sentences reads as speech.
        /// </summary>
        public static string SpokenText(string reply)
        {
            if (!AllInsideAsterisks(reply))
                return string.Empty;
            var parts = new List<ItalicPart>();
            var span = new StringBuilder();
            var inside = false;
            var i = 0;
            while (i < reply.Length)
            {
                var c = reply[i];
                if (c == '<')
                {
                    var end = reply.IndexOf('>', i + 1);
                    if (end > i)
                    {
                        i = end + 1;
                        continue;
                    }
                }

                if (c == '*')
                {
                    while (i < reply.Length && reply[i] == '*')
                        i++;
                    if (inside)
                    {
                        Split(span.ToString(), parts);
                        span.Length = 0;
                    }

                    inside = !inside;
                    continue;
                }

                if (c == '\n' || c == '\r')
                {
                    if (inside)
                        Split(span.ToString(), parts);
                    span.Length = 0;
                    inside = false;
                }
                else if (inside)
                    span.Append(c);

                i++;
            }

            if (inside)
                Split(span.ToString(), parts);

            var spoken = new StringBuilder();
            for (var p = 0; p < parts.Count; p++)
            {
                if (!parts[p].Spoken)
                    continue;
                if (spoken.Length > 0)
                    spoken.Append(' ');
                spoken.Append(parts[p].Text);
            }

            return spoken.ToString();
        }

        static void Add(string sentence, List<ItalicPart> parts)
        {
            var trimmed = sentence.Trim();
            if (trimmed.Length == 0)
                return;
            var spoken = ReadsAsSpeech(trimmed);
            parts.Add(new ItalicPart { Spoken = spoken, Text = spoken ? TrimQuotes(trimmed).Trim() : trimmed });
        }

        static bool IsFirstPerson(string lower, int start, int length)
        {
            for (var i = 0; i < FirstPersonWords.Length; i++)
            {
                var word = FirstPersonWords[i];
                if (word.Length == length && string.CompareOrdinal(lower, start, word, 0, length) == 0)
                    return true;
            }

            return false;
        }

        static bool IsWordChar(char c)
        {
            return char.IsLetterOrDigit(c) || c == '\'' || c == '’';
        }

        static bool IsQuote(char c)
        {
            return c == '"' || c == '“' || c == '”';
        }

        static string TrimQuotes(string text)
        {
            var start = 0;
            var end = text.Length;
            while (start < end && (IsQuote(text[start]) || char.IsWhiteSpace(text[start])))
                start++;
            while (end > start && (IsQuote(text[end - 1]) || char.IsWhiteSpace(text[end - 1])))
                end--;
            return text.Substring(start, end - start);
        }
    }
}
