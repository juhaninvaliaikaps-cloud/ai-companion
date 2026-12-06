using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AICompanion.AI;
using AICompanion.Core;
using AICompanion.UI;
using NUnit.Framework;

namespace AICompanion.Tests.EditMode
{
    /// <summary>
    /// JUH-250, Her Room milestone 1 "she notices you": the room snapshot and its privacy and history
    /// rules, the second rug spot, the one decision per sit-down, and the bedtime rule.
    /// </summary>
    public sealed class RoomNoticeTests
    {
        // ---- the snapshot -------------------------------------------------------------------

        static RoomScene Scene(RoomActivity herDoing, RoomActivity playerDoing, RoomTile her, RoomTile player)
        {
            return new RoomScene
            {
                Her = her, HerDoing = herDoing, Player = player, PlayerDoing = playerDoing, Hobby = RoomHobby.Piano,
            };
        }

        [Test]
        public void Snapshot_SaysWhatSheDoes_WhereTheUserIs_InAboutFortyWords()
        {
            var scene = Scene(RoomActivity.Read, RoomActivity.Sit, new RoomTile(8, 4), new RoomTile(6, 4));
            scene.Event = RoomEvent.SheStayed;
            scene.EventAt = 100f;
            var text = RoomSnapshot.Text(scene, 105f);

            StringAssert.StartsWith(RoomSnapshot.Opening, text);
            StringAssert.EndsWith(RoomSnapshot.Closing, text);
            StringAssert.Contains("You are reading on your pouf.", text);
            StringAssert.Contains("The user is sitting on the rug, close to you.", text);
            StringAssert.Contains("you noticed, but chose to stay where you are", text);
            var words = RoomSnapshot.Words(text);
            Assert.That(words, Is.InRange(25, RoomSnapshot.MaxWords), text);
        }


        [Test]
        public void Snapshot_NamesThePieceSheReadsOn_InTheV2Room()
        {
            var scene = Scene(RoomActivity.Read, RoomActivity.Sit, new RoomTile(12, 4), new RoomTile(6, 4));
            scene.HerPiece = "room_hearth_cushion_oatmeal";
            StringAssert.Contains("You are reading on the oatmeal cushion by the fireplace.", RoomSnapshot.Text(scene, 0f));
            scene.HerPiece = "room_bed";
            StringAssert.Contains("You are reading on your bed.", RoomSnapshot.Text(scene, 0f));
            scene.HerPiece = "room_pouf";
            StringAssert.Contains("You are reading on your pouf.", RoomSnapshot.Text(scene, 0f));
            scene.HerPiece = null;
            StringAssert.Contains("You are reading on your pouf.", RoomSnapshot.Text(scene, 0f), "v1 default");

            scene.HerDoing = RoomActivity.None;
            scene.HerHeading = RoomActivity.Read;
            scene.HerPiece = "room_bed";
            StringAssert.Contains("You are on your way to read on your bed.", RoomSnapshot.Text(scene, 0f));

            var hearth = Scene(RoomActivity.UsePc, RoomActivity.HearthSit, new RoomTile(8, 2), new RoomTile(12, 4));
            StringAssert.Contains("The user is sitting on the oatmeal cushion by the fireplace", RoomSnapshot.Text(hearth, 0f));
        }

        [Test]
        public void Snapshot_SideBySide_AndWalkingOver()
        {
            var beside = Scene(RoomActivity.SitWithYou, RoomActivity.Sit, RoomSlots.BesideYou, new RoomTile(6, 4));
            StringAssert.Contains("The user is sitting right beside you on the rug.", RoomSnapshot.Text(beside, 0f));

            var coming = Scene(RoomActivity.None, RoomActivity.Sit, new RoomTile(9, 2), new RoomTile(6, 4));
            coming.HerHeading = RoomActivity.SitWithYou;
            coming.HerWalking = true;
            coming.Event = RoomEvent.SheIsComing;
            coming.EventAt = 10f;
            var text = RoomSnapshot.Text(coming, 12f);
            StringAssert.Contains("You are walking over to sit beside the user on the rug.", text);
            StringAssert.Contains("you decided to go and sit with them", text);
        }

        [Test]
        public void Snapshot_TheEventIsLeftOut_OnceItIsAMinuteOld()
        {
            var scene = Scene(RoomActivity.UsePc, RoomActivity.Sit, new RoomTile(9, 2), new RoomTile(6, 4));
            scene.Event = RoomEvent.UserSat;
            scene.EventSeat = RoomActivity.Sit;
            scene.EventAt = 10f;
            StringAssert.Contains("The user just sat down on the rug.", RoomSnapshot.Text(scene, 10f + RoomSnapshot.EventSeconds));
            StringAssert.DoesNotContain("just", RoomSnapshot.Text(scene, 10f + RoomSnapshot.EventSeconds + 1f));
        }

