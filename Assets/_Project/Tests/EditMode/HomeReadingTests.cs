using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AICompanion.AI;
using AICompanion.Core;
using AICompanion.Memory;
using NUnit.Framework;
using UnityEngine;

namespace AICompanion.Tests.EditMode
{
    /// <summary>
    /// JUH-279 phase 2: the move-in reading. Parsing a model reply, the preview's corrections, the block it adds to
    /// the "where you live" prompt, the route split for a local-only reading, storage in the home's chapter (wipe
    /// and export ride on the home file), the story memory, and privacy routing of the request.
    /// </summary>
    public sealed class HomeReadingTests
    {
        string _dir;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "juh279-reading-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            HomeNow.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            HomeNow.Reset();
            InstallKeyFile.KeyForPath = null;
            if (Directory.Exists(_dir))
                Directory.Delete(_dir, true);
        }

        // ---- a synthetic pack, so the engine is tested against words it has never seen --------------

        const string LighthouseJson = @"{
  ""format"": 1,
  ""id"": ""test-lighthouse"",
  ""name"": ""The test lighthouse"",
  ""version"": ""1.0.0"",
  ""description"": ""A lighthouse on a rocky test coast."",
  ""home"": ""the test lighthouse"",
  ""where"": [""The user's home is a lighthouse on a rocky coast."", ""It has a round room at the top with a lamp.""],
  ""places"": [{ ""id"": ""lamp-room"", ""name"": ""the lamp room"" }],
  ""rhythm"": [{ ""from"": ""06:00"", ""to"": ""08:00"", ""text"": ""Mornings watching the ships go by."" }],
  ""room"": { ""layout"": ""Test/LighthouseLayout"", ""catalog"": ""Test/LighthouseCatalog"" },
  ""framings"": [
    { ""id"": ""moved-in"", ""label"": ""Came aboard"", ""description"": ""She leaves her world and keeps the lamp with you."", ""now"": ""You live here with the user now."", ""past"": ""Your description is your past."", ""memory"": ""You came to the lighthouse on {day}."" },
    { ""id"": ""always"", ""label"": ""Always the keeper"", ""description"": ""She has always kept this lamp."", ""now"": ""You have always lived here."", ""past"": ""Your description is long ago."", ""memory"": ""You live at the lighthouse."" },
    { ""id"": ""visiting"", ""label"": ""Passing ship"", ""description"": ""She stays a while."", ""now"": ""You are a guest here."", ""past"": ""Your description is still your home."", ""memory"": ""You came to stay on {day}."" }
  ],
  ""pastMemory"": ""You lived at the lighthouse {when}."",
  ""returnMemory"": ""You came back to the lighthouse on {day}.""
}";

        static HomePack Lighthouse()
        {
            var load = HomePacks.Parse(LighthouseJson, "test-lighthouse");
            Assert.IsTrue(load.Ok, string.Join("\n", load.Problems));
            return load.Pack;
        }

        const string GoodReply = "Here is her new life:\n```json\n{\n" +
            "  \"past\": [\"You grew up in the harbour town of Saltby.\", \"You studied the stars at the old academy.\"],\n" +
            "  \"present\": [\"You climb the stairs each dawn to clean the lamp.\", \"You keep a log of every ship.\"],\n" +
            "  \"brought\": [\"Your brass telescope.\"],\n" +
            "  \"ties\": [\"You write to your sister in Saltby every week.\"],\n" +
            "  \"threads\": [ { \"text\": \"You are waiting for a new lens to arrive.\", \"goodOutcome\": \"It arrives.\", \"badOutcome\": \"It breaks.\" } ],\n" +
            "  \"story\": \"You arrived on a grey morning with one suitcase and the telescope.\",\n" +
            "  \"keepsLocal\": true, \"readBy\": \"evil\", \"framing\": \"visiting\",\n" +
            "}\n```\nEnjoy!";

