using System;

namespace AICompanion.Core
{
    /// <summary>JUH-250: what she decided when the player sat down on the rug.</summary>
    public enum RoomNoticeChoice
    {
        /// <summary>No decision: he isn't sitting on the rug.</summary>
        None = 0,

        /// <summary>She comes over and sits beside him.</summary>
        Comes = 1,

        /// <summary>She noticed, and stays where she is.</summary>
        Stays = 2,

        /// <summary>It's her bedtime or she's asleep: no roll, she stays in (or goes to) bed (<see cref="RoomBedtime"/>).</summary>
        Bedtime = 3,
    }

    /// <summary>JUH-250: what the room view should do this frame for <see cref="RoomNotice"/>.</summary>
    public enum RoomNoticeStep
    {
        None = 0,

        /// <summary>She has finished up: start her walk over (<see cref="RoomRoutine.Join"/>).</summary>
        Come = 1,

        /// <summary>He got up before she sat down: she drops the approach (<see cref="RoomRoutine.Stop"/>).</summary>
        Cancel = 2,

        /// <summary>He got up a while ago and she lingered: now she gets up too (<see cref="RoomRoutine.Stop"/>).</summary>
        GetUp = 3,
    }

    /// <summary>JUH-250: the latest thing that happened in the room, for the chat snapshot.</summary>
    public enum RoomEvent
    {
        None = 0,

        /// <summary>He came into her room (the room opened).</summary>
        Entered = 1,

        /// <summary>He sat down; <see cref="RoomNotice.EventSeat"/> says where.</summary>
        UserSat = 2,

        /// <summary>He got up.</summary>
        UserGotUp = 3,

        /// <summary>She noticed him sit on the rug and is coming over.</summary>
        SheIsComing = 4,

        /// <summary>She sat down beside him.</summary>
        SheSatBeside = 5,

        /// <summary>She noticed him sit on the rug and stayed where she is.</summary>
        SheStayed = 6,

        /// <summary>He sat on the rug at her bedtime: she stayed in (or went to) bed.</summary>
        BedtimeStayed = 7,

        /// <summary>Phase 3: he asked her over and she chose to come (<see cref="RoomModelActions"/>).</summary>
        SheAccepted = 8,

        /// <summary>Phase 3: she chose to come, but he had got up by the time her reply arrived.</summary>
        InviteMissedMoved = 9,

        /// <summary>Phase 3: she chose to come, but her bedtime had started by the time her reply arrived.</summary>
        InviteMissedBedtime = 10,

        /// <summary>Sleeping together: she said yes and they're going to bed.</summary>
        SleepAgreed = 11,

        /// <summary>Sleeping together: she said no, not close enough yet.</summary>
        SleepRefusedNotClose = 12,

        /// <summary>Sleeping together: she said no, not in the mood.</summary>
        SleepRefusedMood = 13,

        /// <summary>They lie in bed together (the pillow-level view).</summary>
        BedSettled = 14,

        /// <summary>She fell asleep beside him.</summary>
        FellAsleep = 15,

        /// <summary>He woke her gently.</summary>
        WokeGently = 16,

        /// <summary>He woke her with a shout.</summary>
        WokeAbruptly = 17,

        /// <summary>He took her hand.</summary>
        HandTaken = 18,

        /// <summary>He let go of her hand.</summary>
        HandReleased = 19,

        /// <summary>He got up out of bed.</summary>
        GotUpFromBed = 20,

        /// <summary>The morning after they slept together: they woke up side by side.</summary>
        MorningTogether = 21,

        /// <summary>Phase 4: he just gave her a gift; she loves it.</summary>
        GiftLoved = 22,

        /// <summary>Phase 4: he just gave her a gift; she likes it.</summary>
        GiftLiked = 23,

        /// <summary>Phase 4: he just gave her a gift she isn't fond of.</summary>
        GiftDisliked = 24,

        /// <summary>Phase 4: he moved one of her gifts to another spot.</summary>
        GiftMoved = 25,
    }

