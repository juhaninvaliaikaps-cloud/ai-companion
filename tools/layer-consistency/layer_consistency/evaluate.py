"""Run the five checks and build the report data.

Colours, proportions and identity are judged against the approved reference.
A set that matches the reference is not failed because some other set does
not. It is failed when it disagrees with another set that also matches the
reference: both cannot be right. Structure and hidden-area seams are
properties of each set on its own.
"""

from __future__ import annotations

from layer_consistency.color_space import palette_delta_e
from layer_consistency.colours import PARTS, layer_part_colours, palette_of, part_delta, region_colours
from layer_consistency.config import Config
from layer_consistency.identity import cosine, embed
from layer_consistency.images import source_over
from layer_consistency.io_layers import LayerSet
from layer_consistency.proportions import METRIC_NAMES, measure, relative_delta
from layer_consistency.seams import check_seams
from layer_consistency.structure import check_structure

import numpy as np


def _row(label: str, status: str, detail: str, delta: float | None = None, limit: float | None = None, counts: bool | None = None) -> dict:
    if counts is None:
        counts = status in {"pass", "fail"}
    return {"label": label, "status": status, "detail": detail, "delta": delta, "limit": limit, "counts": counts}


def _rollup(rows: list[dict]) -> str:
    if any(row["counts"] and row["status"] == "fail" for row in rows):
        return "fail"
    if any(row["status"] == "pass" for row in rows):
        return "pass"
    if any(row["status"] == "info" for row in rows):
        return "pass"
    return "skipped"


def _fmt(value: float | None, digits: int = 3) -> str:
    if value is None:
        return "n/a"
    return f"{value:.{digits}f}"


def evaluate(reference: np.ndarray, sets: list[LayerSet], config: Config) -> dict:
    ref_measure = measure(reference)
    ref_embed = embed(reference)
    ref_regions = region_colours(reference, ref_measure)
    ref_palette = palette_of(reference)

    prepared = []
    for layer_set in sets:
        composite = source_over(layer_set.composites())
        measurement = measure(composite)
        prepared.append(
            {
                "set": layer_set,
                "composite": composite,
                "measurement": measurement,
                "embed": embed(composite),
                "regions": region_colours(composite, measurement),
                "layers": layer_part_colours(layer_set),
                "palette": palette_of(composite),
                "structure": check_structure(layer_set, config),
                "seams": check_seams(layer_set, config),
            }
        )

    ref_match = [_matches_reference(item, ref_measure, ref_embed, ref_regions, ref_palette, config) for item in prepared]

    set_reports = []
    for index, item in enumerate(prepared):
        colours = _colour_rows(index, item, prepared, ref_regions, ref_palette, ref_match, config)
        proportions = _proportion_rows(index, item, prepared, ref_measure, ref_match, config)
        identity = _identity_rows(index, item, prepared, ref_embed, ref_match, config)
        checks = {
            "colours": {"name": "colours", "status": _rollup(colours), "rows": colours},
            "proportions": {"name": "proportions", "status": _rollup(proportions), "rows": proportions},
            "identity": {"name": "identity", "status": _rollup(identity), "rows": identity},
            "structure": {**item["structure"], "status": _rollup(item["structure"]["rows"])},
            "seams": {**item["seams"], "status": _rollup(item["seams"]["rows"])},
        }
        passed = all(check["status"] != "fail" for check in checks.values())
        layer_set = item["set"]
        set_reports.append(
            {
                "name": layer_set.name,
                "source": layer_set.source,
                "kind": layer_set.kind,
                "passed": passed,
                "warnings": list(layer_set.warnings),
                "notes": list(item["measurement"].notes),
                "checks": checks,
                "composite": item["composite"],
            }
        )

    return {
        "tool": "layer-consistency",
        "issue": "JUH-310",
        "thresholds_status": config.status,
        "thresholds": config.to_dict(),
        "passed": all(item["passed"] for item in set_reports) if set_reports else False,
        "sets": set_reports,
        "reference_image": reference,
    }


def _matches_reference(item, ref_measure, ref_embed, ref_regions, ref_palette, config: Config) -> dict[str, bool]:
    """True when this set is inside the provisional limit of the reference, per metric."""
    matched: dict[str, bool] = {}
    for part in PARTS:
        distance = part_delta(item["regions"][part], ref_regions[part])
        matched[f"colour:{part}"] = distance is not None and distance <= config.part_delta_e_max
    palette_distance = palette_delta_e(item["palette"], ref_palette)
    matched["colour:palette"] = palette_distance <= config.palette_delta_e_max
    for name in METRIC_NAMES:
        value = item["measurement"].metrics[name]
        reference = ref_measure.metrics[name]
        if value is None or reference is None:
            matched[f"proportion:{name}"] = False
        else:
            matched[f"proportion:{name}"] = relative_delta(value, reference) <= config.proportion_relative_delta_max
    matched["identity"] = cosine(item["embed"], ref_embed) >= config.identity_cosine_min
    return matched


def _pair_status(delta: float, limit: float, this_ok: bool, other_ok: bool, higher_is_worse: bool) -> tuple[str, bool]:
    outside = delta > limit if higher_is_worse else delta < limit
    if not outside:
        return "pass", True
    if this_ok and other_ok:
        return "fail", True
    if not this_ok and other_ok:
        return "fail", True
    return "info", False