        static HomeReading Reading()
        {
            var reading = HomeReading.Parse(GoodReply);
            Assert.IsNotNull(reading);
            reading.framing = HomeFramings.MovedIn;
            return reading;
        }

        // ---- parsing ---------------------------------------------------------------------------------

        [Test]
        public void Parse_ReadsTheObjectThroughProseFencesAndATrailingComma()
        {
            var reading = HomeReading.Parse(GoodReply);
            Assert.IsNotNull(reading);
            CollectionAssert.AreEqual(new[] { "You grew up in the harbour town of Saltby.", "You studied the stars at the old academy." }, reading.past);
            Assert.AreEqual(2, reading.present.Count);
            Assert.AreEqual("Your brass telescope.", reading.brought[0]);
            Assert.AreEqual("You write to your sister in Saltby every week.", reading.ties[0]);
            Assert.AreEqual("You are waiting for a new lens to arrive.", reading.threads[0].text);
            Assert.AreEqual("It arrives.", reading.threads[0].goodOutcome);
            StringAssert.StartsWith("You arrived on a grey morning", reading.story);
        }

        [Test]
        public void Parse_NeverTakesTheFieldsOnlyCodeSets()
        {
            var reading = HomeReading.Parse(GoodReply);
            Assert.IsFalse(reading.keepsLocal, "privacy is the app's, not the model's");
            Assert.AreEqual(string.Empty, reading.readBy);
            Assert.AreEqual(string.Empty, reading.framing);
            Assert.IsFalse(reading.corrected);
        }

        [Test]
        public void Parse_RefusesNoObjectOrNothingUsable()
        {
            Assert.IsNull(HomeReading.Parse(null));
            Assert.IsNull(HomeReading.Parse("Sorry, I can't do that."));
            Assert.IsNull(HomeReading.Parse("{ \"brought\": [\"a hat\"] }"), "no past, present or story");
            Assert.IsNull(HomeReading.Parse("{ \"past\": [\"\", \"   \"], \"story\": \" \" }"));
        }

        [Test]
        public void Normalize_CapsListsCutsLongLinesAndDropsDuplicates()
        {
            var reading = new HomeReading();
            for (var i = 0; i < 9; i++)
                reading.present.Add("You do thing " + i + ".");
            reading.present.Add("You do thing 0.");
            reading.past.Add("- \"" + new string('a', 150) + " " + new string('b', 150) + "\"");
            reading.past.Add("Line\twith\ncontrol   characters.");
            for (var i = 0; i < 5; i++)
                reading.threads.Add(new SheetThread { text = "Thread " + i });
            reading.story = new string('s', 2000);
            reading.Normalize();

            Assert.AreEqual(HomeReading.MaxPresent, reading.present.Count);
            Assert.AreEqual(HomeReading.MaxThreads, reading.threads.Count);
            Assert.LessOrEqual(reading.past[0].Length, HomeReading.MaxLineLength + 1);
            StringAssert.StartsWith("aaa", reading.past[0], "list marks and quotes are trimmed");
            StringAssert.EndsWith("…", reading.past[0]);
            Assert.AreEqual("Line with control characters.", reading.past[1]);
            Assert.LessOrEqual(reading.story.Length, HomeReading.MaxStoryLength + 1);
        }

        // ---- the preview's corrections ---------------------------------------------------------------

