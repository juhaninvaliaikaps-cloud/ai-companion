using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AICompanion.AI;
using AICompanion.Core;
using AICompanion.Memory;
using AICompanion.NewUI.Wheel;
using AICompanion.Settings;
using NUnit.Framework;
using UnityEngine;

namespace AICompanion.Tests.EditMode
{
    /// <summary>
    /// JUH-279 phase 1: living together. Home packs (format, loader, validator, ownership), her home
    /// choice and chapters per persona, the "where you live" block, and the move-in memory.
    /// </summary>
    public sealed class HomePackTests
    {
        string _dir;
        static readonly DateTime Dec5 = new DateTime(2026, 12, 5, 18, 0, 0, DateTimeKind.Local);
        static readonly DateTime Jan20 = new DateTime(2027, 1, 20, 12, 0, 0, DateTimeKind.Local);
        static readonly DateTime Feb2 = new DateTime(2027, 2, 2, 12, 0, 0, DateTimeKind.Local);

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "juh279-home-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            HomeNow.Reset();
            PackOwnershipNow.Set(null);
        }

        [TearDown]
        public void TearDown()
        {
            HomeNow.Reset();
            PackOwnershipNow.Set(null);
            if (Directory.Exists(_dir))
                Directory.Delete(_dir, true);
        }

        // ---- the cabin, pack #1 ------------------------------------------------------------------

        static string CabinFolder => Path.Combine(Application.streamingAssetsPath, "Packs", "lapland-cabin");

        static HomePack Cabin()
        {
            var load = HomePacks.Load(CabinFolder, path => Resources.Load(path) != null);
            Assert.IsTrue(load.Ok, string.Join("\n", load.Problems));
            return load.Pack;
        }

        [Test]
        public void Cabin_IsPackOne_AndPassesItsChecks_WithItsRoomFound()
        {
            var cabin = Cabin();
            Assert.AreEqual("lapland-cabin", cabin.Id);
            Assert.AreEqual("Living with you at the cabin in Lapland", cabin.LivingLabel);
            Assert.AreEqual(3, cabin.Manifest.framings.Length);
            foreach (var id in HomeFramings.All)
                Assert.AreEqual(id, cabin.Framing(id).id);
            Assert.AreEqual("HerRoom/v2/room_catalog", cabin.Manifest.room.catalog, "it points at the existing v2 catalogue");
        }

        [Test]
        public void Engine_KnowsNoHome_TheCabinIsOnlyData()
        {
            foreach (var file in new[] { "Core/HomePack.cs", "Core/HomeChoice.cs", "Core/HomeLife.cs", "Core/HomePlaces.cs", "Core/PackOwnership.cs", "Settings/HomeKeeper.cs",
                         "UI/NewUI/Wheel/ProfilePanel.Home.cs" })
            {
                var source = File.ReadAllText(Path.Combine(Application.dataPath, "_Project", "Scripts", file));
                foreach (var word in new[] { "cabin", "Lapland", "lapland", "firewood", "snow" })
                    StringAssert.DoesNotContain(word, StripComments(source), file + " names a home; homes are pack data");
            }
        }

        static string StripComments(string source)
        {
            return Regex.Replace(source, @"//[^\n]*", string.Empty);
        }

        // ---- the validator: broken packs are refused with a clear message -----------------------

        static HomePackManifest Good()
        {
            return JsonUtility.FromJson<HomePackManifest>(File.ReadAllText(Path.Combine(CabinFolder, HomePacks.ManifestName)));
        }

        static void AssertRefused(HomePackManifest manifest, string expected, string folder = "lapland-cabin")
        {
            var problems = HomePacks.Validate(manifest, folder);
            CollectionAssert.Contains(problems, expected, "got:\n" + string.Join("\n", problems));
        }

        [Test]
        public void Validate_TheGoodPack_HasNoProblems()
        {
            CollectionAssert.IsEmpty(HomePacks.Validate(Good(), "lapland-cabin"));
        }

