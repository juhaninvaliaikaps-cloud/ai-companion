using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AICompanion.AI;
using AICompanion.Core;
using AICompanion.Settings;
using NUnit.Framework;
using UnityEngine;

namespace AICompanion.Tests.EditMode
{
    /// <summary>JUH-279 phase 2: the blind distinctness test's rules, the judge request and the QA guard.</summary>
    public sealed class PersonaDistinctnessTests
    {
        const string PlanJson = @"{
  ""pack"": ""lapland-cabin"",
  ""framing"": ""moved-in"",
  ""personas"": [
    { ""id"": ""qa-liisa"", ""name"": ""Liisa"", ""personality"": ""Liisa is a marine biologist in a lighthouse."", ""speakingStyle"": ""Dry and precise."" },
    { ""id"": ""qa-noora"", ""name"": ""Noora"", ""personality"": ""Noora is a barista in Helsinki."", ""speakingStyle"": ""Bubbly."" },
    { ""id"": ""qa-maren"", ""name"": ""Maren"", ""personality"": ""Maren is a retired cellist."" }
  ],
  ""prompts"": [""What did you do today?"", "" "", ""What's on your mind?""]
}";

        static readonly List<string> Names = new List<string> { "Liisa", "Noora", "Maren" };

        [Test]
        public void Plan_Parses_AndDropsBlankPrompts()
        {
            var plan = DistinctnessPlan.Parse(PlanJson);
            Assert.IsNotNull(plan);
            Assert.AreEqual(3, plan.personas.Count);
            Assert.AreEqual(2, plan.prompts.Count);
            CollectionAssert.IsEmpty(plan.Problems());
            CollectionAssert.AreEqual(Names, plan.Names());
        }

        [Test]
        public void Plan_RefusesRealPersonaIds_DuplicatesAndTooFewPersonas()
        {
            var plan = DistinctnessPlan.Parse(PlanJson);
            plan.personas[0].id = "leia";
            plan.personas[2].id = "qa-noora";
            var problems = string.Join("\n", plan.Problems());
            StringAssert.Contains("persona 1 needs an id starting with 'qa-'", problems);
            StringAssert.Contains("'qa-noora' is used twice", problems);

            plan = DistinctnessPlan.Parse(PlanJson);
            plan.personas.RemoveRange(1, 2);
            plan.pack = string.Empty;
            problems = string.Join("\n", plan.Problems());
            StringAssert.Contains("needs 2 to 6 personas, has 1", problems);
            StringAssert.Contains("'pack' is missing", problems);

            Assert.IsNull(DistinctnessPlan.Parse("not json"));
            Assert.IsNull(DistinctnessPlan.Parse(" "));
        }

        [Test]
        public void Blind_HidesEveryNameAsAWholeWord_AnyCase_KeepingOtherWords()
        {
            var blinded = PersonaDistinctness.Blind("I'm Liisa. NOORA said hi, and liisa's lamp is lit. Liisanne and Marenka stay.", Names);
            Assert.AreEqual("I'm ___. ___ said hi, and ___'s lamp is lit. Liisanne and Marenka stay.", blinded);
            Assert.AreEqual(string.Empty, PersonaDistinctness.Blind(null, Names));
        }

        [Test]
        public void Card_IsTheDescriptionAndStyle_WithTheNameBlinded()
        {
            var plan = DistinctnessPlan.Parse(PlanJson);
            var card = plan.personas[0].Card(Names);
            Assert.AreEqual("___ is a marine biologist in a lighthouse.\nHow she talks: Dry and precise.", card);
            Assert.AreEqual("___ is a retired cellist.", plan.personas[2].Card(Names));
        }

        [Test]
        public void ParseGuess_ReadsTheFirstLetterInRange()
        {
            Assert.AreEqual(1, PersonaDistinctness.ParseGuess("B", 3));
            Assert.AreEqual(2, PersonaDistinctness.ParseGuess("**C**", 3));
            Assert.AreEqual(0, PersonaDistinctness.ParseGuess("Character A.", 3));
            Assert.AreEqual(1, PersonaDistinctness.ParseGuess("I think it's a B", 3));
            Assert.AreEqual(0, PersonaDistinctness.ParseGuess("a", 3));
            Assert.AreEqual(-1, PersonaDistinctness.ParseGuess("D", 3), "out of range");
            Assert.AreEqual(-1, PersonaDistinctness.ParseGuess("Bubbly one", 3), "inside a word");
            Assert.AreEqual(-1, PersonaDistinctness.ParseGuess("", 3));
            Assert.AreEqual(-1, PersonaDistinctness.ParseGuess("I can't tell.", 3));
        }

