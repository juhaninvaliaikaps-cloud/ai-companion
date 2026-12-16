using System;
using System.Collections.Generic;
using System.IO;
using AICompanion.Core;
using UnityEngine;

namespace AICompanion.UI
{
    /// <summary>
    /// One persona's history file. Load is the only place that turns a partial read into
    /// protection: once protected, this session cannot save over the file.
    /// </summary>
    public sealed class ChatHistoryStore
    {
        public const int KeepBackups = 3;

        public string Path { get; }
        public bool Protected { get; private set; }
        public ChatHistoryReadResult LastRead { get; private set; }

        public ChatHistoryStore(string path)
        {
            Path = path ?? string.Empty;
        }

        public ChatHistoryReadResult Load(ChatConversation conversation)
        {
            if (string.IsNullOrEmpty(Path))
                return ChatHistoryReadResult.Empty;

            var read = ProtectedLocalFile.Read(Path);
            if (read.Status == LocalReadStatus.Missing)
                return LastRead = ChatHistoryReadResult.Empty;
            if (read.Status != LocalReadStatus.Ready)
            {
                Protected = true;
                return LastRead = ChatHistoryReadResult.Partial(0, "file unreadable");
            }

            return Observe(ChatHistoryCodec.ReadInto(read.Text, conversation));
        }

        public ChatHistoryReadResult Observe(ChatHistoryReadResult result)
        {
            LastRead = result;
            if (result.Outcome == ChatHistoryReadOutcome.Partial)
                Protected = true;
            return result;
        }

        public void MarkUnreadable()
        {
            Protected = true;
            LastRead = ChatHistoryReadResult.Partial(0, "file unreadable");
        }

        public bool Save(ChatConversation conversation)
        {
            return conversation != null && SaveTranscript(ChatHistoryCodec.Write(conversation.Lines));
        }

        public bool SaveTranscript(string json)
        {
            if (Protected || json == null || string.IsNullOrEmpty(Path))
                return false;

            var nextCount = ChatHistoryCodec.CountEntries(json);
            var old = ProtectedLocalFile.Read(Path);
            if (old.Status == LocalReadStatus.Unreadable)
            {
                Protected = true;
                return false;
            }

            if (old.Status == LocalReadStatus.Ready)
            {
                var oldCount = ChatHistoryCodec.CountEntries(old.Text);
                if (nextCount < oldCount && !ChatHistoryBackup.Write(Path, old.Text, DateTime.UtcNow))
                    return false;
                if (nextCount < oldCount)
                    Debug.Log("Chat history backup: " + oldCount + " -> " + nextCount + " entries.");
            }

            if (!ProtectedLocalFile.Write(Path, json))
                return false;
            LastRead = ChatHistoryCodec.ReadInto(json, new ChatConversation());
            return true;
        }

        public void ClearProtection()
        {
            Protected = false;
            LastRead = default;
        }
    }

    /// <summary>Encrypted copies made before a save would make the transcript smaller.</summary>
    public static class ChatHistoryBackup
    {
        public static bool Write(string historyPath, string oldJson, DateTime utcNow)
        {
            if (string.IsNullOrEmpty(historyPath) || oldJson == null)
                return false;

            try
            {
                var stamp = utcNow.ToString("yyyyMMdd'T'HHmmssfff", System.Globalization.CultureInfo.InvariantCulture);
                var backup = historyPath + "." + stamp + ".bak";
                var n = 1;
                while (File.Exists(backup) && n < 50)
                {
                    backup = historyPath + "." + stamp + "-" + n.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".bak";
                    n++;
                }

                if (!ProtectedLocalFile.Write(backup, oldJson))
                    return false;
                Prune(historyPath);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("Chat history backup failed: " + e.GetType().Name);
                return false;
            }
        }

        static void Prune(string historyPath)
        {
            var folder = System.IO.Path.GetDirectoryName(historyPath);
            var prefix = System.IO.Path.GetFileName(historyPath) + ".";
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
                return;

            var files = new List<string>(Directory.GetFiles(folder, prefix + "*.bak"));
            files.Sort(StringComparer.Ordinal);
            for (var i = 0; i < files.Count - ChatHistoryStore.KeepBackups; i++)
            {
                try { File.Delete(files[i]); }
                catch (IOException) { }
            }
        }
    }
}