        [Test]
        public void Validate_AFramingWithNoText_IsRefusedByName()
        {
            var m = Good();
            var visiting = Array.Find(m.framings, f => f.id == HomeFramings.Visiting);
            visiting.label = visiting.description = visiting.now = visiting.past = visiting.memory = string.Empty;
            AssertRefused(m, "pack.json: framing 'visiting' has no text");
        }

        [Test]
        public void Validate_AMissingFramingOrField_IsRefused()
        {
            var m = Good();
            m.framings = Array.FindAll(m.framings, f => f.id != HomeFramings.Always);
            AssertRefused(m, "pack.json: framing 'always' is missing (every pack words all three: moved-in, always, visiting)");

            m = Good();
            m.framings[0].past = string.Empty;
            AssertRefused(m, "pack.json: framing 'moved-in' has no past");
        }

        [Test]
        public void Validate_UnknownOrRepeatedFramings_AreRefused()
        {
            var m = Good();
            m.framings[2].id = "pirates";
            AssertRefused(m, "pack.json: framing 'pirates' isn't one of moved-in, always, visiting");
            m = Good();
            m.framings[2].id = HomeFramings.MovedIn;
            AssertRefused(m, "pack.json: framing 'moved-in' is listed twice");
        }

        [Test]
        public void Validate_IdsVersionsAndFormat()
        {
            AssertRefused(Good(), "pack.json: id 'lapland-cabin' doesn't match its folder 'pirate-ship'", "pirate-ship");
            var m = Good();
            m.id = "Lapland Cabin";
            AssertRefused(m, "pack.json: id 'Lapland Cabin' may only use lowercase letters, digits and dashes", null);
            m = Good();
            m.version = "one";
            AssertRefused(m, "pack.json: version 'one' should look like 1.0.0");
            m = Good();
            m.format = 2;
            AssertRefused(m, "pack.json: format 2 is newer than this version of Happi reads (1)");
            m = Good();
            m.format = 0;
            AssertRefused(m, "pack.json: format is missing; write \"format\": 1");
            m = Good();
            m.name = " ";
            AssertRefused(m, "pack.json: name is missing");
        }

        [Test]
        public void Validate_PlaceholdersOutsideTheirList_AreRefused()
        {
            var m = Good();
            m.framings[0].memory = "You moved in on {dya}.";
            AssertRefused(m, "pack.json: framing 'moved-in' memory uses {dya}, which isn't known; use {day}");
            m = Good();
            m.framings[0].now = "You moved in on {day}.";
            AssertRefused(m, "pack.json: framing 'moved-in' now uses {day}, which isn't known (it takes no placeholders)");
            m = Good();
            m.pastMemory = "From {start}.";
            AssertRefused(m, "pack.json: pastMemory uses {start}, which isn't known; use {from}, {to}, {when}, {season}");
        }

        [Test]
        public void Validate_WherePlacesRhythmAndRoom()
        {
            var m = Good();
            m.where = new string[0];
            AssertRefused(m, "pack.json: where has no lines (say where she lives, in the second person)");

            m = Good();
            var many = new List<string>();
            for (var i = 0; i < 10; i++)
                many.Add("one two three four five six seven eight nine ten");
            m.where = many.ToArray();
            AssertRefused(m, "pack.json: where has 100 words; keep it to 90 so it fits the local model");

            m = Good();
            m.places = new[] { new HomePlace { id = "room", name = "a" }, new HomePlace { id = "room", name = "b" } };
            AssertRefused(m, "pack.json: place 'room' is listed twice");

            m = Good();
            m.rhythm[0].from = "7am";
            AssertRefused(m, "pack.json: rhythm line 1 'from' should be a time like 07:00");

            m = Good();
            var problems = HomePacks.Validate(m, "lapland-cabin", path => path != m.room.catalog);
            CollectionAssert.Contains(problems, "pack.json: room catalog 'HerRoom/v2/room_catalog' wasn't found");
        }

