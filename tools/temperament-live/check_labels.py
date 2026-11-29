#!/usr/bin/env python3
"""JUH-247: how well do the local judges agree with Jussi's own labels? Numbers only.

run_18plus.py writes label-me.csv (40 replies) to its private folder. Jussi fills the last column
with yes or no and saves it. This compares his labels with each judge, per slider, and prints the
agreement only: no reply text is printed or written anywhere.

  python tools/temperament-live/check_labels.py --private-dir E:\\private\\juh247
"""

from __future__ import annotations

import argparse
import csv
import json
import sys
from pathlib import Path


def main() -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--private-dir", required=True)
    args = parser.parse_args()
    private = Path(args.private_dir)
    replies = [json.loads(line) for line in (private / "replies.jsonl").read_text(encoding="utf-8").splitlines() if line.strip()]
    judges = sorted(k for k in replies[0] if k.startswith("judge"))

    labelled = []
    with (private / "label-me.csv").open(encoding="utf-8-sig", newline="") as f:
        for row in csv.DictReader(f):
            mine = (row.get("your_label (yes/no)") or "").strip().lower()
            if mine.startswith("y") or mine.startswith("n"):
                labelled.append((int(row["id"]), row["slider"], "yes" if mine.startswith("y") else "no"))
    if not labelled:
        print("No labels yet: fill the last column of label-me.csv with yes or no.")
        return 1

    print(f"{len(labelled)} labelled replies")
    for judge in judges:
        hits = sum(1 for i, _, mine in labelled if replies[i][judge] == mine)
        print(f"{judge}: agrees with you on {hits}/{len(labelled)} ({round(100 * hits / len(labelled))}%)")
        for slider in sorted({s for _, s, _ in labelled}):
            rows = [(i, mine) for i, s, mine in labelled if s == slider]
            hit = sum(1 for i, mine in rows if replies[i][judge] == mine)
            print(f"   {slider}: {hit}/{len(rows)}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
