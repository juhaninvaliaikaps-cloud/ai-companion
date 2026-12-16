"""sRGB to CIE Lab, CIE76 delta E, and a fixed Lab histogram.

CIE76 is the straight-line distance in Lab. It is a perceptual comparison,
not a judgement of whether a colour is attractive. Thresholds that use it
are provisional.
"""

from __future__ import annotations

import numpy as np

# sRGB D65 matrix (IEC 61966-2-1).
_RGB_TO_XYZ = np.array(
    [
        [0.4124564, 0.3575761, 0.1804375],
        [0.2126729, 0.7151522, 0.0721750],
        [0.0193339, 0.1191920, 0.9503041],
    ],
    dtype=np.float64,
)
_D65 = np.array([0.95047, 1.0, 1.08883], dtype=np.float64)
_DELTA = 6.0 / 29.0
_HIST_BINS = 64


def srgb_to_lab(rgb: np.ndarray) -> np.ndarray:
    """rgb is uint8 or float 0-255, shape (..., 3). Returns Lab float64."""
    channel = rgb.astype(np.float64) / 255.0
    linear = np.where(channel <= 0.04045, channel / 12.92, ((channel + 0.055) / 1.055) ** 2.4)
    xyz = linear @ _RGB_TO_XYZ.T
    t = xyz / _D65
    f = np.where(t > _DELTA**3, np.cbrt(t), t / (3.0 * _DELTA**2) + 4.0 / 29.0)
    lab_l = 116.0 * f[..., 1] - 16.0
    lab_a = 500.0 * (f[..., 0] - f[..., 1])
    lab_b = 200.0 * (f[..., 1] - f[..., 2])
    return np.stack([lab_l, lab_a, lab_b], axis=-1)


def delta_e76(lab_a: np.ndarray, lab_b: np.ndarray) -> float:
    return float(np.linalg.norm(np.asarray(lab_a, dtype=np.float64) - np.asarray(lab_b, dtype=np.float64)))


def mean_lab(rgba: np.ndarray, mask: np.ndarray) -> np.ndarray | None:
    """Alpha-weighted mean Lab of masked pixels. None when the mask is empty."""
    weights = rgba[:, :, 3].astype(np.float64)
    weights = np.where(mask, weights, 0.0)
    total = float(weights.sum())
    if total < 1.0:
        return None
    lab = srgb_to_lab(rgba[:, :, :3])
    return (lab * weights[..., None]).sum(axis=(0, 1)) / total


def lab_histogram(lab: np.ndarray) -> np.ndarray:
    """64-bin histogram (4×4×4) over L 0..100 and a,b −100..100. Sums to 1."""
    flat = lab.reshape(-1, 3)
    if flat.shape[0] == 0:
        return np.zeros(_HIST_BINS, dtype=np.float64)
    ell = np.clip(flat[:, 0], 0.0, 100.0)
    a = np.clip(flat[:, 1], -100.0, 100.0)
    b = np.clip(flat[:, 2], -100.0, 100.0)
    li = np.minimum((ell / 25.0).astype(np.int32), 3)
    ai = np.minimum(((a + 100.0) / 50.0).astype(np.int32), 3)
    bi = np.minimum(((b + 100.0) / 50.0).astype(np.int32), 3)
    index = li * 16 + ai * 4 + bi
    counts = np.bincount(index, minlength=_HIST_BINS).astype(np.float64)
    total = counts.sum()
    if total <= 0:
        return counts
    return counts / total


def histogram_palette(lab: np.ndarray, mask: np.ndarray, min_fraction: float = 0.02) -> list[tuple[np.ndarray, float]]:
    """Large Lab bins as (center, fraction). Bins under min_fraction are dropped."""
    selected = lab[mask]
    if selected.shape[0] == 0:
        return []
    counts = lab_histogram(selected) * selected.shape[0]
    total = float(counts.sum())
    bins: list[tuple[np.ndarray, float]] = []
    for index, count in enumerate(counts.tolist()):
        if count <= 0:
            continue
        fraction = count / total
        if fraction < min_fraction:
            continue
        li, rem = divmod(index, 16)
        ai, bi = divmod(rem, 4)
        center = np.array(
            [(li + 0.5) * 25.0, -100.0 + (ai + 0.5) * 50.0, -100.0 + (bi + 0.5) * 50.0],
            dtype=np.float64,
        )
        bins.append((center, fraction))
    return bins


def palette_delta_e(left: list[tuple[np.ndarray, float]], right: list[tuple[np.ndarray, float]]) -> float:
    """Greedy CIE76 match of two palettes. Unmatched weight costs 50."""
    if not left and not right:
        return 0.0
    if not left or not right:
        return 50.0
    used: set[int] = set()
    cost = 0.0
    weight = 0.0
    penalty = 50.0
    for center, share in sorted(left, key=lambda item: -item[1]):
        best_index = None
        best_distance = None
        for index, (other, _) in enumerate(right):
            if index in used:
                continue
            distance = delta_e76(center, other)
            if best_distance is None or distance < best_distance:
                best_distance = distance
                best_index = index
        if best_index is None or best_distance is None:
            cost += share * penalty
        else:
            used.add(best_index)
            cost += share * best_distance
        weight += share
    leftover = sum(share for index, (_, share) in enumerate(right) if index not in used)
    cost += leftover * penalty
    weight += leftover
    if weight <= 0:
        return 0.0
    return cost / weight
