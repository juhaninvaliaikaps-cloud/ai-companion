using System.Text.RegularExpressions;

namespace AICompanion.Core
{
    /// <summary>JUH-250 phase 3: the room actions the chat model may choose. Only one so far.</summary>
    public enum RoomModelAction
    {
        None = 0,

        /// <summary>She walks over and sits beside the user on the rug (<see cref="RoomActivity.SitWithYou"/>).</summary>
        SitNearYou = 1,
    }

    /// <summary>JUH-250 phase 3: the room as it is when her reply arrives, against the action she chose.</summary>
    public enum RoomActionCheck
    {
        /// <summary>Valid: she comes over.</summary>
        Done = 0,

        /// <summary>The room closed before the reply arrived: dropped quietly.</summary>
        RoomClosed = 1,

        /// <summary>He got up or moved off the rug: dropped, and the next snapshot says she missed him.</summary>
        UserNotSeated = 2,

        /// <summary>Her bedtime started (or she is asleep): dropped, the night rule wins (<see cref="RoomBedtime"/>).</summary>
        Bedtime = 3,

        /// <summary>She is already sitting beside him, or on her way: nothing to do.</summary>
        AlreadyBeside = 4,
    }

    /// <summary>
    /// JUH-250 phase 3: the model may choose <c>sit_near_you</c>. Code drives the room; the model only
    /// picks from this short menu, and code checks the choice and carries it out.
    /// <list type="bullet">
    /// <item><b>Offered only when it could work now</b> (<see cref="Offered"/>): the room snapshot goes
    /// with this turn, he is sitting on the rug, she isn't already beside him or on her way, and it
    /// isn't her bedtime. The offer (<see cref="Offer"/>) rides on the turn reminder with the snapshot,
    /// so it is never saved in history and follows the same privacy route.</item>
    /// <item><b>One call, the action in the cue tag.</b> She writes <c>room="sit_near_you"</c> in the
    /// cue tag at the start of her reply (<see cref="FromTag"/>), so her words and her choice come from
    /// the same call: no second call and no extra wait before her first word.</item>
    /// <item><b>Checked when the reply arrives</b> (<see cref="Check"/>), against the room as it is
    /// then. If it no longer works (he got up, the room closed, bedtime began), the action is dropped.
    /// Her words may already have said she's coming, so the next turn's snapshot says what happened
    /// (<see cref="RoomEvent.InviteMissedMoved"/>, <see cref="RoomEvent.InviteMissedBedtime"/>) and
    /// her next line can cover it. A closed room needs nothing: the next turn has no snapshot.</item>
    /// <item><b>Saying no is hers.</b> If she'd rather stay she leaves the action out and gives a
    /// reason that fits what she's doing; the snapshot tells her what that is.</item>
    /// </list>
    /// </summary>
    public static class RoomModelActions
    {
        public const string Attribute = "room";
        public const string SitNearYouName = "sit_near_you";

        public const string Offer =
            "(Room action: if the user asks you to come and sit with them and you want to, put room=\"sit_near_you\" "
            + "inside your cue tag, like <animation emotion=\"happy\" room=\"sit_near_you\" />, and the game walks you over. "
            + "If you'd rather stay, leave it out and give a reason that fits what you are doing.)";

        static readonly Regex Pattern = new Regex(
            @"\broom\s*=\s*[""']?\s*sit[_\s-]?near[_\s-]?you\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>
        /// Whether to offer the action on this turn: only with the room snapshot (so never while the
        /// room is closed, on an 18+ turn, or on a private send to the cloud), and only when it could
        /// work now.
        /// </summary>
        public static bool Offered(bool snapshotSent, RoomScene scene)
        {
            return snapshotSent && Possible(scene) == RoomActionCheck.Done;
        }

        /// <summary>The action named in the cue tag as the model wrote it (the raw tag), or None.</summary>
        public static RoomModelAction FromTag(string rawTag)
        {
            if (string.IsNullOrEmpty(rawTag))
                return RoomModelAction.None;
            return Pattern.IsMatch(rawTag) ? RoomModelAction.SitNearYou : RoomModelAction.None;
        }

        /// <summary>The action against the room as it is now, when her reply has arrived.</summary>
        public static RoomActionCheck Check(bool roomOpen, RoomScene now)
        {
            return roomOpen ? Possible(now) : RoomActionCheck.RoomClosed;
        }

        static RoomActionCheck Possible(RoomScene s)
        {
            var onRug = s.PlayerDoing == RoomActivity.Sit;
            var onHearth = s.PlayerDoing == RoomActivity.HearthSitRed;
            if (!onRug && !onHearth)
                return RoomActionCheck.UserNotSeated;
            if (onRug && (s.HerDoing == RoomActivity.SitWithYou || s.HerHeading == RoomActivity.SitWithYou))
                return RoomActionCheck.AlreadyBeside;
            if (onHearth && (s.HerDoing == RoomActivity.SitWithYouHearth || s.HerHeading == RoomActivity.SitWithYouHearth
                || (s.HerDoing == RoomActivity.Read && (s.HerPiece == "room_hearth_cushion_oatmeal"
                    || s.Her == RoomSlots.HearthCushion))))
                return RoomActionCheck.AlreadyBeside;
            if (RoomBedtime.KeepsHerAway(s.Night, s.HerDoing == RoomActivity.Sleep) || s.HerHeading == RoomActivity.Sleep)
                return RoomActionCheck.Bedtime;
            if (s.PlayerWalking)
                return RoomActionCheck.UserNotSeated;
            return RoomActionCheck.Done;
        }
    }
}
