"""Proportion landmarks from the silhouette. No pose model and no GPU.

The neck is the narrow span under the head and above the shoulders. Eyes are
the dark pair in the head. Shoulders and hips are the widest spans in the
upper and lower body. Ratios cancel a change of resolution. These are
geometric estimates, not a reading of the drawing's quality.
"""

from __future__ import annotations

from dataclasses import dataclass, field

import numpy as np

from layer_consistency.color_space import srgb_to_lab
from layer_consistency.images import ALPHA_PRESENT, components, reachable_from_border

# Top fraction of the head used as the hair sample. The face sits below it
# on a normal front view; 0.22 stays above the eyes on the synthetic figure
# and on a typical bust.
HAIR_BAND_FRACTION = 0.22
METRIC_NAMES = ("head_to_body", "eye_spacing", "eye_size", "shoulder_width", "hip_width")


@dataclass
class Measurement:
    metrics: dict[str, float | None]
    hair_mask: np.ndarray
    skin_mask: np.ndarray
    eye_mask: np.ndarray
    outfit_mask: np.ndarray
    notes: list[str] = field(default_factory=list)


def _empty(shape: tuple[int, int], note: str) -> Measurement:
    blank = np.zeros(shape, dtype=bool)
    return Measurement(
        metrics={name: None for name in METRIC_NAMES},
        hair_mask=blank,
        skin_mask=blank.copy(),
        eye_mask=blank.copy(),
        outfit_mask=blank.copy(),
        notes=[note],
    )


def foreground_mask(rgba: np.ndarray) -> np.ndarray:
    """Painted pixels, or pixels that are not the flat corner colour."""
    alpha = rgba[:, :, 3]
    painted = alpha >= ALPHA_PRESENT
    transparent = alpha < 250
    if float(transparent.mean()) > 0.005 and float(painted.mean()) > 0.005:
        return painted
    corners = np.stack(
        [
            rgba[0, 0, :3],
            rgba[0, -1, :3],
            rgba[-1, 0, :3],
            rgba[-1, -1, :3],
        ]
    ).astype(np.float64)
    bg_rgb = np.median(corners, axis=0)
    if float(np.max(np.linalg.norm(corners - bg_rgb, axis=1))) > 18.0:
        return np.ones(alpha.shape, dtype=bool)
    lab = srgb_to_lab(rgba[:, :, :3])
    bg_lab = srgb_to_lab(bg_rgb.reshape(1, 1, 3))[0, 0]
    distance = np.linalg.norm(lab - bg_lab, axis=2)
    foreground = distance > 14.0
    if float(foreground.mean()) < 0.02:
        return np.ones(alpha.shape, dtype=bool)
    return foreground


def plain_sheet_mask(rgba: np.ndarray) -> np.ndarray:
    """Border-connected pixels of one flat corner colour.

    Empty when the picture already has transparency, or when no two corners
    share a colour. Interior paint is kept even when it is close to that
    colour, because only pixels that reach the border are the sheet.
    """
    alpha = rgba[:, :, 3]
    height, width = alpha.shape
    none = np.zeros(alpha.shape, dtype=bool)
    painted = alpha >= ALPHA_PRESENT
    if float((alpha < 250).mean()) > 0.005 and float(painted.mean()) > 0.005:
        return none
    if height < 2 or width < 2:
        return none
    corners = np.stack(
        [rgba[0, 0, :3], rgba[0, -1, :3], rgba[-1, 0, :3], rgba[-1, -1, :3]]
    ).astype(np.float64)
    corner_lab = srgb_to_lab(corners.reshape(1, 4, 3))[0]
    background = None
    best = 1
    for index in range(4):
        close = [
            corner_lab[other]
            for other in range(4)
            if float(np.linalg.norm(corner_lab[index] - corner_lab[other])) <= 8.0
        ]
        if len(close) > best:
            best = len(close)
            background = np.mean(np.stack(close), axis=0)
    if background is None:
        return none
    lab = srgb_to_lab(rgba[:, :, :3])
    near = np.linalg.norm(lab - background, axis=2) <= 8.0
    return reachable_from_border(near)


def figure_mask(rgba: np.ndarray) -> np.ndarray:
    """Paint used for the palette and the identity embedding.

    A plain sheet connected to the border is not paint. A transparent picture
    uses its alpha. A flat picture with no shared corner colour keeps every pixel.
    """
    sheet = plain_sheet_mask(rgba)
    if np.any(sheet):
        return ~sheet
    alpha = rgba[:, :, 3]
    if float((alpha < 250).mean()) > 0.005:
        return alpha >= ALPHA_PRESENT
    return np.ones(alpha.shape, dtype=bool)


def _smooth(values: np.ndarray, radius: int) -> np.ndarray:
    if radius <= 0:
        return values.astype(np.float64)
    kernel = radius * 2 + 1
    padded = np.pad(values.astype(np.float64), (radius, radius), mode="edge")
    cumulative = np.concatenate([np.zeros(1, dtype=np.float64), np.cumsum(padded)])
    length = values.shape[0]
    return (cumulative[kernel : kernel + length] - cumulative[:length]) / kernel