    /// <summary>
    /// JUH-250, the night rule for the room, written down once. From bedtime to morning
    /// (<see cref="RoomClock"/>: 22:30 to 06:30), or while she is asleep:
    /// <list type="bullet">
    /// <item>She doesn't come over when he sits on the rug. There is no roll; the decision is
    /// <see cref="RoomNoticeChoice.Bedtime"/>, and it holds until he gets up.</item>
    /// <item>If bedtime starts while she is walking over or sitting beside him, she gets up and goes
    /// to bed (<see cref="RoomRoutine"/>'s night branch wins over everything).</item>
    /// <item>A request (right click) is refused, as before.</item>
    /// </list>
    /// Sleeping together and waking her are phase 3 of Her Room (JUH-175), not this rule.
    /// </summary>
    public static class RoomBedtime
    {
        public static bool KeepsHerAway(bool night, bool asleep)
        {
            return night || asleep;
        }
    }

    /// <summary>
    /// JUH-250, "she notices you": one decision per moment. When the player sits down on the rug,
    /// she decides once, from her affection and mood, whether she comes over. While he stays seated
    /// there is no new roll. If she comes, she first finishes up (a few seconds), then walks over
    /// and sits beside him. If he gets up before she sits down, the approach is cancelled; if he
    /// gets up after, she lingers a moment and then gets up too. The night rule is
    /// <see cref="RoomBedtime"/>. Plain logic: the view ticks it every frame and acts on the step.
    /// It also keeps the latest room event for the chat snapshot (<see cref="RoomSnapshot"/>).
    /// </summary>
    public sealed class RoomNotice
    {
        /// <summary>The chance at affection 0 in a Content mood.</summary>
        public const float BaseChance = 0.5f;

        /// <summary>How far affection moves the chance: ±0.4 at ±100.</summary>
        public const float AffectionReach = 0.4f;

        public const float MinChance = 0.05f;
        public const float MaxChance = 0.95f;

        /// <summary>How long she takes to finish up before walking over: busy with an activity, or not.</summary>
        public const float MinFinishBusy = 2f;
        public const float MaxFinishBusy = 5f;
        public const float MinFinishIdle = 0.5f;
        public const float MaxFinishIdle = 1.5f;

        /// <summary>How long she stays on the rug after he gets up.</summary>
        public const float MinLinger = 4f;
        public const float MaxLinger = 8f;

        readonly Func<double> _roll;

        RoomActivity _playerDoing;
        RoomActivity _seat;
        bool _seated;
        bool _sent;
        bool _beside;
        bool _alreadyReadingBeside;
        float _comeAt;
        float _leaveAt = float.NaN;

        public RoomNotice(int seed)
        {
            var random = new Random(seed);
            _roll = random.NextDouble;
        }

        /// <summary>For tests: every random draw (the decision, then the timing) comes from <paramref name="roll"/>.</summary>
        public RoomNotice(Func<double> roll)
        {
            _roll = roll ?? throw new ArgumentNullException(nameof(roll));
        }

        /// <summary>This moment's decision. None while he isn't sitting on the rug.</summary>
        public RoomNoticeChoice Choice { get; private set; }

        /// <summary>How many times she has decided (one per sit-down). Never goes up while he stays seated.</summary>
        public int Rolls { get; private set; }

        /// <summary>The chance she had at the last roll, for the log.</summary>
        public float LastChance { get; private set; }

        public RoomEvent Event { get; private set; }

        /// <summary>When <see cref="Event"/> happened (the clock the view ticks with).</summary>
        public float EventAt { get; private set; }

        /// <summary>Where he sat, for <see cref="RoomEvent.UserSat"/>.</summary>
        public RoomActivity EventSeat { get; private set; }

        /// <summary>The room opened: a fresh moment, and he has just come in.</summary>
        public void Reset(float now)
        {
            _playerDoing = RoomActivity.None;
            _seat = RoomActivity.None;
            _seated = false;
            _sent = false;
            _beside = false;
            _alreadyReadingBeside = false;
            _leaveAt = float.NaN;
            Choice = RoomNoticeChoice.None;
            Record(RoomEvent.Entered, now);
        }

        /// <summary>
        /// How likely she is to come over: 0.5 at affection 0, ±0.4 across the affection range,
        /// moved by her mood, kept within 0.05 and 0.95. Intimate (only while the 18+ gate is open)
        /// draws her to him most (JUH-280).
        /// </summary>
        public static float Chance(float affection, CompanionMood mood)
        {
            if (float.IsNaN(affection))
                affection = 0f;
            affection = Math.Max(-100f, Math.Min(100f, affection));
            var chance = BaseChance + affection / 100f * AffectionReach + MoodShift(mood);
            return Math.Max(MinChance, Math.Min(MaxChance, chance));
        }

