using System;
using System.Collections.Generic;
using System.IO;
using AICompanion.UI;
using NUnit.Framework;
using UnityEngine;

namespace AICompanion.Tests.EditMode
{
    /// <summary>
    /// JUH-277: routing keeps private mode and the 18+ gate on the local model, and the cloud
    /// provider refuses any request marked <c>BlockCloud</c> as a backstop. Every request that can
    /// carry private text sets that mark, so a routing mistake can't reach the cloud.
    /// </summary>
    public class PrivateBackstopTests
    {
        [Test]
        public void SceneDigest_LocalDigestIsMarked()
        {
            Assert.IsTrue(SceneDigest.BuildRequest("Earlier.", "User: hi", true).BlockCloud);
            Assert.IsFalse(SceneDigest.BuildRequest("Earlier.", "User: hi", false).BlockCloud);
            Assert.IsFalse(SceneDigest.BuildRequest("Earlier.", "User: hi").BlockCloud);
        }

        /// <summary>/search works in private mode, but the user is told the search words leave the PC.</summary>
        [Test]
        public void WebSearch_PrivateModeSaysTheWordsLeaveThePc()
        {
            Assert.AreEqual(WebSearchNotice.Public, WebSearchNotice.Line(false));
            StringAssert.Contains("Google News", WebSearchNotice.Line(true));
            StringAssert.Contains("stays on this PC", WebSearchNotice.Line(true));
        }

        /// <summary>
        /// Files whose requests are allowed without a <c>BlockCloud</c> line, and why. Anything else
        /// that builds a <c>ChatRequest</c> must set it.
        /// </summary>
        static readonly Dictionary<string, string> Allowed = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // Cloud-only features: they refuse before building the request while private mode or the 18+ gate is on.
            { "ChatPanel.Describe.cs", "cloud only, refuses when KeepsLocal" },
            { "ChatPanel.Games.cs", "cloud only, refuses when KeepsLocal" },
            // The chat request builder: the caller's options set BlockCloud right after the request is built.
            { "ChatConversation.cs", "set from the send options" },
        };

        [Test]
        public void SourceScan_EveryChatRequestSetsTheCloudBackstop()
        {
            var scripts = Path.Combine(Application.dataPath, "_Project", "Scripts");
            var offenders = new List<string>();
            foreach (var file in Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories))
            {
                var name = Path.GetFileName(file);
                if (Allowed.ContainsKey(name))
                    continue;
                var text = File.ReadAllText(file);
                var at = 0;
                while ((at = text.IndexOf("new ChatRequest", at, StringComparison.Ordinal)) >= 0)
                {
                    var end = text.IndexOf("};", at, StringComparison.Ordinal);
                    var body = end > at ? text.Substring(at, end - at) : text.Substring(at, Math.Min(600, text.Length - at));
                    if (body.IndexOf("BlockCloud", StringComparison.Ordinal) < 0)
                    {
                        var line = 1;
                        for (var i = 0; i < at; i++)
                        {
                            if (text[i] == '\n')
                                line++;
                        }

                        offenders.Add(file.Substring(scripts.Length + 1) + ":" + line);
                    }

                    at += "new ChatRequest".Length;
                }
            }

            Assert.IsEmpty(offenders, "ChatRequests without BlockCloud (set it, or add the file to Allowed with a reason):\n" + string.Join("\n", offenders));
        }
    }
}
