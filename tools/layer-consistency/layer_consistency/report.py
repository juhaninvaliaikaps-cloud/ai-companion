"""HTML and JSON report. Thumbnails are embedded so the HTML file stands alone."""

from __future__ import annotations

import base64
import html
import io
import json
from pathlib import Path

import numpy as np
from PIL import Image

from layer_consistency.images import on_gray

CHECK_ORDER = ("colours", "proportions", "identity", "structure", "seams")


def write_report(result: dict, out_dir: Path, reference_name: str) -> tuple[Path, Path]:
    out_dir.mkdir(parents=True, exist_ok=True)
    html_path = out_dir / "report.html"
    json_path = out_dir / "report.json"
    html_path.write_text(_html(result, reference_name), encoding="utf-8")
    json_path.write_text(json.dumps(_jsonable(result), indent=2), encoding="utf-8")
    return html_path, json_path


def _jsonable(result: dict) -> dict:
    sets = []
    for item in result["sets"]:
        sets.append(
            {
                "name": item["name"],
                "source": item["source"],
                "kind": item["kind"],
                "passed": item["passed"],
                "warnings": item["warnings"],
                "notes": item["notes"],
                "checks": {
                    name: {"status": check["status"], "rows": check["rows"]}
                    for name, check in item["checks"].items()
                },
            }
        )
    return {
        "tool": result["tool"],
        "issue": result["issue"],
        "thresholds_status": result["thresholds_status"],
        "thresholds": result["thresholds"],
        "passed": result["passed"],
        "sets": sets,
    }


def _thumb(rgba: np.ndarray, height: int = 180) -> str:
    rgb = on_gray(rgba)
    image_h, image_w = rgb.shape[:2]
    width = max(1, round(image_w * height / max(image_h, 1)))
    thumb = Image.fromarray(rgb, "RGB").resize((width, height), Image.Resampling.BOX)
    buffer = io.BytesIO()
    thumb.save(buffer, format="PNG")
    encoded = base64.standard_b64encode(buffer.getvalue()).decode("ascii")
    return f"data:image/png;base64,{encoded}"


def _status_cell(status: str) -> str:
    label = {"pass": "pass", "fail": "FAIL", "skipped": "skipped"}.get(status, status)
    return f'<td class="{html.escape(status)}">{html.escape(label)}</td>'


def _html(result: dict, reference_name: str) -> str:
    provisional = result["thresholds_status"] != "tuned"
    banner = (
        "Thresholds are provisional. They are not the real Happi limits. "
        "Jussi sets those after the first run on real layer sets."
        if provisional
        else "Thresholds are marked tuned."
    )
    header = "".join(f"<th>{html.escape(name)}</th>" for name in CHECK_ORDER)
    body_rows = []
    for item in result["sets"]:
        cells = "".join(_status_cell(item["checks"][name]["status"]) for name in CHECK_ORDER)
        overall = "pass" if item["passed"] else "fail"
        overall_label = "PASS" if item["passed"] else "FAIL"
        body_rows.append(
            "<tr>"
            f"<td>{html.escape(item['name'])}</td>"
            f"<td>{html.escape(item['kind'])}</td>"
            f"{cells}"
            f'<td class="{overall}">{overall_label}</td>'
            "</tr>"
        )
    thumbs = [
        f'<figure><figcaption>reference</figcaption><img alt="reference" src="{_thumb(result["reference_image"])}"></figure>'
    ]
    for item in result["sets"]:
        thumbs.append(
            f'<figure><figcaption>{html.escape(item["name"])}</figcaption>'
            f'<img alt="{html.escape(item["name"])}" src="{_thumb(item["composite"])}"></figure>'
        )
    details = []
    for item in result["sets"]:
        blocks = []
        if item["warnings"]:
            items = "".join(f"<li>{html.escape(warning)}</li>" for warning in item["warnings"])
            blocks.append(f"<p>Warnings</p><ul>{items}</ul>")
        if item["notes"]:
            items = "".join(f"<li>{html.escape(note)}</li>" for note in item["notes"])
            blocks.append(f"<p>Measurement notes</p><ul>{items}</ul>")
        for name in CHECK_ORDER:
            check = item["checks"][name]
            row_html = []
            for row in check["rows"]:
                delta = "" if row["delta"] is None else f"{row['delta']:.4g}"
                limit = "" if row["limit"] is None else f"{row['limit']:.4g}"
                row_html.append(
                    "<tr>"
                    f"<td>{html.escape(row['label'])}</td>"
                    f'<td class="{html.escape(row["status"])}">{html.escape(row["status"])}</td>'
                    f"<td>{html.escape(delta)}</td>"
                    f"<td>{html.escape(limit)}</td>"
                    f"<td>{html.escape(row['detail'])}</td>"
                    "</tr>"
                )
            blocks.append(
                f"<h3>{html.escape(name)}: {html.escape(check['status'])}</h3>"
                "<table><tr><th>Check</th><th>Status</th><th>Value</th><th>Limit</th><th>Detail</th></tr>"
                + "".join(row_html)
                + "</table>"
            )
        details.append(f"<section><h2>{html.escape(item['name'])}</h2>{''.join(blocks)}</section>")
    overall = "PASS" if result["passed"] else "FAIL"
    return f"""<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<title>Layer consistency {html.escape(overall)}</title>
<style>
body {{ font-family: Georgia, serif; margin: 2rem; color: #1c1915; background: #f7f4ee; }}
table {{ border-collapse: collapse; margin: 1rem 0 2rem; }}
th, td {{ border: 1px solid #c9c1b4; padding: 0.35rem 0.6rem; text-align: left; vertical-align: top; }}
th {{ background: #efe8dc; }}
.pass {{ background: #e5f2e5; }}
.fail {{ background: #f8dede; font-weight: bold; }}
.info, .skipped {{ background: #f3f0ea; }}
.thumbs {{ display: flex; gap: 1rem; flex-wrap: wrap; align-items: flex-end; }}
figure {{ margin: 0; }}
figcaption {{ font-size: 0.9rem; margin-bottom: 0.3rem; }}
img {{ background: #808080; }}
.banner {{ background: #fff4d6; border: 1px solid #e0c56a; padding: 0.8rem 1rem; }}
</style>
</head>
<body>
<h1>Layer consistency: {overall}</h1>
<p class="banner">{html.escape(banner)}</p>
<p>Reference: {html.escape(reference_name)}. This check flags colour, proportion and structure drift. It does not judge artistic quality.</p>
<table>
<tr><th>Set</th><th>Input</th>{header}<th>Overall</th></tr>
{''.join(body_rows)}
</table>
<h2>Side by side</h2>
<div class="thumbs">
{''.join(thumbs)}
</div>
{''.join(details)}
</body>
</html>
"""
