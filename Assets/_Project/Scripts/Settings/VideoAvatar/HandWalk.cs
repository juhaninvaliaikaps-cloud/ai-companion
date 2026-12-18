using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using UnityEngine;

namespace AICompanion.Settings
{
    /// <summary>Maps the desktop pointer into the preview's y-down, 960-unit stage.</summary>
    public sealed class HandWalk
    {
        public const int Width = 736, Height = 960;
        // Match the source painting's hairline and soles to the full-body rig.
        const float BodyHeight = 916f, Top = 10f;
        public int Part { get; private set; }
        public Vector2 Goal { get; private set; }
        public float Scale { get; private set; }
        Vector2 _offset;

        public static Rect Stage(Rect body)
        {
            float scale = body.height / BodyHeight;
            float width = scale * Width;
            float y = body.yMax + (36f - Top) * scale - Height * scale;
            return new Rect(body.center.x - width * .5f, y, width, Height * scale);
        }

        Vector2 Local(Rect body, Vector2 screen) =>
            new Vector2(screen.x - body.center.x, body.yMax - screen.y) / Scale - new Vector2(0, Top);

        public void Start(Rect body, Vector2 screen, int part, Vector2 hand)
        {
            Scale = body.height / BodyHeight;
            Part = part;
            Goal = hand;
            _offset = hand - Local(body, screen);
        }

        public void Move(Rect body, Vector2 screen, bool held)
        {
            Goal = Local(body, screen) + _offset;
            if (!held) Part = 0;
        }

        // A closing step consumes half a stride. Slow the request before the
        // work-area boundary so the trailing foot can come alongside.
        public float LimitedX(Rect body, int windowX, int left, int right)
        {
            if (Part == 2) return Goal.x;
            float room = Goal.x < 0 ? windowX + body.xMin - left : right - windowX - body.xMax;
            return Mathf.Clamp(Goal.x, -Mathf.Max(97, room / Scale), Mathf.Max(97, room / Scale));
        }

        public static int Hit(Vector2 point, Vector2 front, Vector2 back, int direction)
        {
            if ((point - front).sqrMagnitude <= 33 * 33) return direction;
            if ((point - back).sqrMagnitude <= 33 * 33) return -direction;
            if (Mathf.Abs(point.x) < 60 && point.y >= 0 && point.y < 145) return 2;
            return 0;
        }

        public bool Regrab(Rect body, Vector2 screen, float[] pose)
        {
            var front = new Vector2(pose[2], pose[3]);
            var back = new Vector2(pose[4], pose[5]);
            int direction = (int)pose[6];
            int part = Hit(Local(body, screen), front, back, direction);
            if (part == 0) return false;
            Start(body, screen, part, part == 2 ? Vector2.zero : part == direction ? front : back);
            return true;
        }

        // Restrict travel by the body, not the wide transparent gutters around chat.
        public static int Travel(float delta, float scale, Rect body, int windowX, int left, int right)
        {
            int pixels = Mathf.RoundToInt(delta * scale);
            int min = Mathf.Min(0, Mathf.CeilToInt(left - windowX - body.xMin));
            int max = Mathf.Max(0, Mathf.FloorToInt(right - windowX - body.xMax));
            return Mathf.Clamp(pixels, min, max);
        }
    }

    /// <summary>Private binary pipes to the installed local JUH-316 renderer. One frame in flight.</summary>
    internal sealed class WalkRenderer : IDisposable
    {
        readonly Process _process;
        readonly AutoResetEvent _request = new AutoResetEvent(false);
        readonly float[] _input = new float[4];
        readonly byte[] _message = new byte[16];
        readonly byte[] _header = new byte[32];
        readonly float[] _result = new float[8];
        readonly byte[] _pixels = new byte[HandWalk.Width * HandWalk.Height * 4];
        volatile bool _ready, _closed;
        bool _busy;
        public readonly float[] Pose = new float[8];
        public bool Failed => _closed;

        public static WalkRenderer Open(string directory)
        {
            if (!File.Exists(Path.Combine(directory, "walk.cjs")) ||
                !File.Exists(Path.Combine(directory, "Happi-Body.html"))) return null;
            var node = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "nodejs", "node.exe");
            if (!File.Exists(node)) return null;
            return new WalkRenderer(node, directory);
        }

        WalkRenderer(string node, string directory)
        {
            _process = Process.Start(new ProcessStartInfo(node, "walk.cjs")
            {
                WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true
            });
            new Thread(Run) { IsBackground = true, Name = "Happi walk" }.Start();
        }

        public bool Request(HandWalk input, float x, float seconds)
        {
            if (_busy || _closed) return false;
            _input[0] = input.Part;
            _input[1] = x;
            _input[2] = input.Goal.y;
            _input[3] = seconds;
            _busy = true;
            _request.Set();
            return true;
        }

        public bool Receive(Texture2D target)
        {
            if (!_ready) return false;
            Array.Copy(_result, Pose, Pose.Length);
            target.LoadRawTextureData(_pixels);
            target.Apply(false, false);
            _ready = _busy = false;
            return true;
        }

        static void Read(Stream stream, byte[] buffer)
        {
            int offset = 0;
            while (offset < buffer.Length)
            {
                int count = stream.Read(buffer, offset, buffer.Length - offset);
                if (count == 0) throw new EndOfStreamException();
                offset += count;
            }
        }

        void Run()
        {
            try
            {
                var input = _process.StandardInput.BaseStream;
                var output = _process.StandardOutput.BaseStream;
                while (_request.WaitOne() && !_closed)
                {
                    Buffer.BlockCopy(_input, 0, _message, 0, _message.Length);
                    input.Write(_message, 0, _message.Length);
                    input.Flush();
                    Read(output, _header);
                    Read(output, _pixels);
                    Buffer.BlockCopy(_header, 0, _result, 0, _header.Length);
                    _ready = true;
                }
            }
            catch (Exception e)
            {
                if (!_closed) UnityEngine.Debug.LogWarning("Walk renderer stopped: " + e.Message);
                _closed = true;
            }
        }

        public void Dispose()
        {
            _closed = true;
            _request.Set();
            try { if (!_process.HasExited) _process.Kill(); }
            catch (InvalidOperationException) { }
            _process.Dispose();
            _request.Dispose();
        }
    }
}