        [Test]
        public void Snapshot_IsNeverOverSixtyWords_AndNeverNamesTiles()
        {
            var events = (RoomEvent[])Enum.GetValues(typeof(RoomEvent));
            var hobbies = (RoomHobby[])Enum.GetValues(typeof(RoomHobby));
            var longest = 0;
            for (var her = 0; her < RoomRoutine.ActivityCount; her++)
            for (var heading = 0; heading < RoomRoutine.ActivityCount; heading++)
            for (var player = 0; player < 4; player++)
            for (var e = 0; e < events.Length; e++)
            for (var h = 0; h < hobbies.Length; h++)
            for (var walking = 0; walking < 2; walking++)
            {
                var scene = Scene((RoomActivity)her, (RoomActivity)player, new RoomTile(2, 2), new RoomTile(9, 7));
                scene.HerHeading = (RoomActivity)heading;
                scene.HerWalking = walking == 1;
                scene.PlayerWalking = walking == 1;
                scene.Hobby = hobbies[h];
                scene.Event = events[e];
                scene.EventSeat = RoomActivity.Read;
                var text = RoomSnapshot.Text(scene, 0f);
                longest = Math.Max(longest, RoomSnapshot.Words(text));
                Assert.That(RoomSnapshot.Words(text), Is.LessThanOrEqualTo(RoomSnapshot.MaxWords), text);
                Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(text, @"\d"), "no tiles or numbers: " + text);
            }

            Assert.That(longest, Is.LessThanOrEqualTo(RoomSnapshot.MaxWords));
        }

        [Test]
        public void Snapshot_ForTurn_OnlyWhileTheRoomIsOpen_FollowsTheRoute_AndGoesWith18PlusLocally()
        {
            var scene = Scene(RoomActivity.Read, RoomActivity.None, new RoomTile(8, 4), new RoomTile(5, 7));

            // Open, public: on any route.
            Assert.IsNotEmpty(RoomSnapshot.ForTurn(true, scene, 0f, false, true, false), "public cloud");
            Assert.IsNotEmpty(RoomSnapshot.ForTurn(true, scene, 0f, false, false, false), "public local");
            // Private: it goes with the chat to the local model, never to the cloud.
            Assert.IsNotEmpty(RoomSnapshot.ForTurn(true, scene, 0f, true, false, false), "private local");
            Assert.IsEmpty(RoomSnapshot.ForTurn(true, scene, 0f, true, true, false), "a private send never carries it to the cloud");
            // Closed: none.
            Assert.IsEmpty(RoomSnapshot.ForTurn(false, scene, 0f, false, true, false), "the room is closed");
            // 18+ (JUH-280): the room is part of her world there too, on the local route only.
            Assert.IsNotEmpty(RoomSnapshot.ForTurn(true, scene, 0f, true, false, true), "an 18+ turn, local");
            Assert.IsEmpty(RoomSnapshot.ForTurn(true, scene, 0f, true, true, true), "an 18+ turn never carries it to the cloud");
            Assert.IsEmpty(RoomSnapshot.ForTurn(true, scene, 0f, false, true, true), "even with a stale private flag");
        }

        [Test]
        public void Route_OnlyLocalAndTheCustomServerAreNotCloud()
        {
            Assert.IsFalse(PrivateChatRouting.IsCloud(ChatDefaults.LocalId));
            Assert.IsFalse(PrivateChatRouting.IsCloud(ChatDefaults.CustomId));
            Assert.IsTrue(PrivateChatRouting.IsCloud(ChatDefaults.GrokId));
            Assert.IsTrue(PrivateChatRouting.IsCloud(null), "unknown counts as cloud");
            // Private mode always picks a non-cloud provider, so the private snapshot always goes.
            Assert.IsFalse(PrivateChatRouting.IsCloud(PrivateChatRouting.ProviderId(true, ChatDefaults.GrokId, string.Empty)));
        }