        [Test]
        public void Load_MissingOrBrokenFiles_AreRefused_AndLoadAllKeepsTheGoodOnes()
        {
            var root = Path.Combine(_dir, "Packs");
            var good = Path.Combine(root, "lapland-cabin");
            var broken = Path.Combine(root, "broken");
            var empty = Path.Combine(root, "empty");
            Directory.CreateDirectory(good);
            Directory.CreateDirectory(broken);
            Directory.CreateDirectory(empty);
            File.Copy(Path.Combine(CabinFolder, HomePacks.ManifestName), Path.Combine(good, HomePacks.ManifestName));
            File.WriteAllText(Path.Combine(broken, HomePacks.ManifestName), "{ \"format\": 1, \"id\": \"broken\", ");

            var loads = HomePacks.LoadAll(root);
            Assert.AreEqual(3, loads.Count);
            var byFolder = new Dictionary<string, HomePackLoad>();
            foreach (var load in loads)
                byFolder[load.Pack != null ? load.Pack.Id : load.Problems[0]] = load;
            Assert.IsTrue(byFolder.ContainsKey("lapland-cabin"));
            Assert.IsTrue(byFolder.ContainsKey("pack.json: isn't valid JSON (check commas, quotes and brackets)"));
            Assert.IsTrue(byFolder.ContainsKey("pack.json: missing in empty"));
            Assert.IsEmpty(HomePacks.LoadAll(Path.Combine(_dir, "nowhere")), "no packs folder: no packs, no error");
        }

        // ---- ownership -------------------------------------------------------------------------

        sealed class LockedDemo : IPackOwnership
        {
            public PackAccess AccessTo(string packId) => PackAccess.Locked;
        }

        [Test]
        public void Ownership_PhaseOneOwnsEverything_ADemoCanLockAPackWithoutHidingIt()
        {
            Assert.IsTrue(PackOwnershipNow.Owns("lapland-cabin"));
            var packs = new List<HomePack> { Cabin() };
            var state = new HomeState();
            state.MoveIn("lapland-cabin", HomeFramings.MovedIn, Dec5.ToUniversalTime());

            var owned = ProfileHome.Build(packs, state, PackOwnershipNow.Current);
            Assert.AreEqual("Living with you at the cabin in Lapland", owned.Current);
            Assert.IsFalse(owned.Packs[0].Locked);

            var demo = ProfileHome.Build(packs, state, new LockedDemo());
            Assert.AreEqual(1, demo.Packs.Count, "a locked pack is still shown");
            Assert.IsTrue(demo.Packs[0].Locked);
            Assert.AreEqual(ProfileHome.OwnWorld, demo.Current, "she can't live in a locked home");
        }

        // ---- her home choice and chapters ------------------------------------------------------

        [Test]
        public void HomeState_DefaultIsHerOwnWorld()
        {
            var state = new HomeState();
            Assert.IsFalse(state.LivesAtHome);
            Assert.IsFalse(HomeState.FromJson("not json").LivesAtHome);
            Assert.AreEqual(HomeMoveKind.None, state.MoveOut(Dec5.ToUniversalTime()).Kind);
        }

        [Test]
        public void HomeState_MovingBackKeepsTheChapter_AndMovingInAgainContinuesIt()
        {
            var state = new HomeState();
            var move = state.MoveIn("lapland-cabin", HomeFramings.Visiting, Dec5.ToUniversalTime());
            Assert.AreEqual(HomeMoveKind.MovedIn, move.Kind);
            Assert.AreEqual(HomeFramings.Visiting, state.framing);
            Assert.AreEqual(HomeMoveKind.None, state.MoveIn("lapland-cabin", HomeFramings.MovedIn, Dec5.ToUniversalTime()).Kind,
                "already there: nothing changes");

            var left = state.MoveOut(Jan20.ToUniversalTime());
            Assert.AreEqual(HomeMoveKind.MovedOut, left.Kind);
            Assert.IsFalse(state.LivesAtHome);
            Assert.AreEqual(1, state.chapters.Count, "the chapter stays, as her past");
            Assert.AreEqual(Jan20.Date, state.chapters[0].Left.Date);

            var again = state.MoveIn("lapland-cabin", HomeFramings.MovedIn, Feb2.ToUniversalTime());
            Assert.AreEqual(HomeMoveKind.MovedInAgain, again.Kind);
            Assert.AreEqual(1, state.chapters.Count, "the same chapter continues");
            Assert.AreEqual(2, again.Chapter.stays);
            Assert.AreEqual(Dec5.Date, again.Chapter.First.Date, "first moved in stays");
            Assert.AreEqual(string.Empty, again.Chapter.leftUtc);
            Assert.AreEqual(HomeFramings.MovedIn, state.framing, "the new framing is used");

            var back = HomeState.FromJson(state.ToJson());
            Assert.AreEqual("lapland-cabin", back.packId);
            Assert.AreEqual(2, back.chapters[0].stays);
        }

