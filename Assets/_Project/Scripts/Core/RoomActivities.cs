using System.Collections.Generic;
using UnityEngine;

namespace AICompanion.Core
{
    /// <summary>JUH-231: what she can do in her room. None is standing or strolling.</summary>
    public enum RoomActivity
    {
        None = 0,
        Sit = 1,
        Read = 2,
        UsePc = 3,
        LookWindow = 4,
        Wardrobe = 5,
        Hobby = 6,
        Sleep = 7,

        /// <summary>
        /// JUH-250: sitting on the rug beside the player. Never picked by her routine: only
        /// <see cref="RoomNotice"/> starts it, when he sits on the rug and she decides to come over.
        /// </summary>
        SitWithYou = 8,

        /// <summary>The player sits on the hearth cushion while it is free.</summary>
        HearthSit = 9,
        HearthSitRed = 10,

        /// <summary>JUH-267: sitting on the oatmeal hearth cushion beside the player on the red one.</summary>
        SitWithYouHearth = 11,
    }

    /// <summary>
    /// JUH-231: where an activity happens. She walks to <see cref="Stand"/>, turns to
    /// <see cref="Facing"/>, and the view draws <see cref="Pose"/> (the art pack's activity name;
    /// empty means she just stands there facing it) with its feet at <see cref="PosePoint"/>
    /// (room fraction, y down). <see cref="Piece"/> is the furniture it uses, by catalogue id.
    /// </summary>
    public struct RoomSlot
    {
        public RoomActivity Activity;
        public RoomTile Stand;
        public RoomFacing Facing;
        public Vector2 PosePoint;
        public string Pose;
        public string Piece;
        public float MinSeconds;
        public float MaxSeconds;

        /// <summary>The player can use it too (he has a sit pose; no other).</summary>
        public bool PlayerSits;
    }

    /// <summary>
    /// JUH-231: the activity spots in the v1 room. The pose points started as the art catalogue's
    /// anchors; JUH-252 lined them up on the furniture by eye (room pixels on the 1024 px shell,
    /// where a pose frame is drawn 1:1 with its feet 16 px above its bottom edge).
    /// </summary>
    public sealed class RoomSlots
    {
        readonly RoomSlot[] _slots;
        public readonly RoomHobby Hobby;

        /// <summary>JUH-250: her spot beside the player on the rug, one tile left of his rug spot (6, 4).</summary>
        public static readonly RoomTile BesideYou = new RoomTile(5, 4);

        /// <summary>JUH-267: the oatmeal hearth cushion beside the player's red one at (14, 5).</summary>
        public static readonly RoomTile HearthCushion = new RoomTile(12, 4);

        RoomSlots(RoomHobby hobby, RoomSlot[] slots)
        {
            Hobby = hobby;
            _slots = slots;
        }

        public int Count => _slots.Length;
        public RoomSlot this[int index] => _slots[index];

