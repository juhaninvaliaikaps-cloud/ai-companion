using System;
using System.Collections.Generic;
using System.Text;
using AICompanion.AI;
using AICompanion.Core;
using UnityEngine;

namespace AICompanion.UI
{
    public enum ChatHistoryReadOutcome
    {
        Empty = 0,
        Complete = 1,
        Partial = 2
    }

    /// <summary>
    /// The result of one history read. It never carries line text: a partial read can be
    /// reported without copying the user's private transcript into a log or a status line.
    /// </summary>
    public struct ChatHistoryReadResult
    {
        public ChatHistoryReadOutcome Outcome;
        public int EntriesRead;

        /// <summary>The zero-based index of the first entry that was not read.</summary>
        public int StoppedAtIndex;
        public string Reason;

        public bool Complete => Outcome == ChatHistoryReadOutcome.Complete;

        public static ChatHistoryReadResult Empty
        {
            get { return new ChatHistoryReadResult { Outcome = ChatHistoryReadOutcome.Empty, Reason = "empty file" }; }
        }

        public static ChatHistoryReadResult Partial(int entriesRead, string reason)
        {
            return new ChatHistoryReadResult
            {
                Outcome = ChatHistoryReadOutcome.Partial,
                EntriesRead = entriesRead,
                StoppedAtIndex = entriesRead,
                Reason = reason ?? "unreadable entry"
            };
        }

        public static ChatHistoryReadResult CompleteRead(int entriesRead)
        {
            return new ChatHistoryReadResult
            {
                Outcome = ChatHistoryReadOutcome.Complete,
                EntriesRead = entriesRead,
                StoppedAtIndex = entriesRead,
                Reason = "end of file"
            };
        }
    }

    /// <summary>
    /// Transcript file. Memory links store only local references and their displayed phrases.
    /// </summary>
    public static class ChatHistoryCodec
    {
        public const int MaxLines = 1000;

        [Serializable]
        sealed class MemoryLinksFile
        {
            public ChatMemoryLink[] links;
        }