        [Test]
        public void HomeState_AnUnknownFramingFallsBackToMovedIn()
        {
            var state = new HomeState();
            state.MoveIn("lapland-cabin", "pirates", Dec5.ToUniversalTime());
            Assert.AreEqual(HomeFramings.MovedIn, state.framing);
        }

        [Test]
        public void Store_SavedPerPersona_Encrypted_InWipeAndExport()
        {
            var lola = HomeStore.FileFor(_dir, "Lola");
            var mira = HomeStore.FileFor(_dir, "Mira");
            Assert.AreEqual("home-lola.json", Path.GetFileName(lola));
            Assert.AreEqual("home.json", Path.GetFileName(HomeStore.FileFor(_dir, string.Empty)));
            var state = new HomeState();
            state.MoveIn("lapland-cabin", HomeFramings.MovedIn, Dec5.ToUniversalTime());
            Assert.IsTrue(HomeStore.Save(lola, state));
            StringAssert.DoesNotContain("lapland", File.ReadAllText(lola), "encrypted on disk");
            Assert.AreEqual("lapland-cabin", HomeStore.Load(lola).packId);
            Assert.IsFalse(HomeStore.Load(mira).LivesAtHome, "another persona never knows");
            Assert.IsTrue(LocalDataInventory.IsHomeName("home-lola.json"));
            Assert.IsTrue(LocalDataInventory.IsEncryptedFile("home-lola.json"));
            Assert.IsTrue(LocalDataInventory.IsEncryptedFile("home.json"));
        }

        // ---- the move-in memory ----------------------------------------------------------------

        [Test]
        public void MemoryLines_ComeFromThePack_AndFrameLeavingAsThePast()
        {
            var cabin = Cabin();
            var state = new HomeState();
            var moved = state.MoveIn(cabin.Id, HomeFramings.MovedIn, Dec5.ToUniversalTime());
            Assert.AreEqual("You moved in with the user at the cabin in Lapland on Dec 5.", HomeMemoryLine.For(moved, cabin));

            var left = state.MoveOut(Jan20.ToUniversalTime());
            Assert.AreEqual("You lived with the user at the cabin in Lapland from Dec 5 to Jan 20: the winter you spent together up north.",
                HomeMemoryLine.For(left, cabin));

            var sameDay = new HomeState();
            sameDay.MoveIn(cabin.Id, HomeFramings.MovedIn, Dec5.ToUniversalTime());
            Assert.AreEqual("You lived with the user at the cabin in Lapland on Dec 5: the winter you spent together up north.",
                HomeMemoryLine.For(sameDay.MoveOut(Dec5.AddHours(2).ToUniversalTime()), cabin), "one day reads as one day");

            var again = state.MoveIn(cabin.Id, HomeFramings.MovedIn, Feb2.ToUniversalTime());
            Assert.AreEqual("You first moved in with the user at the cabin in Lapland on Dec 5, spent time away, and came back on Feb 2.",
                HomeMemoryLine.For(again, cabin));

            var visiting = new HomeState().MoveIn(cabin.Id, HomeFramings.Visiting, Dec5.ToUniversalTime());
            Assert.AreEqual("You came to stay with the user at the cabin in Lapland on Dec 5.", HomeMemoryLine.For(visiting, cabin));
        }

