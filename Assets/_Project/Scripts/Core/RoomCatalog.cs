using System;
using System.Collections.Generic;
using UnityEngine;

namespace AICompanion.Core
{
    /// <summary>JUH-250 phase 4: a rectangle in room pixels (a wall) or tiles (a block of furniture).</summary>
    [Serializable]
    public sealed class RoomBlock
    {
        public int x;
        public int y;
        public int w;
        public int h;
        public string note;
    }

    /// <summary>
    /// JUH-250 phase 4: one allowed spot for a piece (Jussi, 2026-11-29: a few allowed spots per
    /// piece, no free placement). "default" uses the piece's <c>defaultAnchorRoomPx</c>; another spot
    /// gives its own anchor. A surface spot names the piece it stands <c>on</c>.
    /// </summary>
    [Serializable]
    public sealed class RoomSpot
    {
        public string id;
        public int[] anchorRoomPx;
        public RoomBlock[] blocks;
        public string on;
        public string label;
    }

    /// <summary>JUH-250 phase 4: an activity spot in the catalogue (what <see cref="RoomSlots"/> is built from).</summary>
    [Serializable]
    public sealed class RoomSlotData
    {
        public string activity;
        public string piece;
        public int[] stand;
        public string facing;
        public string pose;
        public float min;
        public float max;
        public bool playerSits;
        public int[] posePx;
        public int[] poseTile;
    }

    /// <summary>JUH-250 phase 4: the room itself in the catalogue: its grid, floor, window, doors, low walls, fixed blocks and activity spots, in order.</summary>
    [Serializable]
    public sealed class RoomShape
    {
        public int[] grid;
        public RoomBlock floorPx;
        public RoomBlock windowPx;
        public int[] herEntry;
        public int[] playerEntry;
        public RoomBlock[] walls;
        public RoomBlock[] blocks;
        public RoomSlotData[] slots;

        public bool Valid => grid != null && grid.Length == 2 && floorPx != null && windowPx != null
            && herEntry != null && herEntry.Length == 2 && playerEntry != null && playerEntry.Length == 2;
    }

    /// <summary>One furniture picture from the art catalogue (JUH-225's room_catalog.art.json).</summary>
    [Serializable]
    public sealed class RoomPiece
    {
        public string id;
        public string file;
        public int[] sizePx;
        public int[] anchorPx;
        public string placement;
        public bool walkable;
        public string variantOf;
        public int[] defaultAnchorRoomPx;

        /// <summary>JUH-250 phase 4: the spots this piece may stand on (the first is "default").</summary>
        public RoomSpot[] spots;

        /// <summary>JUH-250 phase 4: the name on its catalogue card, and whether it's a gift he can give her.</summary>
        public string label;
        public bool gift;

        /// <summary>
        /// JUH-250 phase 4: how a gift is spoken of, so a new gift is data only. <c>giftName</c> with "the"
        /// ("the plant"), <c>giftPhrase</c> with "a" ("a small potted plant"), <c>giftPlural</c> for "they"
        /// (flowers), and <c>giftWords</c>, the words that name it in her character sheet (<see cref="GiftLikes"/>).
        /// The picture is <c>file</c>, like any piece.
        /// </summary>
        public string giftName;
        public string giftPhrase;
        public bool giftPlural;
        public string[] giftWords;

        /// <summary>The spot it stands on now (the room view's placement); "default" unless placed elsewhere.</summary>
        [NonSerialized] public string Spot = RoomCatalog.DefaultSpot;
        [NonSerialized] internal Vector2 CanvasPixels = new Vector2(RoomCatalog.RoomPixels, RoomCatalog.RoomPixels);

        public bool IsVariant => !string.IsNullOrEmpty(variantOf);
        public bool HasDefaultSpot => defaultAnchorRoomPx != null && defaultAnchorRoomPx.Length == 2;
        public bool OnWall => placement == "wall";
        public bool OnSurface => placement == "surface";

        /// <summary>The Resources path without the extension, e.g. "HerRoom/furniture/room_bed".</summary>
        public string ResourcePath
        {
            get
            {
                var path = file ?? string.Empty;
                if (path.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                    path = path.Substring(0, path.Length - 4);
                return "HerRoom/" + path;
            }
        }
    }

    /// <summary>
    /// JUH-229: the furniture data from ChatGPT's art pack. Pixel positions are on the 1024 px room
    /// shell, y down; a floor piece's anchor is where it touches the floor at the front. The view
    /// places each picture with <see cref="RectOf"/> and draws it back to front by <see cref="DepthOf"/>.
    /// </summary>
    public sealed class RoomCatalog
    {
        public const float RoomPixels = 1024f;

        /// <summary>Rugs lie under everything; wall pieces hang behind everything on the floor.</summary>
        public const float RugDepth = -1f;
        public const float WallDepth = -0.5f;

        [Serializable]
        sealed class Data
        {
            public RoomPiece[] furniture;
            public int[] artworkSizePx;
            public RoomShape room;
        }

