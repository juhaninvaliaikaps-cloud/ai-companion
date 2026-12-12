"""Seams and smears where a lower layer continues under an upper one."""

from __future__ import annotations

import numpy as np

from layer_consistency.color_space import delta_e76, mean_lab, srgb_to_lab
from layer_consistency.config import Config
from layer_consistency.images import dilate4, mean_abs_gradient, present_mask
from layer_consistency.io_layers import LayerSet


def _row(label: str, status: str, detail: str, delta: float | None = None, limit: float | None = None) -> dict:
    return {
        "label": label,
        "status": status,
        "detail": detail,
        "delta": delta,
        "limit": limit,
        "counts": status in {"pass", "fail"},
    }


def check_seams(layer_set: LayerSet, config: Config) -> dict:
    """Compare the covered part of a layer with the part that stays visible.

    A seam is a CIE76 jump across that boundary. A smear is a hidden region
    whose lightness jumps around much more than the visible part of the same
    layer. No overlap means there is nothing hidden to judge.
    """
    rows: list[dict] = []
    layers = layer_set.layers
    if len(layers) < 2:
        rows.append(_row("overlap", "pass", "fewer than two layers, so nothing is hidden"))
        return {"name": "seams", "rows": rows}

    masks = [present_mask(layer.rgba) for layer in layers]
    judged = 0
    for index, layer in enumerate(layers[:-1]):
        upper = np.zeros(masks[index].shape, dtype=bool)
        for above in masks[index + 1 :]:
            upper |= above
        own = masks[index]
        hidden = own & upper
        visible = own & ~upper
        hidden_count = int(hidden.sum())
        if hidden_count < config.min_overlap_pixels or int(visible.sum()) < config.min_overlap_pixels:
            continue
        hidden_band = hidden & dilate4(visible)
        visible_band = visible & dilate4(hidden)
        if int(hidden_band.sum()) < 8 or int(visible_band.sum()) < 8:
            continue
        judged += 1
        hidden_lab = mean_lab(layer.rgba, hidden_band)
        visible_lab = mean_lab(layer.rgba, visible_band)
        if hidden_lab is None or visible_lab is None:
            continue
        distance = delta_e76(hidden_lab, visible_lab)
        if distance > config.seam_boundary_delta_e_max:
            rows.append(
                _row(
                    f"seam: {layer.raw_name}",
                    "fail",
                    f"hidden edge differs from the visible edge by CIE76 {distance:.1f}",
                    delta=distance,
                    limit=config.seam_boundary_delta_e_max,
                )
            )
        lab_l = srgb_to_lab(layer.rgba[:, :, :3])[:, :, 0]
        hidden_grad = mean_abs_gradient(lab_l, hidden)
        visible_grad = mean_abs_gradient(lab_l, visible)
        if hidden_grad > config.smear_gradient_ratio_max * max(visible_grad, 0.5):
            rows.append(
                _row(
                    f"smear: {layer.raw_name}",
                    "fail",
                    f"hidden lightness variation {hidden_grad:.1f} against visible {visible_grad:.1f}",
                    delta=hidden_grad,
                    limit=config.smear_gradient_ratio_max * max(visible_grad, 0.5),
                )
            )
    if judged == 0:
        rows.append(_row("overlap", "pass", "no layer continues far enough under another to judge"))
    elif not any(row["status"] == "fail" for row in rows):
        rows.append(_row("hidden edges", "pass", f"{judged} overlapping layers stay continuous at the edge"))
    return {"name": "seams", "rows": rows}
