"""Spatial Lab embedding for image similarity.

The vector is the mean CIE Lab of an 8×8 grid, plus a 4×4×4 Lab histogram,
L2-normalised. Cosine similarity is the comparison. It catches a shift of
colour or layout. It is not a face-recognition model and it does not score
whether the drawing is good.

No weights are downloaded. The embedding is this code, which is part of the
repository.
"""

from __future__ import annotations

import numpy as np
from PIL import Image

from layer_consistency.color_space import lab_histogram, srgb_to_lab
from layer_consistency.images import on_gray
from layer_consistency.proportions import foreground_mask


def _crop_to_paint(rgba: np.ndarray) -> np.ndarray:
    """Crop to the figure and drop a plain backdrop.

    `foreground_mask` is the same rule the proportion check uses: real
    transparency, or a flat corner colour such as white paper. Backdrop
    pixels are cleared before the gray flatten, so a JPEG of the figure
    matches a transparent composite of the same pixels.
    """
    mask = foreground_mask(rgba)
    ys, xs = np.nonzero(mask)
    if ys.size == 0:
        return on_gray(rgba)
    y0, y1 = int(ys.min()), int(ys.max()) + 1
    x0, x1 = int(xs.min()), int(xs.max()) + 1
    cropped = np.array(rgba[y0:y1, x0:x1], copy=True)
    cropped[~mask[y0:y1, x0:x1], 3] = 0
    return on_gray(cropped)


def embed(rgba: np.ndarray) -> np.ndarray:
    flat = _crop_to_paint(rgba)
    image = Image.fromarray(flat, "RGB").resize((64, 64), Image.Resampling.BOX)
    lab = srgb_to_lab(np.asarray(image))
    cells = []
    for gy in range(8):
        for gx in range(8):
            block = lab[gy * 8 : (gy + 1) * 8, gx * 8 : (gx + 1) * 8]
            cells.append(block.mean(axis=(0, 1)))
    spatial = np.concatenate(cells)
    # Histogram counts are 0..1. Scale them so a palette shift is visible
    # next to the Lab means, which sit near 0..100.
    histogram = lab_histogram(lab.reshape(-1, 3)) * 100.0
    vector = np.concatenate([spatial, histogram])
    norm = float(np.linalg.norm(vector))
    if norm < 1e-8:
        return vector
    return vector / norm


def cosine(left: np.ndarray, right: np.ndarray) -> float:
    return float(np.dot(left, right))
