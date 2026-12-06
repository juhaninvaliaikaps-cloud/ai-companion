using System;
using System.Collections.Generic;
using System.IO;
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
    /// JUH-250 phase 5: she remembers what happens in her room. Which moments are notable and their
    /// lines (Core), one memory per thing in the existing memory store, privacy, the cap, and logs.
    /// </summary>
    public sealed class RoomMemoryTests
    {
        string _dir;
        MemoryStore _store;
        static readonly DateTime Dec5 = new DateTime(2026, 12, 5, 21, 30, 0, DateTimeKind.Local);

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "juh250-room-memory-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _store = MemoryStore.Load(Path.Combine(_dir, "memory.json"));
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir))
                Directory.Delete(_dir, true);
        }

        static RoomMoment Plant(RoomMomentKind kind, DateTime when, string spot = "on the bench", GiftFeeling feeling = GiftFeeling.Loves)
        {
            return new RoomMoment
            {
                Kind = kind, When = when, GiftId = "gift_potted_plant-1", GiftPhrase = "a small potted plant", Feeling = feeling, SpotLabel = spot,
            };
        }

        static RoomMoment Shared(RoomMomentKind kind, DateTime when) => new RoomMoment { Kind = kind, When = when };

        List<MemoryEntry> Room()
        {
            var list = new List<MemoryEntry>();
            foreach (var e in _store.Entries)
            {
                if (e.origin == MemoryOrigins.Room)
                    list.Add(e);
            }

            return list;
        }

        // ---- which moments, and their lines (Core) --------------------------------------------

        [Test]
        public void Notable_GiftsSittingTogetherSleepingTogetherAndTheMorning_RoutineStaysInTheSnapshot()
        {
            Assert.AreEqual(RoomMomentKind.GiftGiven, RoomMoments.KindOf(RoomEvent.GiftLoved, false));
            Assert.AreEqual(RoomMomentKind.GiftGiven, RoomMoments.KindOf(RoomEvent.GiftDisliked, false));
            Assert.AreEqual(RoomMomentKind.GiftMoved, RoomMoments.KindOf(RoomEvent.GiftMoved, false));
            Assert.AreEqual(RoomMomentKind.SatByFireplace, RoomMoments.KindOf(RoomEvent.SheSatBeside, true));
            Assert.AreEqual(RoomMomentKind.SatOnRug, RoomMoments.KindOf(RoomEvent.SheSatBeside, false));
            Assert.AreEqual(RoomMomentKind.SleptTogether, RoomMoments.KindOf(RoomEvent.FellAsleep, false));
            Assert.AreEqual(RoomMomentKind.MorningAfter, RoomMoments.KindOf(RoomEvent.MorningTogether, false));
            foreach (var routine in new[] { RoomEvent.Entered, RoomEvent.UserSat, RoomEvent.UserGotUp, RoomEvent.SheStayed,
                         RoomEvent.HandTaken, RoomEvent.WokeGently, RoomEvent.GotUpFromBed, RoomEvent.SleepRefusedMood, RoomEvent.None })
                Assert.AreEqual(RoomMomentKind.None, RoomMoments.KindOf(routine, false), routine.ToString());
        }

        [Test]
        public void Lines_AreShortCodeLines_InTheWordsOfTheBrief()
        {
            Assert.AreEqual("The user gave you a small potted plant on Dec 5; you love it. It stands on the bench.",
                RoomMoments.GiftLine(Plant(RoomMomentKind.GiftGiven, Dec5), Dec5));
            Assert.AreEqual("The user gave you a small potted plant on Dec 5; you like it.",
                RoomMoments.GiftLine(Plant(RoomMomentKind.GiftGiven, Dec5, spot: null, feeling: GiftFeeling.Likes), Dec5));
            Assert.AreEqual("You and the user sat together by the fireplace in your room on Dec 5.", RoomMoments.SharedLine(RoomMomentKind.SatByFireplace, 1, Dec5));
            Assert.AreEqual("You fell asleep next to the user in your bed on Dec 5.", RoomMoments.SharedLine(RoomMomentKind.SleptTogether, 1, Dec5));
            Assert.AreEqual("You woke up beside the user on the morning of Dec 5.", RoomMoments.SharedLine(RoomMomentKind.MorningAfter, 1, Dec5));
            Assert.AreEqual("You and the user have sat together by the fireplace in your room 10 times, most recently on Dec 5.",
                RoomMoments.SharedLine(RoomMomentKind.SatByFireplace, 10, Dec5));
            var flowers = new RoomMoment { Kind = RoomMomentKind.GiftGiven, GiftPhrase = "a bouquet of flowers", GiftPlural = true, Feeling = GiftFeeling.Loves, SpotLabel = "on your desk" };
            Assert.AreEqual("The user gave you a bouquet of flowers on Dec 5; you love them. They stand on your desk.", RoomMoments.GiftLine(flowers, Dec5));
        }

        // ---- one memory per thing -------------------------------------------------------------

        [Test]
        public void Gift_OneMemory_MovingItRewritesWhereItStands_TheDayItWasGivenStays()
        {
            var added = RoomMemories.Record(_store, Plant(RoomMomentKind.GiftGiven, Dec5), false, Dec5);
            Assert.AreEqual(RoomMemoryChange.Added, added.Change);
            Assert.AreEqual(RoomMemoryChange.Unchanged, RoomMemories.Record(_store, Plant(RoomMomentKind.GiftGiven, Dec5), false, Dec5).Change);

            var later = Dec5.AddDays(1);
            Assert.AreEqual(RoomMemoryChange.Updated, RoomMemories.Record(_store, Plant(RoomMomentKind.GiftMoved, later, "on your desk"), false, later).Change);
            var room = Room();
            Assert.AreEqual(1, room.Count, "one memory per gift");
            Assert.AreEqual("The user gave you a small potted plant on Dec 5; you love it. It stands on your desk.", room[0].text);
            Assert.AreEqual(RoomMemories.IdFor("gift-gift_potted_plant-1", false), room[0].id);
            Assert.IsFalse(room[0].isPrivate);
            Assert.AreEqual(MemoryHorizons.Long, room[0].horizon);
        }

        [Test]
        public void Shared_CountsOnceADay_TenEveningsAreOneMemory()
        {
            Assert.AreEqual(RoomMemoryChange.Added, RoomMemories.Record(_store, Shared(RoomMomentKind.SatByFireplace, Dec5), false, Dec5).Change);
            Assert.AreEqual(RoomMemoryChange.Unchanged, RoomMemories.Record(_store, Shared(RoomMomentKind.SatByFireplace, Dec5), false, Dec5.AddHours(1)).Change, "same evening");
            RoomMemoryResult last = default(RoomMemoryResult);
            for (var day = 1; day < 10; day++)
                last = RoomMemories.Record(_store, Shared(RoomMomentKind.SatByFireplace, Dec5.AddDays(day)), false, Dec5.AddDays(day));
            Assert.AreEqual(10, last.Times);
            var room = Room();
            Assert.AreEqual(1, room.Count);
            Assert.AreEqual("You and the user have sat together by the fireplace in your room 10 times, most recently on Dec 14.", room[0].text);

            RoomMemories.Record(_store, Shared(RoomMomentKind.SleptTogether, Dec5), false, Dec5);
            RoomMemories.Record(_store, Shared(RoomMomentKind.MorningAfter, Dec5.AddDays(1)), false, Dec5.AddDays(1));
            RoomMemories.Record(_store, Shared(RoomMomentKind.SatOnRug, Dec5), false, Dec5);
            Assert.AreEqual(4, Room().Count, "one per kind");
        }

        [Test]
        public void Gifts_AreCapped_TheOldestGiftIsForgotten_SharedMomentsStay()
        {
            RoomMemories.Record(_store, Shared(RoomMomentKind.SatByFireplace, Dec5), false, Dec5);
            for (var i = 0; i < RoomMemories.GiftCap + 3; i++)
            {
                var moment = Plant(RoomMomentKind.GiftGiven, Dec5.AddDays(i));
                moment.GiftId = "gift-" + i;
                RoomMemories.Record(_store, moment, false, Dec5.AddDays(i));
            }

            var gifts = 0;
            foreach (var e in Room())
            {
                if (e.id.StartsWith("room-gift-", StringComparison.Ordinal))
                    gifts++;
                Assert.AreNotEqual(RoomMemories.IdFor("gift-gift-0", false), e.id, "the oldest gift went first");
            }

            Assert.AreEqual(RoomMemories.GiftCap, gifts);
            Assert.AreEqual(RoomMemories.GiftCap + 1, Room().Count, "the fireplace memory stays");
        }

        [Test]
        public void TheMemoriesAreSaved_AndLoadAgain()
        {
            RoomMemories.Record(_store, Shared(RoomMomentKind.SleptTogether, Dec5), true, Dec5);
            var again = MemoryStore.Load(_store.Path);
            var found = false;
            foreach (var e in again.Entries)
            {
                if (e.id == RoomMemories.IdFor("sleep", true))
                {
                    found = true;
                    Assert.IsTrue(e.isPrivate);
                    Assert.AreEqual(1, e.times);
                    Assert.AreEqual(MemoryOrigins.Room, e.origin);
                }
            }

            Assert.IsTrue(found);
        }

        // ---- privacy -------------------------------------------------------------------------

        [Test]
        public void Private_AMomentInAPrivateSessionIsAPrivateMemory_ThePublicOneNeverLearnsIt()
        {
            RoomMemories.Record(_store, Shared(RoomMomentKind.SatByFireplace, Dec5), false, Dec5);
            var result = RoomMemories.Record(_store, Shared(RoomMomentKind.SatByFireplace, Dec5.AddDays(1)), true, Dec5.AddDays(1));
            Assert.AreEqual(RoomMemoryChange.Added, result.Change);
            Assert.IsTrue(result.Private);

            MemoryEntry pub = null, priv = null;
            foreach (var e in Room())
            {
                if (e.id == RoomMemories.IdFor("fireplace", false))
                    pub = e;
                if (e.id == RoomMemories.IdFor("fireplace", true))
                    priv = e;
            }

            Assert.IsNotNull(pub);
            Assert.IsNotNull(priv);
            Assert.IsFalse(pub.isPrivate);
            Assert.IsTrue(priv.isPrivate);
            StringAssert.Contains("on Dec 5", pub.text, "the public memory keeps only the public evening");
            StringAssert.Contains("on Dec 6", priv.text);

            // A gift given in a private session stays private when it's moved later in public.
            RoomMemories.Record(_store, Plant(RoomMomentKind.GiftGiven, Dec5), true, Dec5);
            RoomMemories.Record(_store, Plant(RoomMomentKind.GiftMoved, Dec5.AddDays(1), "on your desk"), false, Dec5.AddDays(1));
            foreach (var e in Room())
            {
                if (e.id.StartsWith("room-gift-", StringComparison.Ordinal))
                    Assert.IsTrue(e.isPrivate, "privacy only escalates");
            }
        }

        [Test]
        public void Private_ARoomMemoryFromAPrivateSession_NeverReachesACloudRequest()
        {
            RoomMemories.Record(_store, Plant(RoomMomentKind.GiftGiven, Dec5), true, Dec5);
            RoomMemories.Record(_store, Shared(RoomMomentKind.SleptTogether, Dec5), true, Dec5);

            var cloud = new RecordingProvider(ChatDefaults.GrokId);
            new MemoryChatProvider(cloud, _store).StreamChat(Request("do you remember the plant I gave you?"), null, CancellationToken.None).GetAwaiter().GetResult();
            StringAssert.DoesNotContain("potted plant", cloud.Seen.SystemPrompt, "the cloud request never carries it");
            StringAssert.DoesNotContain("fell asleep", cloud.Seen.SystemPrompt);
            foreach (var m in cloud.Seen.Messages)
                StringAssert.DoesNotContain("potted plant", m.Content);

            var local = new RecordingProvider(ChatDefaults.LocalId);
            new MemoryChatProvider(local, _store).StreamChat(Request("do you remember the plant I gave you?"), null, CancellationToken.None).GetAwaiter().GetResult();
            StringAssert.Contains("The user gave you a small potted plant on Dec 5", local.Seen.SystemPrompt, "the local model recalls it");
        }

        [Test]
        public void Public_ARoomMemoryIsRecalledInOrdinaryChat_OnTheCloudToo()
        {
            RoomMemories.Record(_store, Plant(RoomMomentKind.GiftGiven, Dec5), false, Dec5);
            var cloud = new RecordingProvider(ChatDefaults.GrokId);
            new MemoryChatProvider(cloud, _store).StreamChat(Request("what did I give you for your room?"), null, CancellationToken.None).GetAwaiter().GetResult();
            StringAssert.Contains("The user gave you a small potted plant on Dec 5; you love it.", cloud.Seen.SystemPrompt);
        }

        // ---- logs ---------------------------------------------------------------------------

        [Test]
        public void Logs_NameTheKindAndCounts_NeverTheMemoryLine()
        {
            foreach (var file in new[] { "_Project/Scripts/Memory/RoomMemories.cs", "_Project/Scripts/UI/NewUI/HerRoomView.cs" })
            {
                var source = File.ReadAllText(Path.Combine(Application.dataPath, file));
                foreach (Match log in Regex.Matches(source, @"Debug\.Log(Warning|Error)?\((?:[^;]|\n)*?\);"))
                {
                    var call = log.Value;
                    if (call.IndexOf("memory", StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    StringAssert.DoesNotContain(".text", call, file + ": " + call);
                    StringAssert.DoesNotContain("Line(", call, file + ": " + call);
                    StringAssert.DoesNotContain("GiftPhrase", call, file + ": " + call);
                }
            }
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
