#!/usr/bin/env python3
"""Package the independently switchable Happi art layers into one P2LRT v2 rig."""
from argparse import ArgumentParser
import math
from pathlib import Path
import struct
from generate_example_rig import W, file_bytes, strings

WIDTH, HEIGHT, STEP = 416, 1192, 20
PARAMS = ("Outfit", "Hairstyle", "Breath")
# A variant controls only its own meshes. Hairstyle key 2 hides both styles.
LAYERS = (
    ("hair_straight_back", 1, 0),
    ("hair_waves_back", 1, 1),
    ("limbs", None, None),
    ("torso_bikini", 0, 0),
    ("torso_training", 0, 1),
    ("face", None, None),
    ("hair_straight_front", 1, 0),
    ("hair_waves_front", 1, 1),
)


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


def offsets(positions, name, pose):
    result = []
    for x, y in zip(positions[::2], positions[1::2]):
        # A gentle common motion keeps matching seam vertices registered.
        # Longer locks also bend progressively below their attachment.
        body = math.exp(-((y - 390.0) / 230.0) ** 2)
        dx = (x - WIDTH * .5) * .012 * body
        dy = -.14 - 1.65 * body
        if name.startswith("hair_"):
            loose = min(1.0, max(0.0, (y - 194.0) / 253.0))
            dx += 2.85 * loose * loose
            dy += 0.6 * loose
        result.extend((pose * dx, pose * dy))
    return result


def scalar_channel(w, parameter, selected):
    w.u8(1).u8(1).u8(0)  # opacity
    keys = [0, 1, 2] if parameter == 1 else [0, 1]
    w.u16(1).u32(parameter).floats(keys).u32(len(keys))
    for key in keys:
        w.u16(key).f32(1 if key == selected else 0)


def build(layers):
    positions, uv, indices = geometry()
    params = W().u32(len(PARAMS))
    for index in range(len(PARAMS)):
        low = -1 if index == 2 else 0
        high = 2 if index == 1 else 1
        params.u32(index).u32(index).f32(low).f32(high).f32(0).u8(0)
    meshes = W().u32(len(LAYERS))
    draw = W().i32(-1).i32(0).u8(0).u8(0).u32(len(LAYERS))
    pages = W().u32(len(LAYERS))
    for index, (name, variant, chosen) in enumerate(LAYERS):
        label = index + len(PARAMS)
        meshes.u32(label).u32(label).i32(-1).u8(0).u8(0).u32(0)
        meshes.u8(4 | 8).i32(index).floats(positions).floats(uv).u16s(indices)
        meshes.u16(1).u32(2).floats([-1, 0, 1]).u32(3)
        for key, pose in enumerate((-1, 0, 1)):
            meshes.u16(key).floats(offsets(positions, name, pose))
        if variant is None:
            meshes.u8(0)
        else:
            scalar_channel(meshes, variant, chosen)
        meshes.f32(index).f32(1)
        for value in (1, 1, 1, 0, 0, 0):
            meshes.f32(value)
        meshes.u16(0)

        png = (layers / (name + ".png")).read_bytes()
        if png[:8] != b"\x89PNG\r\n\x1a\n" or struct.unpack_from(">II", png, 16) != (WIDTH, HEIGHT):
            raise ValueError(f"{name} must be a registered {WIDTH}x{HEIGHT} PNG")
        pages.u8(0).u32(WIDTH).u32(HEIGHT).bytes_field(png)
        draw.u8(1).u32(index)

    return file_bytes([
        ("STRS", strings(PARAMS + tuple(layer[0] for layer in LAYERS)).b),
        ("CANV", W().f32(WIDTH).f32(HEIGHT).f32(0).f32(0).f32(-1).b),
        ("PARM", params.b),
        ("DEFM", W().u32(0).b),
        ("PART", W().u32(0).b),
        ("MESH", meshes.b),
        ("DRAW", draw.b),
        ("TEXR", pages.b),
    ])


if __name__ == "__main__":
    cli = ArgumentParser(description=__doc__)
    cli.add_argument("layers", type=Path)
    cli.add_argument("output", type=Path)
    args = cli.parse_args()
    args.output.write_bytes(build(args.layers))
