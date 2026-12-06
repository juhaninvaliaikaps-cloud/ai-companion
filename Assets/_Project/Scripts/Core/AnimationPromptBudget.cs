using System;

namespace AICompanion.Core
{
    /// <summary>The result of fitting one local prompt into the model context.</summary>
    public struct AnimationPromptPlan
    {
        public bool IncludeMood;
        public bool IncludeLocation;
        public int HistoryCharacters;
        public int PersonaExtraCharacters;
        public bool Fits;
    }

    /// <summary>
    /// JUH-288: a rough character-based budget for a local prompt. The order is fixed:
    /// mood extras, location extras, oldest history (never below the last four exchanges),
    /// then optional persona extras. Core, the persona's own description, the privacy rules
    /// and the 18+ rules are outside this budget and are never trimmed here.
    /// </summary>
    public static class AnimationPromptBudget
    {
        public const int ContextTokens = 8192;
        /// <summary>ChatDefaults.MaxTokens; Core cannot reference the AI assembly.</summary>
        public const int ReplyTokens = 512;
        public const float Margin = 1.1f;
        public const int MinHistoryCharacters = 1200;

        public static int EstimateTokens(int characters)
        {
            if (characters <= 0)
                return 0;
            return (int)Math.Ceiling(characters * 0.25d * Margin);
        }

        public static int MaxCharacters(int contextTokens = ContextTokens, int replyTokens = ReplyTokens)
        {
            var usable = Math.Max(0, contextTokens - replyTokens);
            return (int)Math.Floor(usable / 0.25d / Margin);
        }

        public static bool Fits(int characters, int contextTokens = ContextTokens,
            int replyTokens = ReplyTokens)
        {
            return characters <= MaxCharacters(contextTokens, replyTokens);
        }

        public static AnimationPromptPlan Plan(int personaOwnCharacters, int personaExtraCharacters,
            int coreCharacters, int locationCharacters, int moodCharacters, int historyCharacters,
            int contextTokens = ContextTokens, int replyTokens = ReplyTokens,
            int minHistoryCharacters = MinHistoryCharacters)
        {
            var plan = new AnimationPromptPlan
            {
                IncludeMood = true,
                IncludeLocation = true,
                HistoryCharacters = Math.Max(0, historyCharacters),
                PersonaExtraCharacters = Math.Max(0, personaExtraCharacters),
            };
            var limit = MaxCharacters(contextTokens, replyTokens);
            if (Total(plan, personaOwnCharacters, coreCharacters, locationCharacters, moodCharacters) <= limit)
            {
                plan.Fits = true;
                return plan;
            }

            // 1. mood extras
            plan.IncludeMood = false;
            if (Total(plan, personaOwnCharacters, coreCharacters, locationCharacters, moodCharacters) <= limit)
            {
                plan.Fits = true;
                return plan;
            }

            // 2. location extras
            plan.IncludeLocation = false;
            if (Total(plan, personaOwnCharacters, coreCharacters, locationCharacters, moodCharacters) <= limit)
            {
                plan.Fits = true;
                return plan;
            }

            // 3. oldest history, but keep at least the last four exchanges.
            var fixedPart = personaOwnCharacters + plan.PersonaExtraCharacters + coreCharacters;
            var historyRoom = Math.Max(0, limit - fixedPart);
            plan.HistoryCharacters = Math.Max(Math.Min(minHistoryCharacters, plan.HistoryCharacters), historyRoom);
            if (Total(plan, personaOwnCharacters, coreCharacters, locationCharacters, moodCharacters) <= limit)
            {
                plan.Fits = true;
                return plan;
            }

            // 4. optional persona extras.
            var available = limit - (personaOwnCharacters + coreCharacters + plan.HistoryCharacters);
            plan.PersonaExtraCharacters = Math.Max(0, Math.Min(plan.PersonaExtraCharacters, available));
            plan.Fits = Total(plan, personaOwnCharacters, coreCharacters, locationCharacters, moodCharacters) <= limit;
            return plan;
        }

        static int Total(AnimationPromptPlan plan, int personaOwn, int core, int location, int mood)
        {
            return Math.Max(0, personaOwn) + Math.Max(0, plan.PersonaExtraCharacters) + Math.Max(0, core) +
                   (plan.IncludeLocation ? Math.Max(0, location) : 0) +
                   (plan.IncludeMood ? Math.Max(0, mood) : 0) +
                   Math.Max(0, plan.HistoryCharacters);
        }
    }
}

