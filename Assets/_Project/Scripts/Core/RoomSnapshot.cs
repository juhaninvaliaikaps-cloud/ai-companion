using System.Text;

namespace AICompanion.Core
{
    /// <summary>
    /// JUH-250: what is happening in her room right now, as the room view knows it. Published every
    /// frame through <see cref="HerRoomNow.Scene"/> while the room is open; the chat turns it into
    /// the snapshot (<see cref="RoomSnapshot"/>). A plain struct, so publishing it allocates nothing.
    /// </summary>
    public struct RoomScene
    {
        public RoomTile Her;
        public RoomActivity HerDoing;
        public RoomActivity HerHeading;
        public bool HerWalking;

        public RoomTile Player;
        public RoomActivity PlayerDoing;
        public bool PlayerWalking;

        public RoomHobby Hobby;

        /// <summary>The piece she uses or heads for (the slot's catalogue id; the v2 room reads on the bed or by the fireplace), or null.</summary>
        public string HerPiece;

        /// <summary>Phase 4: the gifts standing in her room, in one line written when they change (<see cref="GiftKinds.Line"/>), or null.</summary>
        public string GiftLine;

        /// <summary>Phase 4: the gift the latest gift event is about (its catalogue entry, for its words).</summary>
        public RoomPiece EventGift;

        /// <summary>Her bedtime by the room clock (<see cref="RoomBedtime"/>), for the model's room actions.</summary>
        public bool Night;

        /// <summary>Sleeping together (<see cref="BedScene"/>): they lie in bed together, whether she is asleep, and whether he holds her hand.</summary>
        public bool InBed;
        public bool BedAsleep;
        public bool HoldingHands;

        /// <summary>The latest event (<see cref="RoomNotice"/>), when it happened, and where he sat for a sit-down.</summary>
        public RoomEvent Event;
        public float EventAt;
        public RoomActivity EventSeat;
    }

    /// <summary>
    /// JUH-250, milestone 1: the room snapshot that goes with each chat turn while Her Room is open.
    /// About 40 words of game state written by code (never more than <see cref="MaxWords"/>): what
    /// she is doing and where, where the user is, and the latest event when it is recent. Rules:
    /// <list type="bullet">
    /// <item>It rides on the turn reminder (<c>ChatExchange.TurnReminder</c>), which is added to the
    /// newest user message of the request only: it is never saved in chat history, the transcript
    /// or memory, and each turn gets the freshest state.</item>
    /// <item>Only while the room is open. The next turn after it closes carries none.</item>
    /// <item>It follows the chat's route. A private send goes to the local (or private custom) model
    /// and the snapshot with it; a private send that would reach the cloud carries none.</item>
    /// <item>An 18+ turn (an adult interaction line, or while the 18+ gate is open) carries it like any
    /// other turn: 18+ follows the gate, and the room is part of her world in 18+ chat too (JUH-280,
    /// Jussi). An 18+ turn is always local; as a backstop it never carries the snapshot to the cloud.</item>
    /// </list>
    /// The model is never sent tiles, only places she knows by name.
    /// </summary>
    public static class RoomSnapshot
    {
        public const int MaxWords = 60;

        /// <summary>An event older than this (seconds) is left out: "just now" would be stale.</summary>
        public const float EventSeconds = 60f;

        public const string Opening = "(Your room right now, game state:";
        public const string Closing = "Mention the room only when it fits; don't invent furniture.)";

        /// <summary>
        /// The snapshot for this turn, or empty when the rules above leave it out.
        /// <paramref name="cloudRoute"/> is true when the request goes to a cloud provider.
        /// </summary>
        public static string ForTurn(bool roomOpen, RoomScene scene, float now, bool privateSend, bool cloudRoute, bool adultTurn)
        {
            if (!roomOpen || ((privateSend || adultTurn) && cloudRoute))
                return string.Empty;
            return Text(scene, now);
        }

        public static string Text(RoomScene scene, float now)
        {
            var text = new StringBuilder(320);
            text.Append(Opening);
            if (scene.InBed)
            {
                text.Append(' ').Append(InBed(scene));
            }
            else
            {
                text.Append(' ').Append(Her(scene));
                text.Append(' ').Append(Player(scene));
            }

            var recent = Recent(scene, now);
            if (recent.Length > 0)
                text.Append(' ').Append(recent);
            if (scene.InBed && scene.BedAsleep)
                text.Append(' ').Append(StayAsleep);
            // Phase 4: her gifts, when the line still fits in the word limit.
            if (!string.IsNullOrEmpty(scene.GiftLine) && Words(text.ToString()) + Words(scene.GiftLine) + Words(Closing) <= MaxWords)
                text.Append(' ').Append(scene.GiftLine);
            text.Append(' ').Append(Closing);
            return text.ToString();
        }

