using System;
using System.Collections.Generic;
using System.IO;
using AICompanion.Core;
using NUnit.Framework;

namespace AICompanion.Tests.EditMode
{
    /// <summary>
    /// JUH-250 / JUH-175: sleeping together. Who may, the scene (settling, falling asleep, waking her
    /// gently or with a shout, holding hands, getting up), which still shows, the snapshot in bed,
    /// and the one morning greeting per persona.
    /// </summary>
    public sealed class RoomBedTests
    {
        // ---- who may --------------------------------------------------------------------------

        [Test]
        public void SleepTogether_OnlyInLove_AndNotWhenAnnoyedOrAnxious()
        {
            Assert.AreEqual(SleepTogetherAnswer.Yes, SleepTogether.Ask(80f, CompanionMood.Content));
            Assert.AreEqual(SleepTogetherAnswer.Yes, SleepTogether.Ask(100f, CompanionMood.Sleepy));
            Assert.AreEqual(SleepTogetherAnswer.Yes, SleepTogether.Ask(90f, CompanionMood.Intimate), "Intimate counts as Content");
            Assert.AreEqual(SleepTogetherAnswer.NotClose, SleepTogether.Ask(79.9f, CompanionMood.Affectionate));
            Assert.AreEqual(SleepTogetherAnswer.NotClose, SleepTogether.Ask(float.NaN, CompanionMood.Content));
            Assert.AreEqual(SleepTogetherAnswer.NotInTheMood, SleepTogether.Ask(95f, CompanionMood.Annoyed));
            Assert.AreEqual(SleepTogetherAnswer.NotInTheMood, SleepTogether.Ask(95f, CompanionMood.Anxious));
        }

        // ---- shouts -------------------------------------------------------------------------

        [Test]
        public void WakeCalls_AClearShoutWakesHer_OkAcronymsAndStrayCapitalsDont()
        {
            Assert.AreEqual(WakeCall.Shout, WakeCalls.Classify("HAPPI, WAKE UP!"));
            Assert.AreEqual(WakeCall.Shout, WakeCalls.Classify("WAKE UP"));
            Assert.AreEqual(WakeCall.Shout, WakeCalls.Classify("HEY HAPPI"));
            Assert.AreEqual(WakeCall.Shout, WakeCalls.Classify("MIRA MIRA", "Mira"));
            Assert.AreEqual(WakeCall.Shout, WakeCalls.Classify("I LOVE YOU SO MUCH!!"), "a long shout");

            Assert.AreEqual(WakeCall.Ordinary, WakeCalls.Classify("OK"));
            Assert.AreEqual(WakeCall.Ordinary, WakeCalls.Classify("ok"));
            Assert.AreEqual(WakeCall.Ordinary, WakeCalls.Classify("LOL"));
            Assert.AreEqual(WakeCall.Ordinary, WakeCalls.Classify("BRB TTYL"), "two acronyms");
            Assert.AreEqual(WakeCall.Ordinary, WakeCalls.Classify("I saw NASA on TV today"));
            Assert.AreEqual(WakeCall.Ordinary, WakeCalls.Classify("Happi, wake up!"), "typed softly");
            Assert.AreEqual(WakeCall.Ordinary, WakeCalls.Classify("HEY!"));
            Assert.AreEqual(WakeCall.Ordinary, WakeCalls.Classify(string.Empty));
            Assert.AreEqual(WakeCall.Ordinary, WakeCalls.Classify(null));
        }

        // ---- the scene ------------------------------------------------------------------------

        static BedScene Settled(bool night, double roll = 0.0)
        {
            var bed = new BedScene(() => roll);
            Assert.AreEqual(RoomEvent.SleepAgreed, bed.Start(0f));
            Assert.AreEqual(BedPhase.Settling, bed.Phase);
            Assert.AreEqual(RoomEvent.BedSettled, bed.Settled(5f, night));
            Assert.AreEqual(BedPhase.Together, bed.Phase);
            Assert.IsFalse(bed.Asleep, "she lies awake at first");
            return bed;
        }

