using System.Collections.Generic;
using System.Reflection;
using AICompanion.AI;
using AICompanion.Core;
using AICompanion.UI;
using NUnit.Framework;
using UnityEngine;

namespace AICompanion.Tests.EditMode
{
    /// <summary>JUH-171: she keeps her manner and stops reusing stock phrases.</summary>
    public sealed class ChatVoiceTests
    {
        // ---- Repeated phrases --------------------------------------------------------------------

        [Test]
        public void JussisCase_CantJust_IsNamed()
        {
            var replies = new List<string>
            {
                "\"You can't just—\" *She starts, her cheeks burning.* \"That's not fair.\"",
                "\"We can't just... do this here,\" she whispers.",
                "*She looks away.* \"I can't just pretend nothing happened.\"",
            };
            var phrases = RepeatedPhrases.Find(replies);
            CollectionAssert.Contains(phrases, "can't just");
            StringAssert.Contains("\"can't just\"", RepeatedPhrases.Line(phrases));
        }

        [Test]
        public void SmallWordsAlone_AndTooFewReplies_NameNothing()
        {
            Assert.AreEqual(0, RepeatedPhrases.Find(new List<string> { "one of the best", "most of the time", "out of the blue" }).Count, "\"of the\" is never named");
            Assert.AreEqual(0, RepeatedPhrases.Find(new List<string> { "can't just", "can't just" }).Count, "needs three replies");
            Assert.AreEqual(0, RepeatedPhrases.Find(null).Count);
            Assert.AreEqual(string.Empty, RepeatedPhrases.Line(new List<string>()));
        }

        [Test]
        public void TheLongestPhrase_IsNamedOnce()
        {
            var replies = new List<string>
            {
                "Her cheeks flushed red at that.",
                "Again her cheeks flushed red.",
                "She laughed, her cheeks flushed red.",
            };
            var phrases = RepeatedPhrases.Find(replies);
            CollectionAssert.Contains(phrases, "her cheeks flushed red");
            CollectionAssert.DoesNotContain(phrases, "cheeks flushed", "inside the longer one");
            Assert.LessOrEqual(phrases.Count, RepeatedPhrases.MaxPhrases);
        }

        [Test]
        public void Words_AreLowerCase_WithStraightApostrophes()
        {
            CollectionAssert.AreEqual(new[] { "you", "can't", "just" }, RepeatedPhrases.Words("You can’t just—"));
        }

        [Test]
        public void OnlyTheLastFiveRepliesCount()
        {
            var replies = new List<string> { "can't just", "can't just", "can't just", "a", "b", "c", "d", "e" };
            Assert.AreEqual(0, RepeatedPhrases.Find(replies).Count);
        }

        // ---- Her manner -------------------------------------------------------------------------

        [Test]
        public void ASelfAssuredLeader_KeepsHerMannerInRomanticScenes()
        {
            var axes = TemperamentAxes.Neutral();
            axes.Set(TemperamentAxes.Assertiveness, 85f);
            axes.Set(TemperamentAxes.Confidence, 90f);
            axes.Set(TemperamentAxes.Directness, 75f);
            var line = PersonaManner.Line(axes);
            StringAssert.Contains("takes the lead", line);
            StringAssert.Contains("self-assured", line);
            StringAssert.Contains("says what she means", line);
            StringAssert.Contains("romantic and intimate ones included", line);
            StringAssert.Contains(PersonaManner.NotTimid, line);
        }

        [Test]
        public void AnInsecureOne_IsNotToldToBeBold_AndTheMiddleSaysNothing()
        {
            var axes = TemperamentAxes.Neutral();
            axes.Set(TemperamentAxes.Confidence, 15f);
            var line = PersonaManner.Line(axes);
            StringAssert.Contains("insecure", line);
            StringAssert.DoesNotContain(PersonaManner.NotTimid, line);

            Assert.AreEqual(string.Empty, PersonaManner.Line(TemperamentAxes.Neutral()));
            Assert.AreEqual(string.Empty, PersonaManner.Line(null));

            PersonaMannerNow.Set(axes);
            StringAssert.StartsWith("Persona.\nHer manner:", PersonaMannerNow.Append("Persona."));
            PersonaMannerNow.Reset();
            Assert.AreEqual("Persona.", PersonaMannerNow.Append("Persona."));
        }

