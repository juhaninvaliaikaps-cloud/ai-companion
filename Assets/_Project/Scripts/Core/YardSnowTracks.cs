using System;
using UnityEngine;

namespace AICompanion.Core
{
    /// <summary>
    /// JUH-298: the yard's 16x9 movement grid. It uses the same logical grid as the cabin room,
    /// but the yard picture has no visible lines. Only the snow floor below the buildings is
    /// walkable, so the track map can never paint over the cabin, trees or lake.
    /// </summary>
    public sealed class YardGrid
    {
        public const int Columns = 16;
        public const int Rows = 9;

        // The approved yard art is painted over this normalized floor rectangle. The separate
        // clean-snow layer can replace the rectangle later without changing the grid.
        public const float FloorLeft = 0.02f;
        public const float FloorTop = 0.52f;
        public const float FloorRight = 0.98f;
        public const float FloorBottom = 0.95f;

        public readonly RoomLayout Layout;

        public YardGrid()
        {
            Layout = new RoomLayout(Columns, Rows, FloorLeft, FloorTop, FloorRight, FloorBottom,
                0.5f, 0f, 0.5f, 0.2f, new RoomTile(8, 8), new RoomTile(8, 8));
        }

        public bool TryTileAt(Vector2 point, out RoomTile tile)
        {
            return Layout.TryTileAt(point, out tile);
        }

        public bool IsWalkable(RoomTile tile)
        {
            return Layout.IsFree(tile);
        }

        public Vector2 FeetOf(float x, float y)
        {
            return Layout.FeetOf(x, y);
        }

        public Vector2 PointOf(RoomTile tile)
        {
            return Layout.PointOf(tile);
        }
    }

    /// <summary>
    /// JUH-298: the trampled-snow map for one visit to the yard. It is plain C# so the placement
    /// of a step and its bounds are testable; the view only uploads the map to a texture. The map
    /// is reset when the yard is entered, because tracks are not saved yet.
    /// </summary>
    public sealed class YardSnowTracks
    {
        public const int MapWidth = 256;
        public const int MapHeight = 144;

        readonly YardGrid _grid;
        readonly float[] _tracks = new float[MapWidth * MapHeight];
        readonly bool[] _walkable = new bool[MapWidth * MapHeight];

        public YardSnowTracks(YardGrid grid)
        {
            _grid = grid ?? throw new ArgumentNullException(nameof(grid));
            BuildWalkableMask();
        }

        public bool Dirty { get; private set; }
        public bool HasTracks { get; private set; }

        public void Clear()
        {
            Array.Clear(_tracks, 0, _tracks.Length);
            Dirty = true;
            HasTracks = false;
        }

        /// <summary>
        /// Marks one boot print at a normalized picture point. Returns false when the point is
        /// off the snow floor; a point on the cabin, trees or lake is never marked.
        /// </summary>
        public bool Mark(Vector2 point, RoomFacing facing, bool leftFoot)
        {
            RoomTile tile;
            if (!_grid.TryTileAt(point, out tile) || !_grid.IsWalkable(tile))
                return false;

            var cx = point.x * MapWidth;
            var cy = point.y * MapHeight;
            var dx = facing == RoomFacing.Right ? 1f : facing == RoomFacing.Left ? -1f : 0f;
            var dy = facing == RoomFacing.Up ? -1f : facing == RoomFacing.Down ? 1f : 0f;
            if (dx == 0f && dy == 0f)
                dy = 1f;

            // One boot per step, alternating feet. The print is short along the walk and
            // narrow across it, with a soft edge.
            var side = leftFoot ? -1f : 1f;
            var px = cx - dy * side * 2.8f + dx * 0.8f;
            var py = cy + dx * side * 2.8f + dy * 0.8f;
            var along = 3.6f;
            var across = 1.7f;
            var marked = false;
            for (var y = Mathf.FloorToInt(py - along); y <= Mathf.CeilToInt(py + along); y++)
            {
                for (var x = Mathf.FloorToInt(px - along); x <= Mathf.CeilToInt(px + along); x++)
                {
                    if (x < 0 || y < 0 || x >= MapWidth || y >= MapHeight)
                        continue;
                    var index = y * MapWidth + x;
                    if (!_walkable[index])
                        continue;
                    var u = (x - px) / (dx != 0f ? along : across);
                    var v = (y - py) / (dy != 0f ? along : across);
                    var distance = Mathf.Sqrt(u * u + v * v);
                    if (distance > 1f)
                        continue;
                    var strength = 0.95f * (1f - distance * distance);
                    if (strength <= _tracks[index])
                        continue;
                    _tracks[index] = strength;
                    marked = true;
                }
            }

            if (marked)
            {
                Dirty = true;
                HasTracks = true;
            }

            return marked;
        }

        /// <summary>Strongest track near a normalized point, for tests and diagnostics.</summary>
        public float StrengthAt(Vector2 point)
        {
            var cx = Mathf.Clamp(Mathf.FloorToInt(point.x * MapWidth), 0, MapWidth - 1);
            var cy = Mathf.Clamp(Mathf.FloorToInt(point.y * MapHeight), 0, MapHeight - 1);
            var best = 0f;
            for (var y = Mathf.Max(0, cy - 4); y <= Mathf.Min(MapHeight - 1, cy + 4); y++)
            {
                for (var x = Mathf.Max(0, cx - 4); x <= Mathf.Min(MapWidth - 1, cx + 4); x++)
                    best = Mathf.Max(best, _tracks[y * MapWidth + x]);
            }

            return best;
        }

        /// <summary>Copies the map into a preallocated pixel buffer; no allocation per frame.</summary>
        public void CopyTo(Color32[] destination)
        {
            if (destination == null || destination.Length < _tracks.Length)
                return;
            for (var i = 0; i < _tracks.Length; i++)
            {
                var alpha = Mathf.Clamp(_tracks[i], 0f, 1f);
                destination[i] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
            }

            Dirty = false;
        }

        void BuildWalkableMask()
        {
            for (var y = 0; y < MapHeight; y++)
            {
                for (var x = 0; x < MapWidth; x++)
                {
                    var point = new Vector2((x + 0.5f) / MapWidth, (y + 0.5f) / MapHeight);
                    RoomTile tile;
                    _walkable[y * MapWidth + x] = _grid.TryTileAt(point, out tile) && _grid.IsWalkable(tile);
                }
            }
        }
    }
}
