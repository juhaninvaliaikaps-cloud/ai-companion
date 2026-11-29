using System;
using System.Threading;
using System.Threading.Tasks;
using AICompanion.AI;
using AICompanion.Core;
using AICompanion.UI;
using NUnit.Framework;

namespace AICompanion.Tests.EditMode
{
    /// <summary>
    /// JUH-250 phase 3: the model chooses sit_near_you. When it is offered, how it is read from her
    /// cue tag, the check against the room when her reply arrives, and what the room does with it.
    /// </summary>
    public sealed class RoomModelActionTests
    {
        static readonly RoomTile Rug = new RoomTile(6, 4);

        static RoomScene Seated(RoomActivity herDoing = RoomActivity.Read)
        {
            return new RoomScene
            {
                Her = new RoomTile(8, 4), HerDoing = herDoing, Player = Rug, PlayerDoing = RoomActivity.Sit, Hobby = RoomHobby.Piano,
            };
        }

        [TearDown]
        public void Clear()
        {
            HerRoomNow.Reset();
        }

        // ---- reading her choice -------------------------------------------------------------

        [Test]
        public void FromTag_ReadsTheRoomAttribute_InTheFormsModelsWrite()
        {
            Assert.AreEqual(RoomModelAction.SitNearYou, RoomModelActions.FromTag("<animation emotion=\"happy\" room=\"sit_near_you\" />"));
            Assert.AreEqual(RoomModelAction.SitNearYou, RoomModelActions.FromTag("<animation emotion='happy' room='sit_near_you'>"));
            Assert.AreEqual(RoomModelAction.SitNearYou, RoomModelActions.FromTag("<animation room=sit_near_you emotion=happy />"));
            Assert.AreEqual(RoomModelAction.SitNearYou, RoomModelActions.FromTag("<Animation Emotion=\"happy\" ROOM = \"Sit_Near_You\" />"));
            Assert.AreEqual(RoomModelAction.SitNearYou, RoomModelActions.FromTag("<animation emotion=\"happy\" room=\"sit near you\" />"));

            Assert.AreEqual(RoomModelAction.None, RoomModelActions.FromTag("<animation emotion=\"happy\" />"));
            Assert.AreEqual(RoomModelAction.None, RoomModelActions.FromTag("<animation emotion=\"happy\" room=\"sleep\" />"));
            Assert.AreEqual(RoomModelAction.None, RoomModelActions.FromTag("<animation emotion=\"happy\" bedroom=\"sit_near_you\" />"));
            Assert.AreEqual(RoomModelAction.None, RoomModelActions.FromTag(string.Empty));
            Assert.AreEqual(RoomModelAction.None, RoomModelActions.FromTag(null));
        }

        [Test]
        public void TheChatReadsItFromTheTag_AndTheTagNeverShows()
        {
            var filter = new CueStreamFilter();
            var shown = filter.Push("<animation emotion=\"happy\" room=\"sit_near_you\" /> *I close my book.* Coming!") + filter.Flush();
            Assert.AreEqual(RoomModelAction.SitNearYou, RoomModelActions.FromTag(filter.RawTag));
            StringAssert.DoesNotContain("sit_near_you", shown);
            StringAssert.DoesNotContain("room=", shown);
        }

        [Test]
        public void TheRoomAttribute_DoesNotBreakTheCue()
        {
            var parsed = AnimationCueParser.Parse("<animation emotion=\"happy\" room=\"sit_near_you\" /> Coming!");
            Assert.AreEqual(CueParseStatus.Parsed, parsed.Status);
            Assert.AreEqual(Emotion.Happy, parsed.Cue.Emotion);
            Assert.AreEqual("Coming!", parsed.Text);
        }

        // ---- when it is offered -------------------------------------------------------------

