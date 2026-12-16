"""Array helpers shared by the checks. CPU only, no GPU libraries."""

from __future__ import annotations

from pathlib import Path

import numpy as np
from PIL import Image

# Pixels at or above this alpha count as paint. Below it, the pixel is a hole
# or empty space.
ALPHA_PRESENT = 16
# Pixels at or above this alpha are the solid interior. Between the two
# thresholds is a semi-transparent fringe (anti-alias or a halo).
ALPHA_SOLID = 200

GRAY = (128, 128, 128)


def load_rgba(path: Path) -> np.ndarray:
    image = Image.open(path)
    if image.mode != "RGBA":
        image = image.convert("RGBA")
    array = np.asarray(image)
    if array.ndim != 3 or array.shape[2] != 4:
        raise ValueError(f"{path} did not convert to an RGBA image")
    return np.ascontiguousarray(array)


def save_rgba(path: Path, rgba: np.ndarray) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    Image.fromarray(rgba, "RGBA").save(path)


def on_gray(rgba: np.ndarray, gray: int = 128) -> np.ndarray:
    """Flatten transparency onto a neutral gray so embeddings share a backdrop."""
    alpha = rgba[:, :, 3:4].astype(np.float32) / 255.0
    rgb = rgba[:, :, :3].astype(np.float32)
    out = rgb * alpha + gray * (1.0 - alpha)
    return np.clip(out + 0.5, 0, 255).astype(np.uint8)


def source_over(layers: list[np.ndarray]) -> np.ndarray:
    """Composite full-canvas RGBA layers, bottom to top."""
    if not layers:
        raise ValueError("no layers to composite")
    acc = np.zeros(layers[0].shape, np.float32)
    for layer in layers:
        src = layer.astype(np.float32) / 255.0
        src_a = src[:, :, 3:4]
        dst_a = acc[:, :, 3:4]
        out_a = src_a + dst_a * (1.0 - src_a)
        out_rgb = src[:, :, :3] * src_a + acc[:, :, :3] * dst_a * (1.0 - src_a)
        safe = np.maximum(out_a, 1e-6)
        rgb = np.divide(out_rgb, safe, out=np.zeros_like(out_rgb), where=out_a > 1e-6)
        acc = np.concatenate([rgb, out_a], axis=2)
    return np.clip(acc * 255.0 + 0.5, 0, 255).astype(np.uint8)


def place(image: np.ndarray, left: int, top: int, width: int, height: int) -> np.ndarray:
    """Copy a layer image onto a transparent canvas at its PSD offset."""
    canvas = np.zeros((height, width, 4), np.uint8)
    layer = image
    if layer.ndim == 2:
        layer = np.stack([layer, layer, layer, np.full_like(layer, 255)], axis=2)
    if layer.shape[2] == 3:
        alpha = np.full(layer.shape[:2] + (1,), 255, np.uint8)
        layer = np.concatenate([layer, alpha], axis=2)
    h, w = layer.shape[:2]
    x0 = max(0, left)
    y0 = max(0, top)
    x1 = min(width, left + w)
    y1 = min(height, top + h)
    if x1 <= x0 or y1 <= y0:
        return canvas
    canvas[y0:y1, x0:x1] = layer[y0 - top : y0 - top + (y1 - y0), x0 - left : x0 - left + (x1 - x0)]
    return canvas


def apply_opacity(image: np.ndarray, opacity: int) -> np.ndarray:
    if opacity >= 255:
        return image
    out = image.copy()
    out[:, :, 3] = (out[:, :, 3].astype(np.uint16) * int(opacity) // 255).astype(np.uint8)
    return out


def present_mask(rgba: np.ndarray) -> np.ndarray:
    return rgba[:, :, 3] >= ALPHA_PRESENT


def solid_mask(rgba: np.ndarray) -> np.ndarray:
    return rgba[:, :, 3] >= ALPHA_SOLID


def erode4(mask: np.ndarray) -> np.ndarray:
    up = np.pad(mask[:-1], ((1, 0), (0, 0)), constant_values=False)
    down = np.pad(mask[1:], ((0, 1), (0, 0)), constant_values=False)
    left = np.pad(mask[:, :-1], ((0, 0), (1, 0)), constant_values=False)
    right = np.pad(mask[:, 1:], ((0, 0), (0, 1)), constant_values=False)
    return mask & up & down & left & right


def dilate4(mask: np.ndarray) -> np.ndarray:
    out = mask.copy()
    out[1:] |= mask[:-1]
    out[:-1] |= mask[1:]
    out[:, 1:] |= mask[:, :-1]
    out[:, :-1] |= mask[:, 1:]
    return out


def components(mask: np.ndarray, min_pixels: int = 1) -> list[list[tuple[int, int]]]:
    """4-connected components of a boolean mask."""
    height, width = mask.shape
    seen = np.zeros(mask.shape, dtype=bool)
    found: list[list[tuple[int, int]]] = []
    ys, xs = np.nonzero(mask)
    for y0, x0 in zip(ys.tolist(), xs.tolist()):
        if seen[y0, x0]:
            continue
        stack = [(y0, x0)]
        seen[y0, x0] = True
        pixels: list[tuple[int, int]] = []
        while stack:
            y, x = stack.pop()
            pixels.append((y, x))
            if y > 0 and mask[y - 1, x] and not seen[y - 1, x]:
                seen[y - 1, x] = True
                stack.append((y - 1, x))
            if y + 1 < height and mask[y + 1, x] and not seen[y + 1, x]:
                seen[y + 1, x] = True
                stack.append((y + 1, x))
            if x > 0 and mask[y, x - 1] and not seen[y, x - 1]:
                seen[y, x - 1] = True
                stack.append((y, x - 1))
            if x + 1 < width and mask[y, x + 1] and not seen[y, x + 1]:
                seen[y, x + 1] = True
                stack.append((y, x + 1))
        if len(pixels) >= min_pixels:
            found.append(pixels)
    return found


def reachable_from_border(mask: np.ndarray) -> np.ndarray:
    """True where a True pixel can reach the image border through other True pixels."""
    height, width = mask.shape
    seen = np.zeros(mask.shape, dtype=bool)
    stack: list[tuple[int, int]] = []

    def push(y: int, x: int) -> None:
        if mask[y, x] and not seen[y, x]:
            seen[y, x] = True
            stack.append((y, x))

    for x in range(width):
        push(0, x)
        if height > 1:
            push(height - 1, x)
    for y in range(height):
        push(y, 0)
        if width > 1:
            push(y, width - 1)
    while stack:
        y, x = stack.pop()
        if y > 0:
            push(y - 1, x)
        if y + 1 < height:
            push(y + 1, x)
        if x > 0:
            push(y, x - 1)
        if x + 1 < width:
            push(y, x + 1)
    return seen


def mean_abs_gradient(values: np.ndarray, mask: np.ndarray) -> float:
    """Mean absolute neighbour difference of `values` inside `mask`."""
    total = 0.0
    count = 0
    horizontal = np.abs(values[:, 1:] - values[:, :-1])
    both = mask[:, 1:] & mask[:, :-1]
    if np.any(both):
        total += float(horizontal[both].sum())
        count += int(both.sum())
    vertical = np.abs(values[1:, :] - values[:-1, :])
    both_v = mask[1:, :] & mask[:-1, :]
    if np.any(both_v):
        total += float(vertical[both_v].sum())
        count += int(both_v.sum())
    if count == 0:
        return 0.0
    return total / count
