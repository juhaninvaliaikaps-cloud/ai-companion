"""Command line for the layer consistency check."""

from __future__ import annotations

import argparse
import sys
from pathlib import Path

from layer_consistency.config import ConfigError, load_config
from layer_consistency.evaluate import evaluate
from layer_consistency.io_layers import InputError, load_flat, load_layer_set
from layer_consistency.report import CHECK_ORDER, write_report


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        description="Compare See-through layer sets with an approved reference picture. CPU only."
    )
    parser.add_argument("--reference", required=True, help="Approved reference picture (PNG or JPEG).")
    parser.add_argument(
        "--set",
        dest="sets",
        action="append",
        required=True,
        help="Layer set as name=path. The path is a layered PSD or a folder of PNG layers.",
    )
    parser.add_argument("--config", default=None, help="Threshold JSON. The shipped file is provisional.")
    parser.add_argument("--out", required=True, help="Folder for report.html and report.json.")
    return parser


def parse_set(text: str) -> tuple[str, Path]:
    if "=" in text:
        name, raw_path = text.split("=", 1)
        name = name.strip()
        path = Path(raw_path.strip())
        if not name:
            raise InputError(f"missing set name in '{text}'")
    else:
        path = Path(text.strip())
        name = path.stem if path.suffix else path.name
    if not name:
        raise InputError(f"missing set name in '{text}'")
    return name, path


def main(argv: list[str] | None = None) -> int:
    parser = build_parser()
    args = parser.parse_args(argv)
    try:
        config = load_config(Path(args.config) if args.config else None)
        reference_path = Path(args.reference)
        reference = load_flat(reference_path)
        sets = [load_layer_set(name, path) for name, path in (parse_set(text) for text in args.sets)]
        result = evaluate(reference, sets, config)
        html_path, json_path = write_report(result, Path(args.out), str(reference_path))
    except (InputError, ConfigError) as exc:
        print(f"error: {exc}", file=sys.stderr)
        return 2
    _print_table(result)
    print(f"wrote {html_path}")
    print(f"wrote {json_path}")
    if config.status == "provisional":
        print("thresholds are provisional; they are not the real Happi limits")
    return 0 if result["passed"] else 1


def _print_table(result: dict) -> None:
    header = f"{'set':<16}{'colours':<14}{'proportions':<14}{'identity':<12}{'structure':<12}{'seams':<10}overall"
    print(header)
    for item in result["sets"]:
        cells = [item["checks"][name]["status"] for name in CHECK_ORDER]
        overall = "PASS" if item["passed"] else "FAIL"
        print(f"{item['name']:<16}{cells[0]:<14}{cells[1]:<14}{cells[2]:<12}{cells[3]:<12}{cells[4]:<10}{overall}")


if __name__ == "__main__":
    raise SystemExit(main())