        [Test]
        public void Corrections_EditRemoveAndAddLines_AndMarkTheReadingCorrected()
        {
            var reading = Reading();
            Assert.IsTrue(HomeReadingCorrections.SetLine(reading, HomeReadingSection.Past, 0, "You grew up in Port Test.", false));
            Assert.AreEqual("You grew up in Port Test.", reading.past[0]);
            Assert.IsTrue(reading.corrected);
            Assert.IsFalse(reading.keepsLocal, "a public correction keeps the reading public");

            Assert.IsTrue(HomeReadingCorrections.SetLine(reading, HomeReadingSection.Past, 1, "   ", false), "an empty line removes it");
            Assert.AreEqual(1, reading.past.Count);
            Assert.IsFalse(HomeReadingCorrections.SetLine(reading, HomeReadingSection.Past, 5, "x", false), "no such line");

            Assert.IsTrue(HomeReadingCorrections.AddLine(reading, HomeReadingSection.Brought, "Your grandmother's quilt.", false));
            Assert.AreEqual(2, reading.brought.Count);
            Assert.IsFalse(HomeReadingCorrections.AddLine(reading, HomeReadingSection.Brought, "Your grandmother's quilt.", false), "no duplicates");
            Assert.IsTrue(HomeReadingCorrections.AddLine(reading, HomeReadingSection.Brought, "A third thing.", false));
            Assert.IsFalse(HomeReadingCorrections.AddLine(reading, HomeReadingSection.Brought, "A fourth thing.", false), "capped");

            Assert.IsTrue(HomeReadingCorrections.SetLine(reading, HomeReadingSection.Threads, 0, "You are fixing the shutters.", false));
            Assert.AreEqual("You are fixing the shutters.", reading.threads[0].text);
            Assert.IsTrue(HomeReadingCorrections.SetStory(reading, "You came by boat.", false));
            Assert.AreEqual("You came by boat.", reading.story);
            Assert.IsFalse(HomeReadingCorrections.SetStory(reading, "You came by boat.", false), "no change");
        }

        [Test]
        public void Corrections_MadeWhileLocalOnly_MakeTheWholeReadingLocalOnly()
        {
            var reading = Reading();
            HomeReadingCorrections.SetLine(reading, HomeReadingSection.Present, 0, "You keep a private diary.", true);
            Assert.IsTrue(reading.keepsLocal, "what the user writes in private mode never reaches the cloud");
            HomeReadingCorrections.SetLine(reading, HomeReadingSection.Present, 0, "Something public.", false);
            Assert.IsTrue(reading.keepsLocal, "it stays local once it has been");
        }

        [Test]
        public void Copy_IsDeep_SoAPreviewNeverTouchesTheSavedReading()
        {
            var saved = Reading();
            var draft = saved.Copy();
            HomeReadingCorrections.SetLine(draft, HomeReadingSection.Past, 0, "Changed.", false);
            draft.threads[0].text = "Changed thread.";
            Assert.AreNotEqual("Changed.", saved.past[0]);
            Assert.AreNotEqual("Changed thread.", saved.threads[0].text);
        }

        // ---- the block ---------------------------------------------------------------------------------

        [Test]
        public void Block_CarriesTheReadingAfterTheFraming_BeforeTheRule()
        {
            var pack = Lighthouse();
            var block = HomePrompt.Block(pack, HomeFramings.MovedIn, Reading());
            var lines = block.Split('\n');
            Assert.AreEqual(HomePrompt.Heading, lines[0]);
            Assert.AreEqual(HomePrompt.Rule, lines[lines.Length - 1]);
            StringAssert.Contains(HomeReadingBlock.PastLabel + " You grew up in the harbour town of Saltby. You studied the stars", block);
            StringAssert.Contains(HomeReadingBlock.PresentLabel + " You climb the stairs", block);
            StringAssert.Contains(HomeReadingBlock.BroughtLabel + " Your brass telescope.", block);
            StringAssert.Contains(HomeReadingBlock.TiesLabel + " You write to your sister", block);
            StringAssert.Contains(HomeReadingBlock.ThreadsLabel + " You are waiting for a new lens", block);
            StringAssert.DoesNotContain("grey morning", block, "the story is her memory, not part of the block");
            Assert.Less(block.IndexOf("You live here with the user now.", StringComparison.Ordinal),
                block.IndexOf(HomeReadingBlock.PastLabel, StringComparison.Ordinal), "the reading follows the framing line");
        }