        [Test]
        public void MoveInMemory_OnePerHome_RewrittenNotAdded()
        {
            var store = MemoryStore.Load(Path.Combine(_dir, "memory-lola.json"));
            Assert.AreEqual(RoomMemoryChange.Added,
                RoomMemories.RecordHome(store, "lapland-cabin", "You moved in with the user at the cabin in Lapland on Dec 5.", false, Dec5).Change);
            var result = RoomMemories.RecordHome(store, "lapland-cabin", "You lived with the user at the cabin in Lapland from Dec 5 to Jan 20.", false, Jan20);
            Assert.AreEqual(RoomMemoryChange.Updated, result.Change);
            Assert.AreEqual(1, RoomMemories.Count(store));
            var entry = Find(store, "room-home-lapland-cabin");
            Assert.IsNotNull(entry);
            StringAssert.StartsWith("You lived with the user", entry.text);
            Assert.AreEqual(MemoryOrigins.Room, entry.origin);
            Assert.AreEqual(MemoryHorizons.Long, entry.horizon);
        }

        [Test]
        public void MoveInMemory_FromAPrivateSession_IsPrivate_AndNeverReachesACloudRequest()
        {
            var store = MemoryStore.Load(Path.Combine(_dir, "memory-lola.json"));
            var result = RoomMemories.RecordHome(store, "lapland-cabin", "You moved in with the user at the cabin in Lapland on Dec 5.", true, Dec5);
            Assert.IsTrue(result.Private);
            Assert.IsTrue(Find(store, "room-home-lapland-cabin-private").isPrivate);
            // Moving out later in public rewrites the same memory, which stays private.
            RoomMemories.RecordHome(store, "lapland-cabin", "You lived with the user at the cabin in Lapland from Dec 5 to Jan 20.", false, Jan20);
            Assert.AreEqual(1, RoomMemories.Count(store));
            Assert.IsTrue(Find(store, "room-home-lapland-cabin-private").isPrivate);

            var cloud = new RecordingProvider(ChatDefaults.GrokId);
            new MemoryChatProvider(cloud, store).StreamChat(Request("where did we live together?"), null, CancellationToken.None).GetAwaiter().GetResult();
            StringAssert.DoesNotContain("cabin in Lapland", cloud.Seen.SystemPrompt, "the cloud request never carries it");
            foreach (var m in cloud.Seen.Messages)
                StringAssert.DoesNotContain("cabin in Lapland", m.Content);

            var local = new RecordingProvider(ChatDefaults.LocalId);
            new MemoryChatProvider(local, store).StreamChat(Request("where did we live together?"), null, CancellationToken.None).GetAwaiter().GetResult();
            StringAssert.Contains("You lived with the user at the cabin in Lapland", local.Seen.SystemPrompt, "the local model recalls it");
        }

        [Test]
        public void MoveInMemory_IsPerPersona_AnotherPersonaNeverKnows()
        {
            var lola = MemoryStore.Load(Path.Combine(_dir, "memory-lola.json"));
            var mira = MemoryStore.Load(Path.Combine(_dir, "memory-mira.json"));
            RoomMemories.RecordHome(lola, "lapland-cabin", "You moved in with the user at the cabin in Lapland on Dec 5.", false, Dec5);
            Assert.AreEqual(0, RoomMemories.Count(mira));
            var cloud = new RecordingProvider(ChatDefaults.GrokId);
            new MemoryChatProvider(cloud, mira).StreamChat(Request("have you ever lived at the cabin?"), null, CancellationToken.None).GetAwaiter().GetResult();
            StringAssert.DoesNotContain("moved in", cloud.Seen.SystemPrompt);
        }

        // ---- the "where you live" block ----------------------------------------------------------

