using System.Collections.Generic;
using System.Linq;
using AICompanion.AI;
using AICompanion.AnimationDirector;
using AICompanion.Core;
using NUnit.Framework;
using UnityEditor;

namespace AICompanion.Tests.EditMode
{
    public sealed class AnimationSituationTests
    {
        static AnimationClipCatalog Catalog()
        {
            AssetDatabase.ImportAsset("Assets/_Project/Settings/AnimationCatalog.asset",
                ImportAssetOptions.ForceUpdate);
            var catalog = AssetDatabase.LoadAssetAtPath<AnimationClipCatalog>(
                "Assets/_Project/Settings/AnimationCatalog.asset");
            Assert.NotNull(catalog, "the real animation catalogue is present");
            return catalog;
        }

        static AnimationSituation Situation(AnimationAvatarMode avatar = AnimationAvatarMode.Model3D,
            AnimationLocation location = AnimationLocation.Desktop, AnimationScene scene = AnimationScene.Normal,
            CompanionMood mood = CompanionMood.Content, bool gate = false)
        {
            return new AnimationSituation(avatar, location, scene, mood, gate);
        }

        [Test]
        public void CoreSet_IsAlwaysPresent()
        {
            var catalog = Catalog();
            var selected = catalog.SelectEntries(Situation(), true, true);
            var ids = selected.Select(e => e.id).ToList();
            CollectionAssert.Contains(ids, "happy");
            CollectionAssert.Contains(ids, "idle");
        }

        [Test]
        public void Portrait2D_HasNoGestureRows()
        {
            var catalog = Catalog();
            var selected = catalog.SelectEntries(Situation(avatar: AnimationAvatarMode.Portrait2D), true, true);
            Assert.IsTrue(selected.Count > 0);
            foreach (var entry in selected)
                Assert.IsFalse(entry.HasGesture, "portrait 2D must not offer " + entry.id);
        }

        [Test]
        public void HerRoom_AddsItsOwnRows()
        {
            var catalog = Catalog();
            var ids = catalog.SelectEntries(Situation(location: AnimationLocation.HerRoom), true, true)
                .Select(e => e.id).ToList();
            CollectionAssert.Contains(ids, "sit");
            CollectionAssert.Contains(ids, "read");
            CollectionAssert.Contains(ids, "fireplace");
            CollectionAssert.Contains(ids, "bed");
        }

        [Test]
        public void GameInFront_HasNoBigGestures()
        {
            var catalog = Catalog();
            var ids = catalog.SelectEntries(Situation(location: AnimationLocation.GameInFront), true, true)
                .Select(e => e.id).ToList();
            CollectionAssert.DoesNotContain(ids, "walk");
            CollectionAssert.DoesNotContain(ids, "turn_around");
        }

        [Test]
        public void BedOrAsleep_HasOnlyTheBedSetAndCore()
        {
            var catalog = Catalog();
            var selected = catalog.SelectEntries(Situation(scene: AnimationScene.BedOrAsleep), true, true);
            var ids = selected.Select(e => e.id).ToList();
            CollectionAssert.Contains(ids, "sleepy");
            CollectionAssert.Contains(ids, "loving");
            CollectionAssert.DoesNotContain(ids, "walk");
            CollectionAssert.DoesNotContain(ids, "fireplace");
        }

        [Test]
        public void IntimateRows_NeedTheOpenGate()
        {
            var catalog = Catalog();
            var closed = catalog.SelectEntries(Situation(scene: AnimationScene.Intimate), true, true)
                .Select(e => e.id).ToList();
            Assert.IsFalse(closed.Any(IntimateExpressions.IsIntimateId));
            var open = catalog.SelectEntries(Situation(scene: AnimationScene.Intimate, gate: true), true, true)
                .Select(e => e.id).ToList();
            Assert.IsTrue(open.Any(IntimateExpressions.IsIntimateId));
        }

        [Test]
        public void Mood_AddsAtMostThreeExtras()
        {
            var catalog = Catalog();
            var plain = catalog.SelectEntries(Situation(), true, true).Select(e => e.id).ToHashSet();
            var happy = catalog.SelectEntries(Situation(mood: CompanionMood.Happy), true, true)
                .Select(e => e.id).ToList();
            Assert.LessOrEqual(happy.Count(id => !plain.Contains(id)), 3);
        }

        [Test]
        public void LocalFormat_HasOnlyIdAndFace()
        {
            var catalog = Catalog();
            var text = catalog.BuildPromptList(Situation(), true);
            Assert.IsNotEmpty(text);
            StringAssert.DoesNotContain(";", text);
            StringAssert.DoesNotContain("gesture:", text);
            StringAssert.DoesNotContain("tags:", text);
            StringAssert.Contains("- happy (", text);
        }

