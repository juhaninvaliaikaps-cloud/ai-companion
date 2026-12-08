using AICompanion.Core;

namespace AICompanion.Audio
{
    /// <summary>
    /// JUH-303: which place's ambience belongs to the room view. The user's place decides, so the
    /// yard plays the yard's sounds and the cabin room plays the cabin's. A room built without a pack
    /// has no visit, and it keeps the cabin room.
    /// </summary>
    public static class HomeAmbience
    {
        /// <summary>Nothing plays. The room is closed.</summary>
        public const string Silence = "";

        /// <summary>The cabin room, which is also what a room without a visit plays.</summary>
        public const string Room = "main-room";

        /// <summary>The place id for this visit, or <see cref="Room"/> when the visit does not name one.</summary>
        public static string For(HomeVisit visit)
        {
            if (visit == null || string.IsNullOrEmpty(visit.UserPlace))
                return Room;
            return visit.UserPlace;
        }
    }
}
