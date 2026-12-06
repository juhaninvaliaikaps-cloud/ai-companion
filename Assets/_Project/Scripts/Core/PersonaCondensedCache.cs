using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace AICompanion.Core
{
    /// <summary>
    /// JUH-291: the condensed persona for the Light local profile. The file is per persona,
    /// encrypted with the profile key, keyed by a hash of the full description so a changed
    /// persona is condensed again. Wipe and export see it through the personas rule, and
    /// deleting the persona deletes it.
    /// </summary>
    public static class PersonaCondensedCache
    {
        public const int Budget = 3500;
        public const string Extension = ".condensed";

        /// <summary>The personas folder under the app data folder (ProjectLeia/personas), or null.</summary>
        public static string PersonasFolder(string applicationData)
        {
            return string.IsNullOrEmpty(applicationData)
                ? null
                : Path.Combine(applicationData, ReactionVoiceCatalog.ProjectFolder, "personas");
        }

        public static string PathFor(string personasFolder, string personaId)
        {
            var id = CompanionMoodStore.PersonaFileId(personaId);
            if (string.IsNullOrEmpty(personasFolder) || id.Length == 0)
                return null;
            return Path.Combine(personasFolder, id + Extension);
        }

        public static string Hash(string description)
        {
            // FNV-1a 64-bit: stable, no crypto dependency and enough to notice an edit.
            ulong hash = 14695981039346656037UL;
            var text = description ?? string.Empty;
            for (var i = 0; i < text.Length; i++)
            {
                hash ^= text[i];
                hash *= 1099511628211UL;
            }
            return hash.ToString("x16");
        }

        public static bool TryRead(string personasFolder, string personaId, string description, out string text)
        {
            text = null;
            var path = PathFor(personasFolder, personaId);
            if (path == null || !File.Exists(path))
                return false;
            try
            {
                var read = ProtectedLocalFile.Read(path);
                if (read.Status != LocalReadStatus.Ready || string.IsNullOrEmpty(read.Text))
                    return false;
                object tree;
                if (!JsonTree.TryParse(read.Text, out tree))
                    return false;
                var root = tree as Dictionary<string, object>;
                if (root == null)
                    return false;
                var stored = JsonTree.String(root, "hash");
                if (!string.Equals(stored, Hash(description), StringComparison.Ordinal))
                    return false;
                text = JsonTree.String(root, "text");
                return !string.IsNullOrWhiteSpace(text);
            }
            catch (Exception)
            {
                text = null;
                return false;
            }
        }

        public static bool Save(string personasFolder, string personaId, string description, string text)
        {
            var path = PathFor(personasFolder, personaId);
            if (path == null || string.IsNullOrWhiteSpace(text))
                return false;
            try
            {
                Directory.CreateDirectory(personasFolder);
                return ProtectedLocalFile.Write(path, ToJson(description, text));
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Deletes the cache file for a persona. Returns false only when a file stayed.</summary>
        public static bool Clear(string personasFolder, string personaId)
        {
            var path = PathFor(personasFolder, personaId);
            try
            {
                if (path != null && File.Exists(path))
                    File.Delete(path);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>The stored JSON. Public so a test can read it back without the profile key.</summary>
        public static string ToJson(string description, string text)
        {
            var sb = new StringBuilder();
            sb.Append("{\"hash\":");
            Quote(sb, Hash(description));
            sb.Append(",\"text\":");
            Quote(sb, text);
            return sb.Append('}').ToString();
        }

        static void Quote(StringBuilder sb, string value)
        {
            sb.Append('"');
            var text = value ?? string.Empty;
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        // Other control characters and the line separators JSON readers trip on.
                        if (c < ' ' || c == (char)0x2028 || c == (char)0x2029)
                            sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else
                            sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }
    }
}
