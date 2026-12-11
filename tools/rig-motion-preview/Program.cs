using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using AICompanion.Avatar;
using AICompanion.RigMotion;

// CPU preview of the shared rig motion system (JUH-318).
// Feeds a recorded voice WAV and a scripted cursor path through RigMotionSystem and
// writes every parameter per frame to curves.csv. With --rig-params (the parameter list
// of a .p2lrt, as rig_motion_video.py writes it) it also writes rig-values.csv, mapped
// and clamped by RigParameterMap exactly as the app will do it.
static class Program
{
    const float SimSeconds = 20f;

    static int Main(string[] args)
    {
        string wav = null, outDir = "out", rigParams = null;
        var seed = 7;
        var fps = 60;
        var bindings = new List<RigParameterBinding>();
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--wav": wav = args[++i]; break;
                case "--out": outDir = args[++i]; break;
                case "--seed": seed = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--fps": fps = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--rig-params": rigParams = args[++i]; break;
                case "--invert":
                    // A standard name whose rig axis runs the other way, e.g. ParamAngleX.
                    if (!RigParams.TryParse(args[++i], out var inverted))
                    {
                        Console.Error.WriteLine("unknown standard parameter " + args[i]);
                        return 2;
                    }

                    bindings.Add(new RigParameterBinding(inverted, args[i], invert: true));
                    break;
                default:
                    Console.WriteLine("usage: RigMotionPreview --wav <voice.wav> [--out <dir>] [--seed 7] [--fps 60] [--rig-params <params.json>] [--invert ParamAngleX ...]");
                    return 2;
            }
        }

        if (wav == null)
        {
            Console.Error.WriteLine("--wav is required");
            return 2;
        }

        Directory.CreateDirectory(outDir);
        var voice = Wav.Read(wav);
        var scenario = new Scenario(voice);
        var system = new RigMotionSystem(seed);
        var tuning = LipSyncTuning.Default;
        var lip = default(LipSyncFrame);
        var gesture = default(DragTurnGesture);
        var dt = 1f / fps;
        var frames = (int)(SimSeconds * fps);

        RigParameterMap map = null;
        List<RigParameterInfo> rigList = null;
        float[] rigValues = null;
        StringBuilder rigCsv = null;
        if (rigParams != null)
        {
            rigList = RigParamsFile.Read(rigParams);
            map = RigParameterMap.Build(rigList, bindings);
            rigValues = new float[rigList.Count];
            rigCsv = new StringBuilder();
            rigCsv.Append("time");
            foreach (var p in rigList)
                rigCsv.Append(',').Append(p.Id);
            rigCsv.Append('\n');
            Console.WriteLine($"rig: {rigList.Count} parameters, {map.BoundCount} driven");
        }

        var csv = new StringBuilder();
        csv.Append("time,cursor_dx,cursor_dy,has_cursor,drag_mode,drag_x,drag_y,talking,excitement,level,viseme,");
        csv.Append("target_yaw,target_pitch,eye_yaw,eye_pitch,blink_phase,blink_start,blink_double,blink_gaze");
        for (var p = 0; p < RigParams.Count; p++)
            csv.Append(',').Append(RigParams.StandardName((RigParam)p));
        csv.Append('\n');

        for (var f = 0; f < frames; f++)
        {
            var t = (f + 1) * dt;
            var cursor = scenario.Cursor(t);
            var drag = scenario.Drag(t);
            gesture.Update(drag.Down, drag.Modifier, drag.X, drag.Y);

            var rms = 0f;
            var viseme = MouthViseme.Rest;
            var talking = scenario.Speaking(t, out var sample);
            if (talking)
            {
                rms = voice.Rms(sample);
                viseme = LipSyncMath.Estimate(voice.Spectrum(sample), voice.HzPerBin, rms, tuning.SilenceThreshold);
            }

            lip = LipSyncMath.Advance(lip, rms, viseme, dt, tuning);

            var input = new RigMotionInput
            {
                HasCursor = true,
                CursorDeltaX = cursor.X,
                CursorDeltaY = cursor.Y,
                Talking = talking,
                Excitement = scenario.Excitement(t)
            };
            input.SetDrag(gesture);
            input.SetLipSync(lip, tuning);
            var pose = system.Update(input, dt);

            csv.Append(F(t)).Append(',').Append(F(cursor.X)).Append(',').Append(F(cursor.Y)).Append(",1,")
                .Append((int)gesture.Mode).Append(',').Append(F(gesture.OffsetX)).Append(',').Append(F(gesture.OffsetY)).Append(',')
                .Append(talking ? 1 : 0).Append(',').Append(F(input.Excitement)).Append(',').Append(F(lip.Level)).Append(',')
                .Append(lip.Viseme).Append(',')
                .Append(F(system.HeadTarget.Yaw)).Append(',').Append(F(system.HeadTarget.Pitch)).Append(',')
                .Append(F(system.Gaze.EyeYaw)).Append(',').Append(F(system.Gaze.EyePitch)).Append(',')
                .Append((int)system.Blink.Phase).Append(',').Append(system.Blink.StartedThisFrame ? 1 : 0).Append(',')
                .Append(system.Blink.StartedDoubleThisFrame ? 1 : 0).Append(',').Append(system.Blink.StartedFromGazeThisFrame ? 1 : 0);
            for (var p = 0; p < RigParams.Count; p++)
                csv.Append(',').Append(F(pose[(RigParam)p]));
            csv.Append('\n');

            if (map != null)
            {
                for (var i = 0; i < rigList.Count; i++)
                    rigValues[i] = rigList[i].Default;
                map.Apply(pose, rigValues);
                rigCsv.Append(F(t));
                foreach (var v in rigValues)
                    rigCsv.Append(',').Append(F(v));
                rigCsv.Append('\n');
            }
        }

        File.WriteAllText(Path.Combine(outDir, "curves.csv"), csv.ToString());
        if (rigCsv != null)
            File.WriteAllText(Path.Combine(outDir, "rig-values.csv"), rigCsv.ToString());
        Console.WriteLine($"{frames} frames at {fps} fps, seed {seed}: {system.Blink.BlinkCount} blinks " +
            $"({system.Blink.DoubleBlinkCount} double, {system.Blink.GazeBlinkCount} on gaze shifts), {system.Breath.Cycles} breaths");
        Console.WriteLine("wrote " + Path.GetFullPath(Path.Combine(outDir, "curves.csv")));
        return 0;
    }

    static string F(float v) => v.ToString("0.#####", CultureInfo.InvariantCulture);
}