        [Test]
        public void Block_SaysWhereSheLives_FramesHerWorldAsThePast_AndWins()
        {
            var cabin = Cabin();
            var block = HomePrompt.Block(cabin, HomeFramings.MovedIn);
            StringAssert.StartsWith(HomePrompt.Heading, block);
            StringAssert.Contains("The user's home is a small log cabin deep in the woods of Finnish Lapland.", block);
            StringAssert.Contains("You moved in with the user here, and this is your home now.", block);
            StringAssert.Contains("where you lived before you moved here", block);
            StringAssert.EndsWith(HomePrompt.Rule, block);

            var visiting = HomePrompt.Block(cabin, HomeFramings.Visiting);
            StringAssert.Contains("You are staying here with the user for a while, as a guest.", visiting);
            StringAssert.Contains("still your home", visiting);
            Assert.AreEqual(string.Empty, HomePrompt.Block(null, HomeFramings.MovedIn));
        }

        [Test]
        public void Block_StaysSmall_ForTheLocalContext()
        {
            // About 4 characters a token in English; the block must stay a small part of 4096.
            foreach (var id in HomeFramings.All)
            {
                var block = HomePrompt.Block(Cabin(), id);
                Assert.LessOrEqual(block.Length / 4, 160, id + ": " + block.Length + " characters");
            }
        }

        [Test]
        public void HomeNow_AppendsLast_OnlyWhileSheLivesAtAHome()
        {
            Assert.AreEqual("persona", HomeNow.Append("persona"));
            HomeNow.Set(HomePrompt.Block(Cabin(), HomeFramings.MovedIn), "lapland-cabin", HomeFramings.MovedIn);
            Assert.IsTrue(HomeNow.LivesAtHome);
            StringAssert.StartsWith("persona\n\n" + HomePrompt.Heading, HomeNow.Append("persona"));
            HomeNow.Reset();
            Assert.IsFalse(HomeNow.LivesAtHome);
            Assert.AreEqual(string.Empty, HomeNow.PackId);
        }

        [Test]
        public void Chat_PutsTheHomeBlockLast_AndLeavesHerOwnWorldsLinesOut()
        {
            var source = File.ReadAllText(Path.Combine(Application.dataPath, "_Project", "Scripts", "UI", "ChatPanel.Session.cs"));
            var start = source.IndexOf("string PersonaPrompt(", StringComparison.Ordinal);
            var end = source.IndexOf("bool ConversationIsEmpty()", start, StringComparison.Ordinal);
            var body = source.Substring(start, end - start);
            StringAssert.Contains("return HomeNow.Append(prompt, localRoute, light);", body);
            // Phase 3: the first scene stays out at a home; the away line comes on every route.
            StringAssert.Contains("prompt = WorldPromptNow.Append(prompt, !HomeNow.LivesAtHome && chatMessage && ConversationIsEmpty());", body);
        }

        // ---- start over, wipe, the profile and the check tool (#282 review) ----------------------

        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        static HomeKeeper LoadedKeeper(GameObject go, string path)
        {
            var keeper = go.AddComponent<HomeKeeper>();
            typeof(HomeKeeper).GetField("_loaded", Private).SetValue(keeper, true);
            typeof(HomeKeeper).GetField("_path", Private).SetValue(keeper, path);
            typeof(HomeKeeper).GetField("_personaId", Private).SetValue(keeper, "Lola");
            keeper.State.MoveIn("lapland-cabin", HomeFramings.MovedIn, Dec5.ToUniversalTime());
            return keeper;
        }

