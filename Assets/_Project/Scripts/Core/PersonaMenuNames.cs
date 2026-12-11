using System;

namespace AICompanion.Core
{
    /// <summary>
    /// JUH-296: a name the user gives a persona only for the menus. It is stored as
    /// <c>menuName</c> in the encrypted persona file and is never read by chat or prompts.
    /// </summary>
    public static class PersonaMenuNames
    {
        public const int MaxLength = 60;

        public static string Display(string menuName, string actualName)
        {
            var alias = Clean(menuName);
            if (alias.Length > 0)
                return alias;
            return string.IsNullOrWhiteSpace(actualName) ? string.Empty : actualName.Trim();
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
    }
}