        [Test]
        public void Snapshot_GoesToTheModelOnly_NeverIntoHistory_AndStopsWhenTheRoomCloses()
        {
            var conversation = new ChatConversation();
            var exchange = new ChatExchange(conversation);
            var provider = new ScriptedProvider();
            var scene = Scene(RoomActivity.Read, RoomActivity.Sit, new RoomTile(8, 4), new RoomTile(6, 4));
            var snapshot = RoomSnapshot.ForTurn(true, scene, 0f, false, true, false);
            exchange.TurnReminder = AnimationCueParser.TurnReminder + "\n" + snapshot;

            exchange.Run(provider, "where are you?", "persona", 0.5f, 200, CancellationToken.None).GetAwaiter().GetResult();
            var sent = provider.Seen.Messages[provider.Seen.Messages.Count - 1];
            StringAssert.StartsWith("where are you?", sent.Content);
            StringAssert.EndsWith(snapshot, sent.Content);

            // Not in the transcript, nor in the next request's history.
            Assert.AreEqual("where are you?", conversation.Lines[0].Text);
            var history = conversation.BuildRequest("persona", 0.5f, 200);
            for (var i = 0; i < history.Messages.Count; i++)
                StringAssert.DoesNotContain(RoomSnapshot.Opening, history.Messages[i].Content);

            // The room closed: the next turn carries none.
            exchange.TurnReminder = AnimationCueParser.TurnReminder
                + RoomSnapshot.ForTurn(false, scene, 0f, false, true, false);
            exchange.Run(provider, "and now?", "persona", 0.5f, 200, CancellationToken.None).GetAwaiter().GetResult();
            for (var i = 0; i < provider.Seen.Messages.Count; i++)
                StringAssert.DoesNotContain(RoomSnapshot.Opening, provider.Seen.Messages[i].Content);
        }

        // ---- the second rug spot ------------------------------------------------------------

        [Test]
        public void BesideYou_IsOnTheRug_OneTileFromHisSpot_InHerSitPose()
        {
            foreach (RoomHobby hobby in Enum.GetValues(typeof(RoomHobby)))
            {
                var layout = RoomLayout.V1(hobby);
                var slots = RoomSlots.V1(layout, hobby);
                RoomSlot beside, rug;
                Assert.IsTrue(slots.TryGet(RoomActivity.SitWithYou, out beside));
                Assert.IsTrue(slots.TryGet(RoomActivity.Sit, out rug));
                Assert.AreEqual(RoomSlots.BesideYou, beside.Stand);
                Assert.AreEqual(1, Math.Abs(beside.Stand.X - rug.Stand.X) + Math.Abs(beside.Stand.Y - rug.Stand.Y));
                Assert.AreEqual("sit", beside.Pose, "her existing sit pose");
                Assert.AreEqual("room_rug", beside.Piece);
                Assert.AreEqual(RoomFacing.Down, beside.Facing, "the same way as his sit pose");
                Assert.IsTrue(rug.PlayerSits);
                Assert.IsFalse(beside.PlayerSits);
                Assert.AreEqual(rug.PosePoint.y, beside.PosePoint.y, 1e-5f, "level with him");
                // A rug click is still his rug spot.
                Assert.AreEqual(RoomActivity.Sit, slots.ForPiece("room_rug"));
            }
        }

        [Test]
        public void BesideYou_HerFeetAreOnTheRugPicture()
        {
            var layout = RoomLayout.V1();
            var slots = RoomSlots.V1(layout, RoomHobby.Piano);
            RoomSlot beside;
            slots.TryGet(RoomActivity.SitWithYou, out beside);
            var path = System.IO.Path.Combine(UnityEngine.Application.dataPath, "_Project/Resources/HerRoom/room_catalog.json");
            var room = RoomCatalog.Parse(System.IO.File.ReadAllText(path)).RoomFor(RoomHobby.Piano);
            RoomPiece rug = null;
            foreach (var piece in room)
            {
                if (piece.id == "room_rug")
                    rug = piece;
            }

            Assert.IsNotNull(rug);
            // The rug is round: her feet are well inside its circle (not just its square picture).
            var rect = RoomCatalog.RectOf(rug);
            var dx = (beside.PosePoint.x - rect.center.x) / (rect.width * 0.5f);
            var dy = (beside.PosePoint.y - rect.center.y) / (rect.height * 0.5f);
            Assert.Less(dx * dx + dy * dy, 0.6f * 0.6f, "inside the rug, away from its edge");
        }

        [Test]
        public void Routine_NeverPicksSittingBesideHim_OnlyJoinDoes()
        {
            var w = new float[RoomRoutine.ActivityCount];
            foreach (CompanionMood mood in Enum.GetValues(typeof(CompanionMood)))
            {
                for (var hour = 0f; hour < 24f; hour += 1f)
                {
                    RoomRoutine.Weights(hour, mood, RoomActivity.None, RoomActivity.Sit, w);
                    Assert.AreEqual(0f, w[(int)RoomActivity.SitWithYou]);
                }
            }

            var layout = RoomLayout.V1();
            var routine = new RoomRoutine(layout, RoomSlots.V1(layout, RoomHobby.Piano), 1, 0f);
            RoomTile target;
            Assert.IsFalse(routine.Request(RoomActivity.SitWithYou, new RoomTile(6, 4), false, out target), "not a request");
            Assert.IsFalse(routine.Join(true, out target), "bedtime");
            Assert.IsTrue(routine.Join(false, out target));
            Assert.AreEqual(RoomSlots.BesideYou, target);
            Assert.AreEqual(RoomActivity.SitWithYou, routine.Heading);
        }