        [Test]
        public void Offered_OnlyWithTheSnapshot_AndOnlyWhenItCouldWorkNow()
        {
            Assert.IsTrue(RoomModelActions.Offered(true, Seated()));
            Assert.IsFalse(RoomModelActions.Offered(false, Seated()), "no snapshot this turn (closed, 18+, private to the cloud)");

            var walking = Seated();
            walking.PlayerWalking = true;
            Assert.IsFalse(RoomModelActions.Offered(true, walking));
            var pouf = Seated();
            pouf.PlayerDoing = RoomActivity.Read;
            Assert.IsFalse(RoomModelActions.Offered(true, pouf), "only the rug has a spot beside him");
            var standing = Seated();
            standing.PlayerDoing = RoomActivity.None;
            Assert.IsFalse(RoomModelActions.Offered(true, standing));

            Assert.IsFalse(RoomModelActions.Offered(true, Seated(RoomActivity.SitWithYou)), "already beside him");
            var coming = Seated(RoomActivity.None);
            coming.HerHeading = RoomActivity.SitWithYou;
            Assert.IsFalse(RoomModelActions.Offered(true, coming), "already on her way");

            var night = Seated();
            night.Night = true;
            Assert.IsFalse(RoomModelActions.Offered(true, night), "bedtime");
            Assert.IsFalse(RoomModelActions.Offered(true, Seated(RoomActivity.Sleep)), "asleep");
            var toBed = Seated(RoomActivity.None);
            toBed.HerHeading = RoomActivity.Sleep;
            Assert.IsFalse(RoomModelActions.Offered(true, toBed), "going to bed");
        }

        [Test]
        public void TheOffer_IsShort_NamesTheActionAndTheWayToSayNo()
        {
            StringAssert.Contains("room=\"sit_near_you\"", RoomModelActions.Offer);
            StringAssert.Contains("reason", RoomModelActions.Offer);
            Assert.LessOrEqual(RoomSnapshot.Words(RoomModelActions.Offer), 55);
        }

        [Test]
        public void TheOffer_GoesToTheModelOnly_NeverIntoHistory()
        {
            var conversation = new ChatConversation();
            var exchange = new ChatExchange(conversation);
            var provider = new ScriptedProvider("<animation emotion=\"happy\" room=\"sit_near_you\" />\nComing!");
            exchange.TurnReminder = AnimationCueParser.TurnReminder + "\n" + RoomSnapshot.Text(Seated(), 0f) + "\n" + RoomModelActions.Offer;

            exchange.Run(provider, "come sit with me?", "persona", 0.5f, 200, CancellationToken.None).GetAwaiter().GetResult();
            StringAssert.EndsWith(RoomModelActions.Offer, provider.Seen.Messages[provider.Seen.Messages.Count - 1].Content);
            Assert.AreEqual(RoomModelAction.SitNearYou, RoomModelActions.FromTag(exchange.LastCueTag));

            var history = conversation.BuildRequest("persona", 0.5f, 200);
            for (var i = 0; i < history.Messages.Count; i++)
            {
                StringAssert.DoesNotContain("Room action", history.Messages[i].Content);
                StringAssert.DoesNotContain("sit_near_you", history.Messages[i].Content);
            }
        }

        // ---- the check when her reply arrives -----------------------------------------------

        [Test]
        public void Check_AgainstTheRoomAsItIsWhenTheReplyArrives()
        {
            Assert.AreEqual(RoomActionCheck.Done, RoomModelActions.Check(true, Seated()));
            Assert.AreEqual(RoomActionCheck.RoomClosed, RoomModelActions.Check(false, Seated()));

            var up = Seated();
            up.PlayerDoing = RoomActivity.None;
            Assert.AreEqual(RoomActionCheck.UserNotSeated, RoomModelActions.Check(true, up), "he got up");
            var moved = Seated();
            moved.PlayerDoing = RoomActivity.UsePc;
            Assert.AreEqual(RoomActionCheck.UserNotSeated, RoomModelActions.Check(true, moved), "he moved to her desk chair");

            var night = Seated();
            night.Night = true;
            Assert.AreEqual(RoomActionCheck.Bedtime, RoomModelActions.Check(true, night));
            Assert.AreEqual(RoomActionCheck.AlreadyBeside, RoomModelActions.Check(true, Seated(RoomActivity.SitWithYou)));
        }

        [Test]
        public void Request_IsRefusedWhileTheRoomIsClosed_AndTakenOnce()
        {
            HerRoomNow.Reset();
            Assert.IsFalse(HerRoomNow.Request(RoomModelAction.SitNearYou), "closed");
            Assert.AreEqual(RoomModelAction.None, HerRoomNow.TakePending());

            HerRoomNow.IsOpen = true;
            Assert.IsFalse(HerRoomNow.Request(RoomModelAction.None));
            Assert.IsTrue(HerRoomNow.Request(RoomModelAction.SitNearYou));
            Assert.AreEqual(RoomModelAction.SitNearYou, HerRoomNow.TakePending());
            Assert.AreEqual(RoomModelAction.None, HerRoomNow.TakePending(), "once");

            HerRoomNow.Request(RoomModelAction.SitNearYou);
            HerRoomNow.Reset();
            Assert.AreEqual(RoomModelAction.None, HerRoomNow.TakePending(), "closing drops it");
        }

