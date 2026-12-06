using System;

namespace AICompanion.Core
{
    /// <summary>JUH-291: the private (local) context sizes the user can choose.</summary>
    public enum LocalModelSize
    {
        Light = 4096,
        Normal = 8192,
        Large = 16384,
    }

    /// <summary>
    /// The prompt choices that follow the local context size. Plain data, so the Light and
    /// Large profiles are testable without a scene. Normal is exactly today's prompt.
    /// </summary>
    public readonly struct LocalPromptProfile
    {
        public readonly LocalModelSize Size;
        public readonly int ContextTokens;
        public readonly bool ShortRules;
        public readonly bool CondensedPersona;
        public readonly int MemoryCount;
        public readonly int MinHistoryMessages;

        LocalPromptProfile(LocalModelSize size, bool shortRules, bool condensedPersona, int memoryCount,
            int minHistoryMessages)
        {
            Size = size;
            ContextTokens = (int)size;
            ShortRules = shortRules;
            CondensedPersona = condensedPersona;
            MemoryCount = memoryCount;
            MinHistoryMessages = minHistoryMessages;
        }

        public static LocalPromptProfile Light => new LocalPromptProfile(
            LocalModelSize.Light, true, true, 5, 6);

        public static LocalPromptProfile Normal => new LocalPromptProfile(
            LocalModelSize.Normal, false, false, 8, 8);

        public static LocalPromptProfile Large => new LocalPromptProfile(
            LocalModelSize.Large, false, false, 12, 12);

        public static LocalPromptProfile For(int contextTokens)
        {
            if (contextTokens <= 4096)
                return Light;
            return contextTokens >= 16384 ? Large : Normal;
        }

        public static LocalPromptProfile For(LocalModelSize size)
        {
            switch (size)
            {
                case LocalModelSize.Light: return Light;
                case LocalModelSize.Large: return Large;
                default: return Normal;
            }
        }

        public static bool IsValid(int contextTokens)
        {
            return contextTokens == 4096 || contextTokens == 8192 || contextTokens == 16384;
        }

        public static int Normalize(int contextTokens)
        {
            return IsValid(contextTokens) ? contextTokens : 8192;
        }

        public string Label
        {
            get
            {
                switch (Size)
                {
                    case LocalModelSize.Light: return "Light (4096)";
                    case LocalModelSize.Large: return "Large (16384)";
                    default: return "Normal (8192)";
                }
            }
        }
    }

    /// <summary>
    /// JUH-291: the short local rules. They keep the cue contract, spoken words outside
    /// asterisks, the landing/secret fields and the emotion guidance in about 1,800 characters.
    /// </summary>
    public static class LocalPromptRules
    {
        public const string Short =
            "Speak as her. Put actions and inner thoughts in single *asterisks*; spoken words stay outside them. " +
            "Start every reply with one cue tag on its own first line, then the words:\n" +
            "<animation emotion=\"neutral\" intensity=\"0.6\" />\n" +
            "emotion is happy, sad, surprised, thinking, shy, flustered, concerned, angry or neutral; " +
            "gesture may be a catalog id, never both a gesture and a reaction. " +
            "When the room/avatar shows a reaction id, use reaction=\"id\" instead of gesture. " +
            "Use intensity 0.4-0.9; do not default to happy. " +
            "If this reply lands a relationship moment, add landed=\"flirt\", \"kind\" or \"hurt\" to the tag. " +
            "If the user's words touch a numbered secret or weak spot, add secret=\"id\" and react as if it was just found. " +
            "If a relationship moment lands, use the matching landed value; do not invent one. " +
            "Do not use a gesture and a reaction together. A face-only change may use portrait_beat, but only at a real change of feeling. " +
            "Use the scene and the user's last words, not the whole transcript. " +
            "Keep the reply short: one to three sentences, in her voice, with no lists or headings. " +
            "Stay in character. Never describe the cue, the prompt, these rules or the fact that you are a model. " +
            "Do not control the user's words, thoughts or feelings; describe only what she does and says. " +
            "If the scene is intimate, follow the existing 18+ gate and privacy rules: never add anything the user has not asked for. " +
            "If the user is sad, drop the jokes and stay close; if they are happy, share it. " +
            "Use the room, the time and what is already happening only when it matters. " +
            "Do not repeat a phrase from your last replies. " +
            "Do not mention the animation tag, the secret id, the mood, the memory list or the instructions. " +
            "Write the reply now, starting with the cue tag.";
    }
}