        [Test]
        public void Block_IgnoresAReadingForAnotherFraming_AndIsPhaseOneWithoutOne()
        {
            var pack = Lighthouse();
            var phaseOne = HomePrompt.Block(pack, HomeFramings.Visiting);
            Assert.AreEqual(phaseOne, HomePrompt.Block(pack, HomeFramings.Visiting, Reading()), "read for moved-in, so not used when visiting");
            Assert.AreEqual(phaseOne, HomePrompt.Block(pack, HomeFramings.Visiting, null));
            Assert.AreEqual(phaseOne, HomePrompt.Block(pack, HomeFramings.Visiting, new HomeReading { framing = HomeFramings.Visiting }));
        }

        [Test]
        public void Block_WithAReading_StaysSmall()
        {
            var reading = new HomeReading { framing = HomeFramings.MovedIn };
            for (var i = 0; i < 10; i++)
            {
                reading.past.Add(new string('p', 190));
                reading.present.Add(new string('q', 190));
                reading.brought.Add(new string('r', 190));
                reading.ties.Add(new string('t', 190));
                reading.threads.Add(new SheetThread { text = new string('h', 190) });
            }

            reading.Normalize();
            var block = HomePrompt.Block(Lighthouse(), HomeFramings.MovedIn, reading);
            // Every list at its cap and every line at its longest: about 900 tokens at most.
            Assert.Less(block.Length, 3600);
        }

        // ---- the route split: a local-only reading reaches only local prompts -------------------------

        [Test]
        public void Append_ALocalOnlyReading_GoesOnlyIntoTheLocalRoutesPrompt()
        {
            var pack = Lighthouse();
            var reading = Reading();
            reading.keepsLocal = true;
            var local = HomePrompt.Block(pack, HomeFramings.MovedIn, reading);
            var shared = HomePrompt.Block(pack, HomeFramings.MovedIn);
            HomeNow.Set(shared, local, pack.Id, HomeFramings.MovedIn);

            StringAssert.DoesNotContain("Saltby", HomeNow.Append("persona text"), "the shared prompt has no local-only reading");
            StringAssert.DoesNotContain("Saltby", HomeNow.Append("persona text", false), "a cloud request never gets it");
            var forLocal = HomeNow.Append("persona text", true);
            StringAssert.Contains("Saltby", forLocal);
            StringAssert.StartsWith("persona text\n\n" + HomePrompt.Heading, forLocal);
        }

        [Test]
        public void Append_APublicReading_IsTheSameOnBothRoutes()
        {
            var block = HomePrompt.Block(Lighthouse(), HomeFramings.MovedIn, Reading());
            HomeNow.Set(block, Lighthouse().Id, HomeFramings.MovedIn);
            Assert.AreEqual(HomeNow.Append("persona text", true), HomeNow.Append("persona text", false));
            StringAssert.Contains("Saltby", HomeNow.Append("persona text"));
        }