        // ---- what the room does with it -----------------------------------------------------

        [Test]
        public void Invite_ReplacesAStay_WithoutARoll_AndSheComesSoon()
        {
            var draws = 0;
            var notice = new RoomNotice(() => { draws++; return draws == 1 ? 0.99 : 0.0; });
            notice.Reset(0f);
            notice.Tick(1f, RoomActivity.Sit, RoomActivity.Read, RoomActivity.None, false, 0f, CompanionMood.Content);
            Assert.AreEqual(RoomNoticeChoice.Stays, notice.Choice);
            Assert.AreEqual(1, notice.Rolls);

            Assert.IsTrue(notice.Invite(20f));
            Assert.AreEqual(RoomNoticeChoice.Comes, notice.Choice);
            Assert.AreEqual(RoomEvent.SheAccepted, notice.Event);
            Assert.AreEqual(1, notice.Rolls, "her choice was in her reply: no roll");
            Assert.AreEqual(RoomNoticeStep.Come, notice.Tick(20f + RoomNotice.MaxFinishIdle, RoomActivity.Sit, RoomActivity.Read, RoomActivity.None, false, 0f, CompanionMood.Content));

            var standing = new RoomNotice(() => 0.0);
            standing.Reset(0f);
            Assert.IsFalse(standing.Invite(1f), "he isn't on the rug");
        }

        [Test]
        public void AMissedInvite_IsInTheNextSnapshot()
        {
            var notice = new RoomNotice(() => 0.5);
            notice.Reset(0f);
            notice.Missed(5f, RoomEvent.InviteMissedMoved);
            var scene = Seated();
            scene.PlayerDoing = RoomActivity.None;
            scene.Event = notice.Event;
            scene.EventAt = notice.EventAt;
            StringAssert.Contains("You meant to come and sit with the user, but they had already got up.", RoomSnapshot.Text(scene, 8f));

            scene.Event = RoomEvent.InviteMissedBedtime;
            StringAssert.Contains("but it's your bedtime", RoomSnapshot.Text(scene, 8f));
            scene.Event = RoomEvent.SheAccepted;
            StringAssert.Contains("The user asked you to come and sit with them, and you are coming over.", RoomSnapshot.Text(scene, 8f));
        }

        [Test]
        public void FromHerReplyToTheRug_TheWholeWay()
        {
            var layout = RoomLayout.V1();
            var slots = RoomSlots.V1(layout, RoomHobby.Piano);
            var routine = new RoomRoutine(layout, slots, 11, 0f);
            var notice = new RoomNotice(() => 0.99); // she stayed when he sat down
            notice.Reset(0f);
            var her = new RoomWalker(layout, new RoomTile(9, 6));
            RoomTile target;
            HerRoomNow.IsOpen = true;

            // He sits; she stays at first.
            notice.Tick(0.1f, RoomActivity.Sit, routine.Doing, routine.Heading, false, 0f, CompanionMood.Content);
            Assert.AreEqual(RoomNoticeChoice.Stays, notice.Choice);

            // He asks her over; her reply chooses to come; the room checks it and she walks over.
            var scene = Seated(routine.Doing);
            scene.Her = her.Tile;
            Assert.IsTrue(RoomModelActions.Offered(true, scene));
            Assert.IsTrue(HerRoomNow.Request(RoomModelActions.FromTag("<animation emotion=\"happy\" room=\"sit_near_you\" />")));

            var now = 1f;
            for (var frame = 0; frame < 20 * 20; frame++, now += 0.05f)
            {
                her.Tick(0.05f);
                if (HerRoomNow.TakePending() == RoomModelAction.SitNearYou)
                {
                    scene.HerDoing = routine.Doing;
                    scene.HerHeading = routine.Heading;
                    Assert.AreEqual(RoomActionCheck.Done, RoomModelActions.Check(HerRoomNow.IsOpen, scene));
                    notice.Invite(now);
                }

                if (routine.TryNext(now, her.Tile, her.Walking, Rug, RoomActivity.Sit, 15f, false, CompanionMood.Content, out target))
                    her.WalkTo(target);
                if (notice.Tick(now, RoomActivity.Sit, routine.Doing, routine.Heading, false, 0f, CompanionMood.Content) == RoomNoticeStep.Come
                    && routine.Join(false, out target))
                    her.WalkTo(target);
                if (routine.Doing == RoomActivity.SitWithYou)
                    break;
            }

            Assert.AreEqual(RoomActivity.SitWithYou, routine.Doing);
            Assert.AreEqual(RoomSlots.BesideYou, her.Tile);
            Assert.AreEqual(1, notice.Rolls);
        }

