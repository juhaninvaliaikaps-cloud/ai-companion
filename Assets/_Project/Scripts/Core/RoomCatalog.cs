using System;
using System.Collections.Generic;
using UnityEngine;

namespace AICompanion.Core
{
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
        }

        public readonly RoomPiece[] Pieces;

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

        static RoomPiece At(RoomPiece piece, int[] spot)
        {
            return new RoomPiece
            {
                id = piece.id, file = piece.file, sizePx = piece.sizePx, anchorPx = piece.anchorPx,
                placement = piece.placement, walkable = piece.walkable, variantOf = piece.variantOf,
                defaultAnchorRoomPx = new[] { spot[0], spot[1] }, CanvasPixels = piece.CanvasPixels,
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