        public static RoomSlots V1(RoomLayout layout, RoomHobby hobby)
        {
            var hobbyPose = RoomHobbies.Pose(hobby);
            var piano = hobby == RoomHobby.Piano;
            var slots = new List<RoomSlot>
            {
                Slot(RoomActivity.Sit, new RoomTile(6, 4), RoomFacing.Down, layout.FeetOf(6f, 4f), "sit", "room_rug", 20f, 45f, true),
                Slot(RoomActivity.Read, new RoomTile(8, 4), RoomFacing.Up, Px(686f, 525f), "read", "room_pouf", 40f, 90f, true),
                // JUH-252: up 10 px, so she sits on the seat at the desk.
                Slot(RoomActivity.UsePc, new RoomTile(9, 2), RoomFacing.Up, Px(756f, 400f), "use_pc", "room_desk_chair", 40f, 90f, true),
                Slot(RoomActivity.LookWindow, new RoomTile(6, 0), RoomFacing.Up, layout.FeetOf(6f, 0f), "look_window", string.Empty, 12f, 25f, false),
                // JUH-252: at the doors, by the handles (the tile centre left her reaching into the air beside it).
                Slot(RoomActivity.Wardrobe, new RoomTile(2, 5), RoomFacing.Left, Px(249f, 734f), "wardrobe", "room_wardrobe", 6f, 10f, false),
                piano
                    // JUH-252: right 9 px, so her hands reach the keys and she still sits on the bench.
                    ? Slot(RoomActivity.Hobby, new RoomTile(8, 7), RoomFacing.Right, Px(804f, 805f), hobbyPose, RoomHobbies.PieceId(hobby), 30f, 70f, false)
                    : Slot(RoomActivity.Hobby, new RoomTile(9, 6), RoomFacing.Right,
                        // JUH-252: inside the rack, between the uprights.
                        hobby == RoomHobby.SquatRack ? Px(899f, 826f) : layout.FeetOf(9f, 6f),
                        hobbyPose, RoomHobbies.PieceId(hobby), 30f, 70f, false),
                // JUH-252: up 107 px, so her head lies on the pillow (it lay mid-bed).
                Slot(RoomActivity.Sleep, RoomWander.BedSide, RoomFacing.Up, Px(202f, 323f), "sleep", "room_bed", 0f, 0f, false),
                // JUH-250: the second rug spot, one tile left of his (6, 4), in the same sit pose. She stays
                // until he gets up (RoomNotice), so it has no length of its own.
                Slot(RoomActivity.SitWithYou, BesideYou, RoomFacing.Down, layout.FeetOf(5f, 4f), "sit", "room_rug", 0f, 0f, false),
            };
            return new RoomSlots(hobby, slots.ToArray());
        }

        public static RoomSlots V2(RoomLayout layout, RoomHobby hobby)
        {
            Vector2 Point(int x, int y) => RoomLayout.V2Point(x, y);
            var piano = hobby == RoomHobby.Piano;
            return new RoomSlots(hobby, new[]
            {
                Slot(RoomActivity.Sit, new RoomTile(6, 4), RoomFacing.Down, layout.FeetOf(6, 4), "sit", "room_rug", 20f, 45f, true),
                Slot(RoomActivity.Read, new RoomTile(2, 3), RoomFacing.Left, Point(215, 359), "read_bed", "room_bed", 40f, 90f, false),
                Slot(RoomActivity.Read, new RoomTile(12, 4), RoomFacing.Right, Point(1182, 621), "read_fireplace_cushion",
                    "room_hearth_cushion_oatmeal", 40f, 90f, false),
                Slot(RoomActivity.HearthSit, new RoomTile(12, 4), RoomFacing.Right, Point(1182, 621), string.Empty,
                    "room_hearth_cushion_oatmeal", 0f, 0f, true),
                Slot(RoomActivity.HearthSitRed, new RoomTile(14, 5), RoomFacing.Up, Point(1274, 646), string.Empty,
                    "room_hearth_cushion_terracotta", 0f, 0f, true),
                // JUH-267: she comes to the oatmeal cushion beside the red one, using her sit pose.
                Slot(RoomActivity.SitWithYouHearth, HearthCushion, RoomFacing.Right, Point(1182, 621), "sit",
                    "room_hearth_cushion_oatmeal", 0f, 0f, false),
                Slot(RoomActivity.UsePc, new RoomTile(8, 2), RoomFacing.Up, Point(753, 421), "use_pc", "room_desk_chair", 40f, 90f, true),
                Slot(RoomActivity.LookWindow, new RoomTile(5, 0), RoomFacing.Up, layout.FeetOf(5, 0), "look_window", string.Empty, 12f, 25f, false),
                Slot(RoomActivity.Wardrobe, new RoomTile(2, 5), RoomFacing.Left, Point(243, 712), "wardrobe", "room_wardrobe", 6f, 10f, false),
                Slot(RoomActivity.Hobby, new RoomTile(13, 7), RoomFacing.Right,
                    piano ? Point(1269, 850) : Point(1364, 877), RoomHobbies.Pose(hobby), RoomHobbies.PieceId(hobby), 30f, 70f, false),
                Slot(RoomActivity.Sleep, new RoomTile(2, 3), RoomFacing.Up, Point(215, 344), "sleep", "room_bed", 0f, 0f, false),
                Slot(RoomActivity.SitWithYou, BesideYou, RoomFacing.Down, layout.FeetOf(5, 4), "sit", "room_rug", 0f, 0f, false),
            });
        }