        [Test]
        public void SheDriftsOff_SoonerAtNight_AndTalkingKeepsHerUp()
        {
            var night = Settled(true);
            Assert.AreEqual(RoomEvent.None, night.Tick(5f + BedScene.MinDrowseNight - 0.1f, true));
            Assert.AreEqual(RoomEvent.FellAsleep, night.Tick(5f + BedScene.MinDrowseNight, true));
            Assert.IsTrue(night.Asleep);
            Assert.IsTrue(night.SleptTheNight);

            var day = Settled(false);
            Assert.AreEqual(RoomEvent.None, day.Tick(5f + BedScene.MinDrowseNight, false));
            Assert.AreEqual(RoomEvent.FellAsleep, day.Tick(5f + BedScene.MinDrowseDay, false));
            Assert.IsFalse(day.SleptTheNight, "a nap earns no morning greeting");

            var talking = Settled(true);
            talking.Chat(30f, "are you sleepy?");
            Assert.AreEqual(RoomEvent.None, talking.Tick(5f + BedScene.MinDrowseNight, true), "still talking");
            Assert.AreEqual(RoomEvent.FellAsleep, talking.Tick(30f + BedScene.ChatKeepsAwake, true));
        }

        [Test]
        public void Asleep_OrdinaryChatLeavesHerAsleep_GentleAndShoutedWakesAreDistinct()
        {
            var bed = Settled(true);
            bed.Tick(500f, true);
            Assert.IsTrue(bed.Asleep);

            foreach (var line in new[] { "goodnight", "OK", "LOL", "I saw NASA today", "you're cute when you sleep" })
            {
                Assert.AreEqual(RoomEvent.None, bed.Chat(501f, line), line);
                Assert.IsTrue(bed.Asleep, line);
            }

            Assert.AreEqual(RoomEvent.WokeGently, bed.WakeGently(502f));
            Assert.IsFalse(bed.Asleep);
            Assert.AreEqual(RoomEvent.None, bed.WakeGently(503f), "already awake");

            bed.Tick(1000f, true);
            Assert.IsTrue(bed.Asleep);
            Assert.AreEqual(RoomEvent.WokeAbruptly, bed.Chat(1001f, "HAPPI, WAKE UP!"));
            Assert.IsFalse(bed.Asleep);

            // Awake, chat goes on as usual.
            Assert.AreEqual(RoomEvent.None, bed.Chat(1002f, "morning, sleepyhead"));
            Assert.IsFalse(bed.Asleep);
        }

        [Test]
        public void HoldAndLetGo_SwitchOnce_AndGettingUpEndsTheScene()
        {
            var bed = Settled(false);
            Assert.AreEqual(RoomEvent.HandTaken, bed.Hold(6f));
            Assert.AreEqual(RoomEvent.None, bed.Hold(7f), "told once");
            Assert.IsTrue(bed.HoldingHands);
            Assert.AreEqual(RoomEvent.HandReleased, bed.LetGo(8f));
            Assert.AreEqual(RoomEvent.None, bed.LetGo(9f));

            bed.Hold(10f);
            Assert.AreEqual(RoomEvent.GotUpFromBed, bed.GetUp(11f));
            Assert.AreEqual(BedPhase.None, bed.Phase);
            Assert.IsFalse(bed.HoldingHands);
            Assert.AreEqual(RoomEvent.None, bed.GetUp(12f));
            Assert.AreEqual(RoomEvent.None, bed.Hold(13f), "not in bed");
            Assert.AreEqual(RoomEvent.None, bed.Chat(13f, "HAPPI, WAKE UP!"));
        }