        [Test]
        public void StartOver_SavesHerOwnWorld_SoTheNextLoadDoesNotPutHerBackAtTheHome()
        {
            var path = HomeStore.FileFor(_dir, "Lola");
            var go = new GameObject("home-start-over-test");
            try
            {
                var keeper = LoadedKeeper(go, path);
                Assert.IsTrue(HomeStore.Save(path, keeper.State));

                keeper.StartOver();

                var saved = HomeStore.Load(path);
                Assert.IsFalse(saved.LivesAtHome, "start over is saved, like mood, desire and innocence");
                Assert.AreEqual(0, saved.chapters.Count, "start over forgets her chapters too");
                Assert.IsFalse(HomeNow.LivesAtHome);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Forget_DropsTheLoadedChoice_AndAWipeCallsIt()
        {
            var path = HomeStore.FileFor(_dir, "Lola");
            var go = new GameObject("home-forget-test");
            try
            {
                var keeper = LoadedKeeper(go, path);
                HomeNow.Set("block", "lapland-cabin", HomeFramings.MovedIn);

                keeper.Forget();

                Assert.IsFalse(keeper.IsLoaded, "the next Update loads the persona fresh, even when its id didn't change");
                Assert.IsFalse(keeper.State.LivesAtHome);
                Assert.IsFalse(HomeNow.LivesAtHome);
                typeof(HomeKeeper).GetMethod("Save", Private).Invoke(keeper, null);
                Assert.IsFalse(File.Exists(path), "a wiped home is never written back");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }

            var wipe = File.ReadAllText(Path.Combine(Application.dataPath, "_Project", "Scripts", "Settings", "SettingsPanel.LocalData.cs"));
            var body = wipe.Substring(wipe.IndexOf("void ConfirmWipe()", StringComparison.Ordinal));
            StringAssert.Contains("GetComponent<HomeKeeper>()", body);
            StringAssert.Contains("home.Forget();", body);
        }

        [Test]
        public void Profile_PastHome_OfOneDay_ReadsOnThatDay()
        {
            var state = new HomeState();
            state.MoveIn("lapland-cabin", HomeFramings.MovedIn, Dec5.ToUniversalTime());
            state.MoveOut(Dec5.AddHours(2).ToUniversalTime());

            var home = ProfileHome.Build(new List<HomePack> { Cabin() }, state, PackOwnershipNow.Current);

            Assert.AreEqual(1, home.Past.Count);
            Assert.AreEqual("The Lapland cabin: on Dec 5", home.Past[0]);
        }

        [Test]
        public void HomeCheckTool_RunsOnlyOnADataFolder()
        {
            try
            {
                UserDataFolder.SetOverrideForTests(string.Empty);
                Assert.IsFalse(HomeCheckTool.MayRun(), "the real profile: refused");
                UserDataFolder.SetOverrideForTests(_dir);
                Assert.IsTrue(HomeCheckTool.MayRun(), "--data-folder: allowed");
            }
            finally
            {
                UserDataFolder.SetOverrideForTests(null);
            }

            // The refusal comes first in Start(), before the step file is read or anything is touched.
            var source = File.ReadAllText(Path.Combine(Application.dataPath, "_Project", "Scripts", "Settings", "HomeCheckTool.cs"));
            var start = source.Substring(source.IndexOf("IEnumerator Start()", StringComparison.Ordinal));
            var guard = start.IndexOf("QaGuard.Require(", StringComparison.Ordinal);
            Assert.GreaterOrEqual(guard, 0);
            Assert.Less(guard, start.IndexOf("GetCommandLineArgs", StringComparison.Ordinal));
        }

        // ---- logs --------------------------------------------------------------------------------

        [Test]
        public void Logs_CarryIdsAndCounts_NeverPromptOrMemoryText()
        {
            var source = File.ReadAllText(Path.Combine(Application.dataPath, "_Project", "Scripts", "Settings", "HomeKeeper.cs"));
            var calls = Regex.Matches(source, @"Debug\.Log(Warning|Error)?\((?:[^;]|\n)*?\);");
            Assert.Greater(calls.Count, 0);
            foreach (Match log in calls)
            {
                foreach (var forbidden in new[] { "line", "Block(", "Memory(", ".text", "Description", ".where", "HomeNow.Block" })
                    StringAssert.DoesNotContain(forbidden, log.Value, log.Value);
            }
        }

        static MemoryEntry Find(MemoryStore store, string id)
        {
            foreach (var entry in store.Entries)
            {
                if (entry.id == id)
                    return entry;
            }

            return null;
        }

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
    }
}
