using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
namespace AICompanion.Core
{
    /// <summary>
    /// JUH-291: the condensed persona for the Light local profile. The file is per persona,
    /// encrypted with the profile key, keyed by a hash of the full description so a changed
    /// persona is condensed again. Wipe and export see it through the personas rule.
    /// </summary>
    public static class PersonaCondensedCache
    {
        public const int Budget = 3500;

        public static string PathFor(string personasFolder, string personaId)
        {
            if (string.IsNullOrWhiteSpace(personasFolder) || string.IsNullOrWhiteSpace(personaId))
                return null;
            return Path.Combine(personasFolder, personaId.Trim() + ".condensed");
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

        public static bool Save(string personasFolder, string personaId, string description, string text)
        {
            var path = PathFor(personasFolder, personaId);
            if (path == null || string.IsNullOrWhiteSpace(text))
                return false;
            var json = "{\"hash\":\"" + Hash(description) + "\",\"text\":\"" +
                       JsonEscape(text) + "\"}";
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
            return ProtectedLocalFile.Write(path, json);
        }

        public static void Clear(string personasFolder, string personaId)
        {
            var path = PathFor(personasFolder, personaId);
            if (path != null && File.Exists(path))
                File.Delete(path);
        }

        static string JsonEscape(string text)
        {
            return (text ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"")
                .Replace("\r", "\\r").Replace("\n", "\\n");
        }
    }
}