        [Test]
        public void Stills_MatchTheTimeHerSleepAndTheHand_AndExistInTheProject()
        {
            Assert.AreEqual("HerRoom/bed/night_bedside_asleep_holding_hands", BedStills.Bedside(true, true, true));
            Assert.AreEqual("HerRoom/bed/morning_bedside_awake_no_hand_hold", BedStills.Bedside(false, false, false));
            Assert.AreEqual("HerRoom/bed/morning_cuddle_waking_up_pov", BedStills.MorningGreeting(false));

            var paths = new List<string> { BedStills.MorningGreeting(false), BedStills.MorningGreeting(true) };
            foreach (var night in new[] { false, true })
            foreach (var asleep in new[] { false, true })
            foreach (var hand in new[] { false, true })
                paths.Add(BedStills.Bedside(night, asleep, hand));
            foreach (var path in paths)
            {
                var file = Path.Combine(UnityEngine.Application.dataPath, "_Project/Resources/" + path + ".png");
                Assert.IsTrue(File.Exists(file), path);
            }
        }


        [Test]
        public void BedTogether_IsAVariantOfTheV2Bed_SameSpot_NeverPlacedOnItsOwn()
        {
            var path = Path.Combine(UnityEngine.Application.dataPath, "_Project/Resources/HerRoom/v2/room_catalog.json");
            var catalog = RoomCatalog.Parse(File.ReadAllText(path));
            RoomPiece bed = null;
            foreach (var piece in catalog.RoomFor(RoomHobby.Piano))
            {
                Assert.AreNotEqual("room_bed_together", piece.id, "only shown while they lie together");
                if (piece.id == "room_bed")
                    bed = piece;
            }

            Assert.IsNotNull(bed);
            var together = catalog.VariantAt("room_bed_together", bed);
            Assert.IsNotNull(together);
            Assert.AreEqual("room_bed", together.variantOf);
            Assert.AreEqual(RoomCatalog.RectOf(bed), RoomCatalog.RectOf(together), "drawn on the same spot");
            Assert.IsTrue(File.Exists(Path.Combine(UnityEngine.Application.dataPath, "_Project/Resources/HerRoom/" + together.file)));
        }

        // ---- the snapshot in bed --------------------------------------------------------------

        [Test]
        public void Snapshot_InBed_SaysAsleepOrAwake_TheHand_AndKeepsHerAsleep()
        {
            var scene = new RoomScene { InBed = true, BedAsleep = true, HoldingHands = true, Event = RoomEvent.HandTaken, EventAt = 10f };
            var asleep = RoomSnapshot.Text(scene, 12f);
            StringAssert.Contains("You are asleep in bed beside the user, holding hands.", asleep);
            StringAssert.Contains(RoomSnapshot.StayAsleep, asleep);
            StringAssert.Contains("The user just took your hand.", asleep);
            Assert.LessOrEqual(RoomSnapshot.Words(asleep), RoomSnapshot.MaxWords);

            scene.BedAsleep = false;
            scene.Event = RoomEvent.WokeAbruptly;
            var woke = RoomSnapshot.Text(scene, 12f);
            StringAssert.Contains("You are lying awake in bed beside the user", woke);
            StringAssert.DoesNotContain(RoomSnapshot.StayAsleep, woke);
            StringAssert.Contains("woke you with a shout", woke);

            scene.Event = RoomEvent.WokeGently;
            StringAssert.Contains("woke you gently", RoomSnapshot.Text(scene, 12f));
        }

        [Test]
        public void Snapshot_InBed_NeverOverSixtyWords()
        {
            foreach (RoomEvent e in Enum.GetValues(typeof(RoomEvent)))
            foreach (var asleep in new[] { false, true })
            foreach (var hand in new[] { false, true })
            {
                var scene = new RoomScene { InBed = true, BedAsleep = asleep, HoldingHands = hand, Event = e, EventAt = 0f };
                var text = RoomSnapshot.Text(scene, 1f);
                Assert.LessOrEqual(RoomSnapshot.Words(text), RoomSnapshot.MaxWords, text);
            }
        }

        // ---- the morning greeting -------------------------------------------------------------

