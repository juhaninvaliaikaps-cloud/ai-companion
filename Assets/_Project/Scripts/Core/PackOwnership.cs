namespace AICompanion.Core
{
    /// <summary>JUH-279: what the user may do with an installed pack.</summary>
    public enum PackAccess
    {
        /// <summary>Owned: she can move in.</summary>
        Owned = 0,

        /// <summary>
        /// Installed but not owned (the demo, JUH-285, or a DLC not bought): the user can look at it,
        /// but moving in is locked behind "Get the full game". Never hidden.
        /// </summary>
        Locked = 1,
    }

    /// <summary>
    /// JUH-279: who owns which pack. Phase 1 owns everything (<see cref="AllPacksOwned"/>). Steam's DLC
    /// check and the demo's lock (JUH-285) plug in here, through <see cref="PackOwnershipNow.Set"/>.
    /// </summary>
    public interface IPackOwnership
    {
        PackAccess AccessTo(string packId);
    }

    /// <summary>Phase 1: every installed pack is owned.</summary>
    public sealed class AllPacksOwned : IPackOwnership
    {
        public PackAccess AccessTo(string packId)
        {
            return PackAccess.Owned;
        }
    }

    /// <summary>JUH-279: the ownership check in use. Main thread only.</summary>
    public static class PackOwnershipNow
    {
        static IPackOwnership _current = new AllPacksOwned();

        public static IPackOwnership Current => _current;

        public static void Set(IPackOwnership ownership)
        {
            _current = ownership ?? new AllPacksOwned();
        }

        public static bool Owns(string packId)
        {
            return _current.AccessTo(packId) == PackAccess.Owned;
        }
    }
}
