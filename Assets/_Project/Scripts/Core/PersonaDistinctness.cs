using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace AICompanion.Core
{
    /// <summary>JUH-279 phase 2: one synthetic test persona for the blind distinctness test.</summary>
    [Serializable]
    public sealed class DistinctnessPersona
    {
        public string id = string.Empty;
        public string name = string.Empty;
        public string personality = string.Empty;
        public string speakingStyle = string.Empty;

        /// <summary>What the judge sees for her: her description and how she talks, with her name blinded.</summary>
        public string Card(IList<string> names)
        {
            var text = (personality ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(speakingStyle))
                text += "\nHow she talks: " + speakingStyle.Trim();
            return PersonaDistinctness.Blind(text, names);
        }
    }

    /// <summary>
    /// JUH-279 phase 2: the plan file for the blind distinctness test (<c>-home-distinctness &lt;file&gt;</c>):
    /// which home and framing, the synthetic personas, and the prompts each of them answers before and after the move.
    /// </summary>
    [Serializable]
    public sealed class DistinctnessPlan
    {
        public const int MinPersonas = 2;
        public const int MaxPersonas = 6;
        public const int MaxPrompts = 20;

        /// <summary>QA persona ids start with this, so the test never writes over a real persona.</summary>
        public const string IdPrefix = "qa-";

        public string pack = string.Empty;
        public string framing = string.Empty;
        public List<DistinctnessPersona> personas = new List<DistinctnessPersona>();
        public List<string> prompts = new List<string>();

        public static DistinctnessPlan Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;
            try
            {
                var plan = JsonUtility.FromJson<DistinctnessPlan>(json);
                if (plan == null)
                    return null;
                plan.personas = plan.personas ?? new List<DistinctnessPersona>();
                plan.prompts = plan.prompts ?? new List<string>();
                plan.prompts.RemoveAll(string.IsNullOrWhiteSpace);
                return plan;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        /// <summary>Plain problems with the plan; empty when it can run. They name fields, never persona text.</summary>
        public List<string> Problems()
        {
            var problems = new List<string>();
            if (string.IsNullOrWhiteSpace(pack))
                problems.Add("plan: 'pack' is missing");
            if (personas.Count < MinPersonas || personas.Count > MaxPersonas)
                problems.Add("plan: needs " + MinPersonas + " to " + MaxPersonas + " personas, has " + personas.Count);
            if (prompts.Count == 0 || prompts.Count > MaxPrompts)
                problems.Add("plan: needs 1 to " + MaxPrompts + " prompts, has " + prompts.Count);
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < personas.Count; i++)
            {
                var persona = personas[i];
                if (persona == null || string.IsNullOrWhiteSpace(persona.id) || !persona.id.StartsWith(IdPrefix, StringComparison.Ordinal))
                    problems.Add("plan: persona " + (i + 1) + " needs an id starting with '" + IdPrefix + "'");
                else if (!ids.Add(persona.id))
                    problems.Add("plan: persona id '" + persona.id + "' is used twice");
                if (persona == null || string.IsNullOrWhiteSpace(persona.name) || string.IsNullOrWhiteSpace(persona.personality))
                    problems.Add("plan: persona " + (i + 1) + " needs a name and a personality");
            }

            return problems;
        }

        public List<string> Names()
        {
            var names = new List<string>();
            foreach (var persona in personas)
            {
                if (persona != null && !string.IsNullOrWhiteSpace(persona.name))
                    names.Add(persona.name.Trim());
            }

            return names;
        }
    }

    /// <summary>The judge's score for one phase of the test.</summary>
    public struct DistinctnessScore
    {
        public int Correct;
        public int Total;

        /// <summary>Answers the judge gave that named no persona (counted as wrong).</summary>
        public int Unanswered;

        public float Accuracy => Total > 0 ? (float)Correct / Total : 0f;

        public void Add(int guess, int truth)
        {
            Total++;
            if (guess < 0)
                Unanswered++;
            else if (guess == truth)
                Correct++;
        }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0}/{1} ({2:0}%){3}", Correct, Total, Accuracy * 100f,
                Unanswered > 0 ? ", " + Unanswered + " unanswered" : string.Empty);
        }
    }

    /// <summary>
    /// JUH-279 phase 2: the blind distinctness test's rules, plain C#. Several synthetic personas answer the same
    /// prompts before and after they move into a home; a judge model reads each reply with every persona's card and
    /// guesses who wrote it. The move passes when the judge tells them apart about as well after the move as before:
    /// living in the same home must not flatten them into one voice.
    /// <list type="bullet">
    /// <item><b>Blind:</b> persona names are replaced with "___" in the replies and the cards
    /// (<see cref="Blind"/>), so the judge reads voice and content, not a name.</item>
    /// <item><b>Card order</b> rotates with each question (<see cref="Order"/>), so a judge that favours one letter
    /// can't score by position.</item>
    /// </list>
    /// </summary>
    public static class PersonaDistinctness
    {
        public const string Blank = "___";

        /// <summary>How much lower the accuracy after the move may be and still pass ("about as well as before").</summary>
        public const float Tolerance = 0.15f;

        public const int JudgeMaxTokens = 12;

        public static string JudgeSystem()
        {
            return "You are judging a writing test. You get several character cards, each with a letter, and one reply " +
                   "that one of these characters wrote. Decide which character wrote the reply, from how it sounds and " +
                   "what it says. Names are hidden as " + Blank + ". Answer with the letter only.";
        }

        /// <summary>The judge's message: the cards in <paramref name="order"/> (A, B, C…) and the blinded reply.</summary>
        public static string JudgeInput(IList<string> cards, IList<int> order, string reply, IList<string> names)
        {
            var text = new StringBuilder();
            for (var slot = 0; slot < order.Count; slot++)
            {
                text.Append("Character ").Append(Letter(slot)).Append(":\n").Append(cards[order[slot]]).Append("\n\n");
            }

            text.Append("The reply:\n").Append(Blind(reply, names)).Append("\n\n");
            text.Append("Which character wrote it? Answer with one letter: ");
            for (var slot = 0; slot < order.Count; slot++)
            {
                if (slot > 0)
                    text.Append(slot == order.Count - 1 ? " or " : ", ");
                text.Append(Letter(slot));
            }

            text.Append('.');
            return text.ToString();
        }

        public static char Letter(int slot)
        {
            return (char)('A' + slot);
        }

        /// <summary>The persona index shown in each slot for question <paramref name="question"/>: a rotation.</summary>
        public static int[] Order(int question, int count)
        {
            var order = new int[count];
            if (count == 0)
                return order;
            var shift = ((question % count) + count) % count;
            for (var slot = 0; slot < count; slot++)
                order[slot] = (slot + shift) % count;
            return order;
        }

        /// <summary>
        /// The slot the judge picked: the first standalone letter in range, such as "B", "B.", "**C**" or
        /// "Character A". -1 when there is none.
        /// </summary>
        public static int ParseGuess(string answer, int count)
        {
            if (string.IsNullOrWhiteSpace(answer) || count <= 0)
                return -1;
            var text = answer.Trim();
            for (var i = 0; i < text.Length; i++)
            {
                var c = char.ToUpperInvariant(text[i]);
                if (c < 'A' || c >= 'A' + count)
                    continue;
                var before = i == 0 || !char.IsLetterOrDigit(text[i - 1]);
                var after = i == text.Length - 1 || !char.IsLetterOrDigit(text[i + 1]);
                // A lone lower-case "a" is the article, not an answer.
                if (before && after && (text[i] != 'a' || text.Length == 1))
                    return c - 'A';
            }

            return -1;
        }

        /// <summary>Replaces each name (whole word, any case, with a possessive) with <see cref="Blank"/>.</summary>
        public static string Blind(string text, IList<string> names)
        {
            if (string.IsNullOrEmpty(text) || names == null)
                return text ?? string.Empty;
            var result = text;
            foreach (var name in names)
            {
                if (string.IsNullOrWhiteSpace(name))
                    continue;
                result = ReplaceWord(result, name.Trim());
            }

            return result;
        }

        static string ReplaceWord(string text, string word)
        {
            var output = new StringBuilder(text.Length);
            var i = 0;
            while (i < text.Length)
            {
                var at = text.IndexOf(word, i, StringComparison.OrdinalIgnoreCase);
                if (at < 0)
                {
                    output.Append(text, i, text.Length - i);
                    break;
                }

                var end = at + word.Length;
                var before = at == 0 || !char.IsLetterOrDigit(text[at - 1]);
                var after = end >= text.Length || !char.IsLetterOrDigit(text[end]);
                output.Append(text, i, at - i);
                output.Append(before && after ? Blank : text.Substring(at, word.Length));
                i = end;
            }

            return output.ToString();
        }

        /// <summary>True when the judge tells the personas apart about as well after the move as before.</summary>
        public static bool Passes(DistinctnessScore before, DistinctnessScore after)
        {
            return after.Total > 0 && before.Total > 0 && after.Accuracy >= before.Accuracy - Tolerance;
        }

        /// <summary>Chance level: a judge that guesses at random among <paramref name="count"/> personas.</summary>
        public static float Chance(int count)
        {
            return count > 0 ? 1f / count : 0f;
        }
    }
}
