using System;
using UnityEngine;

namespace AICompanion.Core
{
    /// <summary>
    /// JUH-298: one visit's trampled-snow map in full-yard normalized coordinates. The map is
    /// independent of the four picture tiles, so a print stays on the same snow point while the
    /// camera moves across a tile seam. Plain C# so the placement and bounds are EditMode-tested.
    /// </summary>
    public sealed class YardSnowTracks
    {
        public const int MapWidth = 256;
        public const int MapHeight = 144;

        readonly Func<Vector2, bool> _isSnow;
        readonly float[] _tracks = new float[MapWidth * MapHeight];
        readonly bool[] _walkable = new bool[MapWidth * MapHeight];

        public YardSnowTracks(Func<Vector2, bool> isSnow)
        {
            _isSnow = isSnow ?? throw new ArgumentNullException(nameof(isSnow));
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
        /// Marks one boot print at a full-yard normalized point. Returns false when the point is
        /// off the snow; a print can never appear on a building, tree or the lake.
        /// </summary>
        public bool Mark(Vector2 point, RoomFacing facing, bool leftFoot)
        {
            if (!_isSnow(point))
                return false;

            var cx = point.x * MapWidth;
            var cy = point.y * MapHeight;
            var dx = facing == RoomFacing.Right ? 1f : facing == RoomFacing.Left ? -1f : 0f;
            var dy = facing == RoomFacing.Up ? -1f : facing == RoomFacing.Down ? 1f : 0f;
            if (dx == 0f && dy == 0f)
                dy = 1f;

            // One short print along the walk and narrow across it, with a soft edge.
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

        /// <summary>Copies the map into a preallocated buffer; no allocation per frame.</summary>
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
                    _walkable[y * MapWidth + x] = _isSnow(point);
                }
            }
        }
    }

    /// <summary>
    /// Turns a stream of <see cref="YardWalk.Feet"/> points into evenly spaced prints. It is
    /// normalized full-map distance, so camera movement and tile seams cannot change spacing.
    /// </summary>
    public sealed class YardFootprintStepper
    {
        public const float StepDistance = 0.01f;

        readonly YardSnowTracks _tracks;
        Vector2 _last;
        bool _hasLast;
        float _carry;
        bool _left = true;

        public YardFootprintStepper(YardSnowTracks tracks)
        {
            _tracks = tracks ?? throw new ArgumentNullException(nameof(tracks));
        }

        public int Steps { get; private set; }

        public void Reset(Vector2 feet)
        {
            _last = feet;
            _hasLast = true;
            _carry = 0f;
            _left = true;
            Steps = 0;
        }

        public bool Observe(Vector2 feet, RoomFacing facing)
        {
            if (!_hasLast)
            {
                Reset(feet);
                return false;
            }

            var distance = Vector2.Distance(_last, feet);
            if (distance <= 0.00001f)
            {
                _last = feet;
                return false;
            }

            var from = _last;
            var remaining = distance;
            var changed = false;
            while (_carry + remaining >= StepDistance)
            {
                var travel = StepDistance - _carry;
                var t = travel / remaining;
                from = Vector2.Lerp(from, feet, t);
                if (_tracks.Mark(from, facing, _left))
                {
                    Steps++;
                    changed = true;
                }
                _left = !_left;
                _carry = 0f;
                remaining -= travel;
            }

            _carry += remaining;
            _last = feet;
            return changed;
        }
    }
}
