using System;
using UnityEngine;

namespace AICompanion.Core
{
    /// <summary>Movement and camera for the Lapland cabin's four registered yard tiles.
    /// Map points use the pack's top-left, normalized coordinates, independent of lighting.</summary>
    public sealed class YardWalk
    {
        public const int TileWidth = 1152;
        public const int TileHeight = 864;
        public const float CameraHeight = 0.5f;

        // Collision is authored against the original 1152 × 864 yard picture. Only the
        // traversable snow is open. Major obstacles are conservative at a figure's feet.
        static readonly Vector2[] Snow = Polygon(
            20, 415, 102, 390, 181, 373, 252, 348, 301, 326, 390, 304, 480, 272,
            548, 245, 630, 248, 712, 278, 833, 339, 949, 374, 1082, 403, 1128, 491,
            1128, 822, 1060, 847, 92, 847, 20, 803);

        static readonly Vector2[][] Obstacles = {
            Polygon(201, 467, 296, 387, 495, 454, 509, 560, 431, 610, 374, 665, 284, 609, 207, 555),
            Polygon(540, 824, 630, 749, 633, 724, 673, 724, 673, 748, 760, 799, 780, 864, 530, 864),
            Polygon(825, 567, 850, 516, 920, 455, 1031, 508, 1045, 600, 965, 651, 847, 649),
            Polygon(26, 424, 123, 388, 181, 410, 183, 516, 141, 588, 103, 661, 146, 745, 59, 828, 20, 808),
            Polygon(186, 584, 209, 587, 228, 617, 210, 649, 166, 641, 155, 612),
            // The cleared snow below the sauna is open. Block the visible bush
            // to its west, where its base meets the path's bend.
            Polygon(185, 660, 208, 643, 236, 642, 255, 652, 268, 673, 258, 695, 231, 705, 203, 699, 186, 680),
            Polygon(179, 709, 225, 710, 244, 750, 220, 765, 174, 754),
            Polygon(225, 751, 286, 746, 323, 794, 287, 821, 226, 805),
            Polygon(331, 778, 372, 763, 420, 794, 428, 836, 348, 845),
            Polygon(796, 383, 817, 378, 841, 405, 829, 429, 800, 432, 787, 408),
            Polygon(1001, 372, 1037, 365, 1061, 396, 1039, 427, 1000, 425),
            Polygon(1040, 676, 1128, 615, 1152, 652, 1152, 864, 1000, 864, 960, 818, 1009, 772),
            Polygon(858, 829, 899, 823, 950, 846, 954, 864, 846, 864),
        };

        readonly RoomLayout _layout;
        readonly RoomWalker _walker;
        string _pendingDoor;
        float _strideTiles;
        const float FrameRounding = 0.0001f;

        public YardWalk()
        {
            _layout = CreateLayout();
            _walker = new RoomWalker(_layout, _layout.PlayerEntry) { Speed = 4f };
        }

        public Vector2 Feet => _layout.FeetOf(_walker.X, _walker.Y);
        public bool Walking => _walker.Walking;
        public RoomFacing Facing => _walker.Facing;
        public int GaitFrame => Mathf.FloorToInt(_strideTiles * 2f + 1f + FrameRounding) % 4;
        public bool FootPlanted { get; private set; }

        /// <summary>JUH-298: whether a full-yard normalized point is walkable snow.</summary>
        public bool IsSnow(Vector2 point)
        {
            RoomTile tile;
            return _layout.TryTileAt(point, out tile) && _layout.IsFree(tile);
        }

        public static string TilePath(string picture, string corner)
        {
            const string root = "HerRoom/places/";
            return picture != null && picture.StartsWith(root, StringComparison.Ordinal)
                ? root + "YardTiles/" + picture.Substring(root.Length) + "_" + corner
                : string.Empty;
        }