        [TestCase(1, "Let the user lead")]
        [TestCase(3, "Let the user lead")]
        [TestCase(4, "")]
        [TestCase(5, "")]
        [TestCase(6, "")]
        [TestCase(7, "Ask at most one")]
        [TestCase(8, "Ask at most one")]
        [TestCase(9, "one specific follow-up")]
        [TestCase(10, "one specific follow-up")]
        public void CuriosityRuleMatchesTheVisibleStep(int step, string expected)
        {
            var axes = TemperamentAxes.Neutral();
            axes.Set(TemperamentAxes.Curiosity, TemperamentSteps.ValueForStep(step));
            var line = PersonaManner.CuriosityLine(axes);
            if (expected.Length == 0)
                Assert.AreEqual(string.Empty, line);
            else
                StringAssert.Contains(expected, line);
        }

        [Test]
        public void LiveCuriosityFollowsCachedVoiceOnlyForOrdinaryChat()
        {
            var host = new GameObject("Chat prompt test");
            host.SetActive(false);
            try
            {
                var chat = host.AddComponent<ChatPanel>();
                var prompt = typeof(ChatPanel).GetMethod("PersonaPrompt", BindingFlags.Instance | BindingFlags.NonPublic);
                string Build(bool ordinaryChat) => (string)prompt.Invoke(chat, new object[] { ordinaryChat, false });
                var axes = TemperamentAxes.Neutral();
                axes.Set(TemperamentAxes.Curiosity, 100);
                PersonaMannerNow.Set(axes);
                VoiceNow.Reset();
                StringAssert.Contains("one specific follow-up", Build(true));

                VoiceNow.Set("Cached voice calibration.", null, null);
                StringAssert.Contains("Cached voice calibration.\n\nConversation curiosity:", Build(true));
                StringAssert.DoesNotContain("Conversation curiosity:", Build(false));

                axes.Set(TemperamentAxes.Curiosity, 0);
                PersonaMannerNow.Set(axes);
                StringAssert.Contains("Let the user lead", Build(true));
                StringAssert.DoesNotContain("one specific follow-up", Build(true));
                PersonaMannerNow.Reset();
                StringAssert.DoesNotContain("Conversation curiosity:", Build(true));
            }
            finally
            {
                PersonaMannerNow.Reset();
                VoiceNow.Reset();
                Object.DestroyImmediate(host);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CurrentInitiativeAndDirectnessReachOnlyOrdinaryChat(bool cachedVoice)
        {
            var host = new GameObject("Chat style prompt test");
            host.SetActive(false);
            try
            {
                var chat = host.AddComponent<ChatPanel>();
                var prompt = typeof(ChatPanel).GetMethod("PersonaPrompt", BindingFlags.Instance | BindingFlags.NonPublic);
                string Build(bool ordinary, bool interaction = false) =>
                    (string)prompt.Invoke(chat, new object[] { ordinary, interaction });
                VoiceNow.Set(cachedVoice ? "Fixed voice calibration." : string.Empty, null, null);
                var axes = TemperamentAxes.Neutral();
                PersonaMannerNow.Set(axes);
                var neutral = Build(true);
                StringAssert.DoesNotContain("Initiative:", neutral);
                StringAssert.DoesNotContain("Directness:", neutral);
                axes.Set(TemperamentAxes.Assertiveness, TemperamentSteps.ValueForStep(9));
                axes.Set(TemperamentAxes.Directness, TemperamentSteps.ValueForStep(2));
                PersonaMannerNow.Set(axes);
                var first = Build(true);
                StringAssert.Contains("propose one specific action to try now", first);
                StringAssert.Contains("Start with a relevant observation", first);
                if (cachedVoice)
                    StringAssert.Contains("Fixed voice calibration.\n\nInitiative:", first);
                StringAssert.DoesNotContain("Initiative:", Build(false));
                StringAssert.DoesNotContain("Directness:", Build(true, interaction: true));

                axes.Set(TemperamentAxes.Assertiveness, TemperamentSteps.ValueForStep(2));
                axes.Set(TemperamentAxes.Directness, TemperamentSteps.ValueForStep(9));
                PersonaMannerNow.Set(axes);
                var second = Build(true);
                StringAssert.Contains("Leave the next move with the user", second);
                StringAssert.Contains("State your take plainly in the first sentence", second);
                StringAssert.DoesNotContain("propose one specific action to try now", second);
            }
            finally
            {
                PersonaMannerNow.Reset();
                VoiceNow.Reset();
                Object.DestroyImmediate(host);
            }
        }

        // JUH-236: Openness and Playfulness, live in ordinary chat like the three above, with the same
        // ends as Assertiveness and Directness: stored 30 or less (steps 1-3) and 70 or more (steps 8-10).
        [TestCase(TemperamentAxes.Openness, 2, "Keep your own feelings, memories and private life mostly to yourself")]
        [TestCase(TemperamentAxes.Openness, 3, "Keep your own feelings, memories and private life mostly to yourself")]
        [TestCase(TemperamentAxes.Openness, 5, "")]
        [TestCase(TemperamentAxes.Openness, 7, "")]
        [TestCase(TemperamentAxes.Openness, 8, "Share a little of yourself in most replies")]
        [TestCase(TemperamentAxes.Openness, 9, "Share a little of yourself in most replies")]
        [TestCase(TemperamentAxes.Playfulness, 2, "Do not tease the user, joke or use wordplay")]
        [TestCase(TemperamentAxes.Playfulness, 3, "Do not tease the user, joke or use wordplay")]
        [TestCase(TemperamentAxes.Playfulness, 5, "")]
        [TestCase(TemperamentAxes.Playfulness, 7, "")]
        [TestCase(TemperamentAxes.Playfulness, 8, "one friendly tease or small joke")]
        [TestCase(TemperamentAxes.Playfulness, 9, "one friendly tease or small joke")]
        public void OpennessAndPlayfulness_HaveALineOnlyAtTheEnds(int axis, int step, string expected)
        {
            var axes = TemperamentAxes.Neutral();
            axes.Set(axis, TemperamentSteps.ValueForStep(step));
            var line = PersonaManner.ConversationLine(axes);
            var label = axis == TemperamentAxes.Openness ? "Openness:" : "Playfulness:";
            if (expected.Length == 0)
                StringAssert.DoesNotContain(label, line, "the middle keeps her current behaviour");
            else
                StringAssert.Contains(expected, line);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OpennessAndPlayfulness_ReachOrdinaryChat_WithAndWithoutCachedVoice(bool cachedVoice)
        {
            var host = new GameObject("Openness and playfulness prompt test");
            host.SetActive(false);
            try
            {
                var chat = host.AddComponent<ChatPanel>();
                var prompt = typeof(ChatPanel).GetMethod("PersonaPrompt", BindingFlags.Instance | BindingFlags.NonPublic);
                string Build(bool ordinary, bool interaction = false) =>
                    (string)prompt.Invoke(chat, new object[] { ordinary, interaction });
                VoiceNow.Set(cachedVoice ? "Fixed voice calibration." : string.Empty, null, null);
                var axes = TemperamentAxes.Neutral();
                axes.Set(TemperamentAxes.Openness, TemperamentSteps.ValueForStep(9));
                axes.Set(TemperamentAxes.Playfulness, TemperamentSteps.ValueForStep(2));
                PersonaMannerNow.Set(axes);
                var first = Build(true);
                StringAssert.Contains("Share a little of yourself in most replies", first);
                StringAssert.Contains("Do not tease the user, joke or use wordplay", first);
                if (cachedVoice)
                    StringAssert.Contains("Fixed voice calibration.\n\nOpenness:", first, "after the voice block, so the slider wins");
                StringAssert.DoesNotContain("Openness:", Build(false), "not for screen, game or other requests");
                StringAssert.DoesNotContain("Playfulness:", Build(true, interaction: true), "not for avatar interactions");

                axes.Set(TemperamentAxes.Openness, TemperamentSteps.ValueForStep(2));
                axes.Set(TemperamentAxes.Playfulness, TemperamentSteps.ValueForStep(9));
                PersonaMannerNow.Set(axes);
                var second = Build(true);
                StringAssert.Contains("Keep your own feelings, memories and private life mostly to yourself", second);
                StringAssert.Contains("one friendly tease or small joke", second);
                StringAssert.DoesNotContain("Share a little of yourself", second);
            }
            finally
            {
                PersonaMannerNow.Reset();
                VoiceNow.Reset();
                Object.DestroyImmediate(host);
            }
        }

        // JUH-248: Warmth and Energy in ordinary chat, after the voice block, with the same ends.
        [TestCase(TemperamentAxes.Warmth, 2, "Keep a cool, matter-of-fact distance")]
        [TestCase(TemperamentAxes.Warmth, 5, "")]
        [TestCase(TemperamentAxes.Warmth, 9, "Be openly warm and affectionate")]
        [TestCase(TemperamentAxes.Energy, 2, "Keep it calm and low-key")]
        [TestCase(TemperamentAxes.Energy, 5, "")]
        [TestCase(TemperamentAxes.Energy, 9, "Be lively and animated")]
        public void WarmthAndEnergy_HaveALineOnlyAtTheEnds(int axis, int step, string expected)
        {
            var axes = TemperamentAxes.Neutral();
            axes.Set(axis, TemperamentSteps.ValueForStep(step));
            var line = PersonaManner.ConversationLine(axes);
            var label = axis == TemperamentAxes.Warmth ? "Warmth:" : "Energy:";
            if (expected.Length == 0)
                StringAssert.DoesNotContain(label, line);
            else
                StringAssert.Contains(expected, line);
        }

        [Test]
        public void LowDirectnessAndAssertiveness_AreStricter()
        {
            // JUH-248: with a cached voice the cloud model folded its opinion into the first sentence and
            // still proposed a plan at step 2.
            var axes = TemperamentAxes.Neutral();
            axes.Set(TemperamentAxes.Directness, TemperamentSteps.ValueForStep(2));
            axes.Set(TemperamentAxes.Assertiveness, TemperamentSteps.ValueForStep(2));
            var line = PersonaManner.ConversationLine(axes);
            StringAssert.Contains("your first sentence holds no opinion or recommendation", line);
            StringAssert.Contains("Do not propose a specific action or plan of your own", line);
        }

        // JUH-247: Confidence in ordinary chat, after the voice block, with the same ends.
        [TestCase(2, "Sound a little unsure of yourself")]
        [TestCase(3, "Sound a little unsure of yourself")]
        [TestCase(5, "")]
        [TestCase(7, "")]
        [TestCase(8, "Sound sure of yourself in every scene, intimate ones included")]
        [TestCase(9, "Sound sure of yourself in every scene, intimate ones included")]
        public void Confidence_HasALineOnlyAtTheEnds(int step, string expected)
        {
            var axes = TemperamentAxes.Neutral();
            axes.Set(TemperamentAxes.Confidence, TemperamentSteps.ValueForStep(step));
            var line = PersonaManner.ConversationLine(axes);
            if (expected.Length == 0)
                StringAssert.DoesNotContain("Confidence:", line);
            else
                StringAssert.Contains(expected, line);
        }

        [Test]
        public void Confidence_ReachesOrdinaryChat_WithACachedVoice()
        {
            var host = new GameObject("Confidence prompt test");
            host.SetActive(false);
            try
            {
                var chat = host.AddComponent<ChatPanel>();
                var prompt = typeof(ChatPanel).GetMethod("PersonaPrompt", BindingFlags.Instance | BindingFlags.NonPublic);
                VoiceNow.Set("Fixed voice calibration.", null, null);
                var axes = TemperamentAxes.Neutral();
                axes.Set(TemperamentAxes.Confidence, TemperamentSteps.ValueForStep(9));
                PersonaMannerNow.Set(axes);
                var built = (string)prompt.Invoke(chat, new object[] { true, false });
                StringAssert.Contains("Fixed voice calibration.\n\nConfidence:", built, "after the voice block, so the slider wins");
            }
            finally
            {
                PersonaMannerNow.Reset();
                VoiceNow.Reset();
                Object.DestroyImmediate(host);
            }
        }

        // JUH-236: the local route's per-turn rule for the low ends.
        [Test]
        public void LocalTurnRule_NamesOnlyTheLowEnds()
        {
            var axes = TemperamentAxes.Neutral();
            Assert.AreEqual(string.Empty, PersonaTurnRule.ForLocal(axes), "the middle adds nothing");
            Assert.AreEqual(string.Empty, PersonaTurnRule.ForLocal(null));

            axes.Set(TemperamentAxes.Openness, TemperamentSteps.ValueForStep(9));
            axes.Set(TemperamentAxes.Playfulness, TemperamentSteps.ValueForStep(9));
            axes.Set(TemperamentAxes.Curiosity, TemperamentSteps.ValueForStep(9));
            Assert.AreEqual(string.Empty, PersonaTurnRule.ForLocal(axes), "the high ends work from the system prompt");

            axes.Set(TemperamentAxes.Openness, TemperamentSteps.ValueForStep(2));
            Assert.AreEqual("(For this reply: " + PersonaTurnRule.NothingAboutHerself + ".)", PersonaTurnRule.ForLocal(axes));

            axes.Set(TemperamentAxes.Playfulness, TemperamentSteps.ValueForStep(3));
            axes.Set(TemperamentAxes.Curiosity, TemperamentSteps.ValueForStep(2));
            Assert.AreEqual("(For this reply: " + PersonaTurnRule.NothingAboutHerself + "; "
                + PersonaTurnRule.NoQuestion + "; " + PersonaTurnRule.NoJokes + ".)", PersonaTurnRule.ForLocal(axes), "one instruction");

            axes.Set(TemperamentAxes.Openness, TemperamentSteps.ValueForStep(4));
            axes.Set(TemperamentAxes.Playfulness, TemperamentSteps.ValueForStep(4));
            axes.Set(TemperamentAxes.Curiosity, TemperamentSteps.ValueForStep(4));
            Assert.AreEqual(string.Empty, PersonaTurnRule.ForLocal(axes), "step 4 is not an end");
        }

        // JUH-242: the low ends of Directness and Assertiveness get a rule too; the high ends don't.
        [TestCase(TemperamentAxes.Directness, 2, PersonaTurnRule.ObservationFirst)]
        [TestCase(TemperamentAxes.Directness, 3, PersonaTurnRule.ObservationFirst)]
        [TestCase(TemperamentAxes.Directness, 5, "")]
        [TestCase(TemperamentAxes.Directness, 9, "")]
        [TestCase(TemperamentAxes.Assertiveness, 2, PersonaTurnRule.NoNextStep)]
        [TestCase(TemperamentAxes.Assertiveness, 3, PersonaTurnRule.NoNextStep)]
        [TestCase(TemperamentAxes.Assertiveness, 5, "")]
        [TestCase(TemperamentAxes.Assertiveness, 9, "")]
        public void LocalTurnRule_DirectnessAndAssertiveness_LowEndsOnly(int axis, int step, string expected)
        {
            var axes = TemperamentAxes.Neutral();
            axes.Set(axis, TemperamentSteps.ValueForStep(step));
            var rule = PersonaTurnRule.ForLocal(axes);
            if (expected.Length == 0)
                Assert.AreEqual(string.Empty, rule);
            else
                Assert.AreEqual("(For this reply: " + expected + ".)", rule);
        }

        // JUH-248: the cloud route's rule covers Warmth at both ends; JUH-261 adds low Confidence only.
        [TestCase(TemperamentAxes.Confidence, 2, PersonaTurnRule.ConfidenceLow)]
        [TestCase(TemperamentAxes.Confidence, 3, PersonaTurnRule.ConfidenceLow)]
        [TestCase(TemperamentAxes.Confidence, 5, "")]
        [TestCase(TemperamentAxes.Confidence, 9, "")]
        [TestCase(TemperamentAxes.Warmth, 2, PersonaTurnRule.WarmthLow)]
        [TestCase(TemperamentAxes.Warmth, 3, PersonaTurnRule.WarmthLow)]
        [TestCase(TemperamentAxes.Warmth, 5, "")]
        [TestCase(TemperamentAxes.Warmth, 8, PersonaTurnRule.WarmthHigh)]
        [TestCase(TemperamentAxes.Warmth, 9, PersonaTurnRule.WarmthHigh)]
        [TestCase(TemperamentAxes.Directness, 2, "")]
        [TestCase(TemperamentAxes.Openness, 2, "")]
        [TestCase(TemperamentAxes.Assertiveness, 2, "")]
        public void CloudTurnRule_WarmthAndLowConfidence(int axis, int step, string expected)
        {
            var axes = TemperamentAxes.Neutral();
            axes.Set(axis, TemperamentSteps.ValueForStep(step));
            var rule = PersonaTurnRule.ForCloud(axes);
            if (expected.Length == 0)
                Assert.AreEqual(string.Empty, rule);
            else
                Assert.AreEqual("(For this reply: " + expected + ".)", rule);
            Assert.AreEqual(string.Empty, PersonaTurnRule.ForCloud(null));
        }

        [Test]
        public void CloudTurnRule_WarmthAndLowConfidence_ShareOneLine()
        {
            var axes = TemperamentAxes.Neutral();
            axes.Set(TemperamentAxes.Warmth, TemperamentSteps.ValueForStep(9));
            axes.Set(TemperamentAxes.Confidence, TemperamentSteps.ValueForStep(2));

            Assert.AreEqual("(For this reply: " + PersonaTurnRule.WarmthHigh + "; " + PersonaTurnRule.ConfidenceLow + ".)",
                PersonaTurnRule.ForCloud(axes));
        }

        [Test]
        public void CloudConfidenceRule_DescribesTheEffect_NotAPhrase()
        {
            // Like the Warmth rule: a rule that names a hedge gets the same hedge back every reply.
            StringAssert.DoesNotContain("I think", PersonaTurnRule.ConfidenceLow);
            StringAssert.DoesNotContain("maybe", PersonaTurnRule.ConfidenceLow);
            StringAssert.Contains("don't reuse", PersonaTurnRule.ConfidenceLow);
        }

        [Test]
        public void CloudWarmthRule_DescribesTheEffect_NotAPhrase()
        {
            // JUH-248 review: a per-turn rule that names a phrase gets the same sentence back every reply.
            StringAssert.DoesNotContain("glad", PersonaTurnRule.WarmthHigh);
            StringAssert.DoesNotContain("say ", PersonaTurnRule.WarmthHigh);
            StringAssert.Contains("don't repeat an affectionate phrase", PersonaTurnRule.WarmthHigh);
        }

        [Test]
        public void DirectnessLines_SayTheyOutrankTheVoiceStyle()
        {
            // JUH-242: with a cached voice, the block's own style decided how she opened a reply.
            var axes = TemperamentAxes.Neutral();
            axes.Set(TemperamentAxes.Directness, TemperamentSteps.ValueForStep(2));
            var low = PersonaManner.ConversationLine(axes);
            StringAssert.Contains("Directness: This sets how a reply opens, over any voice style above.", low);
            StringAssert.Contains("Start with a relevant observation", low);
            axes.Set(TemperamentAxes.Directness, TemperamentSteps.ValueForStep(9));
            var high = PersonaManner.ConversationLine(axes);
            StringAssert.Contains("Directness: This sets how a reply opens, over any voice style above.", high);
            StringAssert.Contains("State your take plainly in the first sentence", high);
            axes.Set(TemperamentAxes.Directness, TemperamentSteps.ValueForStep(5));
            StringAssert.DoesNotContain("Directness:", PersonaManner.ConversationLine(axes), "the middle adds nothing");
        }

        [Test]
        public void TurnRule_EachRouteGetsItsOwn_AfterTheReminder()
        {
            const string reminder = "(Start your reply with your cue tag.)";
            const string rule = "(For this reply: no jokes or teasing.)";
            const string cloud = "(For this reply: be warm.)";
            Assert.AreEqual(reminder + "\n" + rule, PersonaTurnRule.Reminder(reminder, rule, cloud, true, false));
            Assert.AreEqual(reminder + "\n" + cloud, PersonaTurnRule.Reminder(reminder, rule, cloud, false, false), "the cloud route gets its own rule");
            Assert.AreEqual(reminder, PersonaTurnRule.Reminder(reminder, rule, string.Empty, false, false), "never the local rule on the cloud route");
            Assert.AreEqual(reminder, PersonaTurnRule.Reminder(reminder, rule, cloud, true, true), "not for avatar interactions");
            Assert.AreEqual(reminder, PersonaTurnRule.Reminder(reminder, rule, cloud, false, true), "not for avatar interactions");
            Assert.AreEqual(reminder, PersonaTurnRule.Reminder(reminder, string.Empty, cloud, true, false));
            Assert.AreEqual(rule, PersonaTurnRule.Reminder(null, rule, cloud, true, false));

            var axes = TemperamentAxes.Neutral();
            axes.Set(TemperamentAxes.Playfulness, TemperamentSteps.ValueForStep(2));
            try
            {
                PersonaMannerNow.Set(axes);
                Assert.AreEqual("(For this reply: " + PersonaTurnRule.NoJokes + ".)", PersonaMannerNow.LocalTurnRule);
                Assert.AreEqual(string.Empty, PersonaMannerNow.CloudTurnRule, "low Playfulness works on the cloud route");
                axes.Set(TemperamentAxes.Warmth, TemperamentSteps.ValueForStep(9));
                PersonaMannerNow.Set(axes);
                Assert.AreEqual("(For this reply: " + PersonaTurnRule.WarmthHigh + ".)", PersonaMannerNow.CloudTurnRule);
                PersonaMannerNow.Reset();
                Assert.AreEqual(string.Empty, PersonaMannerNow.LocalTurnRule);
                Assert.AreEqual(string.Empty, PersonaMannerNow.CloudTurnRule);
            }
            finally
            {
                PersonaMannerNow.Reset();
            }
        }

        // ---- Sampler settings -------------------------------------------------------------------

        [Test]
        public void HerReplies_GetTheRepeatPenalty_OtherRequestsDoNot()
        {
            var messages = new List<ChatMessage> { new ChatMessage(ChatRole.User, "hi") };
            var chat = OllamaChatJson.Build("demo", 0.7f, 64, "persona", messages, 8192, true);
            StringAssert.Contains("\"repeat_penalty\":1.08", chat);
            StringAssert.Contains("\"repeat_last_n\":1024", chat);
            StringAssert.Contains("\"min_p\":0.05", chat);
            StringAssert.Contains("\"temperature\":0.7", chat, "the user's temperature is kept");

            var reading = OllamaChatJson.Build("demo", 0.3f, 64, "read", messages, 8192);
            StringAssert.DoesNotContain("repeat_penalty", reading);

            var conversation = new ChatConversation();
            Assert.IsTrue(conversation.BuildRequest("persona", 0.7f, 64).Roleplay, "the conversation is her talking");
            Assert.IsFalse(new ChatRequest().Roleplay);
        }
    }
}
