#!/usr/bin/env python3
"""Write the committed sample report from the synthetic figure.

The PNG and PSD inputs are rebuilt in a temporary folder and are not
committed. The report HTML embeds its thumbnails.
"""

from __future__ import annotations

import sys
import tempfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

from layer_consistency.config import load_config  # noqa: E402
from layer_consistency.evaluate import evaluate  # noqa: E402
from layer_consistency.images import save_rgba  # noqa: E402
from layer_consistency.io_layers import load_flat, load_layer_set, write_png_folder, write_psd  # noqa: E402
from layer_consistency.report import write_report  # noqa: E402
from layer_consistency.sample_scene import HEIGHT, WIDTH, build_layers, reference_image  # noqa: E402


def main() -> int:
    out = Path(__file__).resolve().parent / "sample-report"
    config = load_config()
    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        reference = root / "reference.png"
        save_rgba(reference, reference_image())
        good = build_layers("good")
        write_psd(root / "good.psd", (WIDTH, HEIGHT), good)
        drifted_dir = root / "drifted"
        drifted = build_layers("drifted")
        write_png_folder(drifted_dir, drifted, order=[name for name, _ in drifted])
        result = evaluate(
            load_flat(reference),
            [load_layer_set("good", root / "good.psd"), load_layer_set("drifted", drifted_dir)],
            config,
        )
    write_report(result, out, "synthetic reference (composite of the good set)")
    for item in result["sets"]:
        print(item["name"], "PASS" if item["passed"] else "FAIL")
        for name, check in item["checks"].items():
            print(f"  {name}: {check['status']}")
            for row in check["rows"]:
                if row["status"] in {"fail", "skipped"}:
                    print(f"    {row['status']}: {row['label']} — {row['detail']}")
        for warning in item["warnings"]:
            print(f"  warning: {warning}")
    return 0 if result["sets"][0]["passed"] and not result["sets"][1]["passed"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
