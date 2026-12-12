using System;

namespace AICompanion.Core
{
    /// <summary>
    /// Which files under the ProjectLeia folder are private app data.
    /// Paths use forward slashes and are relative to that folder.
    /// </summary>
    public static class LocalDataInventory
    {
        public static string Normalize(string relativePath)
        {
            if (string.IsNullOrWhiteSpace(relativePath))
                return string.Empty;
            var text = relativePath.Trim().Replace('\\', '/');
            while (text.StartsWith("/", StringComparison.Ordinal))
                text = text.Substring(1);
            return text.ToLowerInvariant();
        }

        public static bool IsEncryptedFile(string relativePath)
        {
            var rel = Normalize(relativePath);
            if (rel.StartsWith("personas/", StringComparison.Ordinal))
                return IsPersonaFile(rel);

            if (rel.IndexOf('/') >= 0)
                return false;

            return rel == "settings.json"
                || rel == "personality.json"
                || IsMemoryName(rel)
                || IsDesktopToolLogName(rel)
                || IsTimelineName(rel)
                || IsVoiceName(rel)
                || IsPendingSessionName(rel)
                || IsHistoryName(rel)
                || IsMoodName(rel)
                || IsRelationshipName(rel)
                || IsInnocenceName(rel)
                || IsDesireName(rel)
                || IsHerSecretsName(rel)
                || IsIntimateSecretsName(rel)
                || IsSheetName(rel)
                || IsRoomName(rel)
                || IsHomeName(rel);
        }

        /// <summary>
        /// Files in the personas folder (JUH-278): her file (<c>&lt;id&gt;.json</c>), her picture
        /// (<c>&lt;id&gt;.picture</c>), her lorebook (<c>&lt;id&gt;.lorebook</c>) and her earlier versions
        /// (<c>history/&lt;id&gt;.json.&lt;time&gt;.bak</c>, JUH-154). All are encrypted.
        /// </summary>
        public static bool IsPersonaFile(string relativePath)
        {
            var rel = Normalize(relativePath);
            const string Personas = "personas/";
            const string History = "personas/history/";
            if (rel.StartsWith(History, StringComparison.Ordinal))
            {
                var name = rel.Substring(History.Length);
                return name.Length > 0 && name.IndexOf('/') < 0
                    && name.IndexOf(".json.", StringComparison.Ordinal) > 0
                    && name.EndsWith(".bak", StringComparison.Ordinal);
            }

            if (!rel.StartsWith(Personas, StringComparison.Ordinal))
                return false;
            var file = rel.Substring(Personas.Length);
            if (file.Length == 0 || file.IndexOf('/') >= 0)
                return false;
            return file.EndsWith(".json", StringComparison.Ordinal)
                || file.EndsWith(".picture", StringComparison.Ordinal)
                || file.EndsWith(".lorebook", StringComparison.Ordinal)
                || file.EndsWith(".condensed", StringComparison.Ordinal);
        }

        public static bool IsSecretFile(string relativePath)
        {
            var rel = Normalize(relativePath);
            return rel == "secrets.json" || rel == "private-api-key.json" || rel == "pisara-api-key.json";
        }

        public static bool IsRawCopy(string relativePath)
        {
            var rel = Normalize(relativePath);
            return rel.StartsWith("portraits/", StringComparison.Ordinal) && !rel.EndsWith("/", StringComparison.Ordinal);
        }

        public static bool IsExcluded(string relativePath)
        {
            var rel = Normalize(relativePath);
            var name = rel;
            var slash = rel.LastIndexOf('/');
            if (slash >= 0)
                name = rel.Substring(slash + 1);
            // JUH-165: the downloaded Whisper model is not the user's data: export skips it.
            if (rel.StartsWith("whisper/", StringComparison.Ordinal))
                return true;
            // JUH-274: paired phone keys are private transport secrets. Wipe removes them;
            // export leaves them out, like secrets.json.
            if (rel == "phone-link/devices.leia")
                return true;
            return name == InstallKeyFile.FileName
                || name.IndexOf(".unreadable-", StringComparison.Ordinal) >= 0
                || name.EndsWith(".writing", StringComparison.Ordinal)
                || name.EndsWith(".held", StringComparison.Ordinal)
                || name.IndexOf(".writing.", StringComparison.Ordinal) >= 0
                || name.IndexOf(".held.", StringComparison.Ordinal) >= 0;
        }

        /// <summary>JUH-291: the encrypted condensed-persona cache next to the persona.</summary>
        public static bool IsCondensedName(string fileName)
        {
            return Normalize(fileName).EndsWith(".condensed", StringComparison.Ordinal);
        }

        public static bool IsMemoryName(string fileName)
        {
            var name = Normalize(fileName);
            if (name == "memory.json")
                return true;
            return name.StartsWith("memory-", StringComparison.Ordinal) && name.EndsWith(".json", StringComparison.Ordinal);
        }

        /// <summary>Encrypted local audit of desktop tool requests (JUH-27).</summary>
        public static bool IsDesktopToolLogName(string fileName)
        {
            return string.Equals(Normalize(fileName), "desktop-tool-actions.json", StringComparison.Ordinal);
        }

        /// <summary>How she talks per persona (JUH-171): voice.json and voice-&lt;persona&gt;.json.</summary>
        public static bool IsVoiceName(string fileName)
        {
            var name = Normalize(fileName);
            if (name == "voice.json")
                return true;
            return name.StartsWith("voice-", StringComparison.Ordinal) && name.EndsWith(".json", StringComparison.Ordinal);
        }

