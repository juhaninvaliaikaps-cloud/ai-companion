"""Palette and per-part colours in CIE Lab."""

from __future__ import annotations

import numpy as np

from layer_consistency.color_space import delta_e76, histogram_palette, mean_lab, srgb_to_lab
from layer_consistency.images import present_mask
from layer_consistency.io_layers import LayerSet
from layer_consistency.names import PART_LAYERS
from layer_consistency.proportions import Measurement, foreground_mask

PARTS = ("hair", "eyes", "skin", "outfit")


def region_colours(rgba: np.ndarray, measurement: Measurement) -> dict[str, np.ndarray | None]:
    masks = {
        "hair": measurement.hair_mask,
        "eyes": measurement.eye_mask,
        "skin": measurement.skin_mask,
        "outfit": measurement.outfit_mask,
    }
    return {part: mean_lab(rgba, mask) for part, mask in masks.items()}


def layer_part_colours(layer_set: LayerSet) -> dict[str, np.ndarray | None]:
    """Mean Lab of the named layers for hair, eyes, skin and outfit.

    Eye whites are left out of "eyes" so the iris colour is not pulled to white.
    """
    result: dict[str, np.ndarray | None] = {}
    for part, names in PART_LAYERS.items():
        total = np.zeros(3, dtype=np.float64)
        weight = 0.0
        for layer in layer_set.layers:
            if layer.canonical not in names:
                continue
            mask = present_mask(layer.rgba)
            colour = mean_lab(layer.rgba, mask)
            pixels = float(mask.sum())
            if colour is None or pixels <= 0:
                continue
            total += colour * pixels
            weight += pixels
        result[part] = None if weight <= 0 else total / weight
    return result


def palette_of(rgba: np.ndarray) -> list[tuple[np.ndarray, float]]:
    """Palette of the figure. A plain corner colour is not a paint colour."""
    lab = srgb_to_lab(rgba[:, :, :3])
    return histogram_palette(lab, foreground_mask(rgba))


def part_delta(left: np.ndarray | None, right: np.ndarray | None) -> float | None:
    if left is None or right is None:
        return None
    return delta_e76(left, right)