        public static float MoodShift(CompanionMood mood)
        {
            switch (mood)
            {
                case CompanionMood.Intimate:
                    return 0.3f;
                case CompanionMood.Affectionate:
                    return 0.25f;
                case CompanionMood.Happy:
                    return 0.15f;
                case CompanionMood.Sleepy:
                    return 0.05f;
                case CompanionMood.Sad:
                    return -0.05f;
                case CompanionMood.Flustered:
                case CompanionMood.Anxious:
                    return -0.1f;
                case CompanionMood.Annoyed:
                    return -0.3f;
                default:
                    return 0f;
            }
        }

        /// <summary>
        /// Called every frame. <paramref name="playerDoing"/> is what he is using (the rug is
        /// <see cref="RoomActivity.Sit"/>, the red hearth cushion <see cref="RoomActivity.HearthSitRed"/>);
        /// <paramref name="herDoing"/> and <paramref name="herHeading"/> come from <see cref="RoomRoutine"/>.
        /// <paramref name="her"/> is her tile, so reading on the oatmeal hearth cushion counts as
        /// already beside him.
        /// </summary>
        public RoomNoticeStep Tick(float now, RoomActivity playerDoing, RoomActivity herDoing, RoomActivity herHeading,
            bool night, float affection, CompanionMood mood, RoomTile her = default(RoomTile))
        {
            var seat = SeatOf(playerDoing);
            var seated = seat != RoomActivity.None;
            var herAtRug = herDoing == RoomActivity.SitWithYou;
            var herAtHearth = herDoing == RoomActivity.SitWithYouHearth
                || (herDoing == RoomActivity.Read && her == RoomSlots.HearthCushion);
            var sheWasBeside = (_seat == RoomActivity.Sit && herAtRug)
                || (_seat == RoomActivity.HearthSitRed && herAtHearth);
            var beside = seat == RoomActivity.Sit
                ? herAtRug
                : seat == RoomActivity.HearthSitRed && herAtHearth;
            var alreadyReading = seat == RoomActivity.HearthSitRed && herDoing == RoomActivity.Read
                && her == RoomSlots.HearthCushion;
            var asleep = herDoing == RoomActivity.Sleep;

            if (playerDoing != _playerDoing)
            {
                if (playerDoing != RoomActivity.None)
                    Record(RoomEvent.UserSat, now, playerDoing);
                else
                    Record(RoomEvent.UserGotUp, now);
                _playerDoing = playerDoing;
            }

            if (beside && !_beside && !alreadyReading)
                Record(RoomEvent.SheSatBeside, now);
            _beside = beside;

            if (seated && !_seated)
            {
                _seated = true;
                _seat = seat;
                _leaveAt = float.NaN;
                _alreadyReadingBeside = alreadyReading;
                Decide(now, seat, her, herDoing, herHeading, night, asleep, affection, mood);
                return RoomNoticeStep.None;
            }

            if (!seated && _seated)
            {
                _seated = false;
                var choice = Choice;
                var sent = _sent;
                var reading = _alreadyReadingBeside;
                _alreadyReadingBeside = false;
                Choice = RoomNoticeChoice.None;
                _sent = false;
                if (choice != RoomNoticeChoice.Comes || !sent)
                    return RoomNoticeStep.None;
                if (reading)
                    return RoomNoticeStep.None; // she was reading on the cushion; she keeps reading
                if (sheWasBeside)
                {
                    // She was already sitting with him: let the moment breathe before she gets up.
                    _leaveAt = now + Between(MinLinger, MaxLinger);
                    return RoomNoticeStep.None;
                }

                return herHeading == RoomActivity.SitWithYou || herHeading == RoomActivity.SitWithYouHearth
                    ? RoomNoticeStep.Cancel
                    : RoomNoticeStep.None;
            }

            if (!seated)
            {
                var stillThere = (_seat == RoomActivity.Sit && herAtRug)
                    || (_seat == RoomActivity.HearthSitRed && herAtHearth);
                if (!float.IsNaN(_leaveAt) && now >= _leaveAt)
                {
                    _leaveAt = float.NaN;
                    return stillThere ? RoomNoticeStep.GetUp : RoomNoticeStep.None;
                }

                if (!stillThere)
                    _leaveAt = float.NaN;
                return RoomNoticeStep.None;
            }

            // Seated: no new roll. She follows through on a "comes" once she has finished up.
            if (Choice == RoomNoticeChoice.Comes && !_sent && now >= _comeAt)
            {
                if (RoomBedtime.KeepsHerAway(night, asleep))
                {
                    // Bedtime started while she was finishing up: the night rule wins.
                    Choice = RoomNoticeChoice.Bedtime;
                    Record(RoomEvent.BedtimeStayed, now, _seat);
                    return RoomNoticeStep.None;
                }

                _sent = true;
                return RoomNoticeStep.Come;
            }

            return RoomNoticeStep.None;
        }

