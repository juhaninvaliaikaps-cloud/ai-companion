using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using AICompanion.Core;
using AICompanion.Memory;
using NUnit.Framework;
using UnityEngine;

namespace AICompanion.Tests.EditMode
{
    /// <summary>
    /// JUH-275: Player.log never holds chat text, memory text or secret text. The log helpers
    /// write lengths, counts and ids, and a source scan keeps the known leaks from coming back.
    /// </summary>
    public class LogPrivacyTests
    {
        const string PrivateWords = "the hot spring night with Aleksi";

        [Test]
        public void AwayLogLine_SaysHowItWent_NotTheMemory()
        {
            var away = new AwayEvent { Happened = true, WentWell = true, Text = PrivateWords };
            var line = WorldMemory.AwayLogLine(away);
            Assert.AreEqual("went well, " + PrivateWords.Length + " characters", line);
            StringAssert.DoesNotContain("Aleksi", line);
            Assert.AreEqual("went badly, 0 characters", WorldMemory.AwayLogLine(new AwayEvent { Happened = true }));
            Assert.AreEqual("nothing happened", WorldMemory.AwayLogLine(default(AwayEvent)));
        }

        [Test]
        public void SecretLogId_KeepsRealIds_HidesModelText()
        {
            Assert.AreEqual("k1", HerSecrets.LogId(" (K1) "));
            Assert.AreEqual("t2", HerSecrets.LogId("t2"));
            var line = HerSecrets.LogId(PrivateWords);
            Assert.AreEqual("(not an id, " + PrivateWords.Length + " characters)", line);
            StringAssert.DoesNotContain("Aleksi", line);
            Assert.AreEqual("(not an id, 0 characters)", HerSecrets.LogId(null));
        }

        [Test]
        public void RelationshipLogLine_DropsTheLabelAndTheReason()
        {
            var sheet = new CharacterSheet
            {
                source = CharacterSheet.SourceModel,
                relationship = new SheetRelationship
                {
                    role = "family",
                    label = "stepsister",
                    affection = 25f,
                    familiarity = 70f,
                    sharedHistory = true,
                    reason = PrivateWords,
                },
            };
            var line = PisaraReading.RelationshipLogLine(sheet);
            Assert.AreEqual("Relationship: family, affection 25, familiarity 70, shared past", line);
            StringAssert.DoesNotContain("stepsister", line);
            StringAssert.DoesNotContain("Aleksi", line);
            Assert.AreEqual("Relationship: none", PisaraReading.RelationshipLogLine(null));
        }

        /// <summary>Expressions that carry chat, memory, reading or secret text. None may reach a log call.</summary>
        static readonly Regex[] Forbidden =
        {
            new Regex(@"\baway\.Text\b"),
            new Regex(@"\bcue\.Secret\b"),
            new Regex(@"\bRelationshipLine\("),
            new Regex(@"\bchoice\.Line\b"),
            new Regex(@"\.RawReply\b"),
            new Regex(@"\.AwayText\b"),
            new Regex(@"\bPromptLine\b"),
            // Her character sheet's written text: reasons, secret phrases, backstory, kinks (JUH-250 gifts too).
            new Regex(@"\.reason\b"),
            new Regex(@"\.touchy\b"),
            new Regex(@"\.winsHerOver\b"),
            new Regex(@"\.backstory\b"),
            new Regex(@"\.detail\b"),
        };

        [Test]
        public void SourceScan_NoKnownTextLeaksInLogCalls()
        {
            var scripts = Path.Combine(Application.dataPath, "_Project", "Scripts");
            var offenders = new List<string>();
            foreach (var file in Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories))
            {
                var lines = File.ReadAllLines(file);
                for (var i = 0; i < lines.Length; i++)
                {
                    if (lines[i].IndexOf("Debug.Log", StringComparison.Ordinal) < 0 || lines[i].TrimStart().StartsWith("//", StringComparison.Ordinal))
                        continue;

                    // The whole call, up to the semicolon that ends it.
                    var call = new StringBuilder();
                    for (var j = i; j < lines.Length && j < i + 8; j++)
                    {
                        call.Append(lines[j]).Append(' ');
                        if (lines[j].TrimEnd().EndsWith(";", StringComparison.Ordinal))
                            break;
                    }

                    var text = call.ToString();
                    foreach (var rule in Forbidden)
                    {
                        if (rule.IsMatch(text.Replace("HerSecrets.LogId(cue.Secret)", string.Empty)))
                            offenders.Add(file.Substring(scripts.Length + 1) + ":" + (i + 1) + ": " + lines[i].Trim());
                    }
                }
            }

            Assert.IsEmpty(offenders, "log calls that may write chat, memory or secret text:\n" + string.Join("\n", offenders));
        }
    }
}
