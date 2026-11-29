using System;

namespace AICompanion.Core
{
    /// <summary>
    /// JUH-246: the ten approved trait icons live under Resources/RibbonArt/Traits, named in
    /// the approved table order. The profile looks them up by the clash id and falls back to
    /// text when an icon is absent.
    /// </summary>
    public static class TemperamentClashIcons
    {
        public const string Folder = "RibbonArt/Traits/";

        public static string FileName(string clashId)
        {
            switch (clashId)
            {
                case "hints-not-demands": return "trait-01-hints-but-wants-her-way";
                case "honest-not-pushy": return "trait-02-honest-never-pushy";
                case "warm-heart-closed-book": return "trait-03-warm-heart-closed-book";
                case "sharp-tongue-playful-eyes": return "trait-04-sharp-tongue-playful-eyes";
                case "fire-steady-core": return "trait-05-fire-with-a-steady-core";
                case "bold-step-nervous-glance": return "trait-06-bold-step-nervous-glance";
                case "heart-on-sleeve": return "trait-07-heart-on-her-sleeve";
                case "sleepy-jokester": return "trait-08-sleepy-jokester";
                case "all-questions-no-answers": return "trait-09-all-questions-no-answers";
                case "moods-not-words": return "trait-10-moods-say-what-words-dont";
                default: return string.Empty;
            }
        }

        public static string ResourcePath(string clashId)
        {
            var file = FileName(clashId);
            return file.Length == 0 ? string.Empty : Folder + file;
        }

        public static int Order(string clashId)
        {
            var all = TemperamentClashes.All;
            for (var i = 0; i < all.Count; i++)
            {
                if (string.Equals(all[i].Id, clashId, StringComparison.Ordinal))
                    return i;
            }

            return int.MaxValue;
        }
    }
}
