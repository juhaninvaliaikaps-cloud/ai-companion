using System.Collections.Generic;
using AICompanion.AI;
using AICompanion.Core;
using NUnit.Framework;

namespace AICompanion.Tests.EditMode
{
    public sealed class LocalPromptProfileTests
    {
        [Test]
        public void Profiles_HaveTheChoosingValues()
        {
            Assert.AreEqual(4096, LocalPromptProfile.Light.ContextTokens);
            Assert.IsTrue(LocalPromptProfile.Light.ShortRules);
            Assert.IsTrue(LocalPromptProfile.Light.CondensedPersona);
            Assert.AreEqual(5, LocalPromptProfile.Light.MemoryCount);
            Assert.AreEqual(6, LocalPromptProfile.Light.MinHistoryMessages);

            Assert.AreEqual(8192, LocalPromptProfile.Normal.ContextTokens);
            Assert.IsFalse(LocalPromptProfile.Normal.ShortRules);
            Assert.IsFalse(LocalPromptProfile.Normal.CondensedPersona);

            Assert.AreEqual(16384, LocalPromptProfile.Large.ContextTokens);
            Assert.IsFalse(LocalPromptProfile.Large.ShortRules);
            Assert.IsFalse(LocalPromptProfile.Large.CondensedPersona);
        }

        [Test]
        public void Normal_IsTheDefaultAndTheUnknownSizeFallsBackToIt()
        {
            Assert.AreEqual(8192, LocalPromptProfile.Normalize(0));
            Assert.AreEqual(8192, LocalPromptProfile.Normalize(1234));
            Assert.AreEqual(8192, LocalPromptProfile.Normalize(8192));
            Assert.AreEqual(4096, LocalPromptProfile.Normalize(4096));
            Assert.AreEqual(16384, LocalPromptProfile.Normalize(16384));
        }

        [Test]
        public void ShortRules_AreAboutEighteenHundredCharacters()
        {
            Assert.Greater(LocalPromptRules.Short.Length, 1000);
            Assert.LessOrEqual(LocalPromptRules.Short.Length, 2200);
        }

        [Test]
        public void Setting_ReachesNumCtx()
        {
            var json = OllamaChatJson.Build("demo", 0.7f, 512, "persona",
                new List<ChatMessage> { new ChatMessage(ChatRole.User, "hi") }, 4096, false);
            StringAssert.Contains("\"num_ctx\":4096", json);
            var large = OllamaChatJson.Build("demo", 0.7f, 512, "persona",
                new List<ChatMessage> { new ChatMessage(ChatRole.User, "hi") }, 16384, false);
            StringAssert.Contains("\"num_ctx\":16384", large);
        }

        [Test]
        public void EachProfile_FitsAWorstCasePrompt()
        {
            foreach (var profile in new[] { LocalPromptProfile.Light, LocalPromptProfile.Normal, LocalPromptProfile.Large })
            {
                var plan = AnimationPromptBudget.Plan(
                    personaOwnCharacters: 6000,
                    personaExtraCharacters: 6000,
                    coreCharacters: 1800,
                    locationCharacters: 900,
                    moodCharacters: 500,
                    historyCharacters: 12000,
                    contextTokens: profile.ContextTokens,
                    replyTokens: 512);
                Assert.IsTrue(plan.Fits, profile.Size + " must fit");
            }
        }

        [Test]
        public void CondensedPersona_RequestCarriesTheCloudBackstop()
        {
            var request = PersonaCondenser.BuildRequest("Happi", "a long persona", 3500, true, false);
            Assert.IsTrue(request.BlockCloud);
        }
    }
}