def _colour_rows(index, item, prepared, ref_regions, ref_palette, ref_match, config: Config) -> list[dict]:
    rows = []
    for part in PARTS:
        distance = part_delta(item["regions"][part], ref_regions[part])
        if distance is None:
            rows.append(_row(f"{part} vs reference", "skipped", "the part was not found on both pictures", counts=False))
        elif distance > config.part_delta_e_max:
            rows.append(
                _row(
                    f"{part} vs reference",
                    "fail",
                    f"CIE76 {distance:.1f} (provisional limit {config.part_delta_e_max:.1f})",
                    delta=distance,
                    limit=config.part_delta_e_max,
                )
            )
        else:
            rows.append(
                _row(
                    f"{part} vs reference",
                    "pass",
                    f"CIE76 {distance:.1f} (provisional limit {config.part_delta_e_max:.1f})",
                    delta=distance,
                    limit=config.part_delta_e_max,
                )
            )
    palette_distance = palette_delta_e(item["palette"], ref_palette)
    palette_status = "fail" if palette_distance > config.palette_delta_e_max else "pass"
    rows.append(
        _row(
            "palette vs reference",
            palette_status,
            f"mean matched CIE76 {palette_distance:.1f} (provisional limit {config.palette_delta_e_max:.1f})",
            delta=palette_distance,
            limit=config.palette_delta_e_max,
        )
    )
    for other_index, other in enumerate(prepared):
        if other_index == index:
            continue
        other_name = other["set"].name
        for part in PARTS:
            distance = part_delta(item["layers"][part], other["layers"][part])
            if distance is None:
                continue
            status, counts = _pair_status(
                distance,
                config.part_delta_e_max,
                ref_match[index][f"colour:{part}"],
                ref_match[other_index][f"colour:{part}"],
                higher_is_worse=True,
            )
            rows.append(
                _row(
                    f"{part} layers vs {other_name}",
                    status,
                    f"CIE76 {distance:.1f} between the named layers (provisional limit {config.part_delta_e_max:.1f})",
                    delta=distance,
                    limit=config.part_delta_e_max,
                    counts=counts,
                )
            )
    return rows


def _proportion_rows(index, item, prepared, ref_measure, ref_match, config: Config) -> list[dict]:
    rows = []
    limit = config.proportion_relative_delta_max
    for name in METRIC_NAMES:
        value = item["measurement"].metrics[name]
        reference = ref_measure.metrics[name]
        label = f"{name} vs reference"
        if value is None or reference is None:
            reason = "not measured on this set" if value is None else "not measured on the reference"
            if item["measurement"].notes and value is None:
                reason = "; ".join(item["measurement"].notes)
            rows.append(_row(label, "skipped", reason, counts=False))
            continue
        delta = relative_delta(value, reference)
        status = "fail" if delta > limit else "pass"
        rows.append(
            _row(
                label,
                status,
                f"this {_fmt(value)}, reference {_fmt(reference)}, relative {delta:.3f} (provisional limit {limit:.2f})",
                delta=delta,
                limit=limit,
            )
        )
    for other_index, other in enumerate(prepared):
        if other_index == index:
            continue
        other_name = other["set"].name
        for name in METRIC_NAMES:
            value = item["measurement"].metrics[name]
            other_value = other["measurement"].metrics[name]
            if value is None or other_value is None:
                continue
            reference = ref_measure.metrics[name]
            baseline = reference if reference is not None else max(abs(value), abs(other_value))
            delta = abs(value - other_value) / max(abs(baseline), 0.05)
            status, counts = _pair_status(
                delta,
                limit,
                ref_match[index][f"proportion:{name}"],
                ref_match[other_index][f"proportion:{name}"],
                higher_is_worse=True,
            )
            rows.append(
                _row(
                    f"{name} vs {other_name}",
                    status,
                    f"this {_fmt(value)}, other {_fmt(other_value)}, relative {delta:.3f} (provisional limit {limit:.2f})",
                    delta=delta,
                    limit=limit,
                    counts=counts,
                )
            )
    return rows


def _identity_rows(index, item, prepared, ref_embed, ref_match, config: Config) -> list[dict]:
    rows = []
    limit = config.identity_cosine_min
    similarity = cosine(item["embed"], ref_embed)
    status = "fail" if similarity < limit else "pass"
    rows.append(
        _row(
            "embedding vs reference",
            status,
            f"cosine {similarity:.4f} (provisional minimum {limit:.2f})",
            delta=similarity,
            limit=limit,
        )
    )
    for other_index, other in enumerate(prepared):
        if other_index == index:
            continue
        similarity = cosine(item["embed"], other["embed"])
        status, counts = _pair_status(
            similarity,
            limit,
            ref_match[index]["identity"],
            ref_match[other_index]["identity"],
            higher_is_worse=False,
        )
        rows.append(
            _row(
                f"embedding vs {other['set'].name}",
                status,
                f"cosine {similarity:.4f} (provisional minimum {limit:.2f})",
                delta=similarity,
                limit=limit,
                counts=counts,
            )
        )
    return rows