def _spans(mask: np.ndarray) -> tuple[np.ndarray, int, int]:
    height = mask.shape[0]
    width = np.zeros(height, dtype=np.float64)
    rows = np.nonzero(mask.any(axis=1))[0]
    if rows.size == 0:
        return width, 0, -1
    y0 = int(rows[0])
    y1 = int(rows[-1])
    for y in range(y0, y1 + 1):
        cols = np.nonzero(mask[y])[0]
        if cols.size:
            width[y] = float(cols[-1] - cols[0] + 1)
    return width, y0, y1


def _find_neck(width: np.ndarray, y0: int, y1: int) -> int | None:
    height = y1 - y0 + 1
    if height < 16:
        return None
    smooth = _smooth(width, max(1, height // 40))
    search_lo = y0 + int(0.15 * height)
    search_hi = y0 + int(0.62 * height)
    best_y = None
    best_score = None
    for y in range(search_lo, min(search_hi, y1) + 1):
        above = smooth[y0:y]
        below_end = min(y1, y + max(2, int(0.18 * height)))
        below = smooth[y : below_end + 1]
        if above.size == 0 or below.size == 0:
            continue
        head_w = float(above.max())
        shoulder_w = float(below.max())
        here = float(smooth[y])
        if head_w < 4 or here <= 0 or shoulder_w < 4:
            continue
        if here >= 0.80 * head_w or here >= 0.90 * shoulder_w:
            continue
        score = here / head_w
        if best_score is None or score < best_score - 1e-6:
            best_score = score
            best_y = y
    return best_y


def _find_eyes(
    rgba: np.ndarray, foreground: np.ndarray, y0: int, y1: int, x0: int, x1: int
) -> tuple[np.ndarray | None, float | None, float | None]:
    head_h = y1 - y0 + 1
    head_w = x1 - x0 + 1
    if head_h < 8 or head_w < 8:
        return None, None, None
    band = np.zeros(foreground.shape, dtype=bool)
    sy0 = y0 + int(0.20 * head_h)
    sy1 = y0 + int(0.80 * head_h)
    sx0 = x0 + int(0.08 * head_w)
    sx1 = x1 - int(0.08 * head_w)
    if sy1 <= sy0 or sx1 <= sx0:
        return None, None, None
    band[sy0 : sy1 + 1, sx0 : sx1 + 1] = foreground[sy0 : sy1 + 1, sx0 : sx1 + 1]
    skin_y0 = y0 + int(0.40 * head_h)
    skin_y1 = y0 + int(0.75 * head_h)
    skin_x0 = x0 + int(0.30 * head_w)
    skin_x1 = x0 + int(0.70 * head_w)
    skin_fg = np.zeros(foreground.shape, dtype=bool)
    if skin_y1 > skin_y0 and skin_x1 > skin_x0:
        skin_fg[skin_y0 : skin_y1 + 1, skin_x0 : skin_x1 + 1] = foreground[skin_y0 : skin_y1 + 1, skin_x0 : skin_x1 + 1]
    if int(skin_fg.sum()) < 5:
        return None, None, None
    lab = srgb_to_lab(rgba[:, :, :3])
    skin = np.median(lab[skin_fg], axis=0)
    distance = np.linalg.norm(lab - skin, axis=2)
    candidates = band & (distance > 22.0) & (lab[:, :, 0] < skin[0] - 6.0)
    head_area = max(1, int(foreground[y0 : y1 + 1, x0 : x1 + 1].sum()))
    groups = []
    for pixels in components(candidates, min_pixels=max(4, int(0.002 * head_area))):
        if len(pixels) > int(0.20 * head_area):
            continue
        ys = [pixel[0] for pixel in pixels]
        xs = [pixel[1] for pixel in pixels]
        groups.append(
            {
                "pixels": pixels,
                "area": len(pixels),
                "cy": float(np.mean(ys)),
                "cx": float(np.mean(xs)),
                "w": max(xs) - min(xs) + 1,
            }
        )
    best = None
    for i, left in enumerate(groups):
        for right in groups[i + 1 :]:
            if abs(left["cy"] - right["cy"]) > 0.15 * head_h:
                continue
            separation = abs(left["cx"] - right["cx"])
            if separation < 0.12 * head_w or separation > 0.80 * head_w:
                continue
            area_ratio = min(left["area"], right["area"]) / max(left["area"], right["area"])
            if area_ratio < 0.4:
                continue
            score = area_ratio - abs(left["cy"] - right["cy"]) / head_h
            if best is None or score > best[0]:
                best = (score, left, right)
    if best is None:
        return None, None, None
    _, left, right = best
    mask = np.zeros(foreground.shape, dtype=bool)
    for y, x in left["pixels"] + right["pixels"]:
        mask[y, x] = True
    spacing = abs(left["cx"] - right["cx"]) / head_w
    size = ((left["w"] + right["w"]) / 2.0) / head_w
    return mask, float(spacing), float(size)


def _part_masks(
    rgba: np.ndarray,
    foreground: np.ndarray,
    y0: int,
    neck_y: int | None,
    y1: int,
    eye_mask: np.ndarray | None,
) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    hair = np.zeros(foreground.shape, dtype=bool)
    skin = np.zeros(foreground.shape, dtype=bool)
    outfit = np.zeros(foreground.shape, dtype=bool)
    if neck_y is None:
        return hair, skin, outfit
    head = foreground.copy()
    head[neck_y:, :] = False
    head[:y0, :] = False
    rows = np.nonzero(head.any(axis=1))[0]
    cols = np.nonzero(head.any(axis=0))[0]
    if rows.size == 0 or cols.size == 0:
        return hair, skin, outfit
    hy0, hy1 = int(rows[0]), int(rows[-1])
    hx0, hx1 = int(cols[0]), int(cols[-1])
    band_end = hy0 + max(1, int(HAIR_BAND_FRACTION * (hy1 - hy0 + 1)))
    hair[hy0:band_end, hx0 : hx1 + 1] = head[hy0:band_end, hx0 : hx1 + 1]
    width = hx1 - hx0 + 1
    margin = int(0.20 * width)
    skin_band = np.zeros(foreground.shape, dtype=bool)
    skin_band[band_end : hy1 + 1, hx0 + margin : hx1 + 1 - margin] = head[
        band_end : hy1 + 1, hx0 + margin : hx1 + 1 - margin
    ]
    if eye_mask is not None:
        skin_band &= ~eye_mask
    if int(hair.sum()) >= 5 and int(skin_band.sum()) >= 5:
        lab = srgb_to_lab(rgba[:, :, :3])
        hair_lab = np.median(lab[hair], axis=0)
        distance = np.linalg.norm(lab - hair_lab, axis=2)
        skin[skin_band & (distance > 18.0)] = True
    else:
        skin[skin_band] = True
    outfit[neck_y : y1 + 1, :] = foreground[neck_y : y1 + 1, :]
    return hair, skin, outfit


def measure(rgba: np.ndarray) -> Measurement:
    foreground = foreground_mask(rgba)
    if int(foreground.sum()) < 16:
        return _empty(foreground.shape, "not enough painted pixels to measure proportions")
    width, y0, y1 = _spans(foreground)
    if y1 < y0:
        return _empty(foreground.shape, "not enough painted pixels to measure proportions")
    character_h = y1 - y0 + 1
    neck_y = _find_neck(width, y0, y1)
    notes: list[str] = []
    metrics: dict[str, float | None] = {name: None for name in METRIC_NAMES}
    eye_mask = None
    if neck_y is None:
        notes.append("no neck narrowing found; head-to-body, shoulders and hips were not measured")
        # Still look for eyes in the upper part of the figure.
        eye_bottom = y0 + max(8, int(0.45 * character_h))
        cols = np.nonzero(foreground[y0:eye_bottom].any(axis=0))[0]
        if cols.size:
            eye_mask, spacing, size = _find_eyes(rgba, foreground, y0, eye_bottom, int(cols[0]), int(cols[-1]))
            metrics["eye_spacing"] = spacing
            metrics["eye_size"] = size
    else:
        head_h = neck_y - y0
        body_h = y1 - neck_y + 1
        if head_h >= 4 and body_h >= 4:
            metrics["head_to_body"] = head_h / body_h
        head_cols = np.nonzero(foreground[y0:neck_y].any(axis=0))[0]
        if head_cols.size:
            eye_mask, spacing, size = _find_eyes(rgba, foreground, y0, neck_y - 1, int(head_cols[0]), int(head_cols[-1]))
            metrics["eye_spacing"] = spacing
            metrics["eye_size"] = size
            if eye_mask is None:
                notes.append("eyes were not found in the head")
        if body_h >= 8:
            shoulder_end = neck_y + max(1, int(0.30 * body_h))
            hip_lo = neck_y + int(0.60 * body_h)
            hip_hi = neck_y + int(0.90 * body_h)
            shoulder_span = float(width[neck_y:shoulder_end].max()) if shoulder_end > neck_y else 0.0
            if shoulder_span > 0:
                metrics["shoulder_width"] = shoulder_span / character_h
            if hip_hi > hip_lo:
                hip_span = float(width[hip_lo:hip_hi].max())
                if hip_span > 0:
                    metrics["hip_width"] = hip_span / character_h
    if eye_mask is None:
        eye_mask = np.zeros(foreground.shape, dtype=bool)
    hair, skin, outfit = _part_masks(rgba, foreground, y0, neck_y, y1, eye_mask)
    return Measurement(
        metrics=metrics,
        hair_mask=hair,
        skin_mask=skin,
        eye_mask=eye_mask,
        outfit_mask=outfit,
        notes=notes,
    )


def relative_delta(value: float, reference: float) -> float:
    return abs(value - reference) / max(abs(reference), 0.05)
