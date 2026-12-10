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
        // Square texels in the 2304 x 1728 world. A boot is about 20 world pixels long.
        public const int MapWidth = 768;
        public const int MapHeight = 576;

        readonly Func<Vector2, bool> _isSnow;
        readonly byte[] _tracks = new byte[MapWidth * MapHeight];

        public YardSnowTracks(Func<Vector2, bool> isSnow)
        {
            _isSnow = isSnow ?? throw new ArgumentNullException(nameof(isSnow));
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

            var forward = facing switch
            {
                RoomFacing.Up => Vector2.down,
                RoomFacing.Left => Vector2.left,
                RoomFacing.Right => Vector2.right,
                _ => Vector2.up,
            };
            var right = new Vector2(forward.y, -forward.x);
            var side = leftFoot ? -1f : 1f;
            var center = new Vector2(point.x * MapWidth, point.y * MapHeight)
                + right * (side * 1.78f) - forward * 0.65f;
            var soleForward = (forward + right * (side * 0.11f)).normalized;
            var soleAcross = new Vector2(soleForward.y, -soleForward.x);

            const float radius = 4.5f;
            var left = Mathf.Max(0, Mathf.FloorToInt(center.x - radius));
            var top = Mathf.Max(0, Mathf.FloorToInt(center.y - radius));
            var rightEdge = Mathf.Min(MapWidth - 1, Mathf.CeilToInt(center.x + radius));
            var bottom = Mathf.Min(MapHeight - 1, Mathf.CeilToInt(center.y + radius));
            var marked = false;
            for (var y = top; y <= bottom; y++)
            {
                for (var x = left; x <= rightEdge; x++)
                {
                    var texel = new Vector2(x + 0.5f, y + 0.5f);
                    var offset = texel - center;
                    var across = Vector2.Dot(offset, soleAcross);
                    var along = Vector2.Dot(offset, soleForward);
                    var toe = SoleDepth(across, along - 1.29f, 1.42f, 2.02f) * 0.83f;
                    var heel = SoleDepth(across + side * 0.13f, along + 1.95f, 1.10f, 1.19f) * 0.91f;
                    var arch = SoleDepth(across + side * 0.32f, along + 0.43f, 0.87f, 1.35f) * 0.30f;
                    var depth = (byte)Mathf.RoundToInt(Mathf.Max(toe, Mathf.Max(heel, arch)) * 255f);
                    var index = y * MapWidth + x;
                    if (depth <= _tracks[index] || !_isSnow(new Vector2(texel.x / MapWidth, texel.y / MapHeight)))
                        continue;
                    _tracks[index] = depth;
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

        static float SoleDepth(float across, float along, float width, float length)
        {
            var u = across / width;
            var v = along / length;
            var distance = u * u + v * v;
            return 1f - Mathf.SmoothStep(0f, 1f, (distance - 0.38f) / 0.79f);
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
                    best = Mathf.Max(best, _tracks[y * MapWidth + x] / 255f);
            }

            return best;
        }

        /// <summary>Copies the map into a preallocated buffer; no allocation per frame.</summary>
        public void CopyTo(byte[] destination)
        {
            if (destination == null || destination.Length < _tracks.Length)
                return;
            Array.Copy(_tracks, destination, _tracks.Length);
            Dirty = false;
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

            var offset = feet - _last;
            offset.y *= (float)YardSnowTracks.MapHeight / YardSnowTracks.MapWidth;
            var distance = offset.magnitude;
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
