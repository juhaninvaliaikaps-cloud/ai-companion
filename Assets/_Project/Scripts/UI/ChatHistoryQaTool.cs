using System;
using System.IO;
using AICompanion.Core;
using UnityEngine;

namespace AICompanion.UI
{
    /// <summary>
    /// QA-only reader. It prints where a history file stopped and why, and never prints a
    /// line of transcript text. Run with --history-read-check=&lt;path&gt;.
    /// </summary>
    public static class ChatHistoryQaTool
    {
        public const string Prefix = "--history-read-check=";

        /// <summary>Unity batch entry point: -executeMethod AICompanion.UI.ChatHistoryQaTool.RunFromCommandLine</summary>
        public static void RunFromCommandLine()
        {
            TryRun(Environment.GetCommandLineArgs());
        }

        public static bool TryRun(string[] args)
        {
            if (args == null)
                return false;

            var path = string.Empty;
            for (var i = 0; i < args.Length; i++)
            {
                if (args[i] != null && args[i].StartsWith(Prefix, StringComparison.Ordinal))
                {
                    path = args[i].Substring(Prefix.Length).Trim('"');
                    break;
                }
            }

            if (path.Length == 0)
                return false;

            var read = ProtectedLocalFile.ReadForDiagnostics(path);
            if (read.Status != LocalReadStatus.Ready)
            {
                Debug.Log("History read check: status=" + read.Status + " entries=0 stoppedAt=0 reason=file not readable");
                return true;
            }

            var result = ChatHistoryCodec.ReadInto(read.Text, new ChatConversation());
            Debug.Log("History read check: file=" + Path.GetFileName(path) +
                " entries=" + result.EntriesRead +
                " stoppedAt=" + result.StoppedAtIndex +
                " outcome=" + result.Outcome +
                " reason=" + result.Reason);
            return true;
        }
    }
}