        public void Enter(string doorId)
        {
            _pendingDoor = null;
            _strideTiles = 0f;
            FootPlanted = false;
            var target = _layout.NearestFree(Approach(doorId, new Vector2(0.55f, 0.75f)));
            _walker.Place(target, doorId == "dressing-door" ? RoomFacing.Down : RoomFacing.Up);
        }

        public bool Step(RoomFacing facing)
        {
            if (_walker.Walking)
                return false;
            _pendingDoor = null;
            return _walker.Step(facing);
        }

        public void WalkTo(Vector2 point)
        {
            _pendingDoor = null;
            RoomTile target;
            if (_layout.TryTileAt(point, out target))
                _walker.WalkTo(target);
        }

        public void WalkToDoor(string doorId, Rect spot)
        {
            var target = _layout.NearestFree(Approach(doorId, HomeSpots.StandInside(spot)));
            _pendingDoor = _walker.WalkTo(target) == target ? doorId : null;
        }

        /// <summary>Returns the door once, after reaching its approach tile.</summary>
        public string Tick(float delta)
        {
            var walking = _walker.Tick(delta, out var moved);
            // The four walk drawings plant on frames 0 and 2. At the
            // yard's 4 tiles/s, one tile of travel advances two frames.
            var before = Mathf.FloorToInt(_strideTiles + 0.5f + FrameRounding);
            _strideTiles += moved;
            FootPlanted = Mathf.FloorToInt(_strideTiles + 0.5f + FrameRounding) > before;
            _strideTiles %= 2f;
            if (walking)
                return null;
            var door = _pendingDoor;
            _pendingDoor = null;
            return door;
        }

        public static Rect Camera(Vector2 feet, float aspect)
        {
            var width = Mathf.Clamp(CameraHeight * aspect * TileHeight / TileWidth, 0.01f, 1f);
            return new Rect(Mathf.Clamp(feet.x - width * 0.5f, 0f, 1f - width),
                Mathf.Clamp(feet.y - CameraHeight * 0.5f, 0f, 1f - CameraHeight), width, CameraHeight);
        }

        public static Vector2 ToMap(Rect camera, Vector2 viewPoint) =>
            camera.min + Vector2.Scale(viewPoint, camera.size);

        public static Vector2 ToView(Rect camera, Vector2 mapPoint) =>
            new Vector2((mapPoint.x - camera.xMin) / camera.width, (mapPoint.y - camera.yMin) / camera.height);

        static Vector2 Approach(string doorId, Vector2 fallback)
        {
            if (doorId == "cabin-door")
                return new Vector2(651f / TileWidth, 704f / TileHeight);
            if (doorId == "dressing-door")
                return new Vector2(267f / TileWidth, 606f / TileHeight);
            return fallback;
        }

        static RoomLayout CreateLayout()
        {
            var layout = new RoomLayout(48, 36, 0, 0, 1, 1, 0, 0, 0, 0,
                new RoomTile(27, 29), new RoomTile(27, 29));
            for (var y = 0; y < layout.Rows; y++)
            for (var x = 0; x < layout.Columns; x++)
            {
                var feet = layout.FeetOf(x, y);
                var point = new Vector2(feet.x * TileWidth, feet.y * TileHeight);
                if (!Contains(Snow, point) || IsObstacle(point))
                    layout.Block(x, y, 1, 1);
            }
            return layout;
        }

        static bool IsObstacle(Vector2 point)
        {
            foreach (var obstacle in Obstacles)
                if (Contains(obstacle, point))
                    return true;
            return false;
        }

        static Vector2[] Polygon(params int[] coords)
        {
            var result = new Vector2[coords.Length / 2];
            for (var i = 0; i < result.Length; i++)
                result[i] = new Vector2(coords[2 * i], coords[2 * i + 1]);
            return result;
        }

        static bool Contains(Vector2[] polygon, Vector2 point)
        {
            var inside = false;
            for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
            {
                var a = polygon[i];
                var b = polygon[j];
                if ((a.y > point.y) != (b.y > point.y)
                    && point.x < (b.x - a.x) * (point.y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside;
        }
    }
}