        // ---- JUH-267: the red hearth cushion ------------------------------------------------

        static RoomScene SeatedHearth(RoomActivity herDoing = RoomActivity.Read, RoomTile? her = null)
        {
            return new RoomScene
            {
                Her = her ?? new RoomTile(8, 2), HerDoing = herDoing, Player = new RoomTile(14, 5),
                PlayerDoing = RoomActivity.HearthSitRed, Hobby = RoomHobby.Piano,
            };
        }

        [Test]
        public void Offered_OnTheRedHearthCushion_WhenSheIsElsewhere()
        {
            Assert.IsTrue(RoomModelActions.Offered(true, SeatedHearth()));
            var walking = SeatedHearth();
            walking.PlayerWalking = true;
            Assert.IsFalse(RoomModelActions.Offered(true, walking), "he is still walking to the cushion");

            var beside = SeatedHearth(RoomActivity.Read, RoomSlots.HearthCushion);
            beside.HerPiece = "room_hearth_cushion_oatmeal";
            Assert.IsFalse(RoomModelActions.Offered(true, beside), "she is already reading beside him");

            var sitting = SeatedHearth(RoomActivity.SitWithYouHearth, RoomSlots.HearthCushion);
            Assert.IsFalse(RoomModelActions.Offered(true, sitting), "she is already sitting beside him");

            var coming = SeatedHearth(RoomActivity.None);
            coming.HerHeading = RoomActivity.SitWithYouHearth;
            Assert.IsFalse(RoomModelActions.Offered(true, coming), "she is already on her way");

            var night = SeatedHearth();
            night.Night = true;
            Assert.IsFalse(RoomModelActions.Offered(true, night), "bedtime");

            var pouf = SeatedHearth();
            pouf.PlayerDoing = RoomActivity.HearthSit;
            Assert.IsFalse(RoomModelActions.Offered(true, pouf), "the oatmeal cushion is not the red one");
        }

        [Test]
        public void Check_OnTheRedHearthCushion()
        {
            Assert.AreEqual(RoomActionCheck.Done, RoomModelActions.Check(true, SeatedHearth()));
            var beside = SeatedHearth(RoomActivity.Read, RoomSlots.HearthCushion);
            beside.HerPiece = "room_hearth_cushion_oatmeal";
            Assert.AreEqual(RoomActionCheck.AlreadyBeside, RoomModelActions.Check(true, beside));
            var sitting = SeatedHearth(RoomActivity.SitWithYouHearth, RoomSlots.HearthCushion);
            Assert.AreEqual(RoomActionCheck.AlreadyBeside, RoomModelActions.Check(true, sitting));

            var up = SeatedHearth();
            up.PlayerDoing = RoomActivity.None;
            Assert.AreEqual(RoomActionCheck.UserNotSeated, RoomModelActions.Check(true, up));
            var night = SeatedHearth();
            night.Night = true;
            Assert.AreEqual(RoomActionCheck.Bedtime, RoomModelActions.Check(true, night));
        }

        [Test]
        public void Invite_OnTheRedCushion_ComesToTheHearth()
        {
            var notice = new RoomNotice(() => 0.99);
            notice.Reset(0f);
            notice.Tick(1f, RoomActivity.HearthSitRed, RoomActivity.Read, RoomActivity.None, false, 0f,
                CompanionMood.Content, new RoomTile(8, 2));
            Assert.AreEqual(RoomNoticeChoice.Stays, notice.Choice);
            Assert.IsTrue(notice.Invite(20f));
            Assert.AreEqual(RoomActivity.HearthSitRed, notice.EventSeat);
            Assert.AreEqual(RoomNoticeStep.Come,
                notice.Tick(20f + RoomNotice.MaxFinishIdle, RoomActivity.HearthSitRed, RoomActivity.Read,
                    RoomActivity.None, false, 0f, CompanionMood.Content, new RoomTile(8, 2)));
        }
        sealed class ScriptedProvider : IChatProvider
        {
            readonly string _reply;
            public ChatRequest Seen;

            public ScriptedProvider(string reply)
            {
                _reply = reply;
            }

            public string ProviderId => "fake";
            public string DisplayName => "Fake";
            public bool IsConfigured => true;

            public Task<ChatResult> StreamChat(ChatRequest request, Action<string> onDelta, CancellationToken cancellationToken)
            {
                Seen = request;
                return Task.FromResult(ChatResult.Success(_reply));
            }
        }
    }
}