        [Test]
        public void KnownIdOutsideTheSet_StillParses()
        {
            var catalog = Catalog();
            Assert.IsTrue(catalog.TryGetById("walk", out var walk));
            Assert.AreEqual("walk", walk.id);
            Assert.IsTrue(catalog.TryGetByGesture("walk", out var byGesture));
            Assert.AreEqual("walk", byGesture.gesture);
            Assert.IsTrue(AnimationCueParser.Parse("<animation gesture=\"walk\" />").HasCue);
        }

        [Test]
        public void VideoReactionLine_IsUnder600ForEachSituation()
        {
            var catalog = Catalog();
            AvatarReactionCatalog.Set(
                new[] { "happy", "sad", "shy", "flustered", "laugh", "wave", "kiss", "strip", "naked_idle" },
                new[] { "strip", "naked_idle" });
            try
            {
                var situations = new[]
                {
                    Situation(AnimationAvatarMode.VideoAvatar),
                    Situation(AnimationAvatarMode.VideoAvatar, AnimationLocation.HerRoom),
                    Situation(AnimationAvatarMode.VideoAvatar, scene: AnimationScene.BedOrAsleep),
                    Situation(AnimationAvatarMode.VideoAvatar, scene: AnimationScene.Intimate, gate: true),
                };
                foreach (var situation in situations)
                {
                    var ids = new HashSet<string>(
                        catalog.SelectEntries(situation, true, true).Select(e => e.id));
                    var line = AvatarReactionCatalog.PromptLine(situation, true, ids);
                    Assert.Less(line.Length, 600, situation.SetName + " reaction line");
                }
            }
            finally
            {
                AvatarReactionCatalog.Clear();
            }
        }

        [Test]
        public void Budget_FitsA4kWorstCaseWithAVideoPrompt()
        {
            var plan = AnimationPromptBudget.Plan(
                personaOwnCharacters: 6000,
                personaExtraCharacters: 6000,
                coreCharacters: 1800,
                locationCharacters: 900,
                moodCharacters: 500,
                historyCharacters: 10000,
                contextTokens: 4096,
                replyTokens: 512);
            Assert.IsTrue(plan.Fits);
            Assert.LessOrEqual(Total(plan, 6000, 1800, 900, 500),
                AnimationPromptBudget.MaxCharacters(4096, 512));
        }

        [Test]
        public void OllamaContext_IsReadFromTheProviderConfig()
        {
            var provider = new OllamaChatProvider(new OllamaProviderConfig { ContextTokens = 4096 });
            Assert.AreEqual(4096, provider.ContextTokens);
        }
        [Test]
        public void Budget_TrimsMoodThenLocationThenHistoryThenPersonaExtras()
        {
            var limit = AnimationPromptBudget.MaxCharacters();
            var plan = AnimationPromptBudget.Plan(
                personaOwnCharacters: 1000,
                personaExtraCharacters: 25000,
                coreCharacters: 1800,
                locationCharacters: 900,
                moodCharacters: 500,
                historyCharacters: 4000);
            Assert.IsFalse(plan.IncludeMood);
            Assert.IsFalse(plan.IncludeLocation);
            Assert.Less(plan.HistoryCharacters, 4000);
            Assert.LessOrEqual(plan.PersonaExtraCharacters, 25000);
            Assert.IsTrue(plan.Fits);
            Assert.LessOrEqual(Total(plan, 1000, 1800, 900, 500), limit);
        }

        [Test]
        public void Budget_KeepsTheLastFourExchanges()
        {
            var plan = AnimationPromptBudget.Plan(1000, 0, 1800, 900, 500, 100000, minHistoryCharacters: 1200);
            Assert.GreaterOrEqual(plan.HistoryCharacters, 1200);
        }

        [Test]
        public void Budget_HugePersonaFits()
        {
            var plan = AnimationPromptBudget.Plan(
                personaOwnCharacters: 12000,
                personaExtraCharacters: 30000,
                coreCharacters: 1800,
                locationCharacters: 900,
                moodCharacters: 500,
                historyCharacters: 4000);
            Assert.IsTrue(plan.Fits, "the optional parts must give way");
            Assert.LessOrEqual(Total(plan, 12000, 1800, 900, 500), AnimationPromptBudget.MaxCharacters());
        }

        static int Total(AnimationPromptPlan plan, int personaOwn, int core, int location, int mood)
        {
            return personaOwn + plan.PersonaExtraCharacters + core +
                   (plan.IncludeLocation ? location : 0) +
                   (plan.IncludeMood ? mood : 0) + plan.HistoryCharacters;
        }
    }
}





