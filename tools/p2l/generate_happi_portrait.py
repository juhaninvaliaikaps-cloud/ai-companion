#!/usr/bin/env python3
"""Package the first portrait's three registered art pages into a P2LRT v2 rig."""
from pathlib import Path
import math
import struct
from generate_example_rig import W, file_bytes, strings

ROOT = Path(__file__).resolve().parents[2]
ART = Path(__file__).with_name("happi-portrait")
WIDTH, HEIGHT, STEP = 320, 360, 8


def geometry():
    xs = list(range(0, WIDTH, STEP)) + [WIDTH]
    ys = list(range(0, HEIGHT, STEP)) + [HEIGHT]
    positions = [number for y in ys for x in xs for number in (x, y)]
    uv = [number for y in ys for x in xs for number in (x / WIDTH, y / HEIGHT)]
    indices = []
    for row in range(len(ys) - 1):
        for col in range(len(xs) - 1):
            a = row * len(xs) + col
            b = a + len(xs)
            indices.extend((a, a + 1, b + 1, a, b + 1, b))
    return positions, uv, indices


def offsets(positions, direction):
    """Approximate yaw with local face parallax, anchored neck and image edges."""
    result = []
    for x, y in zip(positions[::2], positions[1::2]):
        horizontal = math.sin(math.pi * x / WIDTH) ** 2
        upper = min(1.0, y / 32.0)
        lower = min(1.0, max(0.0, (260.0 - y) / 86.0))
        face = math.exp(-((x - 154.0) / 61.0) ** 2 - ((y - 128.0) / 74.0) ** 2)
        dx = direction * horizontal * upper * lower * (4.0 + 5.5 * face)
        dy = direction * horizontal * upper * lower * (x - 154.0) * 0.023
        result.extend((dx, dy))
    return result


def scalar_channel(w, parameter, left, right):
    w.u8(1).u8(1).u8(0)  # one scalar opacity channel
    w.u16(1).u32(parameter).floats([0, 1]).u32(2)
    w.u16(0).f32(left).u16(1).f32(right)


def mesh(w, index, positions, uv, indices, keyforms):
    name = 3 + index
    w.u32(name).u32(name).i32(-1).u8(0).u8(0).u32(0)
    w.u8(4 | 8).i32(index).floats(positions).floats(uv).u16s(indices)
    w.u16(1).u32(0).floats([-1, 0, 1]).u32(len(keyforms))
    for key, displacement in enumerate(keyforms):
        w.u16(key).floats(displacement)
    if index == 1:  # eyes closed: blink increases opacity
        scalar_channel(w, 1, 0, 1)
    elif index == 2:  # soft rest mouth covers the open source mouth at silence
        scalar_channel(w, 2, 1, 0)
    else:
        w.u8(0)
    w.f32(index).f32(1)
    for value in (1, 1, 1, 0, 0, 0):
        w.f32(value)
    w.u16(0)


def build():
    names = ("HeadTurn", "Blink", "MouthOpen", "Portrait", "Lids", "RestMouth")
    parameters = W().u32(3)
    for i, low in enumerate((-1, 0, 0)):
        parameters.u32(i).u32(i).f32(low).f32(1).f32(0).u8(0)
    positions, uv, indices = geometry()
    keyforms = [offsets(positions, direction) for direction in (-1, 0, 1)]
    meshes = W().u32(3)
    for index in range(3):
        mesh(meshes, index, positions, uv, indices, keyforms)
    draw = W().i32(-1).i32(0).u8(0).u8(0).u32(3)
    pages = W().u32(3)
    source = ROOT / "Assets/_Project/Resources/RibbonArt/ChatPortrait.png"
    for index, path in enumerate((source, ART / "blink.png", ART / "mouth-rest.png")):
        png = path.read_bytes()
        if png[:8] != b"\x89PNG\r\n\x1a\n" or struct.unpack_from(">II", png, 16) != (WIDTH, HEIGHT):
            raise ValueError(f"{path} must be a registered {WIDTH}x{HEIGHT} PNG")
        pages.u8(0).u32(WIDTH).u32(HEIGHT).bytes_field(png)
        draw.u8(1).u32(index)
    return file_bytes([
        ("STRS", strings(names).b),
        ("CANV", W().f32(WIDTH).f32(HEIGHT).f32(0).f32(0).f32(-1).b),
        ("PARM", parameters.b),
        ("DEFM", W().u32(0).b),
        ("PART", W().u32(0).b),
        ("MESH", meshes.b),
        ("DRAW", draw.b),
        ("TEXR", pages.b),
    ])


if __name__ == "__main__":
    destination = ROOT / "Assets/_Project/Spikes/LivePortrait/happi_portrait.bytes"
    destination.write_bytes(build())
    print(f"Wrote {destination} ({destination.stat().st_size} bytes)")