        // ---- one decision per sit-down ------------------------------------------------------

        [Test]
        public void Chance_FollowsAffectionAndMood_WithinBounds()
        {
            Assert.AreEqual(0.5f, RoomNotice.Chance(0f, CompanionMood.Content), 1e-5f);
            Assert.AreEqual(0.9f, RoomNotice.Chance(100f, CompanionMood.Content), 1e-5f);
            Assert.AreEqual(0.1f, RoomNotice.Chance(-100f, CompanionMood.Content), 1e-5f);
            Assert.AreEqual(RoomNotice.MaxChance, RoomNotice.Chance(100f, CompanionMood.Affectionate), 1e-5f);
            Assert.AreEqual(RoomNotice.MinChance, RoomNotice.Chance(-100f, CompanionMood.Annoyed), 1e-5f);
            Assert.Greater(RoomNotice.Chance(20f, CompanionMood.Affectionate), RoomNotice.Chance(20f, CompanionMood.Content));
            Assert.Less(RoomNotice.Chance(20f, CompanionMood.Annoyed), RoomNotice.Chance(20f, CompanionMood.Content));
            Assert.Greater(RoomNotice.Chance(20f, CompanionMood.Intimate), RoomNotice.Chance(20f, CompanionMood.Affectionate), "JUH-280: intimate draws her most");
            Assert.AreEqual(RoomNotice.Chance(0f, CompanionMood.Content), RoomNotice.Chance(float.NaN, CompanionMood.Content));
            for (var a = -100f; a < 100f; a += 10f)
                Assert.LessOrEqual(RoomNotice.Chance(a, CompanionMood.Content), RoomNotice.Chance(a + 10f, CompanionMood.Content));
        }

        /// <summary>A roll source that hands out the given values in turn and counts the draws.</summary>
        sealed class Rolls
        {
            readonly Queue<double> _values;
            public int Draws;

            public Rolls(params double[] values)
            {
                _values = new Queue<double>(values);
            }

            public double Next()
            {
                Draws++;
                return _values.Count > 0 ? _values.Dequeue() : 0.5;
            }
        }

        [Test]
        public void SitDown_OneRoll_ThenSheFinishesUpAndComes_Once()
        {
            var rolls = new Rolls(0.1, 0.0);
            var notice = new RoomNotice(rolls.Next);
            notice.Reset(0f);

            Assert.AreEqual(RoomNoticeStep.None, notice.Tick(1f, RoomActivity.Sit, RoomActivity.Read, RoomActivity.None, false, 0f, CompanionMood.Content));
            Assert.AreEqual(RoomNoticeChoice.Comes, notice.Choice);
            Assert.AreEqual(1, notice.Rolls);
            Assert.AreEqual(RoomEvent.SheIsComing, notice.Event);

            // She was reading: she finishes up for at least MinFinishBusy first.
            Assert.AreEqual(RoomNoticeStep.None, notice.Tick(1f + RoomNotice.MinFinishBusy - 0.1f, RoomActivity.Sit, RoomActivity.Read, RoomActivity.None, false, 0f, CompanionMood.Content));
            Assert.AreEqual(RoomNoticeStep.Come, notice.Tick(1f + RoomNotice.MinFinishBusy, RoomActivity.Sit, RoomActivity.Read, RoomActivity.None, false, 0f, CompanionMood.Content));
            var steps = 0;
            for (var t = 4f; t < 300f; t += 0.1f)
            {
                if (notice.Tick(t, RoomActivity.Sit, RoomActivity.None, RoomActivity.SitWithYou, false, 0f, CompanionMood.Content) != RoomNoticeStep.None)
                    steps++;
            }

            Assert.AreEqual(0, steps, "Come is handed out once");
            Assert.AreEqual(1, notice.Rolls, "no re-roll while he stays seated");
            Assert.AreEqual(2, rolls.Draws, "the decision and its timing, nothing more");
        }

