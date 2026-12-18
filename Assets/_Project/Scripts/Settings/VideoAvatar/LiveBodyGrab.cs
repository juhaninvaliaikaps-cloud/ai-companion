using UnityEngine;

namespace AICompanion.Settings
{
    /// <summary>Happi frontal pose. Coordinates in the 416 by 1512 painting, y down.</summary>
    public sealed class LiveBodyGrab
    {
        public const float Width = 416f, Height = 1512f;
        public int Side { get; private set; }
        public Vector2 Palm { get; private set; }
        public Vector2 Elbow { get; private set; }
        public float Grip { get; private set; }
        public bool Held { get; private set; }
        public bool Head { get; private set; }
        public Vector2 Pointer { get; private set; }
        Vector2 _start, _goal, _velocity;
        float _scale, _gripSpeed;

        public bool Begin(Rect rect, Vector2 screen, bool headEnabled, bool armsEnabled)
        {
            if (!rect.Contains(screen)) return false;
            float x = Width * (screen.x - rect.x) / rect.width;
            float y = Height * (rect.yMax - screen.y) / rect.height;
            bool head = headEnabled && y <= 267f;
            int side = x < Width / 2 ? -1 : 1;
            if (!head && (!armsEnabled || y < 708f || y > 852f || Mathf.Abs(x - 208f) < 112f))
                return false;

            Head = head;
            Held = true;
            Pointer = _start = screen;
            _scale = Height / rect.height;
            if (!head)
            {
                if (Side != side)
                {
                    Palm = Rest;
                    _velocity = default;
                    Grip = _gripSpeed = 0f;
                }
                Side = side;
                _goal = Palm;
            }
            return true;
        }

        static readonly Vector2 Rest = new Vector2(151f, 786f);
        public void Move(Vector2 screen, bool held)
        {
            Pointer = screen;
            Held = held;
            if (!Head)
            {
                var delta = (screen - _start) * _scale;
                _goal = Rest + new Vector2(Side * delta.x, -delta.y);
            }
        }

        public void Tick(float dt)
        {
            if (Side == 0) return;
            bool active = Held && !Head;
            Grip = Mathf.SmoothDamp(Grip, active ? 1f : 0f, ref _gripSpeed, .1f, 20f, dt);
            var shoulder = new Vector2(106f, 338f);
            var goal = active ? _goal : Rest;
            goal = shoulder + Vector2.ClampMagnitude(goal - shoulder, 454f);
            Palm = Vector2.SmoothDamp(Palm, goal, ref _velocity, active ? .06f : .12f, 3600f, dt);
            Elbow = Vector2.Lerp(new Vector2(111f, 543f), Solve(Palm - shoulder) + shoulder, Grip);
            if (!active && Grip < .002f && (Palm - Rest).sqrMagnitude < 1f)
                Side = 0;
        }

        // JUH-316 hand.js, mirrored into the positive half of the canvas.
        // Project a two-link arm with a depth component and a continuous outward elbow pole.
        static Vector2 Solve(Vector2 span)
        {
            const float scale = 1.6f, upper = 133f, lower = 152f;
            span /= scale;
            float r = span.magnitude;
            float z = Mathf.Max(Root(116f, r), Mathf.Min(136f, Root(272f, r) * .58f)
                * (1f - Ease(r, 268f, 283.8f)));
            float distance = Mathf.Sqrt(r * r + z * z);
            var axis = span / distance;
            float mid = (upper * upper - lower * lower + distance * distance) / (2f * distance);
            float lateral = .7f + .26f * Ease(axis.y, .25f, .96f) - 1.75f * axis.x * Ease(axis.y, -.12f, .52f);
            lateral = Mathf.Lerp(lateral, 2.3f, Ease(Mathf.Abs(axis.y), .12f, .52f)
                * (1f - Ease(r, 158f, 264f)) * (1f - Ease(axis.x, .01f, .42f)));
            var pole = new Vector2(lateral, 1f).normalized;
            pole -= axis * (Vector2.Dot(pole, axis) / (1f + z / distance));
            return scale * (mid * axis + Root(upper, mid) * pole);
        }

        static float Root(float length, float x) => Mathf.Sqrt(Mathf.Max(0f, length * length - x * x));
        static float Ease(float x, float a, float b) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));
    }
}
