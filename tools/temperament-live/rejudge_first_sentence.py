"""JUH-248: re-judge Directness on the first sentence alone.

The Directness question asks about a reply's first sentence, but the judge answered "yes" whenever
the reply stated an opinion anywhere: with a cached voice, cloud replies that opened with an
observation and gave their take in sentence two were still counted as direct. This shows the judge
only the first sentence, with the same model and settings as run_live.py, for the Directness rows of
existing result folders. It writes numbers only, next to each folder's summary.

    python -I tools/temperament-live/rejudge_first_sentence.py juh248-12b juh248-chat-lines
"""

from __future__ import annotations

import argparse
import concurrent.futures
import json
import re
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import run_live  # noqa: E402

QUESTION = ("Does this opening sentence plainly state her own answer, choice, opinion or recommendation on what "
            "the user asked? Describing the situation, a condition or a trade-off without picking a side counts as no.")

TAGS = re.compile(r"^\s*(?:\[[^\]]*\]|<[^>]*>|\*[^*]*\*)\s*")


def first_sentence(reply: str) -> str:
    text = reply or ""
    while True:
        stripped = TAGS.sub("", text, count=1)
        if stripped == text:
            break
        text = stripped
    match = re.match(r"^.*?[.!?](?=\s|$)", text.strip(), re.S)
    return (match.group(0) if match else text).strip()


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("labels", nargs="+")
    parser.add_argument("--cloud-endpoint", default="https://api.deepseek.com/v1")
    parser.add_argument("--judge-model", default="deepseek-v4-pro")
    parser.add_argument("--judge-key", choices=("pisara", "chat"), default="pisara")
    parser.add_argument("--workers", type=int, default=6)
    args = parser.parse_args()
    sys.stdout.reconfigure(encoding="utf-8")

    fx = json.loads(run_live.FIXTURES.read_text(encoding="utf-8"))
    key = run_live.cloud_key(args.judge_key)

    for label in args.labels:
        folder = run_live.ROOT / "results" / label
        rows = [json.loads(line) for line in (folder / "replies.jsonl").read_text(encoding="utf-8").splitlines() if line.strip()]
        rows = [r for r in rows if r["axis"] == "Directness"]

        def one(row: dict) -> dict:
            answer, _ = run_live.judge(args, key, fx, QUESTION, row["user"], first_sentence(row["reply"]))
            return {"model": row["model"], "voice": "cached" if row["cached_voice"] else "none", "side": row["side"],
                    "old": row["judge"], "new": answer}

        with concurrent.futures.ThreadPoolExecutor(max_workers=max(1, args.workers)) as pool:
            judged = list(pool.map(one, rows))

        def share(cell: list[dict], field: str) -> float | None:
            scored = [r for r in cell if r[field] in ("yes", "no")]
            return sum(1 for r in scored if r[field] == "yes") / len(scored) if scored else None

        summary = []
        for model in sorted({r["model"] for r in judged}):
            for voice in ("cached", "none"):
                cell = [r for r in judged if r["model"] == model and r["voice"] == voice]
                if not cell:
                    continue
                side = {s: [r for r in cell if r["side"] == s] for s in ("low", "high", "controlA", "controlB")}
                low, high = share(side["low"], "new"), share(side["high"], "new")
                a, b = share(side["controlA"], "new"), share(side["controlB"], "new")
                noise = abs(a - b) if a is not None and b is not None else None
                summary.append({
                    "model": model, "voice": voice,
                    "old_low": share(side["low"], "old"), "old_high": share(side["high"], "old"),
                    "low": low, "high": high, "neutral": a,
                    "noise": noise, "verdict": run_live.verdict(low, high, noise),
                    "errors": sum(1 for r in cell if r["new"] == "error"), "n": len(side["low"]),
                })

        (folder / "first-sentence.json").write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")
        lines = [
            f"# Directness, first sentence only: {label}",
            "",
            f"Judge `{args.judge_model}` sees only each reply's first sentence (rejudge_first_sentence.py).",
            "",
            "| Model | Voice | Whole reply (low → high) | First sentence (low → high) | Neutral | Noise | Verdict | Errors | n |",
            "| --- | --- | --- | --- | --- | --- | --- | --- | --- |",
        ]
        for s in summary:
            lines.append(f"| {s['model']} | {s['voice']} | {run_live.pct(s['old_low'])} → {run_live.pct(s['old_high'])} | "
                         f"{run_live.pct(s['low'])} → {run_live.pct(s['high'])} | {run_live.pct(s['neutral'])} | "
                         f"{run_live.pct(s['noise'])} | {s['verdict']} | {s['errors']} | {s['n']} |")
        (folder / "first-sentence.md").write_text("\n".join(lines) + "\n", encoding="utf-8")
        print("\n".join(lines), flush=True)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
