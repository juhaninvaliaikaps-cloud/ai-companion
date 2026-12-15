using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using AICompanion.P2lGpu;
using AICompanion.P2lRuntime;

static class Program
{
    static int Main(string[] args)
    {
        var root = args.Length > 0 ? args[0] : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        var library = args.Length > 1 ? args[1] : "/tmp/psd2live-src/runtime/target/release/libp2l_runtime.so";
        var rigPath = Path.Combine(root, "Assets/_Project/Resources/P2l/example.bytes");
        NativeLibrary.SetDllImportResolver(typeof(PSD2Live.Runtime.P2lNative).Assembly, (name, assembly, path) =>
        {
            if (name == "p2l_runtime")
                return NativeLibrary.Load(library);
            return IntPtr.Zero;
        });

        var frame = P2lFrame.Load(File.ReadAllBytes(rigPath));
        try
        {
            Console.WriteLine("canvas {0}x{1} meshes {2} parts {3} pages {4} commands {5}",
                frame.CanvasWidth, frame.CanvasHeight, frame.MeshCount, frame.PartCount, frame.PageCount, frame.CommandCount);
            for (var i = 0; i < frame.PageCount; i++)
                frame.Pages[i].Rgba = DecodePng(frame.Pages[i].Png);
            var angle = frame.ParameterIndex("ParamAngle");
            if (angle != 0)
                throw new InvalidOperationException("ParamAngle index " + angle);
            var worst = 0;
            foreach (var value in new[] { -30f, 0f, 15f, 30f })
            {
                frame.SetParameter(angle, value);
                frame.Evaluate();
                frame.Pull();
                var moved = frame.Meshes[5].Vertices[0];
                foreach (var size in new[] { 64, 160, 256 })
                {
                    var diff = Compare(frame, size);
                    worst = Math.Max(worst, diff);
                    Console.WriteLine("pose {0,5} size {1,3} spinnerX {2,7:0.00} maxChannelDelta {3}", value, size, moved, diff);
                }
            }
            Time("p2l_render 1024", () => RenderNative(frame, 1024));
            Time("p2l_render 1400", () => RenderNative(frame, 1400));
            Time("raster 1024", () => RenderOurs(frame, 1024));
            Time("raster 1400", () => RenderOurs(frame, 1400));
            Time("evaluate+pull x1000", () =>
            {
                for (var i = 0; i < 1000; i++)
                {
                    frame.Evaluate();
                    frame.Pull();
                }
            });
            if (worst > 1)
            {
                Console.Error.WriteLine("pixel check failed, max delta " + worst);
                return 1;
            }
            Console.WriteLine("pixel check passed, max delta " + worst);
            return 0;
        }
        finally
        {
            frame.Free();
        }
    }

    static int Compare(P2lFrame frame, int size)
    {
        var reference = RenderNative(frame, size);
        var ours = RenderOurs(frame, size);
        var worst = 0;
        var count = 0;
        var first = -1;
        for (var i = 0; i < reference.Length; i++)
        {
            var delta = Math.Abs(reference[i] - ours[i]);
            if (delta > worst)
                worst = delta;
            if (delta > 1)
            {
                count++;
                if (first < 0)
                    first = i;
            }
        }
        if (worst > 1 && first >= 0)
        {
            var pixel = first / 4;
            Console.Error.WriteLine("first mismatch pixel {0} ref {1},{2},{3},{4} ours {5},{6},{7},{8} extras {9}",
                pixel, reference[first], reference[first + 1], reference[first + 2], reference[first + 3],
                ours[pixel * 4], ours[pixel * 4 + 1], ours[pixel * 4 + 2], ours[pixel * 4 + 3], count);
        }
        return worst;
    }

    static byte[] RenderNative(P2lFrame frame, int size)
    {
        var rgba = new byte[size * size * 4];
        if (!PSD2Live.Runtime.P2lNative.p2l_render(frame.Handle, rgba, (uint)size, (uint)size, null, 0))
            throw new InvalidOperationException("p2l_render failed");
        return rgba;
    }

    static byte[] RenderOurs(P2lFrame frame, int size)
    {
        var rgba = new byte[size * size * 4];
        P2lRaster.Render(frame, size, size, rgba, false);
        return rgba;
    }

    static void Time(string label, Action action)
    {
        action();
        var samples = new double[5];
        for (var i = 0; i < samples.Length; i++)
        {
            var clock = Stopwatch.StartNew();
            action();
            clock.Stop();
            samples[i] = clock.Elapsed.TotalMilliseconds;
        }
        Array.Sort(samples);
        Console.WriteLine("{0} median {1:0.00} ms (min {2:0.00} max {3:0.00})", label, samples[2], samples[0], samples[4]);
    }

    static byte[] DecodePng(byte[] png)
    {
        var width = ReadInt(png, 16);
        var height = ReadInt(png, 20);
        using (var data = new MemoryStream())
        {
            var at = 8;
            while (at + 8 <= png.Length)
            {
                var length = ReadInt(png, at);
                var kind = Encoding.ASCII.GetString(png, at + 4, 4);
                if (kind == "IDAT")
                    data.Write(png, at + 8, length);
                if (kind == "IEND")
                    break;
                at += 12 + length;
            }
            data.Position = 0;
            using (var zlib = new ZLibStream(data, CompressionMode.Decompress))
            using (var raw = new MemoryStream())
            {
                zlib.CopyTo(raw);
                return Unfilter(raw.ToArray(), width, height);
            }
        }
    }

    static byte[] Unfilter(byte[] raw, int width, int height)
    {
        var stride = width * 4;
        var rgba = new byte[stride * height];
        var row = 0;
        for (var y = 0; y < height; y++)
        {
            var filter = raw[row++];
            var previous = y * stride;
            for (var x = 0; x < stride; x++)
            {
                var value = raw[row++];
                var left = x >= 4 ? rgba[previous + x - 4] : (byte)0;
                var up = y > 0 ? rgba[previous - stride + x] : (byte)0;
                var ul = y > 0 && x >= 4 ? rgba[previous - stride + x - 4] : (byte)0;
                if (filter == 1) value += left;
                else if (filter == 2) value += up;
                else if (filter == 3) value += (byte)((left + up) / 2);
                else if (filter == 4) value += Paeth(left, up, ul);
                rgba[previous + x] = value;
            }
        }
        return rgba;
    }

    static byte Paeth(byte a, byte b, byte c)
    {
        var p = a + b - c;
        var pa = Math.Abs(p - a);
        var pb = Math.Abs(p - b);
        var pc = Math.Abs(p - c);
        if (pa <= pb && pa <= pc) return a;
        return pb <= pc ? b : c;
    }

    static int ReadInt(byte[] png, int at)
    {
        return (png[at] << 24) | (png[at + 1] << 16) | (png[at + 2] << 8) | png[at + 3];
    }
}