/// <summary>The scripted 20 seconds: cursor path, two lines of speech, a turn drag, a window drag, a calm end.</summary>
sealed class Scenario
{
    public const float VoiceStart1 = 1.0f;
    public const float VoiceStart2 = 10.5f;
    public const float TurnDragStart = 6.8f;
    public const float TurnDragEnd = 8.6f;
    public const float WindowDragStart = 13.0f;
    public const float WindowDragEnd = 14.2f;

    // time, dx, dy (pixels from her face, y up)
    static readonly float[,] CursorKeys =
    {
        { 0.0f, 140f, 40f },
        { 1.6f, 140f, 40f },
        { 1.8f, -240f, -20f },  // a fast sweep across: big gaze shift
        { 3.4f, -170f, 70f },
        { 4.8f, 40f, 120f },
        { 6.2f, 180f, -50f },
        { 20f, 180f, -50f }      // then still: she drifts back to neutral after 2.5 s
    };

    readonly Wav _voice;

    public Scenario(Wav voice)
    {
        _voice = voice;
    }

    public (float X, float Y) Cursor(float t)
    {
        if (t >= WindowDragStart && t <= WindowDragEnd)
            return (-60f, 20f); // the window moves with the pointer, so the offset holds
        if (t > WindowDragEnd)
            return (-60f + 25f * (t - WindowDragEnd), 20f);
        for (var i = 0; i < CursorKeys.GetLength(0) - 1; i++)
        {
            var t0 = CursorKeys[i, 0];
            var t1 = CursorKeys[i + 1, 0];
            if (t > t1)
                continue;
            var u = (t - t0) / (t1 - t0);
            u = u * u * (3f - 2f * u);
            return (CursorKeys[i, 1] + (CursorKeys[i + 1, 1] - CursorKeys[i, 1]) * u,
                CursorKeys[i, 2] + (CursorKeys[i + 1, 2] - CursorKeys[i, 2]) * u);
        }

        return (CursorKeys[CursorKeys.GetLength(0) - 1, 1], CursorKeys[CursorKeys.GetLength(0) - 1, 2]);
    }

    public (bool Down, bool Modifier, float X, float Y) Drag(float t)
    {
        if (t >= TurnDragStart && t <= TurnDragEnd)
        {
            var u = Math.Min(1f, (t - TurnDragStart) / 1.2f);
            return (true, true, 900f - 320f * u, 400f + 90f * u);
        }

        if (t >= WindowDragStart && t <= WindowDragEnd)
            return (true, false, 900f + 200f * (t - WindowDragStart), 400f);
        return (false, false, 0f, 0f);
    }

    public bool Speaking(float t, out int sample)
    {
        sample = 0;
        var length = _voice.Seconds;
        foreach (var start in new[] { VoiceStart1, VoiceStart2 })
        {
            if (t >= start && t < start + length)
            {
                sample = (int)((t - start) * _voice.Rate);
                return true;
            }
        }

        return false;
    }

    public float Excitement(float t)
    {
        if (t < 4f)
            return 0f;
        if (t < 6f)
            return (t - 4f) / 2f;
        if (t < 10f)
            return 1f;
        if (t < 14f)
            return 1f - 0.7f * (t - 10f) / 4f;
        return 0.3f;
    }
}