        public static int Words(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return 0;
            var words = 0;
            var inWord = false;
            for (var i = 0; i < text.Length; i++)
            {
                var space = char.IsWhiteSpace(text[i]);
                if (!space && !inWord)
                    words++;
                inWord = !space;
            }

            return words;
        }

        /// <summary>JUH-250: while she sleeps beside him, his lines don't wake her (only a shout or "Wake her gently" does).</summary>
        public const string StayAsleep = "Stay asleep: reply only with a sleepy murmur or a sleeping sound in asterisks, no words.";

        static string InBed(RoomScene s)
        {
            var hand = s.HoldingHands ? ", holding hands." : ".";
            return (s.BedAsleep ? "You are asleep in bed beside the user" : "You are lying awake in bed beside the user") + hand;
        }

        static string Her(RoomScene s)
        {
            if (s.HerDoing == RoomActivity.Sleep && !s.HerWalking)
                return "You are asleep in your bed.";
            if (s.HerHeading == RoomActivity.Sleep)
                return "It's your bedtime and you are going to bed.";
            if (s.HerHeading == RoomActivity.SitWithYou)
                return "You are walking over to sit beside the user on the rug.";
            if (s.HerHeading == RoomActivity.SitWithYouHearth)
                return "You are walking over to sit beside the user on the hearth cushion.";
            if (s.HerHeading != RoomActivity.None)
                return "You are on your way to " + Destination(s.HerHeading, s.Hobby, s.HerPiece) + ".";
            if (s.HerDoing != RoomActivity.None && !s.HerWalking)
                return "You are " + Doing(s.HerDoing, s.Hobby, s.HerPiece) + ".";
            if (s.HerWalking)
                return "You are walking around your room.";
            return "You are standing in your room.";
        }

        static string Player(RoomScene s)
        {
            var close = RoomWander.Close(s.Her, s.Player);
            if (s.PlayerDoing == RoomActivity.Sit && s.HerDoing == RoomActivity.SitWithYou && !s.HerWalking)
                return "The user is sitting right beside you on the rug.";
            if (s.PlayerDoing == RoomActivity.HearthSitRed && BesideOnHearth(s) && !s.HerWalking)
                return "The user is sitting right beside you on the hearth cushion.";
            if (s.PlayerDoing != RoomActivity.None && !s.PlayerWalking)
                return "The user is sitting " + Seat(s.PlayerDoing) + (close ? ", close to you." : ", across the room from you.");
            if (s.PlayerWalking)
                return "The user is walking across the room.";
            return close ? "The user is standing next to you." : "The user is standing across the room from you.";
        }

        static bool BesideOnHearth(RoomScene s)
        {
            return s.HerDoing == RoomActivity.SitWithYouHearth
                || (s.HerDoing == RoomActivity.Read
                    && (s.HerPiece == "room_hearth_cushion_oatmeal" || s.Her == RoomSlots.HearthCushion));
        }

        static string Recent(RoomScene s, float now)
        {
            if (s.Event == RoomEvent.None || now - s.EventAt > EventSeconds || now < s.EventAt - 1f)
                return string.Empty;
            switch (s.Event)
            {
                case RoomEvent.Entered:
                    return "The user just came into your room.";
                case RoomEvent.UserSat:
                    return "The user just sat down " + Seat(s.EventSeat) + ".";
                case RoomEvent.UserGotUp:
                    return "The user just got up.";
                case RoomEvent.SheIsComing:
                    return "The user just sat down " + Seat(s.EventSeat) + ", and you decided to go and sit with them.";
                case RoomEvent.SheSatBeside:
                    return "You just sat down beside the user.";
                case RoomEvent.SheStayed:
                    return "The user just sat down " + Seat(s.EventSeat) + "; you noticed, but chose to stay where you are.";
                case RoomEvent.BedtimeStayed:
                    return "The user just sat down " + Seat(s.EventSeat) + ", but it's your bedtime, so you stay in bed.";
                case RoomEvent.SheAccepted:
                    return "The user asked you to come and sit with them, and you are coming over.";
                case RoomEvent.InviteMissedMoved:
                    return "You meant to come and sit with the user, but they had already got up.";
                case RoomEvent.InviteMissedBedtime:
                    return "You meant to come and sit with the user, but it's your bedtime, so you stay in bed.";
                case RoomEvent.SleepAgreed:
                    return "You agreed to sleep together, and you are both getting into your bed.";
                case RoomEvent.SleepRefusedNotClose:
                    return "The user asked to sleep together; you said no, you're not that close yet.";
                case RoomEvent.SleepRefusedMood:
                    return "The user asked to sleep together; you said no, you're not in the mood right now.";
                case RoomEvent.BedSettled:
                    return "You just settled into bed together.";
                case RoomEvent.FellAsleep:
                    return "You just drifted off to sleep.";
                case RoomEvent.WokeGently:
                    return "The user just woke you gently.";
                case RoomEvent.WokeAbruptly:
                    return "The user just woke you with a shout; you wake with a start.";
                case RoomEvent.HandTaken:
                    return "The user just took your hand.";
                case RoomEvent.HandReleased:
                    return "The user just let go of your hand.";
                case RoomEvent.GotUpFromBed:
                    return "The user just got out of bed.";
                case RoomEvent.MorningTogether:
                    return "It's morning, and you just woke up beside the user after sleeping together.";
                case RoomEvent.GiftLoved:
                case RoomEvent.GiftLiked:
                case RoomEvent.GiftDisliked:
                case RoomEvent.GiftMoved:
                    return GiftKinds.Event(s.Event, s.EventGift);
                default:
                    return string.Empty;
            }
        }