        [Test]
        public void Morning_DueTheNextMorning_OnceOnly_NotTheSameNight()
        {
            var greeting = new MorningGreeting();
            greeting.Earn(new DateTime(2026, 11, 29, 23, 40, 0));
            Assert.AreEqual(new DateTime(2026, 11, 30, 6, 30, 0), greeting.Due);

            Assert.IsFalse(greeting.TryTake(new DateTime(2026, 11, 29, 23, 55, 0)), "reopened the same night");
            Assert.IsFalse(greeting.TryTake(new DateTime(2026, 11, 30, 3, 0, 0)), "still night");
            Assert.IsTrue(greeting.TryTake(new DateTime(2026, 11, 30, 8, 15, 0)), "the next morning");
            Assert.IsFalse(greeting.TryTake(new DateTime(2026, 11, 30, 8, 16, 0)), "only once");
            Assert.IsFalse(greeting.pending);
        }

        [Test]
        public void Morning_AfterMidnight_IsDueThatMorning_AndLapsesAtNoon()
        {
            var late = new MorningGreeting();
            late.Earn(new DateTime(2026, 11, 30, 1, 10, 0));
            Assert.AreEqual(new DateTime(2026, 11, 30, 6, 30, 0), late.Due);

            var missed = new MorningGreeting();
            missed.Earn(new DateTime(2026, 11, 29, 23, 0, 0));
            Assert.IsFalse(missed.TryTake(new DateTime(2026, 11, 30, 14, 0, 0)), "the afternoon: lapsed");
            Assert.IsFalse(missed.pending, "dropped");
            Assert.IsFalse(missed.TryTake(new DateTime(2026, 12, 1, 8, 0, 0)), "and not the morning after");
        }

        [Test]
        public void Morning_SleepingTogetherAgainReplacesIt_SoThereIsOnlyOne()
        {
            var greeting = new MorningGreeting();
            greeting.Earn(new DateTime(2026, 11, 29, 22, 50, 0));
            greeting.Earn(new DateTime(2026, 11, 30, 0, 30, 0));
            Assert.AreEqual(new DateTime(2026, 11, 30, 6, 30, 0), greeting.Due);
            Assert.IsTrue(greeting.TryTake(new DateTime(2026, 11, 30, 7, 0, 0)));
            Assert.IsFalse(greeting.TryTake(new DateTime(2026, 11, 30, 7, 1, 0)));
        }

        [Test]
        public void Morning_SavedPerPersona_Encrypted_InWipeAndExport()
        {
            var folder = Path.Combine(Path.GetTempPath(), "juh250-room-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var lola = RoomMorningStore.FileFor(folder, "Lola");
                var mira = RoomMorningStore.FileFor(folder, "Mira");
                Assert.AreEqual("room-lola.json", Path.GetFileName(lola));
                Assert.AreEqual("room.json", Path.GetFileName(RoomMorningStore.FileFor(folder, string.Empty)));

                var greeting = new MorningGreeting();
                greeting.Earn(new DateTime(2026, 11, 29, 23, 0, 0));
                Assert.IsTrue(RoomMorningStore.Save(lola, greeting));
                StringAssert.DoesNotContain("pending", File.ReadAllText(lola), "encrypted on disk");

                Assert.IsTrue(RoomMorningStore.Load(lola).pending);
                Assert.IsFalse(RoomMorningStore.Load(mira).pending, "another persona has none");
                Assert.IsTrue(LocalDataInventory.IsRoomName("room-lola.json"));
                Assert.IsTrue(LocalDataInventory.IsEncryptedFile("room-lola.json"));
                Assert.IsTrue(LocalDataInventory.IsEncryptedFile("room.json"));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        // ---- the room hears the chat ----------------------------------------------------------

        [Test]
        public void Hear_OnlyWhileTheRoomIsOpen()
        {
            var heard = new List<string>();
            Action<string> listener = heard.Add;
            HerRoomNow.Heard += listener;
            try
            {
                HerRoomNow.Reset();
                HerRoomNow.Hear("HAPPI, WAKE UP!");
                Assert.AreEqual(0, heard.Count, "closed");
                HerRoomNow.IsOpen = true;
                HerRoomNow.Hear("HAPPI, WAKE UP!");
                Assert.AreEqual(1, heard.Count);
            }
            finally
            {
                HerRoomNow.Heard -= listener;
                HerRoomNow.Reset();
            }
        }
    }
}