        [Test]
        public void SitDown_SheStays_NoReroll_WhileHeStaysSeated_EvenAsHerMoodChanges()
        {
            var rolls = new Rolls(0.99);
            var notice = new RoomNotice(rolls.Next);
            notice.Reset(0f);
            notice.Tick(1f, RoomActivity.Sit, RoomActivity.UsePc, RoomActivity.None, false, 0f, CompanionMood.Content);
            Assert.AreEqual(RoomNoticeChoice.Stays, notice.Choice);
            Assert.AreEqual(RoomEvent.SheStayed, notice.Event);

            for (var t = 1f; t < 600f; t += 0.25f)
            {
                var mood = t > 300f ? CompanionMood.Affectionate : CompanionMood.Content;
                Assert.AreEqual(RoomNoticeStep.None, notice.Tick(t, RoomActivity.Sit, RoomActivity.UsePc, RoomActivity.None, false, 100f, mood));
            }

            Assert.AreEqual(1, notice.Rolls);
            Assert.AreEqual(1, rolls.Draws);
            Assert.AreEqual(RoomNoticeChoice.Stays, notice.Choice);
        }

        [Test]
        public void GettingUp_BeforeSheSits_CancelsTheApproach()
        {
            var notice = new RoomNotice(new Rolls(0.0, 0.0).Next);
            notice.Reset(0f);
            notice.Tick(1f, RoomActivity.Sit, RoomActivity.None, RoomActivity.None, false, 0f, CompanionMood.Content);
            Assert.AreEqual(RoomNoticeStep.Come, notice.Tick(1f + RoomNotice.MinFinishIdle, RoomActivity.Sit, RoomActivity.None, RoomActivity.None, false, 0f, CompanionMood.Content));

            // She is on her way; he gets up.
            Assert.AreEqual(RoomNoticeStep.Cancel, notice.Tick(3f, RoomActivity.None, RoomActivity.None, RoomActivity.SitWithYou, false, 0f, CompanionMood.Content));
            Assert.AreEqual(RoomNoticeChoice.None, notice.Choice);
            Assert.AreEqual(RoomEvent.UserGotUp, notice.Event);
        }

        [Test]
        public void GettingUp_WhileSheFinishesUp_SheNeverSetsOff()
        {
            var notice = new RoomNotice(new Rolls(0.0, 1.0).Next);
            notice.Reset(0f);
            notice.Tick(1f, RoomActivity.Sit, RoomActivity.Hobby, RoomActivity.None, false, 0f, CompanionMood.Content);
            Assert.AreEqual(RoomNoticeChoice.Comes, notice.Choice);
            Assert.AreEqual(RoomNoticeStep.None, notice.Tick(2f, RoomActivity.None, RoomActivity.Hobby, RoomActivity.None, false, 0f, CompanionMood.Content));
            for (var t = 2f; t < 60f; t += 0.5f)
                Assert.AreEqual(RoomNoticeStep.None, notice.Tick(t, RoomActivity.None, RoomActivity.Hobby, RoomActivity.None, false, 0f, CompanionMood.Content));
        }

        [Test]
        public void GettingUp_AfterSheSat_SheLingers_ThenGetsUp()
        {
            var notice = new RoomNotice(new Rolls(0.0, 0.0, 0.0).Next);
            notice.Reset(0f);
            notice.Tick(1f, RoomActivity.Sit, RoomActivity.None, RoomActivity.None, false, 0f, CompanionMood.Content);
            notice.Tick(2f, RoomActivity.Sit, RoomActivity.None, RoomActivity.None, false, 0f, CompanionMood.Content);
            notice.Tick(5f, RoomActivity.Sit, RoomActivity.SitWithYou, RoomActivity.None, false, 0f, CompanionMood.Content);
            Assert.AreEqual(RoomEvent.SheSatBeside, notice.Event);

            Assert.AreEqual(RoomNoticeStep.None, notice.Tick(10f, RoomActivity.None, RoomActivity.SitWithYou, RoomActivity.None, false, 0f, CompanionMood.Content));
            Assert.AreEqual(RoomNoticeStep.None, notice.Tick(10f + RoomNotice.MinLinger - 0.1f, RoomActivity.None, RoomActivity.SitWithYou, RoomActivity.None, false, 0f, CompanionMood.Content));
            Assert.AreEqual(RoomNoticeStep.GetUp, notice.Tick(10f + RoomNotice.MinLinger, RoomActivity.None, RoomActivity.SitWithYou, RoomActivity.None, false, 0f, CompanionMood.Content));
            Assert.AreEqual(RoomNoticeStep.None, notice.Tick(20f, RoomActivity.None, RoomActivity.None, RoomActivity.None, false, 0f, CompanionMood.Content));
        }

        [Test]
        public void SittingDownAgain_IsANewMoment_WithANewRoll()
        {
            var rolls = new Rolls(0.99, 0.0, 0.0);
            var notice = new RoomNotice(rolls.Next);
            notice.Reset(0f);
            notice.Tick(1f, RoomActivity.Sit, RoomActivity.Read, RoomActivity.None, false, 0f, CompanionMood.Content);
            Assert.AreEqual(RoomNoticeChoice.Stays, notice.Choice);
            notice.Tick(5f, RoomActivity.None, RoomActivity.Read, RoomActivity.None, false, 0f, CompanionMood.Content);
            notice.Tick(9f, RoomActivity.Sit, RoomActivity.Read, RoomActivity.None, false, 0f, CompanionMood.Content);
            Assert.AreEqual(2, notice.Rolls);
            Assert.AreEqual(RoomNoticeChoice.Comes, notice.Choice);
        }