/// <summary>Mono PCM WAV with the same RMS and spectrum windows LipSyncDriver uses.</summary>
sealed class Wav
{
    const int Window = 256;
    readonly float[] _samples;
    readonly float[] _wave = new float[Window];
    readonly float[] _re = new float[Window * 2];
    readonly float[] _im = new float[Window * 2];
    readonly float[] _spectrum = new float[Window];

    Wav(float[] samples, int rate)
    {
        _samples = samples;
        Rate = rate;
    }

    public int Rate { get; }
    public float Seconds => _samples.Length / (float)Rate;
    public float HzPerBin => Rate / 2f / Window;

    public static Wav Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        int channels = 1, rate = 0, bits = 16, format = 1;
        var pos = 12;
        while (pos + 8 <= bytes.Length)
        {
            var id = Encoding.ASCII.GetString(bytes, pos, 4);
            var size = BitConverter.ToInt32(bytes, pos + 4);
            var body = pos + 8;
            if (id == "fmt ")
            {
                format = BitConverter.ToInt16(bytes, body);
                channels = BitConverter.ToInt16(bytes, body + 2);
                rate = BitConverter.ToInt32(bytes, body + 4);
                bits = BitConverter.ToInt16(bytes, body + 14);
            }
            else if (id == "data")
            {
                var frameBytes = bits / 8 * channels;
                var count = Math.Min(size, bytes.Length - body) / frameBytes;
                var samples = new float[count];
                for (var i = 0; i < count; i++)
                {
                    var o = body + i * frameBytes;
                    samples[i] = format == 3 && bits == 32
                        ? BitConverter.ToSingle(bytes, o)
                        : bits == 16 ? BitConverter.ToInt16(bytes, o) / 32768f
                        : throw new NotSupportedException($"{bits}-bit WAV");
                }

                return new Wav(samples, rate);
            }

            pos = body + size + (size & 1);
        }

        throw new InvalidDataException("no data chunk in " + path);
    }

    public float Rms(int at)
    {
        Fill(_wave, at - Window, Window);
        return LipSyncMath.Rms(_wave);
    }

    /// <summary>Blackman-Harris windowed magnitudes, Window bins up to Nyquist, like GetSpectrumData.</summary>
    public float[] Spectrum(int at)
    {
        var n = Window * 2;
        for (var i = 0; i < n; i++)
        {
            var s = at - n + i;
            var x = s >= 0 && s < _samples.Length ? _samples[s] : 0f;
            var w = 0.35875 - 0.48829 * Math.Cos(2 * Math.PI * i / (n - 1)) + 0.14128 * Math.Cos(4 * Math.PI * i / (n - 1)) - 0.01168 * Math.Cos(6 * Math.PI * i / (n - 1));
            _re[i] = (float)(x * w);
            _im[i] = 0f;
        }

        Fft(_re, _im);
        for (var k = 0; k < Window; k++)
            _spectrum[k] = (float)Math.Sqrt(_re[k] * _re[k] + _im[k] * _im[k]) / Window;
        return _spectrum;
    }

    void Fill(float[] dest, int start, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var s = start + i;
            dest[i] = s >= 0 && s < _samples.Length ? _samples[s] : 0f;
        }
    }

    static void Fft(float[] re, float[] im)
    {
        var n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            var bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1)
                j ^= bit;
            j ^= bit;
            if (i < j)
            {
                (re[i], re[j]) = (re[j], re[i]);
                (im[i], im[j]) = (im[j], im[i]);
            }
        }

        for (var len = 2; len <= n; len <<= 1)
        {
            var ang = -2 * Math.PI / len;
            for (var i = 0; i < n; i += len)
            {
                for (var k = 0; k < len / 2; k++)
                {
                    var wr = (float)Math.Cos(ang * k);
                    var wi = (float)Math.Sin(ang * k);
                    var ur = re[i + k];
                    var ui = im[i + k];
                    var vr = re[i + k + len / 2] * wr - im[i + k + len / 2] * wi;
                    var vi = re[i + k + len / 2] * wi + im[i + k + len / 2] * wr;
                    re[i + k] = ur + vr;
                    im[i + k] = ui + vi;
                    re[i + k + len / 2] = ur - vr;
                    im[i + k + len / 2] = ui - vi;
                }
            }
        }
    }
}

/// <summary>Reads [{"id":..,"min":..,"default":..,"max":..}] as rig_motion_video.py writes it.</summary>
static class RigParamsFile
{
    public static List<RigParameterInfo> Read(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var list = new List<RigParameterInfo>();
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            list.Add(new RigParameterInfo(
                e.GetProperty("id").GetString(),
                e.GetProperty("min").GetSingle(),
                e.GetProperty("default").GetSingle(),
                e.GetProperty("max").GetSingle()));
        }

        return list;
    }
}
