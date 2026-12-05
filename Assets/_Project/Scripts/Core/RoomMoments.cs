using System;
using System.Globalization;

namespace AICompanion.Core
{
    /// <summary>JUH-250 phase 5: the room moments she remembers outside the room.</summary>
    public enum RoomMomentKind
    {
        None = 0,

        /// <summary>The user gave her a gift (one memory per gift).</summary>
        GiftGiven = 1,

        /// <summary>The user moved a gift he gave her: the gift's memory says where it stands now.</summary>
        GiftMoved = 2,

        /// <summary>They sat together by the fireplace.</summary>
        SatByFireplace = 3,

        /// <summary>They sat side by side on the rug (she came over, or he asked her).</summary>
        SatOnRug = 4,

        /// <summary>She fell asleep next to him (sleeping together).</summary>
        SleptTogether = 5,

        /// <summary>The morning after: she woke up beside him.</summary>
        MorningAfter = 6,
    }

    /// <summary>
    /// JUH-250 phase 5 (Jussi, 2026-12-05: "She should remember and be aware of the stuff that happens in
    /// general in her room. It's her room, not another dimension."): one notable moment, as code knows it.
    /// </summary>
    public struct RoomMoment
    {
        public RoomMomentKind Kind;

        /// <summary>The local date and time it happened.</summary>
        public DateTime When;

        /// <summary>For a gift: its memory id, its words from the catalogue, how she felt, and where it stands.</summary>
        public string GiftId;
        public string GiftPhrase;
        public bool GiftPlural;
        public GiftFeeling Feeling;
        public string SpotLabel;
    }

    /// <summary>
    /// JUH-250 phase 5: which room moments become memories, and the one short line code writes for
    /// each. No model text, no secret phrase, nothing from her character sheet: only what happened, when,
    /// and (for a gift) its catalogue words, how she felt and where it stands.
    /// <list type="bullet">
    /// <item><b>Notable:</b> a gift given or moved, sitting together (the fireplace, or the rug when she
    /// comes over or he asks her), sleeping together, and the morning after. Routine things (walking,
    /// reading, her hobby) stay in the snapshot only (<see cref="KindOf"/>).</item>
    /// <item><b>One memory per thing</b> (<see cref="Key"/>): one per gift, and moving it rewrites that
    /// memory; one per kind of shared moment, which counts the days it happened (at most once a day), so ten
    /// evenings by the fireplace are one memory that says "10 times".</item>
    /// </list>
    /// </summary>
    public static class RoomMoments
    {
        /// <summary>
        /// The kind of memory a room event is, or None for routine. <paramref name="atFireplace"/> tells the
        /// fireplace from the rug for <see cref="RoomEvent.SheSatBeside"/> (from his seat).
        /// </summary>
        public static RoomMomentKind KindOf(RoomEvent roomEvent, bool atFireplace)
        {
            switch (roomEvent)
            {
                case RoomEvent.GiftLoved:
                case RoomEvent.GiftLiked:
                case RoomEvent.GiftDisliked:
                    return RoomMomentKind.GiftGiven;
                case RoomEvent.GiftMoved:
                    return RoomMomentKind.GiftMoved;
                case RoomEvent.SheSatBeside:
                    return atFireplace ? RoomMomentKind.SatByFireplace : RoomMomentKind.SatOnRug;
                case RoomEvent.FellAsleep:
                    return RoomMomentKind.SleptTogether;
                case RoomEvent.MorningTogether:
                    return RoomMomentKind.MorningAfter;
                default:
                    return RoomMomentKind.None;
            }
        }

        /// <summary>The thing a moment is about, so it has one memory: "gift-&lt;id&gt;", "fireplace", "rug", "sleep", "morning".</summary>
        public static string Key(RoomMoment moment)
        {
            switch (moment.Kind)
            {
                case RoomMomentKind.GiftGiven:
                case RoomMomentKind.GiftMoved:
                    return string.IsNullOrEmpty(moment.GiftId) ? string.Empty : "gift-" + moment.GiftId;
                case RoomMomentKind.SatByFireplace:
                    return "fireplace";
                case RoomMomentKind.SatOnRug:
                    return "rug";
                case RoomMomentKind.SleptTogether:
                    return "sleep";
                case RoomMomentKind.MorningAfter:
                    return "morning";
                default:
                    return string.Empty;
            }
        }

        public static bool IsGift(RoomMomentKind kind) => kind == RoomMomentKind.GiftGiven || kind == RoomMomentKind.GiftMoved;

        /// <summary>"Dec 5": the day, in English, without the year.</summary>
        public static string Day(DateTime when)
        {
            return when.ToString("MMM d", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// A gift's memory: "The user gave you a small potted plant on Dec 5; you love it. It stands on your desk."
        /// <paramref name="givenOn"/> is the day it was given (a move keeps it).
        /// </summary>
        public static string GiftLine(RoomMoment moment, DateTime givenOn)
        {
            var it = moment.GiftPlural ? "them" : "it";
            var It = moment.GiftPlural ? "They" : "It";
            var phrase = string.IsNullOrEmpty(moment.GiftPhrase) ? "a gift" : moment.GiftPhrase;
            var feeling = moment.Feeling == GiftFeeling.Loves ? "; you love " + it
                : moment.Feeling == GiftFeeling.Dislikes ? "; you're not fond of " + it : "; you like " + it;
            var where = string.IsNullOrEmpty(moment.SpotLabel) ? string.Empty
                : " " + It + (moment.GiftPlural ? " stand " : " stands ") + moment.SpotLabel + ".";
            return "The user gave you " + phrase + " on " + Day(givenOn) + feeling + "." + where;
        }

        /// <summary>A shared moment's memory, by how many days it happened: once, or "N times, most recently on ...".</summary>
        public static string SharedLine(RoomMomentKind kind, int times, DateTime last)
        {
            var day = Day(last);
            var again = times > 1;
            switch (kind)
            {
                case RoomMomentKind.SatByFireplace:
                    return again ? "You and the user have sat together by the fireplace in your room " + times + " times, most recently on " + day + "."
                        : "You and the user sat together by the fireplace in your room on " + day + ".";
                case RoomMomentKind.SatOnRug:
                    return again ? "You and the user have sat side by side on the rug in your room " + times + " times, most recently on " + day + "."
                        : "You and the user sat side by side on the rug in your room on " + day + ".";
                case RoomMomentKind.SleptTogether:
                    return again ? "You have fallen asleep next to the user in your bed " + times + " times, most recently on " + day + "."
                        : "You fell asleep next to the user in your bed on " + day + ".";
                case RoomMomentKind.MorningAfter:
                    return again ? "You have woken up beside the user " + times + " times, most recently on the morning of " + day + "."
                        : "You woke up beside the user on the morning of " + day + ".";
                default:
                    return string.Empty;
            }
        }

        /// <summary>True when a repeat on <paramref name="now"/> counts as a new day (a shared moment counts once a day).</summary>
        public static bool NewDay(DateTime last, DateTime now)
        {
            return now.Date > last.Date;
        }
    }
}