        public bool TryAlternateRead(out RoomSlot slot)
        {
            var found = false;
            foreach (var candidate in _slots)
            {
                if (candidate.Activity != RoomActivity.Read)
                    continue;
                if (found)
                {
                    slot = candidate;
                    return true;
                }
                found = true;
            }
            slot = default;
            return false;
        }

        static RoomSlot Slot(RoomActivity activity, RoomTile stand, RoomFacing facing, Vector2 pose, string poseName,
            string piece, float min, float max, bool playerSits)
        {
            return new RoomSlot
            {
                Activity = activity, Stand = stand, Facing = facing, PosePoint = pose, Pose = poseName ?? string.Empty,
                Piece = piece ?? string.Empty, MinSeconds = min, MaxSeconds = max, PlayerSits = playerSits,
            };
        }

        static Vector2 Px(float x, float y)
        {
            return new Vector2(x / RoomCatalog.RoomPixels, y / RoomCatalog.RoomPixels);
        }

        public bool TryGet(RoomActivity activity, out RoomSlot slot)
        {
            for (var i = 0; i < _slots.Length; i++)
            {
                if (_slots[i].Activity == activity)
                {
                    slot = _slots[i];
                    return true;
                }
            }

            slot = default(RoomSlot);
            return false;
        }

        /// <summary>
        /// The activity a click on a piece of furniture means (phase 2b): the bookshelf means
        /// reading, the desk means the PC, any hobby piece or the bench means the hobby.
        /// </summary>
        public RoomActivity ForPiece(string pieceId)
        {
            if (string.IsNullOrEmpty(pieceId))
                return RoomActivity.None;
            switch (pieceId)
            {
                case "room_book_plant_bench":
                case "room_hearth_cushion_terracotta":
                case "room_bookshelf":
                    return RoomActivity.Read;
                case "room_desk_pc":
                    return RoomActivity.UsePc;
                case "room_piano_bench":
                    return Hobby == RoomHobby.Piano ? RoomActivity.Hobby : RoomActivity.None;
                case "room_wardrobe_open":
                    return RoomActivity.Wardrobe;
                case "room_bed":
                case "room_bed_together":
                    return RoomActivity.Sleep;
            }

            for (var i = 0; i < _slots.Length; i++)
            {
                if (_slots[i].Piece == pieceId)
                    return _slots[i].Activity;
            }

            return RoomActivity.None;
        }
    }

    /// <summary>
    /// JUH-237: the player using a spot (he can sit on the rug, the pouf and the desk chair). He
    /// plans it by clicking the furniture, walks there and uses it; any other move ends it.
    /// </summary>
    public sealed class RoomPlayerUse
    {
        public RoomActivity Planned { get; private set; }
        public RoomActivity Doing { get; private set; }

        public void Plan(RoomActivity activity)
        {
            Planned = activity;
            Doing = RoomActivity.None;
        }

        public void Cancel()
        {
            Planned = RoomActivity.None;
            Doing = RoomActivity.None;
        }

        /// <summary>
        /// Called every frame. True once, when he arrives at the planned spot and starts using it;
        /// the slot says where to face. A walk that ends elsewhere drops the plan.
        /// </summary>
        public bool Arrive(RoomSlots slots, RoomTile tile, bool walking, out RoomSlot slot)
        {
            slot = default(RoomSlot);
            if (Planned == RoomActivity.None || walking)
                return false;
            if (slots != null && slots.TryGet(Planned, out slot) && tile == slot.Stand)
            {
                Doing = Planned;
                Planned = RoomActivity.None;
                return true;
            }

            Planned = RoomActivity.None;
            return false;
        }
    }
}