        public static string Write(IReadOnlyList<ChatLine> lines)
        {
            var sb = new StringBuilder();
            sb.Append("{\"version\":1,\"lines\":[");
            var written = 0;
            if (lines != null)
            {
                // Keep the newest lines when the transcript is longer than the file cap.
                var kept = new List<ChatLine>();
                for (var i = 0; i < lines.Count; i++)
                {
                    var line = lines[i];
                    if (line == null || !line.KeepInHistory)
                        continue;
                    if (line.Streaming && string.IsNullOrEmpty(line.Text))
                        continue;
                    if (string.IsNullOrEmpty(line.Text))
                        continue;
                    kept.Add(line);
                }

                var start = Math.Max(0, kept.Count - MaxLines);
                for (var i = start; i < kept.Count; i++)
                {
                    var line = kept[i];
                    if (written > 0)
                        sb.Append(',');
                    sb.Append("{\"role\":");
                    JsonText.AppendString(sb, RoleName(line.Kind));
                    sb.Append(",\"text\":");
                    JsonText.AppendString(sb, line.Text);
                    if (line.LocalOnly)
                        sb.Append(",\"local\":true");
                    // JUH-174: a scene note or a change line keeps its colour after a restart.
                    if (line.Tag == ChatLineTag.Scene)
                        sb.Append(",\"tag\":\"scene\"");
                    else if (line.Tag == ChatLineTag.Change)
                        sb.Append(",\"tag\":\"change\",\"change\":").Append(line.Change.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    if (line.Adult)
                        sb.Append(",\"adult\":true");
                    if (line.MemoryLinks != null && line.MemoryLinks.Count > 0)
                    {
                        var links = new ChatMemoryLink[line.MemoryLinks.Count];
                        for (var j = 0; j < links.Length; j++)
                            links[j] = line.MemoryLinks[j];
                        sb.Append(",\"memoryLinks\":");
                        JsonText.AppendString(sb, JsonUtility.ToJson(new MemoryLinksFile { links = links }));
                    }
                    sb.Append('}');
                    written++;
                }
            }

            sb.Append("]}");
            return sb.ToString();
        }

        public static ChatHistoryReadResult ReadInto(string json, ChatConversation conversation)
        {
            if (conversation == null)
                return ChatHistoryReadResult.Empty;
            if (string.IsNullOrWhiteSpace(json))
                return ChatHistoryReadResult.Empty;

            var i = 0;
            var count = 0;
            while (count < MaxLines && i < json.Length)
            {
                var roleAt = json.IndexOf("\"role\"", i, StringComparison.Ordinal);
                if (roleAt < 0)
                {
                    return IsClosed(json)
                        ? ChatHistoryReadResult.CompleteRead(count)
                        : ChatHistoryReadResult.Partial(count, "truncated file");
                }
                var roleJson = json.Substring(roleAt);
                if (!JsonText.TryReadStringField(roleJson, "role", out var role))
                    return ChatHistoryReadResult.Partial(count,
                        roleJson.IndexOf('\\') >= 0 ? "role escape" : "role field");

                var textAt = json.IndexOf("\"text\"", roleAt + 6, StringComparison.Ordinal);
                if (textAt < 0)
                    return ChatHistoryReadResult.Partial(count, "missing text field");
                var textJson = json.Substring(textAt);
                if (!JsonText.TryReadStringField(textJson, "text", out var text))
                    return ChatHistoryReadResult.Partial(count,
                        textJson.IndexOf('\\') >= 0 ? "text escape" : "text field");

                var nextRole = json.IndexOf("\"role\"", textAt + 6, StringComparison.Ordinal);
                var end = nextRole < 0 ? json.Length : nextRole;
                var localOnly = json.IndexOf("\"local\":true", textAt, end - textAt, StringComparison.Ordinal) >= 0;
                var adult = json.IndexOf("\"adult\":true", textAt, end - textAt, StringComparison.Ordinal) >= 0;
                var tag = ChatLineTag.None;
                var change = 0;
                if (json.IndexOf("\"tag\":\"scene\"", textAt, end - textAt, StringComparison.Ordinal) >= 0)
                    tag = ChatLineTag.Scene;
                else if (json.IndexOf("\"tag\":\"change\"", textAt, end - textAt, StringComparison.Ordinal) >= 0)
                {
                    tag = ChatLineTag.Change;
                    change = ReadInt(json, "\"change\":", textAt, end);
                }

                if (conversation.ImportLine(ParseRole(role), text, localOnly, tag, change, adult, ReadLinks(json, textAt, end)))
                    count++;
                i = textAt + 6;
            }

            if (json.IndexOf("\"role\"", i, StringComparison.Ordinal) >= 0)
                return ChatHistoryReadResult.Partial(count, "line limit");
            return IsClosed(json)
                ? ChatHistoryReadResult.CompleteRead(count)
                : ChatHistoryReadResult.Partial(count, "truncated file");
        }

        /// <summary>Count entries without keeping their text.</summary>
        public static int CountEntries(string json)
        {
            return ReadInto(json, new ChatConversation()).EntriesRead;
        }

        static bool IsClosed(string json)
        {
            return json != null && json.TrimEnd().EndsWith("]}", StringComparison.Ordinal);
        }

        static ChatMemoryLink[] ReadLinks(string json, int start, int end)
        {
            var marker = json.IndexOf("\"memoryLinks\"", start, end - start, StringComparison.Ordinal);
            if (marker < 0 || !JsonText.TryReadStringField(json.Substring(marker, end - marker), "memoryLinks", out var data)
                || string.IsNullOrEmpty(data) || data.Length > 1024)
                return null;
            try { return JsonUtility.FromJson<MemoryLinksFile>(data)?.links; }
            catch (ArgumentException) { return null; }
        }

        /// <summary>The whole number after <paramref name="key"/> between <paramref name="from"/> and <paramref name="end"/>, or 0.</summary>
        static int ReadInt(string json, string key, int from, int end)
        {
            var at = json.IndexOf(key, from, end - from, StringComparison.Ordinal);
            if (at < 0)
                return 0;
            var i = at + key.Length;
            var value = 0;
            while (i < end && i < json.Length && char.IsDigit(json[i]))
            {
                value = value * 10 + (json[i] - '0');
                i++;
            }

            return value;
        }

        static string RoleName(ChatLineKind kind)
        {
            switch (kind)
            {
                case ChatLineKind.User:
                    return "user";
                case ChatLineKind.Assistant:
                    return "assistant";
                default:
                    return "note";
            }
        }

        static ChatLineKind ParseRole(string role)
        {
            if (string.Equals(role, "user", StringComparison.OrdinalIgnoreCase))
                return ChatLineKind.User;
            if (string.Equals(role, "assistant", StringComparison.OrdinalIgnoreCase))
                return ChatLineKind.Assistant;
            return ChatLineKind.System;
        }
    }
}