        static RoomActivity SeatOf(RoomActivity playerDoing)
        {
            return playerDoing == RoomActivity.Sit || playerDoing == RoomActivity.HearthSitRed
                ? playerDoing
                : RoomActivity.None;
        }

        static bool IsBeside(RoomActivity seat, RoomTile her, RoomActivity herDoing)
        {
            if (seat == RoomActivity.Sit)
                return herDoing == RoomActivity.SitWithYou;
            if (seat == RoomActivity.HearthSitRed)
                return herDoing == RoomActivity.SitWithYouHearth
                    || (herDoing == RoomActivity.Read && her == RoomSlots.HearthCushion);
            return false;
        }

        /// <summary>
        /// Phase 3: he asked her over in chat and she chose <c>sit_near_you</c>, and the room still
        /// allows it (<see cref="RoomModelActions.Check"/>). It replaces this moment's decision without
        /// a roll (her choice was in her reply): she finishes up briefly and comes. False when he isn't
        /// seated on the rug.
        /// </summary>
        public bool Invite(float now)
        {
            if (!_seated)
                return false;
            Choice = RoomNoticeChoice.Comes;
            _sent = false;
            _comeAt = now + Between(MinFinishIdle, MaxFinishIdle);
            Record(RoomEvent.SheAccepted, now, _seat);
            return true;
        }

        /// <summary>An event from elsewhere in the room (the bed scene), for the snapshot.</summary>
        public void Note(float now, RoomEvent roomEvent)
        {
            if (roomEvent != RoomEvent.None)
                Record(roomEvent, now);
        }

        /// <summary>Phase 3: her choice to come arrived too late (<see cref="RoomEvent.InviteMissedMoved"/> or <see cref="RoomEvent.InviteMissedBedtime"/>).</summary>
        public void Missed(float now, RoomEvent why)
        {
            Record(why, now);
        }

        void Decide(float now, RoomActivity seat, RoomTile her, RoomActivity herDoing, RoomActivity herHeading,
            bool night, bool asleep, float affection, CompanionMood mood)
        {
            _sent = false;
            if (IsBeside(seat, her, herDoing))
            {
                // He sat back down beside her before she got up, or she was already reading there:
                // she's already there.
                Choice = RoomNoticeChoice.Comes;
                _sent = true;
                return;
            }

            if (RoomBedtime.KeepsHerAway(night, asleep))
            {
                Choice = RoomNoticeChoice.Bedtime;
                Record(RoomEvent.BedtimeStayed, now, seat);
                return;
            }

            Rolls++;
            LastChance = Chance(affection, mood);
            if (_roll() >= LastChance)
            {
                Choice = RoomNoticeChoice.Stays;
                Record(RoomEvent.SheStayed, now, seat);
                return;
            }

            Choice = RoomNoticeChoice.Comes;
            var busy = herDoing != RoomActivity.None || herHeading != RoomActivity.None;
            _comeAt = now + (busy ? Between(MinFinishBusy, MaxFinishBusy) : Between(MinFinishIdle, MaxFinishIdle));
            Record(RoomEvent.SheIsComing, now, seat);
        }

        float Between(float min, float max)
        {
            return min + (float)_roll() * (max - min);
        }

        void Record(RoomEvent roomEvent, float now, RoomActivity seat = RoomActivity.None)
        {
            Event = roomEvent;
            EventAt = now;
            EventSeat = seat;
        }
    }
}