        /// <summary>What she is doing, after "You are".</summary>
        public static string Doing(RoomActivity activity, RoomHobby hobby, string piece = null)
        {
            switch (activity)
            {
                case RoomActivity.Sit:
                    return "sitting on the rug";
                case RoomActivity.Read:
                    return "reading " + ReadingPlace(piece);
                case RoomActivity.HearthSit:
                case RoomActivity.HearthSitRed:
                    return "sitting on a cushion by the fireplace";
                case RoomActivity.UsePc:
                    return "at your desk, using your PC";
                case RoomActivity.LookWindow:
                    return "looking out of the window";
                case RoomActivity.Wardrobe:
                    return "looking through your wardrobe";
                case RoomActivity.Hobby:
                    return Hobby(hobby);
                case RoomActivity.Sleep:
                    return "asleep in your bed";
                case RoomActivity.SitWithYou:
                    return "sitting on the rug beside the user";
                case RoomActivity.SitWithYouHearth:
                    return "sitting on the oatmeal cushion beside the user";
                default:
                    return "standing in your room";
            }
        }

        static string Destination(RoomActivity activity, RoomHobby hobby, string piece)
        {
            switch (activity)
            {
                case RoomActivity.Sit:
                    return "sit on the rug";
                case RoomActivity.Read:
                    return "read " + ReadingPlace(piece);
                case RoomActivity.UsePc:
                    return "your desk";
                case RoomActivity.LookWindow:
                    return "the window";
                case RoomActivity.Wardrobe:
                    return "your wardrobe";
                case RoomActivity.Hobby:
                    return HobbyPiece(hobby);
                default:
                    return "another spot";
            }
        }

        /// <summary>Where she reads: the v1 pouf, or in the v2 room her bed or a cushion by the fireplace.</summary>
        static string ReadingPlace(string piece)
        {
            if (piece == "room_bed")
                return "on your bed";
            if (piece == "room_hearth_cushion_oatmeal")
                return "on the oatmeal cushion by the fireplace";
            if (piece == "room_hearth_cushion_terracotta")
                return "on the red cushion by the fireplace";
            if (!string.IsNullOrEmpty(piece) && piece.StartsWith("room_hearth_cushion", System.StringComparison.Ordinal))
                return "on a cushion by the fireplace";
            return "on your pouf";
        }

        static string Seat(RoomActivity activity)
        {
            switch (activity)
            {
                case RoomActivity.Read:
                    return "on your pouf";
                case RoomActivity.UsePc:
                    return "on your desk chair";
                case RoomActivity.HearthSit:
                    return "on the oatmeal cushion by the fireplace";
                case RoomActivity.HearthSitRed:
                    return "on the red cushion by the fireplace";
                default:
                    return "on the rug";
            }
        }

        static string Hobby(RoomHobby hobby)
        {
            switch (hobby)
            {
                case RoomHobby.SquatRack:
                    return "training at your squat rack";
                case RoomHobby.Easel:
                    return "painting at your easel";
                case RoomHobby.Guitar:
                    return "playing your guitar";
                case RoomHobby.Plants:
                    return "tending your plants";
                case RoomHobby.Telescope:
                    return "looking through your telescope";
                default:
                    return "playing the piano";
            }
        }

        static string HobbyPiece(RoomHobby hobby)
        {
            switch (hobby)
            {
                case RoomHobby.SquatRack:
                    return "your squat rack";
                case RoomHobby.Easel:
                    return "your easel";
                case RoomHobby.Guitar:
                    return "your guitar";
                case RoomHobby.Plants:
                    return "your plants";
                case RoomHobby.Telescope:
                    return "your telescope";
                default:
                    return "the piano";
            }
        }
    }
}