        [Test]
        public void SittingOnThePouf_IsAnEvent_ButNotAMoment()
        {
            var rolls = new Rolls();
            var notice = new RoomNotice(rolls.Next);
            notice.Reset(0f);
            Assert.AreEqual(RoomEvent.Entered, notice.Event);
            notice.Tick(1f, RoomActivity.Read, RoomActivity.UsePc, RoomActivity.None, false, 0f, CompanionMood.Content);
            Assert.AreEqual(RoomEvent.UserSat, notice.Event);
            Assert.AreEqual(RoomActivity.Read, notice.EventSeat);
            Assert.AreEqual(RoomNoticeChoice.None, notice.Choice);
            Assert.AreEqual(0, rolls.Draws);
        }

        // ---- bedtime ------------------------------------------------------------------------

        [Test]
        public void Bedtime_SheDoesNotComeOver_AndThereIsNoRoll()
        {
            var rolls = new Rolls(0.0, 0.0);
            var notice = new RoomNotice(rolls.Next);
            notice.Reset(0f);
            notice.Tick(1f, RoomActivity.Sit, RoomActivity.None, RoomActivity.Sleep, true, 100f, CompanionMood.Affectionate);
            Assert.AreEqual(RoomNoticeChoice.Bedtime, notice.Choice);
            Assert.AreEqual(RoomEvent.BedtimeStayed, notice.Event);
            Assert.AreEqual(0, rolls.Draws);
            for (var t = 1f; t < 120f; t += 0.5f)
                Assert.AreEqual(RoomNoticeStep.None, notice.Tick(t, RoomActivity.Sit, RoomActivity.Sleep, RoomActivity.None, true, 100f, CompanionMood.Affectionate));

            // Asleep counts too, whatever the clock says.
            var asleep = new RoomNotice(rolls.Next);
            asleep.Reset(0f);
            asleep.Tick(1f, RoomActivity.Sit, RoomActivity.Sleep, RoomActivity.None, false, 100f, CompanionMood.Affectionate);
            Assert.AreEqual(RoomNoticeChoice.Bedtime, asleep.Choice);
            Assert.IsTrue(RoomBedtime.KeepsHerAway(true, false));
            Assert.IsTrue(RoomBedtime.KeepsHerAway(false, true));
            Assert.IsFalse(RoomBedtime.KeepsHerAway(false, false));
        }

        [Test]
        public void Bedtime_StartingWhileSheFinishesUp_WinsOverComing()
        {
            var notice = new RoomNotice(new Rolls(0.0, 1.0).Next);
            notice.Reset(0f);
            notice.Tick(1f, RoomActivity.Sit, RoomActivity.Read, RoomActivity.None, false, 0f, CompanionMood.Content);
            Assert.AreEqual(RoomNoticeChoice.Comes, notice.Choice);
            Assert.AreEqual(RoomNoticeStep.None, notice.Tick(10f, RoomActivity.Sit, RoomActivity.Read, RoomActivity.None, true, 0f, CompanionMood.Content));
            Assert.AreEqual(RoomNoticeChoice.Bedtime, notice.Choice);
            Assert.AreEqual(RoomEvent.BedtimeStayed, notice.Event);
        }

        [Test]
        public void Bedtime_WhileSheSitsBesideHim_SheGoesToBed()
        {
            var layout = RoomLayout.V1();
            var routine = new RoomRoutine(layout, RoomSlots.V1(layout, RoomHobby.Piano), 3, 0f);
            RoomTile target;
            Assert.IsTrue(routine.Join(false, out target));
            routine.TryNext(1f, RoomSlots.BesideYou, false, new RoomTile(6, 4), RoomActivity.Sit, 21f, false, CompanionMood.Content, out target);
            Assert.AreEqual(RoomActivity.SitWithYou, routine.Doing);

            Assert.IsTrue(routine.TryNext(2f, RoomSlots.BesideYou, false, new RoomTile(6, 4), RoomActivity.Sit, 22.6f, true, CompanionMood.Content, out target));
            Assert.AreEqual(RoomActivity.Sleep, routine.Heading);
            Assert.AreEqual(RoomWander.BedSide, target);
        }

        // ---- all together ------------------------------------------------------------------

