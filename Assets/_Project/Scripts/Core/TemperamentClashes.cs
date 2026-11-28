using System;
using System.Collections.Generic;
using System.Text;

namespace AICompanion.Core
{
    /// <summary>
    /// One approved temperament clash. Both sliders must be at their ends: the low side at 30
    /// or less and the high side at 70 or more. The prompt sentence and hover text are the
    /// approved copy from JUH-246, word for word.
    /// </summary>
    public sealed class TemperamentClash
    {
        public readonly string Id;
        public readonly string Prompt;
        public readonly string Hover;
        public readonly int Strength;

        internal TemperamentClash(string id, string prompt, string hover, int strength)
        {
            Id = id;
            Prompt = prompt;
            Hover = hover;
            Strength = strength;
        }
    }

    /// <summary>
    /// JUH-246: the pairs of temperament sliders that pull against each other. At most two
    /// clashes are active, strongest first. Strength is how far the weaker slider of the pair
    /// is from the middle.
    /// </summary>
    public static class TemperamentClashes
    {
        public const int Low = PersonaManner.Low;
        public const int High = PersonaManner.High;
        public const int MaxActive = 2;

        sealed class Rule
        {
            public readonly string Id;
            public readonly string Prompt;
            public readonly string Hover;
            public readonly int LowAxis;
            public readonly int HighAxis;
            public readonly bool BothHigh;

            public Rule(string id, string prompt, string hover, int lowAxis, int highAxis, bool bothHigh = false)
            {
                Id = id;
                Prompt = prompt;
                Hover = hover;
                LowAxis = lowAxis;
                HighAxis = highAxis;
                BothHigh = bothHigh;
            }
        }

        static readonly Rule[] Rules =
        {
            new Rule(
                "hints-not-demands",
                "She gets her way through hints and steering, not demands, and keeps coming back to it.",
                "Hints, but wants her way",
                TemperamentAxes.Directness, TemperamentAxes.Assertiveness),
            new Rule(
                "honest-not-pushy",
                "Says exactly what she thinks when it matters, then leaves the choice to you.",
                "Honest, never pushy",
                TemperamentAxes.Assertiveness, TemperamentAxes.Directness),
            new Rule(
                "warm-heart-closed-book",
                "Shows care through attention and small acts, rarely in words about her feelings.",
                "Warm heart, closed book",
                TemperamentAxes.Openness, TemperamentAxes.Warmth),
            new Rule(
                "sharp-tongue-playful-eyes",
                "She jokes with a dry, pointed edge and rarely softens it; when she's fond of you, it shows in the teasing.",
                "Sharp tongue, playful eyes",
                TemperamentAxes.Warmth, TemperamentAxes.Playfulness),
            new Rule(
                "fire-steady-core",
                "Her reactions can shift quickly, and she owns what she feels in the moment.",
                "Fire with a steady core",
                TemperamentAxes.Volatility, TemperamentAxes.Confidence, true),
            new Rule(
                "bold-step-nervous-glance",
                "She takes the initiative, then briefly second-guesses whether she read the situation right.",
                "Bold step, nervous glance",
                TemperamentAxes.Confidence, TemperamentAxes.Assertiveness),
            new Rule(
                "heart-on-sleeve",
                "Shares her feelings freely, then worries about how they landed.",
                "Heart on her sleeve",
                TemperamentAxes.Confidence, TemperamentAxes.Openness),
            new Rule(
                "sleepy-jokester",
                "She slips in an unhurried, deadpan joke when the moment fits.",
                "Sleepy jokester",
                TemperamentAxes.Energy, TemperamentAxes.Playfulness),
            new Rule(
                "all-questions-no-answers",
                "She's keen to understand you and keeps her own answers brief when the subject turns personal.",
                "All questions, no answers",
                TemperamentAxes.Openness, TemperamentAxes.Curiosity),
            new Rule(
                "moods-not-words",
                "When something bothers or delights her, it slips into her tone before she names the feeling.",
                "Moods say what words don't",
                TemperamentAxes.Directness, TemperamentAxes.Volatility),
        };

        /// <summary>All approved clashes, in the order of the JUH-246 table.</summary>
        public static IReadOnlyList<TemperamentClash> All
        {
            get
            {
                var all = new List<TemperamentClash>(Rules.Length);
                for (var i = 0; i < Rules.Length; i++)
                    all.Add(new TemperamentClash(Rules[i].Id, Rules[i].Prompt, Rules[i].Hover, 0));
                return all;
            }
        }

        /// <summary>
        /// The active clashes, strongest first, at most two. Ties use the table order.
        /// </summary>
        public static IReadOnlyList<TemperamentClash> Active(TemperamentAxes axes)
        {
            var active = new List<TemperamentClash>(Rules.Length);
            if (axes == null)
                return active;

            for (var i = 0; i < Rules.Length; i++)
            {
                var rule = Rules[i];
                var low = axes.Value(rule.LowAxis);
                var high = axes.Value(rule.HighAxis);
                int strength;
                if (rule.BothHigh)
                {
                    if (low < High || high < High)
                        continue;
                    strength = Math.Min(low - TemperamentAxes.Middle, high - TemperamentAxes.Middle);
                }
                else
                {
                    if (low > Low || high < High)
                        continue;
                    strength = Math.Min(TemperamentAxes.Middle - low, high - TemperamentAxes.Middle);
                }

                active.Add(new TemperamentClash(rule.Id, rule.Prompt, rule.Hover, strength));
            }

            active.Sort((a, b) =>
            {
                var byStrength = b.Strength.CompareTo(a.Strength);
                if (byStrength != 0)
                    return byStrength;
                return TableOrder(a.Id).CompareTo(TableOrder(b.Id));
            });
            if (active.Count > MaxActive)
                active.RemoveRange(MaxActive, active.Count - MaxActive);
            return active;
        }

        /// <summary>The clash sentences for the prompt; empty when none are active.</summary>
        public static string PromptBlock(TemperamentAxes axes)
        {
            var active = Active(axes);
            if (active.Count == 0)
                return string.Empty;
            var text = new StringBuilder("Temperament clashes:");
            for (var i = 0; i < active.Count; i++)
                text.Append('\n').Append(active[i].Prompt);
            return text.ToString();
        }

        /// <summary>Look up an approved clash by its stable id, or null.</summary>
        public static TemperamentClash ById(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return null;
            var wanted = id.Trim();
            for (var i = 0; i < Rules.Length; i++)
            {
                if (!string.Equals(Rules[i].Id, wanted, StringComparison.Ordinal))
                    continue;
                return new TemperamentClash(Rules[i].Id, Rules[i].Prompt, Rules[i].Hover, 0);
            }

            return null;
        }

        static int TableOrder(string id)
        {
            for (var i = 0; i < Rules.Length; i++)
            {
                if (string.Equals(Rules[i].Id, id, StringComparison.Ordinal))
                    return i;
            }

            return Rules.Length;
        }
    }
}
