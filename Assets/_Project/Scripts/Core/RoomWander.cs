using System;

namespace AICompanion.Core
{
    /// <summary>
    /// JUH-228: what she does in her room until phase 2 gives her activities. Now and then she
    /// strolls to another free tile; at bedtime she goes to the bed and stays there; and when
    /// the player is close she stays and turns to him. Plain logic: the view asks every frame and
    /// gets a tile only when she should start walking.
    /// </summary>
    public sealed class RoomWander
    {
        public const float MinPause = 6f;
        public const float MaxPause = 14f;

        /// <summary>Tiles (four-direction steps) within which the player counts as "with her".</summary>
        public const int CloseSteps = 2;

        /// <summary>Where she lies down at bedtime: the free tile at the foot of the bed in the v1 layout.</summary>
        public static readonly RoomTile BedSide = new RoomTile(1, 3);

        readonly RoomLayout _layout;
        readonly Random _random;
        float _nextAt;

        public RoomWander(RoomLayout layout, int seed, float now)
        {
            _layout = layout ?? throw new ArgumentNullException(nameof(layout));
            _random = new Random(seed);
            _nextAt = now + MinPause;
        }

        public static bool Close(RoomTile a, RoomTile b)
        {
            return Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) <= CloseSteps;
        }

        /// <summary>
        /// True with a tile when she should start walking now. Never while she is walking, never
        /// while the player is close, and at night only to the bed.
        /// </summary>
        public bool TryNext(float now, RoomTile her, bool walking, RoomTile player, bool night, out RoomTile target)
        {
            target = her;
            if (walking)
                return false;
            if (night)
            {
                if (her == BedSide || !_layout.IsFree(BedSide))
                    return false;
                target = BedSide;
                return true;
            }

            if (Close(her, player))
            {
                _nextAt = Math.Max(_nextAt, now + MinPause);
                return false;
            }

            if (now < _nextAt)
                return false;
            _nextAt = now + MinPause + (float)_random.NextDouble() * (MaxPause - MinPause);

            // A few tries for a free tile that is not where she stands.
            for (var i = 0; i < 12; i++)
            {
                var tile = new RoomTile(_random.Next(_layout.Columns), _random.Next(_layout.Rows));
                if (tile != her && _layout.IsFree(tile))
                {
                    target = tile;
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// JUH-228: whether her room is open, for other assemblies (the desktop presence stops walking
    /// her across the screen while she is in it). Set by the room view on the main thread.
    /// </summary>
    public static class HerRoomNow
    {
        public static bool IsOpen { get; set; }

        /// <summary>
        /// JUH-239: the room window's frame while it is open, in Unity screen pixels (origin
        /// bottom-left), so the chat box can dock beside it. Zero-sized when closed.
        /// </summary>
        public static UnityEngine.Rect Window { get; set; }

        /// <summary>JUH-239: the chat box's size in screen pixels while it shows (zero when hidden), so the room leaves room for it.</summary>
        public static UnityEngine.Vector2 ChatSize { get; set; }

        /// <summary>The frame <see cref="ChatSize"/> was last set; a stale size (chat hidden) is ignored.</summary>
        public static int ChatSeenFrame { get; set; } = -100;

        /// <summary>JUH-239: the line she is saying now, for her speech bubble in the room; empty when she is quiet.</summary>
        public static string Line { get; private set; } = string.Empty;

        /// <summary>Goes up whenever <see cref="Line"/> changes, so the bubble sets its text only then.</summary>
        public static int LineRevision { get; private set; }

        public static void Say(string line)
        {
            line = line ?? string.Empty;
            if (string.Equals(line, Line, System.StringComparison.Ordinal))
                return;
            Line = line;
            LineRevision++;
        }

        /// <summary>
        /// JUH-250: what is happening in the room now (where she is, what she is doing, where the
        /// player is, the latest event), for the chat snapshot (<see cref="RoomSnapshot"/>). Set
        /// every frame while the room is open; read only while <see cref="IsOpen"/>.
        /// </summary>
        public static RoomScene Scene { get; set; }

        /// <summary>
        /// JUH-250 phase 3: a room action her finished reply chose, waiting for the room view to check
        /// it against the room as it is now (<see cref="RoomModelActions.Check"/>) and carry it out.
        /// </summary>
        public static RoomModelAction Pending { get; private set; }

        /// <summary>The chat hands over her chosen action. Refused (and dropped) while the room is closed.</summary>
        public static bool Request(RoomModelAction action)
        {
            if (!IsOpen || action == RoomModelAction.None)
                return false;
            Pending = action;
            return true;
        }

        /// <summary>The room view takes the waiting action, once.</summary>
        public static RoomModelAction TakePending()
        {
            var action = Pending;
            Pending = RoomModelAction.None;
            return action;
        }

        /// <summary>
        /// JUH-250: the room view hears each chat line the user sends while the room is open, before
        /// the turn's snapshot is built (a shout wakes her in bed, <see cref="BedScene.Chat"/>), and
        /// updates <see cref="Scene"/> at once.
        /// </summary>
        public static event System.Action<string> Heard;

        /// <summary>The chat calls this with the user's line, only while the room is open.</summary>
        public static void Hear(string text)
        {
            if (!IsOpen)
                return;
            var handler = Heard;
            if (handler != null)
                handler(text ?? string.Empty);
        }

        public static void Reset()
        {
            IsOpen = false;
            Pending = RoomModelAction.None;
            Window = default(UnityEngine.Rect);
            Scene = default(RoomScene);
            Say(null);
        }
    }
}