        [Test]
        public void HeSitsOnTheRug_SheWalksOverAndSitsBesideHim()
        {
            var layout = RoomLayout.V1();
            var slots = RoomSlots.V1(layout, RoomHobby.Piano);
            var routine = new RoomRoutine(layout, slots, 7, 0f);
            var notice = new RoomNotice(new Rolls(0.0, 0.0).Next);
            notice.Reset(0f);
            var her = new RoomWalker(layout, new RoomTile(9, 2));
            RoomSlot rug;
            slots.TryGet(RoomActivity.Sit, out rug);
            var player = rug.Stand;
            RoomTile target;

            var now = 0f;
            for (var frame = 0; frame < 30 * 20; frame++, now += 0.05f)
            {
                her.Tick(0.05f);
                if (routine.TryNext(now, her.Tile, her.Walking, player, RoomActivity.Sit, 15f, false, CompanionMood.Content, out target))
                    her.WalkTo(target);
                if (notice.Tick(now, RoomActivity.Sit, routine.Doing, routine.Heading, false, 50f, CompanionMood.Happy) == RoomNoticeStep.Come
                    && routine.Join(false, out target))
                    her.WalkTo(target);
                if (routine.Doing == RoomActivity.SitWithYou)
                    break;
            }

            Assert.AreEqual(RoomActivity.SitWithYou, routine.Doing, "she came over");
            Assert.AreEqual(RoomSlots.BesideYou, her.Tile);
            Assert.Less(now, 15f, "within a few seconds of walking");
            Assert.AreEqual(RoomEvent.SheSatBeside, notice.Event);
        }

        // ---- JUH-267: the fireplace cushions ------------------------------------------------

        [Test]
        public void HearthBesideSpot_IsOnTheOatmealCushion_NextToTheRedOne()
        {
            var layout = RoomLayout.V2(RoomHobby.Piano);
            var slots = RoomSlots.V2(layout, RoomHobby.Piano);
            RoomSlot beside, oatmeal, red;
            Assert.IsTrue(slots.TryGet(RoomActivity.SitWithYouHearth, out beside));
            Assert.IsTrue(slots.TryGet(RoomActivity.HearthSit, out oatmeal));
            Assert.IsTrue(slots.TryGet(RoomActivity.HearthSitRed, out red));
            Assert.AreEqual(RoomSlots.HearthCushion, beside.Stand);
            Assert.AreEqual(oatmeal.Stand, beside.Stand);
            Assert.AreEqual("room_hearth_cushion_oatmeal", beside.Piece);
            Assert.AreEqual("sit", beside.Pose);
            Assert.IsFalse(beside.PlayerSits);
            Assert.IsTrue(red.PlayerSits);
            Assert.AreEqual(3, Math.Abs(red.Stand.X - beside.Stand.X) + Math.Abs(red.Stand.Y - beside.Stand.Y),
                "the red cushion is the next spot over");
        }

        [Test]
        public void JoinHearth_WalksToTheOatmealCushion_AndV1HasNoHearth()
        {
            var v2 = RoomLayout.V2(RoomHobby.Piano);
            var routine = new RoomRoutine(v2, RoomSlots.V2(v2, RoomHobby.Piano), 1, 0f);
            RoomTile target;
            Assert.IsFalse(routine.JoinHearth(true, out target), "bedtime");
            Assert.IsTrue(routine.JoinHearth(false, out target));
            Assert.AreEqual(RoomSlots.HearthCushion, target);
            Assert.AreEqual(RoomActivity.SitWithYouHearth, routine.Heading);

            var v1 = RoomLayout.V1();
            var v1Routine = new RoomRoutine(v1, RoomSlots.V1(v1, RoomHobby.Piano), 1, 0f);
            Assert.IsFalse(v1Routine.JoinHearth(false, out target), "the v1 room has no hearth");
        }

        [Test]
        public void Hearth_SheIsAlreadyReadingOnTheOatmealCushion_NoRoll_NoWalk()
        {
            var rolls = new Rolls(0.99);
            var notice = new RoomNotice(rolls.Next);
            notice.Reset(0f);
            var step = notice.Tick(1f, RoomActivity.HearthSitRed, RoomActivity.Read, RoomActivity.None,
                false, 0f, CompanionMood.Content, RoomSlots.HearthCushion);
            Assert.AreEqual(RoomNoticeStep.None, step);
            Assert.AreEqual(0, notice.Rolls);
            Assert.AreEqual(0, rolls.Draws);
            Assert.AreEqual(RoomNoticeChoice.Comes, notice.Choice);
            Assert.AreEqual(RoomEvent.UserSat, notice.Event);
            Assert.AreEqual(RoomActivity.HearthSitRed, notice.EventSeat);

            var scene = Scene(RoomActivity.Read, RoomActivity.HearthSitRed, RoomSlots.HearthCushion, new RoomTile(14, 5));
            scene.HerPiece = "room_hearth_cushion_oatmeal";
            var text = RoomSnapshot.Text(scene, 2f);
            StringAssert.Contains("You are reading on the oatmeal cushion by the fireplace.", text);
            StringAssert.Contains("The user is sitting right beside you on the hearth cushion.", text);
        }

