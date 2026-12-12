"""Render the rig motion preview as a video with p2l_render (PSD2Live MIT runtime, CPU).

1. Loads the .p2lrt with p2l_runtime.dll and writes its parameter list and ranges to
   <out>/rig-params.json.
2. Runs RigMotionPreview with --rig-params, so the standard curves go through
   RigParameterMap (rename + clamp to the rig's own range), as in the app.
3. Renders every frame with p2l_render and pipes it to ffmpeg, with the voice WAV
   placed where the preview plays it.

usage:
  python rig_motion_video.py --dll p2l_runtime.dll --rig Happi.p2lrt --wav voice.wav
         [--out out] [--fps 30] [--width 540] [--crop x,y,w,h] [--seed 7] [--invert ParamAngleX ...]

Needs: dotnet (to run the preview), ffmpeg on PATH, numpy.
"""
import argparse
import csv
import ctypes as C
import json
import os
import subprocess
import sys
from pathlib import Path

import numpy as np

HERE = Path(__file__).resolve().parent
VOICE_STARTS = (1.0, 10.5)  # Scenario.VoiceStart1 / VoiceStart2 in Program.cs
BACKGROUND = (242, 239, 233)
SIMULATION_FPS = 60


def video_frames(rows, fps):
    """Sample each output frame at its end time. The first simulation row is at 1/60 s."""
    count = len(rows) * fps // SIMULATION_FPS
    for frame in range(1, count + 1):
        tick = (frame * SIMULATION_FPS + fps // 2) // fps
        yield rows[max(1, tick) - 1]


def load_dll(path):
    dll = C.CDLL(str(path))
    R = C.c_void_p
    dll.p2l_rig_load.restype = R
    dll.p2l_rig_load.argtypes = [C.c_char_p, C.c_size_t, C.c_char_p, C.c_size_t]
    dll.p2l_parameter_count.argtypes = [R]
    dll.p2l_parameter_count.restype = C.c_uint32
    dll.p2l_parameter_id.argtypes = [R, C.c_uint32]
    dll.p2l_parameter_id.restype = C.c_char_p
    dll.p2l_parameter_range.argtypes = [R, C.c_uint32, C.POINTER(C.c_float), C.POINTER(C.c_float), C.POINTER(C.c_float)]
    dll.p2l_parameter_range.restype = C.c_bool
    dll.p2l_set_parameter.argtypes = [R, C.c_uint32, C.c_float]
    dll.p2l_evaluate.argtypes = [R]
    dll.p2l_canvas.argtypes = [R, C.POINTER(C.c_float), C.POINTER(C.c_float)]
    dll.p2l_render.argtypes = [R, C.c_void_p, C.c_uint32, C.c_uint32, C.POINTER(C.c_float), C.c_uint32]
    dll.p2l_render.restype = C.c_bool
    dll.p2l_rig_free.argtypes = [R]
    return dll


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--dll", required=True)
    ap.add_argument("--rig", required=True)
    ap.add_argument("--wav", required=True)
    ap.add_argument("--out", default=str(HERE / "out"))
    ap.add_argument("--fps", type=int, default=30)
    ap.add_argument("--width", type=int, default=540)
    ap.add_argument("--crop", help="x,y,w,h in canvas pixels (default: whole canvas)")
    ap.add_argument("--seed", type=int, default=7)
    ap.add_argument("--invert", action="append", default=[],
                    help="standard parameter whose rig axis runs the other way (repeatable), e.g. ParamAngleX")
    a = ap.parse_args()
    if a.fps <= 0:
        ap.error("--fps must be positive")

    out = Path(a.out)
    out.mkdir(parents=True, exist_ok=True)
    dll = load_dll(a.dll)
    data = Path(a.rig).read_bytes()
    err = C.create_string_buffer(1024)
    rig = dll.p2l_rig_load(data, len(data), err, 1024)
    if not rig:
        sys.exit("load failed: " + err.value.decode("utf-8", "replace"))

    params = []
    for i in range(dll.p2l_parameter_count(rig)):
        lo, hi, de = C.c_float(), C.c_float(), C.c_float()
        dll.p2l_parameter_range(rig, i, C.byref(lo), C.byref(hi), C.byref(de))
        params.append({"id": dll.p2l_parameter_id(rig, i).decode(), "min": lo.value, "default": de.value, "max": hi.value})
    params_path = out / "rig-params.json"
    params_path.write_text(json.dumps(params, indent=1), encoding="utf-8")

    # Keep the simulation rate independent of the requested video frame rate.
    project = HERE / "RigMotionPreview.csproj"
    subprocess.run(["dotnet", "run", "-c", "Release", "--project", str(project), "--",
                    "--wav", a.wav, "--out", str(out), "--seed", str(a.seed), "--fps", str(SIMULATION_FPS),
                    "--rig-params", str(params_path)] + [x for p in a.invert for x in ("--invert", p)], check=True)

    with open(out / "rig-values.csv", newline="", encoding="utf-8") as f:
        rows = list(csv.reader(f))
    header, rows = rows[0], rows[1:]
    ids = header[1:]
    index = {p["id"]: i for i, p in enumerate(params)}
    rows = list(video_frames(rows, a.fps))

    cw, ch = C.c_float(), C.c_float()
    dll.p2l_canvas(rig, C.byref(cw), C.byref(ch))
    x0, y0, w0, h0 = (float(v) for v in a.crop.split(",")) if a.crop else (0.0, 0.0, cw.value, ch.value)
    scale = a.width / w0
    width = a.width - a.width % 2
    height = int(round(h0 * scale))
    height -= height % 2
    transform = (C.c_float * 6)(scale, 0, 0, scale, -x0 * scale, -y0 * scale)

    video = out / "rig-motion-video.mp4"
    d1, d2 = (int(s * 1000) for s in VOICE_STARTS)
    ffmpeg = subprocess.Popen([
        "ffmpeg", "-y", "-loglevel", "error",
        "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", f"{width}x{height}", "-r", str(a.fps), "-i", "-",
        "-i", a.wav,
        "-filter_complex", f"[1:a]asplit[a1][a2];[a1]adelay={d1}:all=1[b1];[a2]adelay={d2}:all=1[b2];[b1][b2]amix=inputs=2:normalize=0,apad[aout]",
        "-map", "0:v", "-map", "[aout]", "-c:v", "libx264", "-pix_fmt", "yuv420p", "-crf", "18",
        "-c:a", "aac", "-shortest", str(video)], stdin=subprocess.PIPE)

    buf = np.zeros((height, width, 4), np.uint8)
    bg = np.array(BACKGROUND, np.float32)
    for row in rows:
        for pid, value in zip(ids, row[1:]):
            dll.p2l_set_parameter(rig, index[pid], float(value))
        dll.p2l_evaluate(rig)
        buf[:] = 0
        if not dll.p2l_render(rig, buf.ctypes.data, width, height, transform, 1):
            sys.exit("p2l_render failed")
        rgba = buf.astype(np.float32)
        alpha = rgba[..., 3:4] / 255.0
        # p2l_render writes straight (not premultiplied) alpha.
        frame = rgba[..., :3] * alpha + bg * (1.0 - alpha)
        ffmpeg.stdin.write(np.clip(frame, 0, 255).astype(np.uint8).tobytes())

    ffmpeg.stdin.close()
    ffmpeg.wait()
    dll.p2l_rig_free(rig)
    if ffmpeg.returncode != 0:
        sys.exit("ffmpeg failed")
    print(f"wrote {video} ({len(rows)} frames at {a.fps} fps, {width}x{height})")


if __name__ == "__main__":
    main()