        public readonly RoomPiece[] Pieces;

        /// <summary>JUH-250 phase 4: the room's grid, floor, walls and activity spots (v2), or null in an older catalogue.</summary>
        public RoomShape Shape { get; private set; }

        /// <summary>The picture's size in pixels (the v2 shell is 1494 × 1052).</summary>
        public Vector2 Canvas { get; private set; } = new Vector2(RoomPixels, RoomPixels);

        public const string DefaultSpot = "default";

        RoomCatalog(RoomPiece[] pieces)
        {
            Pieces = pieces ?? new RoomPiece[0];
        }

        public static RoomCatalog Parse(string json)
        {
            if (string.IsNullOrEmpty(json))
                return new RoomCatalog(null);
            try
            {
                var data = JsonUtility.FromJson<Data>(json);
                var catalog = new RoomCatalog(data != null ? data.furniture : null);
                var size = data?.artworkSizePx;
                var canvas = size != null && size.Length == 2 && size[0] > 0 && size[1] > 0
                    ? new Vector2(size[0], size[1])
                    : new Vector2(RoomPixels, RoomPixels);
                foreach (var piece in catalog.Pieces)
                    if (piece != null)
                        piece.CanvasPixels = canvas;
                catalog.Canvas = canvas;
                catalog.Shape = data != null && data.room != null && data.room.Valid ? data.room : null;
                return catalog;
            }
            catch (ArgumentException)
            {
                return new RoomCatalog(null);
            }
        }

        /// <summary>The pieces of the default room: each with its own spot, no alternates (the open wardrobe, the shared bed).</summary>
        public List<RoomPiece> DefaultRoom()
        {
            var list = new List<RoomPiece>();
            foreach (var piece in Pieces)
            {
                if (piece != null && piece.HasDefaultSpot && !piece.IsVariant && Valid(piece))
                    list.Add(piece);
            }

            return list;
        }

        public const string PianoId = "room_hobby_piano";
        public const string BenchId = "room_piano_bench";

        public const string WardrobeId = "room_wardrobe";
        public const string WardrobeOpenId = "room_wardrobe_open";
        public const string SquatRackId = "room_hobby_squat_rack";
        public const string SquatRackEmptyId = "room_hobby_squat_rack_empty";

        /// <summary>
        /// The picture a piece swaps to while she uses it, or empty: the open wardrobe while she is
        /// at it, and (JUH-252) the empty squat rack while her squat pose is drawn, because the pose
        /// frames already hold the bar.
        /// </summary>
        public static string InUseVariant(string pieceId)
        {
            switch (pieceId)
            {
                case WardrobeId:
                    return WardrobeOpenId;
                case SquatRackId:
                    return SquatRackEmptyId;
                default:
                    return string.Empty;
            }
        }

        /// <summary>The piece with this id, or null.</summary>
        public RoomPiece Find(string id)
        {
            foreach (var piece in Pieces)
            {
                if (piece != null && piece.id == id)
                    return piece;
            }

            return null;
        }

        /// <summary>
        /// JUH-237: the room with her hobby. Her hobby piece takes the piano's spot (only the piano
        /// has a spot in the catalogue), and the bench is only there with the piano. A missing
        /// or broken hobby picture leaves the piano.
        /// </summary>
        public List<RoomPiece> RoomFor(RoomHobby hobby)
        {
            var room = DefaultRoom();
            if (hobby == RoomHobby.Piano)
                return room;
            var piano = room.FindIndex(p => p.id == PianoId);
            var piece = Find(RoomHobbies.PieceId(hobby));
            if (piano < 0 || piece == null || !Valid(piece))
                return room;
            room[piano] = At(piece, room[piano].defaultAnchorRoomPx);
            room.RemoveAll(p => p.id == BenchId);
            return room;
        }

        /// <summary>An alternate picture (the open wardrobe) on the spot of the piece it replaces.</summary>
        public RoomPiece VariantAt(string variantId, RoomPiece placed)
        {
            var variant = Find(variantId);
            if (variant == null || placed == null || !placed.HasDefaultSpot || !Valid(variant))
                return null;
            return At(variant, placed.defaultAnchorRoomPx);
        }

        /// <summary>JUH-250 phase 4: the spot a piece stands on now (its <see cref="RoomPiece.Spot"/>), else its first, or null.</summary>
        public static RoomSpot SpotOf(RoomPiece piece)
        {
            if (piece == null || piece.spots == null || piece.spots.Length == 0)
                return null;
            foreach (var spot in piece.spots)
            {
                if (spot != null && spot.id == piece.Spot)
                    return spot;
            }

            return piece.spots[0];
        }

        /// <summary>JUH-250 phase 4: one of a piece's allowed spots by id, or null (there's no free placement).</summary>
        public RoomSpot FindSpot(string pieceId, string spotId)
        {
            var piece = Find(pieceId);
            if (piece == null || piece.spots == null)
                return null;
            foreach (var spot in piece.spots)
            {
                if (spot != null && spot.id == spotId)
                    return spot;
            }

            return null;
        }

