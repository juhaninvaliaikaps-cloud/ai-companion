#!/usr/bin/env python3
"""Write a small .p2lrt the PSD2Live runtime (MIT) can load.

PSD2Live's published example bundles are PSD and Cubism files, not .p2lrt.
This generator uses the version-2 chunk layout from the runtime's own format
tests (runtime/src/format_tests.rs at the pinned commit in build-runtime.sh):
one parameter, a rotation deformer, an isolated group, a mask, and several
blend modes. The bytes are what the pixel check and the Unity sample load.
"""

import struct
import zlib
from pathlib import Path

REQUIRED = 1
HAS_CRC = 2
F32 = 0
U16 = 16
U8 = 32


def crc32(data: bytes) -> int:
    return zlib.crc32(data) & 0xFFFFFFFF


class W:
    """A chunk payload. Array headers align to the payload, so nested buffers must
    know the offset they will have once spliced in (`base`)."""

    def __init__(self, base=0):
        self.b = bytearray()
        self.base = base

    def u8(self, v):
        self.b.append(v & 0xFF)
        return self

    def u16(self, v):
        self.b += struct.pack("<H", v & 0xFFFF)
        return self

    def u32(self, v):
        self.b += struct.pack("<I", v & 0xFFFFFFFF)
        return self

    def i32(self, v):
        self.b += struct.pack("<i", v)
        return self

    def f32(self, v):
        self.b += struct.pack("<f", float(v))
        return self

    def raw(self, data: bytes):
        self.b += data
        return self

    def _array(self, codec, count, payload):
        while (self.base + len(self.b)) % 4 != 0:
            self.b.append(0)
        self.b += bytes((codec, 0, 0, 0))
        self.u32(count)
        self.b += payload
        return self

    def floats(self, values):
        payload = b"".join(struct.pack("<f", float(v)) for v in values)
        return self._array(F32, len(values), payload)

    def u16s(self, values):
        payload = b"".join(struct.pack("<H", v) for v in values)
        return self._array(U16, len(values), payload)

    def bytes_field(self, data: bytes):
        return self._array(U8, len(data), data)


def strings(values):
    w = W().u32(len(values)).u32(0)
    at = 0
    blob = bytearray()
    for text in values:
        raw = text.encode("utf-8")
        blob += raw
        at += len(raw)
        w.u32(at)
    w.raw(bytes(blob))
    return w


def png_rgba(width, height, pixels):
    """Non-interlaced 8-bit RGBA, filter None on every row. pixels is RGBA bytes."""
    if len(pixels) != width * height * 4:
        raise ValueError("png size")
    raw = bytearray()
    stride = width * 4
    for y in range(height):
        raw.append(0)
        raw += pixels[y * stride:(y + 1) * stride]

    def chunk(tag, data):
        body = tag + data
        return struct.pack(">I", len(data)) + body + struct.pack(">I", zlib.crc32(body) & 0xFFFFFFFF)

    ihdr = struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)
    return b"".join((
        b"\x89PNG\r\n\x1a\n",
        chunk(b"IHDR", ihdr),
        chunk(b"IDAT", zlib.compress(bytes(raw), 9)),
        chunk(b"IEND", b""),
    ))


def solid(width, height, r, g, b, a):
    pixel = bytes((r, g, b, a))
    return png_rgba(width, height, pixel * (width * height))


def circle_mask(size):
    pixels = bytearray(size * size * 4)
    center = (size - 1) / 2
    radius = size * 0.42
    for y in range(size):
        for x in range(size):
            d = ((x - center) ** 2 + (y - center) ** 2) ** 0.5
            alpha = 255 if d <= radius else 0
            i = (y * size + x) * 4
            pixels[i:i + 4] = bytes((255, 255, 255, alpha))
    return png_rgba(size, size, bytes(pixels))


def quad(x0, y0, x1, y1):
    return [x0, y0, x1, y0, x1, y1, x0, y1]


def uvs():
    return [0.0, 0.0, 1.0, 0.0, 1.0, 1.0, 0.0, 1.0]


def mesh(name, parent, blend, masks, page, positions, order, opacity, multiply, screen, base):
    w = W(base)
    w.u32(name).u32(name).i32(parent).u8(blend).u8(0).u32(len(masks))
    for mask in masks:
        w.u32(mask)
    # visible | geometry. Opacity 0 still leaves the mesh visible so a mask can sample it.
    w.u8(4 | 8).i32(page)
    w.floats(positions).floats(uvs()).u16s([0, 1, 2, 0, 2, 3])
    w.u16(0xFFFF)  # no vertex-offset grid
    w.u8(0)  # no channels
    w.f32(order).f32(opacity)
    for value in multiply + screen:
        w.f32(value)
    w.u16(0)  # no blend shapes
    return w


def composite(blend, opacity, multiply, screen):
    w = W()
    w.u8(blend).u8(0).u32(0).u32(0).u8(0).f32(opacity)
    for value in multiply + screen:
        w.f32(value)
    return w


