using System;

namespace AICompanion.Core
{
    /// <summary>
    /// JUH-295: a name the user gives a persona only for the menus. It is stored in
    /// UserPrefs, never in the persona file, and is never read by chat or prompts.
    /// </summary>
    public static class PersonaMenuNames
    {
        const string Prefix = "persona.menu.name.";
        public const int MaxLength = 60;

        public static string Display(string personaId, string actualName)
        {
            var alias = Alias(personaId);
            if (!string.IsNullOrWhiteSpace(alias))
                return alias;
            return string.IsNullOrWhiteSpace(actualName) ? (personaId ?? string.Empty) : actualName.Trim();
        }

        public static string Alias(string personaId)
        {
            if (string.IsNullOrWhiteSpace(personaId))
                return string.Empty;
            return Clean(UserPrefs.GetString(Key(personaId), string.Empty));
        }

        public static void Set(string personaId, string value)
        {
            if (string.IsNullOrWhiteSpace(personaId))
                return;
            var clean = Clean(value);
            if (clean.Length == 0)
                UserPrefs.DeleteKey(Key(personaId));
            else
                UserPrefs.SetString(Key(personaId), clean);
            UserPrefs.Save();
        }

        public static void Clear(string personaId)
        {
            if (string.IsNullOrWhiteSpace(personaId))
                return;
            UserPrefs.DeleteKey(Key(personaId));
            UserPrefs.Save();
        }

        public static string Clean(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;
            var text = value.Trim().Replace("\r\n", " ").Replace("\r", " ").Replace("\n", " ");
            if (text.Length > MaxLength)
                text = text.Substring(0, MaxLength).Trim();
            return text;
        }

        static string Key(string personaId)
        {
            var id = (personaId ?? string.Empty).Trim().ToLowerInvariant();
            return Prefix + id;
        }
    }
}
