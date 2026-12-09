"""Layer names, empty layers, halos and holes."""

from __future__ import annotations

import numpy as np

from layer_consistency.color_space import srgb_to_lab
from layer_consistency.config import Config
from layer_consistency.images import (
    ALPHA_PRESENT,
    ALPHA_SOLID,
    components,
    dilate4,
    erode4,
    present_mask,
    reachable_from_border,
)
from layer_consistency.io_layers import LayerSet
from layer_consistency.names import canonical_name


def _row(label: str, status: str, detail: str, delta: float | None = None, limit: float | None = None) -> dict:
    return {"label": label, "status": status, "detail": detail, "delta": delta, "limit": limit, "counts": status == "fail" or status == "pass"}


def halo_fraction(rgba: np.ndarray) -> tuple[float, int, int]:
    """Pale semi-transparent fringe against a coloured edge.

    Returns (fringe / perimeter, fringe pixels, perimeter pixels).
    A white or light matte left by a bad cutout counts. Ordinary anti-alias
    in the layer's own colour does not, and a pale outfit has no coloured
    edge for the fringe to sit on.
    """
    alpha = rgba[:, :, 3]
    opaque = alpha >= ALPHA_SOLID
    partial = (alpha >= ALPHA_PRESENT) & ~opaque
    perimeter = int((opaque & ~erode4(opaque)).sum())
    if perimeter == 0 or not np.any(partial):
        return 0.0, 0, perimeter
    lab = srgb_to_lab(rgba[:, :, :3])
    chroma = np.sqrt(lab[:, :, 1] ** 2 + lab[:, :, 2] ** 2)
    pale = (lab[:, :, 0] >= 78.0) & (chroma <= 18.0)
    fringe = dilate4(opaque & ~pale) & partial & pale
    count = int(fringe.sum())
    return count / perimeter, count, perimeter


def largest_hole(rgba: np.ndarray, min_pixels: int) -> tuple[int, float]:
    """Largest interior transparent region, and its fraction of the painted area.

    Transparency that reaches the image border is outside the shape, not a hole.
    """
    transparent = rgba[:, :, 3] < ALPHA_PRESENT
    painted = int((~transparent).sum())
    if painted == 0 or not np.any(transparent):
        return 0, 0.0
    holes = transparent & ~reachable_from_border(transparent)
    if not np.any(holes):
        return 0, 0.0
    groups = components(holes, min_pixels=max(1, min_pixels))
    if not groups:
        return 0, 0.0
    largest = max(len(group) for group in groups)
    return largest, largest / painted


def check_structure(layer_set: LayerSet, config: Config) -> dict:
    rows: list[dict] = []
    present = {layer.canonical for layer in layer_set.layers}
    for group in config.required_any_of:
        wanted = [canonical_name(name) for name in group]
        label = "required: " + " / ".join(wanted)
        if any(name in present for name in wanted):
            found = sorted({name for name in wanted if name in present})
            rows.append(_row(label, "pass", "found " + ", ".join(found)))
        else:
            rows.append(_row(label, "fail", "none of these layers are in the set"))

    empty = []
    for layer in layer_set.layers:
        count = int(present_mask(layer.rgba).sum())
        if count < config.min_opaque_pixels:
            empty.append(layer.raw_name)
            rows.append(
                _row(
                    f"empty: {layer.raw_name}",
                    "fail",
                    f"{count} painted pixels, minimum {config.min_opaque_pixels}",
                    delta=float(count),
                    limit=float(config.min_opaque_pixels),
                )
            )
    if not empty:
        rows.append(_row("painted layers", "pass", f"{len(layer_set.layers)} layers have paint"))

    for layer in layer_set.layers:
        if layer.raw_name in empty:
            continue
        fraction, count, perimeter = halo_fraction(layer.rgba)
        halo_bad = count >= config.min_halo_pixels and fraction > config.halo_boundary_fraction_max
        if halo_bad:
            rows.append(
                _row(
                    f"halo: {layer.raw_name}",
                    "fail",
                    f"{count} pale fringe pixels, {fraction:.2f} of the {perimeter}-pixel edge",
                    delta=fraction,
                    limit=config.halo_boundary_fraction_max,
                )
            )
        hole_pixels, hole_fraction = largest_hole(layer.rgba, config.min_hole_pixels)
        hole_bad = hole_pixels >= config.min_hole_pixels and hole_fraction > config.hole_area_fraction_max
        if hole_bad:
            rows.append(
                _row(
                    f"hole: {layer.raw_name}",
                    "fail",
                    f"largest interior hole is {hole_pixels} pixels, {hole_fraction:.3f} of the layer",
                    delta=hole_fraction,
                    limit=config.hole_area_fraction_max,
                )
            )
    if not any(row["label"].startswith("halo:") for row in rows):
        rows.append(_row("halos", "pass", "no pale fringe on a coloured edge"))
    if not any(row["label"].startswith("hole:") for row in rows):
        rows.append(_row("holes", "pass", "no interior hole above the provisional size"))

    if layer_set.hidden_names:
        rows.append(
            {
                "label": "hidden layers",
                "status": "info",
                "detail": "not checked: " + ", ".join(layer_set.hidden_names),
                "delta": None,
                "limit": None,
                "counts": False,
            }
        )
    return {"name": "structure", "rows": rows}