        /// <summary>Her relationship timeline per persona (JUH-134): timeline.json and timeline-&lt;persona&gt;.json.</summary>
        public static bool IsTimelineName(string fileName)
        {
            var name = Normalize(fileName);
            if (name == "timeline.json")
                return true;
            return name.StartsWith("timeline-", StringComparison.Ordinal) && name.EndsWith(".json", StringComparison.Ordinal);
        }

        /// <summary>
        /// The encrypted sessions being handed to the next start (JUH-134): the old single
        /// pending-session.json and one pending-session-&lt;session&gt;.json per session.
        /// </summary>
        public static bool IsPendingSessionName(string fileName)
        {
            var name = Normalize(fileName);
            if (name == "pending-session.json")
                return true;
            return name.StartsWith("pending-session-", StringComparison.Ordinal) && name.EndsWith(".json", StringComparison.Ordinal);
        }

        /// <summary>Her mood per persona (JUH-103): mood.json and mood-&lt;persona&gt;.json.</summary>
        public static bool IsMoodName(string fileName)
        {
            var name = Normalize(fileName);
            if (name == "mood.json")
                return true;
            return name.StartsWith("mood-", StringComparison.Ordinal) && name.EndsWith(".json", StringComparison.Ordinal);
        }

        /// <summary>Her room per persona (JUH-250): room.json and room-&lt;persona&gt;.json (the morning greeting).</summary>
        public static bool IsRoomName(string fileName)
        {
            var name = Normalize(fileName);
            if (name == "room.json")
                return true;
            return name.StartsWith("room-", StringComparison.Ordinal) && name.EndsWith(".json", StringComparison.Ordinal);
        }

        /// <summary>
        /// Where she lives per persona (JUH-279): home.json and home-&lt;persona&gt;.json (her home choice and chapters), and
        /// the house's shared life per pack, homeworld-&lt;pack&gt;.json (phase 3).
        /// </summary>
        public static bool IsHomeName(string fileName)
        {
            var name = Normalize(fileName);
            if (name == "home.json")
                return true;
            if (name.StartsWith("homeworld-", StringComparison.Ordinal) && name.EndsWith(".json", StringComparison.Ordinal))
                return true;
            return name.StartsWith("home-", StringComparison.Ordinal) && name.EndsWith(".json", StringComparison.Ordinal);
        }

        /// <summary>Her relationship per persona (JUH-119): relationship.json and relationship-&lt;persona&gt;.json.</summary>
        public static bool IsRelationshipName(string fileName)
        {
            var name = Normalize(fileName);
            if (name == "relationship.json")
                return true;
            return name.StartsWith("relationship-", StringComparison.Ordinal) && name.EndsWith(".json", StringComparison.Ordinal);
        }

        /// <summary>Her Innocent–Perverted state per persona (JUH-116): innocence.json and innocence-&lt;persona&gt;.json.</summary>
        public static bool IsInnocenceName(string fileName)
        {
            var name = Normalize(fileName);
            if (name == "innocence.json")
                return true;
            return name.StartsWith("innocence-", StringComparison.Ordinal) && name.EndsWith(".json", StringComparison.Ordinal);
        }

        /// <summary>Her desire per persona (JUH-170): desire.json and desire-&lt;persona&gt;.json.</summary>
        public static bool IsDesireName(string fileName)
        {
            var name = Normalize(fileName);
            if (name == "desire.json")
                return true;
            return name.StartsWith("desire-", StringComparison.Ordinal) && name.EndsWith(".json", StringComparison.Ordinal);
        }

        /// <summary>
        /// Her secrets found per persona (JUH-123): her-secrets.json and her-secrets-&lt;persona&gt;.json.
        /// Not secrets.json, which is the API keys (<see cref="IsSecretFile"/>).
        /// </summary>
        public static bool IsHerSecretsName(string fileName)
        {
            var name = Normalize(fileName);
            if (name == "her-secrets.json")
                return true;
            return name.StartsWith("her-secrets-", StringComparison.Ordinal) && name.EndsWith(".json", StringComparison.Ordinal);
        }

        /// <summary>Her 18+ secrets per persona (JUH-125): intimate-secrets.json and intimate-secrets-&lt;persona&gt;.json.</summary>
        public static bool IsIntimateSecretsName(string fileName)
        {
            var name = Normalize(fileName);
            if (name == "intimate-secrets.json")
                return true;
            return name.StartsWith("intimate-secrets-", StringComparison.Ordinal) && name.EndsWith(".json", StringComparison.Ordinal);
        }

        /// <summary>Her character sheet per persona (JUH-117): sheet.json and sheet-&lt;persona&gt;.json.</summary>
        public static bool IsSheetName(string fileName)
        {
            var name = Normalize(fileName);
            if (name == "sheet.json")
                return true;
            return name.StartsWith("sheet-", StringComparison.Ordinal) && name.EndsWith(".json", StringComparison.Ordinal);
        }

        public static bool IsHistoryName(string fileName)
        {
            var name = Normalize(fileName);
            if (name == "chat-history.json")
                return true;
            if (name.StartsWith("chat-history-", StringComparison.Ordinal) && name.EndsWith(".json", StringComparison.Ordinal))
                return true;
            // JUH-295: encrypted backups made before a shrinking save.
            return name.StartsWith("chat-history", StringComparison.Ordinal)
                && name.IndexOf(".json.", StringComparison.Ordinal) > 0
                && name.EndsWith(".bak", StringComparison.Ordinal);
        }
    }
}
