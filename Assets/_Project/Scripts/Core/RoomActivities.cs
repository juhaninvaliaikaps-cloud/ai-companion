using System;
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

        /// <summary>
        /// The v2 room's activity spots. JUH-250 phase 4: they come from the v2 catalogue's room slots,
        /// in their order (<see cref="FromCatalog"/>).
        /// </summary>
        public static RoomSlots V2(RoomLayout layout, RoomHobby hobby)
        {
            var catalog = RoomCatalog.V2();
            return FromCatalog(catalog, layout, catalog.RoomFor(hobby), hobby);
        }

        /// <summary>
        /// JUH-250 phase 4: the catalogue's activity spots, in order, for the pieces in this room. A slot
        /// that names a piece is kept only when that piece is in the room (so the hobby piece's own slot
        /// is the one used); a slot with no piece (the window) is always kept. Its pose point is a room
        /// pixel (<c>posePx</c>) or a tile's feet (<c>poseTile</c>).
        /// </summary>
        public static RoomSlots FromCatalog(RoomCatalog catalog, RoomLayout layout, IList<RoomPiece> room, RoomHobby hobby)
        {
            var shape = catalog != null ? catalog.Shape : null;
            var list = new List<RoomSlot>();
            if (shape == null || shape.slots == null || layout == null)
                return new RoomSlots(hobby, list.ToArray());
            var present = new HashSet<string>(StringComparer.Ordinal);
            if (room != null)
            {
                foreach (var piece in room)
                {
                    if (piece != null && !string.IsNullOrEmpty(piece.id))
                        present.Add(piece.id);
                }
            }

            var canvas = catalog.Canvas;
            foreach (var d in shape.slots)
            {
                if (d == null || d.stand == null || d.stand.Length != 2)
                    continue;
                if (!string.IsNullOrEmpty(d.piece) && !present.Contains(d.piece))
                    continue;
                RoomActivity activity;
                RoomFacing facing;
                if (!Enum.TryParse(d.activity, out activity) || !Enum.TryParse(d.facing, out facing))
                    continue;
                Vector2 point;
                if (d.posePx != null && d.posePx.Length == 2)
                    point = new Vector2(d.posePx[0] / canvas.x, d.posePx[1] / canvas.y);
                else if (d.poseTile != null && d.poseTile.Length == 2)
                    point = layout.FeetOf(d.poseTile[0], d.poseTile[1]);
                else
                    continue;
                list.Add(Slot(activity, new RoomTile(d.stand[0], d.stand[1]), facing, point, d.pose, d.piece, d.min, d.max, d.playerSits));
            }

            return new RoomSlots(hobby, list.ToArray());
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