def rotation():
    w = W()
    w.u8(1)  # rotation
    w.u32(2).i32(-1).i32(-1)  # id "Spin", no parent, no part
    w.u8(1 | 2)  # visible, enabled
    w.f32(1.0)
    for value in (1, 1, 1, 0, 0, 0):
        w.f32(value)
    w.f32(0.0)  # base angle
    w.u16(1)  # one axis
    w.u32(0)  # ParamAngle
    w.floats([-30.0, 30.0])
    w.u32(2)
    w.u16(0)
    for value in (80.0, 110.0, -24.0, 1.0):
        w.f32(value)
    w.u16(1)
    for value in (80.0, 110.0, 24.0, 1.0):
        w.f32(value)
    w.u8(0).u16(0)
    return w


def part():
    group = composite(10, 1.0, (1, 1, 1), (0.08, 0.02, 0.0))  # screen
    w = W()
    w.u32(9).u32(10)  # PartLayer / Layer
    w.u8(1).u8(2).i32(200)  # visible, isolated, draw order
    w.u32(2).u8(1).u32(1).u8(1).u32(2)  # meshes LayerA and LayerB
    w.u8(0)
    w.raw(group.b)
    w.u16(0)
    return w


def draw_tree():
    group = composite(10, 1.0, (1, 1, 1), (0.08, 0.02, 0.0))
    nested = W()
    nested.i32(0).i32(200).u8(0).u8(1)
    nested.raw(group.b)
    nested.u32(2).u8(1).u32(1).u8(1).u32(2)
    w = W()
    w.i32(-1).i32(0).u8(0).u8(0)
    w.u32(4)
    w.u8(1).u32(0)  # backdrop
    w.u8(0).raw(nested.b)  # isolated group
    w.u8(1).u32(4)  # masked quad
    w.u8(1).u32(5)  # spinner
    return w


def build():
    names = [
        "ParamAngle", "Angle", "Spin",
        "Backdrop", "LayerA", "LayerB", "Mask", "Masked", "Spinner",
        "PartLayer", "Layer",
    ]
    pages = [
        solid(8, 8, 200, 48, 64, 255),
        solid(8, 8, 36, 170, 96, 230),
        solid(8, 8, 250, 210, 40, 255),
        circle_mask(16),
    ]
    meshes = W().u32(6)
    specs = [
        (3, -1, 0, [], 0, quad(0, 0, 160, 160), 100, 1, (1, 1, 1), (0, 0, 0)),
        (4, -1, 0, [], 1, quad(30, 30, 110, 100), 210, 1, (1, 1, 1), (0, 0, 0)),
        (5, -1, 1, [], 2, quad(70, 50, 140, 120), 220, 1, (1, 1, 1), (0, 0, 0)),
        (6, -1, 0, [], 3, quad(40, 40, 120, 120), 0, 0, (1, 1, 1), (0, 0, 0)),
        (7, -1, 0, [3], 1, quad(20, 90, 100, 155), 400, 1, (0.7, 0.85, 1.0), (0.12, 0.04, 0.0)),
        (8, 0, 0, [], 2, quad(-16, -16, 16, 16), 500, 1, (1, 1, 1), (0, 0, 0)),
    ]
    for spec in specs:
        meshes.raw(mesh(*spec, len(meshes.b)).b)
    textures = W().u32(len(pages))
    sizes = [(8, 8), (8, 8), (8, 8), (16, 16)]
    for (width, height), page in zip(sizes, pages):
        textures.u8(0).u32(width).u32(height).bytes_field(page)

    chunks = [
        ("STRS", strings(names).b),
        ("CANV", W().f32(160).f32(160).f32(0).f32(0).f32(-1).b),
        ("PARM", W().u32(1).u32(0).u32(1).f32(-30).f32(30).f32(0).u8(0).b),
        ("DEFM", W().u32(1).raw(rotation().b).b),
        ("PART", W().u32(1).raw(part().b).b),
        ("MESH", meshes.b),
        ("DRAW", draw_tree().b),
        ("TEXR", textures.b),
    ]
    return file_bytes(chunks)


def file_bytes(chunks):
    out = bytearray(b"P2LRT\0\0\0")
    out += struct.pack("<HHII", 2, 0, 0, len(chunks))
    out += struct.pack("<I", 32)
    out += b"\0" * 8
    table = len(out)
    out += b"\0" * (len(chunks) * 40)
    for index, (tag, data) in enumerate(chunks):
        while len(out) % 16 != 0:
            out.append(0)
        flags = REQUIRED | HAS_CRC
        entry = bytearray(tag.encode("ascii"))
        entry += struct.pack("<HH", 1, flags)
        entry += struct.pack("<QQQ", len(out), len(data), len(data))
        entry += struct.pack("<I", crc32(data))
        entry += b"\0" * 4
        at = table + index * 40
        out[at:at + 40] = entry
        out += data
    return bytes(out)


def main():
    payload = build()
    root = Path(__file__).resolve().parents[2]
    destination = root / "Assets/_Project/Resources/P2l/example.bytes"
    destination.parent.mkdir(parents=True, exist_ok=True)
    destination.write_bytes(payload)
    print(f"wrote {destination} ({len(payload)} bytes)")


if __name__ == "__main__":
    main()