        /// <summary>
        /// JUH-250 phase 4: a piece placed at one of its allowed spots, ready to draw; null when that
        /// isn't one of its spots or the spot has no position.
        /// </summary>
        public RoomPiece PlaceAt(string pieceId, string spotId)
        {
            var piece = Find(pieceId);
            var spot = FindSpot(pieceId, spotId);
            if (piece == null || spot == null || !Valid(piece))
                return null;
            var anchor = spot.anchorRoomPx != null && spot.anchorRoomPx.Length == 2 ? spot.anchorRoomPx
                : spot.id == DefaultSpot ? piece.defaultAnchorRoomPx : null;
            if (anchor == null || anchor.Length != 2)
                return null;
            var placed = At(piece, anchor);
            placed.Spot = spot.id;
            return placed;
        }

        static RoomCatalog _v2;

        /// <summary>JUH-250 phase 4: the bundled v2 catalogue (Resources/HerRoom/v2/room_catalog.json), read once.</summary>
        public static RoomCatalog V2()
        {
            if (_v2 == null)
            {
                var asset = Resources.Load<TextAsset>("HerRoom/v2/room_catalog");
                _v2 = Parse(asset != null ? asset.text : null);
            }

            return _v2;
        }

        static RoomPiece At(RoomPiece piece, int[] spot)
        {
            return new RoomPiece
            {
                id = piece.id, file = piece.file, sizePx = piece.sizePx, anchorPx = piece.anchorPx,
                placement = piece.placement, walkable = piece.walkable, variantOf = piece.variantOf,
                defaultAnchorRoomPx = new[] { spot[0], spot[1] }, CanvasPixels = piece.CanvasPixels, spots = piece.spots, label = piece.label, gift = piece.gift, giftName = piece.giftName, giftPhrase = piece.giftPhrase, giftPlural = piece.giftPlural, giftWords = piece.giftWords,
            };
        }

        /// <summary>
        /// JUH-237: the piece a click at this room point (fraction, y down) means: the frontmost
        /// floor or surface piece whose picture contains it. Rugs and wall pieces are never
        /// picked, so a click on them walks there. Empty when nothing is there.
        /// </summary>
        public static string PieceAt(IList<RoomPiece> room, Vector2 point)
        {
            string best = string.Empty;
            var bestDepth = float.NegativeInfinity;
            if (room == null)
                return best;
            foreach (var piece in room)
            {
                if (piece == null || !piece.HasDefaultSpot || piece.walkable || piece.OnWall)
                    continue;
                if (!RectOf(piece).Contains(point))
                    continue;
                var depth = DepthOf(piece, room);
                if (depth > bestDepth)
                {
                    bestDepth = depth;
                    best = piece.id;
                }
            }

            return best;
        }

        static bool Valid(RoomPiece piece)
        {
            return piece.sizePx != null && piece.sizePx.Length == 2 && piece.anchorPx != null && piece.anchorPx.Length == 2
                && piece.sizePx[0] > 0 && piece.sizePx[1] > 0 && !string.IsNullOrEmpty(piece.file);
        }

        /// <summary>The picture's rectangle in room fractions: x, y (top), width, height; y down.</summary>
        public static Rect RectOf(RoomPiece piece)
        {
            var left = piece.defaultAnchorRoomPx[0] - piece.anchorPx[0];
            var top = piece.defaultAnchorRoomPx[1] - piece.anchorPx[1];
            var canvas = piece.CanvasPixels;
            return new Rect(left / canvas.x, top / canvas.y, piece.sizePx[0] / canvas.x, piece.sizePx[1] / canvas.y);
        }

        /// <summary>
        /// How far forward the piece stands (room fraction, y down): the y of its floor contact.
        /// A character whose feet are lower on the floor is drawn over it. A surface piece (a pot on
        /// the wardrobe) takes the depth of the piece it stands on, just in front of it.
        /// </summary>
        public static float DepthOf(RoomPiece piece, IList<RoomPiece> room)
        {
            if (piece.walkable && !piece.OnWall)
                return RugDepth;
            if (piece.OnWall)
                return WallDepth;
            var own = piece.defaultAnchorRoomPx[1] / piece.CanvasPixels.y;
            if (!piece.OnSurface || room == null)
                return own;

            var x = piece.defaultAnchorRoomPx[0] / piece.CanvasPixels.x;
            foreach (var under in room)
            {
                if (under == piece || under.OnSurface || under.OnWall || under.walkable)
                    continue;
                var rect = RectOf(under);
                if (x >= rect.xMin && x <= rect.xMax && own >= rect.yMin && own <= rect.yMax)
                    return under.defaultAnchorRoomPx[1] / under.CanvasPixels.y + 0.0001f;
            }

            return own;
        }
    }
}