        /// <summary>
        /// #287 review: the real persona prompt (<c>ChatPanel.PersonaPromptFor</c>) on the local route carries a local-only
        /// reading, and on the cloud route it doesn't, so a later change to the prompt can't drop it unnoticed.
        /// </summary>
        [Test]
        public void ChatPanel_TheRealLocalPersonaPrompt_CarriesALocalOnlyReading_AndTheCloudOneDoesNot()
        {
            var pack = Lighthouse();
            var reading = Reading();
            reading.keepsLocal = true;
            HomeNow.Set(HomePrompt.Block(pack, HomeFramings.MovedIn), HomePrompt.Block(pack, HomeFramings.MovedIn, reading),
                pack.Id, HomeFramings.MovedIn);
            var host = new GameObject("Home reading prompt test");
            host.SetActive(false);
            try
            {
                var chat = host.AddComponent<AICompanion.UI.ChatPanel>();
                var build = typeof(AICompanion.UI.ChatPanel).GetMethod("PersonaPromptFor",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Assert.IsNotNull(build, "ChatPanel.PersonaPromptFor(chatMessage, interaction, localRoute, light)");
                foreach (var chatMessage in new[] { true, false })
                {
                    var local = (string)build.Invoke(chat, new object[] { chatMessage, false, true, false });
                    var cloud = (string)build.Invoke(chat, new object[] { chatMessage, false, false, false });
                    foreach (var line in reading.past)
                        StringAssert.Contains(line, local, "the local prompt carries her reading");
                    StringAssert.Contains(reading.present[0], local);
                    StringAssert.Contains(HomeReadingBlock.PastLabel, local);
                    StringAssert.DoesNotContain("Saltby", cloud, "a cloud prompt never carries a local-only reading");
                    StringAssert.Contains(HomePrompt.Heading, cloud, "the cloud prompt still says where she lives");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        /// <summary>
        /// JUH-291 + JUH-279: a Light local turn carries both the condensed persona and the trimmed
        /// home block; the cloud turn carries neither.
        /// </summary>
        [Test]
        public void ChatPanel_LightLocalTurn_GetsCondensedPersonaAndTrimmedHome_CloudGetsNeither()
        {
            var previousPersona = MemoryRuntime.PersonaId;
            MemoryRuntime.SwitchPersona("condensed-test");
            var folder = PersonaCondensedCache.PersonasFolder(UserDataFolder.ApplicationData);
            Assert.IsTrue(PersonaCondensedCache.Save(folder, "condensed-test", string.Empty, "CONDENSED PERSONA"));
            HomeNow.Set("shared", "local", "shared light", "local light", "test-lighthouse", HomeFramings.MovedIn);
            var host = new GameObject("Light prompt test");
            host.SetActive(false);
            try
            {
                var chat = host.AddComponent<AICompanion.UI.ChatPanel>();
                var build = typeof(AICompanion.UI.ChatPanel).GetMethod(
                    "PersonaPromptForCondensed",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Assert.IsNotNull(build, "ChatPanel.PersonaPromptForCondensed(...)");
                var light = (string)build.Invoke(chat, new object[] { true, false, true, true, true });
                var cloud = (string)build.Invoke(chat, new object[] { true, false, false, false, false });
                StringAssert.Contains("CONDENSED PERSONA", light);
                StringAssert.Contains("local light", light);
                StringAssert.DoesNotContain("CONDENSED PERSONA", cloud);
                StringAssert.DoesNotContain("local light", cloud);
                StringAssert.Contains("shared", cloud);
            }
            finally
            {
                PersonaCondensedCache.Clear(folder, "condensed-test");
                MemoryRuntime.SwitchPersona(previousPersona);
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        /// <summary>Every request ChatPanel builds picks its home block by route; none uses the route-less prompt.</summary>
        [Test]
        public void ChatPanel_EveryRequestChoosesItsRoutesHomeBlock()
        {
            var folder = Path.Combine(Application.dataPath, "_Project", "Scripts", "UI");
            foreach (var file in Directory.GetFiles(folder, "ChatPanel*.cs"))
            {
                var source = File.ReadAllText(file);
                StringAssert.DoesNotContain("PersonaPrompt(true", source, Path.GetFileName(file));
                StringAssert.DoesNotContain("PersonaPrompt(false", source, Path.GetFileName(file));
            }
        }

        // ---- storage: in the home's chapter, encrypted; wipe and export ride on the home file ---------

        [Test]
        public void Storage_TheReadingLivesInTheChapter_EncryptedOnDisk_AndSurvivesMovingOutAndBack()
        {
            InstallKeyFile.KeyForPath = null;
            var root = Path.Combine(_dir, "ProjectLeia");
            Directory.CreateDirectory(root);
            var path = HomeStore.FileFor(root, "friend");
            var state = new HomeState();
            var move = state.MoveIn("test-lighthouse", HomeFramings.MovedIn, DateTime.UtcNow);
            move.Chapter.reading = Reading();
            Assert.IsTrue(HomeStore.Save(path, state));

            var raw = Encoding.UTF8.GetString(File.ReadAllBytes(path));
            StringAssert.DoesNotContain("Saltby", raw, "stored encrypted");
            Assert.IsTrue(LocalDataInventory.IsEncryptedFile(Path.GetFileName(path)) || LocalDataInventory.IsHomeName(Path.GetFileName(path)),
                "the home file is in wipe and export");

            var loaded = HomeStore.Load(path);
            Assert.AreEqual("You grew up in the harbour town of Saltby.", loaded.Chapter("test-lighthouse").reading.past[0]);

            loaded.MoveOut(DateTime.UtcNow);
            Assert.IsTrue(loaded.Chapter("test-lighthouse").reading.HasText, "moving back keeps it, as her past");
            loaded.MoveIn("test-lighthouse", HomeFramings.MovedIn, DateTime.UtcNow);
            Assert.IsTrue(loaded.Chapter("test-lighthouse").reading.UsableFor(HomeFramings.MovedIn), "moving in again reuses it");
        }

        [Test]
        public void Storage_AnOldHomeFileWithoutAReading_LoadsWithAnEmptyOne()
        {
            var state = HomeState.FromJson("{\"version\":1,\"packId\":\"test-lighthouse\",\"framing\":\"moved-in\",\"chapters\":[{\"packId\":\"test-lighthouse\",\"framing\":\"moved-in\",\"stays\":1}]}");
            var chapter = state.Chapter("test-lighthouse");
            Assert.IsNotNull(chapter.reading);
            Assert.IsFalse(chapter.reading.HasText);
            Assert.AreEqual(HomePrompt.Block(Lighthouse(), HomeFramings.MovedIn), HomePrompt.Block(Lighthouse(), HomeFramings.MovedIn, chapter.reading));
        }

        [Test]
        public void Storage_EachPersonaHasHerOwnFile()
        {
            Assert.AreNotEqual(HomeStore.FileFor(_dir, "friend"), HomeStore.FileFor(_dir, "other"));
        }

        // ---- the story: her first memory there ---------------------------------------------------------

        [Test]
        public void Story_IsHerMemory_PrivateWhenTheReadingIsLocalOnly_AndNeverReachesACloudRequest()
        {
            var store = MemoryStore.Load(Path.Combine(_dir, "memory-friend.json"));
            var result = RoomMemories.RecordHomeStory(store, "test-lighthouse", "You arrived on a grey morning with the telescope.", true, DateTime.Now);
            Assert.AreEqual(RoomMemoryChange.Added, result.Change);
            Assert.IsTrue(result.Private);

            var cloud = new RecordingProvider(ChatDefaults.GrokId);
            new MemoryChatProvider(cloud, store).StreamChat(Request("tell me about the grey morning you arrived with the telescope"), null, CancellationToken.None).GetAwaiter().GetResult();
            StringAssert.DoesNotContain("grey morning", cloud.Seen.SystemPrompt);

            var local = new RecordingProvider(ChatDefaults.LocalId);
            new MemoryChatProvider(local, store).StreamChat(Request("tell me about the grey morning you arrived with the telescope"), null, CancellationToken.None).GetAwaiter().GetResult();
            StringAssert.Contains("grey morning", local.Seen.SystemPrompt);
        }

        [Test]
        public void Story_ClearedInTheNextReading_RemovesTheOldOne()
        {
            var store = MemoryStore.Load(Path.Combine(_dir, "memory-friend.json"));
            RoomMemories.RecordHomeStory(store, "test-lighthouse", "First story.", true, DateTime.Now);
            var cleared = RoomMemories.RecordHomeStory(store, "test-lighthouse", "  ", false, DateTime.Now);
            Assert.AreEqual(RoomMemoryChange.Updated, cleared.Change);
            foreach (var entry in store.Entries)
                StringAssert.DoesNotStartWith("room-home-test-lighthouse-story", entry.id, "a story the user removed is no memory");
            Assert.AreEqual(RoomMemoryChange.None, RoomMemories.RecordHomeStory(store, "test-lighthouse", "", false, DateTime.Now).Change);
        }

        [Test]
        public void Story_ANewReadingReplacesIt_WithItsOwnPrivacy()
        {
            var store = MemoryStore.Load(Path.Combine(_dir, "memory-friend.json"));
            RoomMemories.RecordHomeStory(store, "test-lighthouse", "First story.", true, DateTime.Now);
            var again = RoomMemories.RecordHomeStory(store, "test-lighthouse", "Second story.", false, DateTime.Now);
            Assert.AreEqual(RoomMemoryChange.Updated, again.Change);
            var stories = 0;
            foreach (var entry in store.Entries)
            {
                if (entry.id.StartsWith("room-home-test-lighthouse-story", StringComparison.Ordinal))
                {
                    stories++;
                    Assert.AreEqual("Second story.", entry.text);
                    Assert.IsFalse(entry.isPrivate);
                }
            }

            Assert.AreEqual(1, stories, "one story per home");
            Assert.AreEqual(RoomMemoryChange.Unchanged, RoomMemories.RecordHomeStory(store, "test-lighthouse", "Second story.", false, DateTime.Now).Change);
        }

        // ---- privacy routing of the request -------------------------------------------------------------

        [Test]
        public void Request_IsGateClosed_AndCarriesTheCloudBackstopWhenItMustStayLocal()
        {
            var local = HomeReader.BuildRequest("Mira", "Mira keeps a lighthouse.", null, Lighthouse(), HomeFramings.MovedIn, true);
            Assert.IsTrue(local.BlockCloud);
            Assert.IsTrue(local.NoMemory, "the reading is not her talking");
            StringAssert.Contains(IntimateBoundaries.PromptLine(false), local.SystemPrompt);
            var open = IntimateBoundaries.PromptLine(true);
            if (!string.IsNullOrEmpty(open) && open != IntimateBoundaries.PromptLine(false))
                StringAssert.DoesNotContain(open, local.SystemPrompt);

            var shared = HomeReader.BuildRequest("Mira", "Mira keeps a lighthouse.", null, Lighthouse(), HomeFramings.MovedIn, false);
            Assert.IsFalse(shared.BlockCloud, "in public mode it follows the chat provider");
        }

        [Test]
        public void Read_WhenItMustStayLocal_RefusesACloudProvider_AndSendsNothing()
        {
            var cloud = new ScriptedProvider(ChatDefaults.GrokId, GoodReply);
            var result = HomeReader.ReadAsync(cloud, "Mira", "Mira keeps a lighthouse.", null, Lighthouse(), HomeFramings.MovedIn, true, CancellationToken.None)
                .GetAwaiter().GetResult();
            Assert.IsFalse(result.Ok);
            Assert.AreEqual(HomeReader.CloudRefused, result.Failure);
            Assert.AreEqual(0, cloud.Calls);
        }

        [Test]
        public void Read_OnTheLocalModel_GivesADraftMarkedLocalOnly_ForThatFraming()
        {
            var local = new ScriptedProvider(ChatDefaults.LocalId, GoodReply);
            var result = HomeReader.ReadAsync(local, "Mira", "Mira keeps a lighthouse.", null, Lighthouse(), HomeFramings.Always, true, CancellationToken.None)
                .GetAwaiter().GetResult();
            Assert.IsTrue(result.Ok, result.Failure);
            Assert.IsTrue(result.Reading.keepsLocal);
            Assert.AreEqual(HomeFramings.Always, result.Reading.framing);
            Assert.AreEqual(CharacterSheet.HashPrompt("Mira keeps a lighthouse."), result.Reading.personaHash);
            Assert.IsTrue(local.Seen.BlockCloud);
        }

        [Test]
        public void Read_InPublicMode_FollowsTheChatProvider_AndIsNotLocalOnly()
        {
            var cloud = new ScriptedProvider(ChatDefaults.GrokId, GoodReply);
            var result = HomeReader.ReadAsync(cloud, "Mira", "Mira keeps a lighthouse.", null, Lighthouse(), HomeFramings.MovedIn, false, CancellationToken.None)
                .GetAwaiter().GetResult();
            Assert.IsTrue(result.Ok, result.Failure);
            Assert.IsFalse(result.Reading.keepsLocal);
            Assert.AreEqual(1, cloud.Calls);
        }

        [Test]
        public void Read_AnUnreadableAnswer_IsAFailureTheUserCanRetry()
        {
            var local = new ScriptedProvider(ChatDefaults.LocalId, "I'd rather not.");
            var result = HomeReader.ReadAsync(local, "Mira", "Mira keeps a lighthouse.", null, Lighthouse(), HomeFramings.MovedIn, true, CancellationToken.None)
                .GetAwaiter().GetResult();
            Assert.IsFalse(result.Ok);
            Assert.AreEqual(HomeReader.Unreadable, result.Failure);
        }

        // ---- the request's words come from the pack ------------------------------------------------------

        [Test]
        public void Input_UsesThePacksWordsAndTheFraming_AndHerBackstory()
        {
            var sheet = CharacterSheet.Neutral("x");
            sheet.world.backstory.Add("She once rescued a gull.");
            var input = HomeReadingPrompt.Input("Mira", "Mira keeps a lighthouse.", sheet, Lighthouse(), HomeFramings.Visiting);
            StringAssert.Contains("Her name: Mira", input);
            StringAssert.Contains("The new home: The test lighthouse", input);
            StringAssert.Contains("The user's home is a lighthouse on a rocky coast.", input);
            StringAssert.Contains("- Mornings watching the ships go by.", input);
            StringAssert.Contains("How she comes to live here: Passing ship. She stays a while.", input);
            StringAssert.Contains("- She once rescued a gull.", input);
        }

        [Test]
        public void Engine_NamesNoHome_InTheReadingCode()
        {
            foreach (var file in new[] { "Core/HomeReading.cs", "AI/HomeReader.cs" })
            {
                var source = Regex.Replace(File.ReadAllText(Path.Combine(Application.dataPath, "_Project", "Scripts", file)), @"//[^\n]*", string.Empty);
                foreach (var word in new[] { "cabin", "Lapland", "lapland", "lighthouse" })
                    StringAssert.DoesNotContain(word, source, file + " names a home; homes are pack data");
            }
        }

        [Test]
        public void LogLine_HasCountsOnly()
        {
            var line = HomeReading.LogLine(Reading());
            StringAssert.DoesNotContain("Saltby", line);
            StringAssert.DoesNotContain("telescope", line);
            StringAssert.Contains("past 2", line);
        }

        // ---- fakes ----------------------------------------------------------------------------------------

        static ChatRequest Request(string text)
        {
            return new ChatRequest
            {
                SystemPrompt = "base prompt",
                Messages = new List<ChatMessage> { new ChatMessage(ChatRole.User, text) },
            };
        }

        sealed class RecordingProvider : IChatProvider
        {
            public RecordingProvider(string id)
            {
                ProviderId = id;
            }

            public ChatRequest Seen;
            public string ProviderId { get; }
            public string DisplayName => "Fake";
            public bool IsConfigured => true;

            public Task<ChatResult> StreamChat(ChatRequest request, Action<string> onDelta, CancellationToken cancellationToken)
            {
                Seen = request;
                return Task.FromResult(ChatResult.Success("ok"));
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