        [Test]
        public void Order_RotatesSoEachPersonaTakesEachSlot()
        {
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, PersonaDistinctness.Order(0, 3));
            CollectionAssert.AreEqual(new[] { 1, 2, 0 }, PersonaDistinctness.Order(1, 3));
            CollectionAssert.AreEqual(new[] { 2, 0, 1 }, PersonaDistinctness.Order(2, 3));
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, PersonaDistinctness.Order(3, 3));
            CollectionAssert.IsEmpty(PersonaDistinctness.Order(5, 0));
        }

        [Test]
        public void JudgeInput_ListsTheCardsInOrder_AndTheBlindedReply()
        {
            var cards = new List<string> { "card zero", "card one", "card two" };
            var input = PersonaDistinctness.JudgeInput(cards, PersonaDistinctness.Order(1, 3), "Noora here, hello!", Names);
            Assert.Less(input.IndexOf("Character A:\ncard one", StringComparison.Ordinal), input.IndexOf("Character B:\ncard two", StringComparison.Ordinal));
            StringAssert.Contains("Character C:\ncard zero", input);
            StringAssert.Contains("___ here, hello!", input);
            StringAssert.DoesNotContain("Noora", input);
            StringAssert.EndsWith("Answer with one letter: A, B or C.", input);
        }

        [Test]
        public void Score_CountsRightWrongAndUnanswered_AndPassesWithinTheTolerance()
        {
            var before = new DistinctnessScore();
            before.Add(0, 0);
            before.Add(1, 1);
            before.Add(2, 2);
            before.Add(0, 1);
            Assert.AreEqual(0.75f, before.Accuracy, 0.001f);

            var after = new DistinctnessScore();
            after.Add(0, 0);
            after.Add(1, 1);
            after.Add(-1, 2);
            after.Add(2, 2);
            Assert.AreEqual(1, after.Unanswered);
            Assert.AreEqual("3/4 (75%), 1 unanswered", after.ToString());
            Assert.IsTrue(PersonaDistinctness.Passes(before, after));

            var flat = new DistinctnessScore();
            flat.Add(0, 0);
            flat.Add(0, 1);
            flat.Add(0, 2);
            flat.Add(0, 1);
            Assert.IsFalse(PersonaDistinctness.Passes(before, flat), "25% after 75% is a flattened voice");
            Assert.IsFalse(PersonaDistinctness.Passes(new DistinctnessScore(), after), "no data before: no pass");
            Assert.AreEqual(1f / 3f, PersonaDistinctness.Chance(3), 0.001f);
        }

        [Test]
        public async Task Judge_RunsLocalOnly_GateClosed_AndMapsTheSlotBackToThePersona()
        {
            var cards = new List<string> { "zero", "one", "two" };
            var order = PersonaDistinctness.Order(1, 3); // A = 1, B = 2, C = 0
            var local = new ScriptedProvider(ChatDefaults.LocalId, "C");
            var guess = await DistinctnessJudge.GuessAsync(local, cards, order, "Liisa says hi", Names, CancellationToken.None);
            Assert.AreEqual(0, guess);
            Assert.IsTrue(local.Seen.BlockCloud);
            Assert.IsTrue(local.Seen.NoMemory);
            StringAssert.Contains(IntimateBoundaries.PromptLine(false), local.Seen.SystemPrompt);
            StringAssert.DoesNotContain("Liisa", local.Seen.Messages[0].Content);

            var cloud = new ScriptedProvider(ChatDefaults.GrokId, "A");
            Assert.AreEqual(-1, await DistinctnessJudge.GuessAsync(cloud, cards, order, "hi", Names, CancellationToken.None));
            Assert.AreEqual(0, cloud.Calls, "the judge never goes to the cloud");

            var vague = new ScriptedProvider(ChatDefaults.LocalId, "Hard to say.");
            Assert.AreEqual(-1, await DistinctnessJudge.GuessAsync(vague, cards, order, "hi", Names, CancellationToken.None));
        }

        [Test]
        public void Tool_RefusesWithoutADataFolder_BeforeItReadsThePlan_AndLogsNoReplyText()
        {
            var source = File.ReadAllText(Path.Combine(Application.dataPath, "_Project", "Scripts", "Settings", "HomeDistinctnessTool.cs"));
            var start = source.Substring(source.IndexOf("IEnumerator Start()", StringComparison.Ordinal));
            var guard = start.IndexOf("QaGuard.Require(", StringComparison.Ordinal);
            Assert.GreaterOrEqual(guard, 0);
            Assert.Less(guard, start.IndexOf("GetCommandLineArgs", StringComparison.Ordinal));
            Assert.Less(guard, start.IndexOf("PersonaStore.Save", StringComparison.Ordinal));

            foreach (System.Text.RegularExpressions.Match log in System.Text.RegularExpressions.Regex.Matches(source,
                         @"Debug\.Log(Warning|Error)?\((?:[^;]|\n)*?\);"))
            {
                foreach (var forbidden in new[] { "reply)", "reply +", "prompts[", "personality", ".name", "Card(", "ToJson", "report" })
                    StringAssert.DoesNotContain(forbidden, log.Value, log.Value);
            }
        }

        sealed class ScriptedProvider : IChatProvider
        {
            readonly string _reply;

            public ScriptedProvider(string id, string reply)
            {
                ProviderId = id;
                _reply = reply;
            }

            public int Calls;
            public ChatRequest Seen;
            public string ProviderId { get; }
            public string DisplayName => "Fake";
            public bool IsConfigured => true;

            public Task<ChatResult> StreamChat(ChatRequest request, Action<string> onDelta, CancellationToken cancellationToken)
            {
                Calls++;
                Seen = request;
                return Task.FromResult(ChatResult.Success(_reply));
            }
        }
    }
}