        [Test]
        public void Hearth_OneRoll_ThenSheComesToTheOatmealCushion()
        {
            var rolls = new Rolls(0.0, 0.0);
            var notice = new RoomNotice(rolls.Next);
            notice.Reset(0f);
            Assert.AreEqual(RoomNoticeStep.None,
                notice.Tick(1f, RoomActivity.HearthSitRed, RoomActivity.Read, RoomActivity.None, false, 0f,
                    CompanionMood.Content, new RoomTile(8, 2)));
            Assert.AreEqual(RoomNoticeChoice.Comes, notice.Choice);
            Assert.AreEqual(1, notice.Rolls);
            Assert.AreEqual(RoomEvent.SheIsComing, notice.Event);
            Assert.AreEqual(RoomActivity.HearthSitRed, notice.EventSeat);
            Assert.AreEqual(RoomNoticeStep.Come,
                notice.Tick(1f + RoomNotice.MinFinishBusy, RoomActivity.HearthSitRed, RoomActivity.Read, RoomActivity.None,
                    false, 0f, CompanionMood.Content, new RoomTile(8, 2)));

            // She arrives on the oatmeal cushion: no new roll, and the room knows they are side by side.
            Assert.AreEqual(RoomNoticeStep.None,
                notice.Tick(10f, RoomActivity.HearthSitRed, RoomActivity.SitWithYouHearth, RoomActivity.None,
                    false, 0f, CompanionMood.Content, RoomSlots.HearthCushion));
            Assert.AreEqual(1, notice.Rolls);
            Assert.AreEqual(RoomEvent.SheSatBeside, notice.Event);
        }

        [Test]
        public void Hearth_GettingUpBeforeSheSits_CancelsTheApproach()
        {
            var notice = new RoomNotice(new Rolls(0.0, 0.0).Next);
            notice.Reset(0f);
            notice.Tick(1f, RoomActivity.HearthSitRed, RoomActivity.None, RoomActivity.None, false, 0f,
                CompanionMood.Content, new RoomTile(8, 2));
            Assert.AreEqual(RoomNoticeStep.Come,
                notice.Tick(1f + RoomNotice.MinFinishIdle, RoomActivity.HearthSitRed, RoomActivity.None, RoomActivity.None,
                    false, 0f, CompanionMood.Content, new RoomTile(8, 2)));
            Assert.AreEqual(RoomNoticeStep.Cancel,
                notice.Tick(3f, RoomActivity.None, RoomActivity.None, RoomActivity.SitWithYouHearth, false, 0f,
                    CompanionMood.Content, new RoomTile(8, 2)));
        }

        [Test]
        public void Hearth_Bedtime_NoRoll()
        {
            var rolls = new Rolls(0.0);
            var notice = new RoomNotice(rolls.Next);
            notice.Reset(0f);
            notice.Tick(1f, RoomActivity.HearthSitRed, RoomActivity.Read, RoomActivity.None, true, 100f,
                CompanionMood.Affectionate, new RoomTile(8, 2));
            Assert.AreEqual(RoomNoticeChoice.Bedtime, notice.Choice);
            Assert.AreEqual(0, notice.Rolls);
            Assert.AreEqual(0, rolls.Draws);
        }

        [Test]
        public void Snapshot_NamesTheRedHearthCushion()
        {
            var scene = Scene(RoomActivity.UsePc, RoomActivity.HearthSitRed, new RoomTile(8, 2), new RoomTile(14, 5));
            StringAssert.Contains("The user is sitting on the red cushion by the fireplace", RoomSnapshot.Text(scene, 0f));
            scene.Event = RoomEvent.UserSat;
            scene.EventSeat = RoomActivity.HearthSitRed;
            scene.EventAt = 0f;
            StringAssert.Contains("The user just sat down on the red cushion by the fireplace.",
                RoomSnapshot.Text(scene, 1f));
        }
        sealed class ScriptedProvider : IChatProvider
        {
            public ChatRequest Seen;

            public string ProviderId => "fake";
            public string DisplayName => "Fake";
            public bool IsConfigured => true;

            public Task<ChatResult> StreamChat(ChatRequest request, Action<string> onDelta, CancellationToken cancellationToken)
            {
                Seen = request;
                return Task.FromResult(ChatResult.Success("<animation emotion=\"happy\" />\nHere."));
            }
        }
    }
}
