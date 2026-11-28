#!/usr/bin/env python3
"""JUH-242: why does the cached voice block beat low Directness?

Low Directness (step 2) works without a cached voice and fails with one. Two things differ
between those paths: the manner line ("speaks in hints") is only in the no-voice prompt, and the
voice block brings its own style ("Clear ... Short and medium sentences. Plain words."). This
runs low Directness on the cached-voice path three ways, with the same messages, seeds and
judge as run_live.py, to see which one matters:

  app       the prompt as ChatPanel builds it (voice block, then the conversation line)
  +manner   the same, with the manner line put back (as in the no-voice path)
  -style    the voice block with its summary, register, rhythm and words removed

Synthetic only; the cloud key stays in memory. Nothing here changes the app.

  python tools/temperament-live/ablate_directness.py --models cloud,local
"""

from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))  # run_live sits next to this file
import run_live as rl  # noqa: E402


def strip_style(voice_block: str) -> str:
    """Drop the voice block's first bullet: the summary, register, rhythm and words."""
    lines = voice_block.split("\n")
    return "\n".join(line for i, line in enumerate(lines) if not (i == 1 and line.startswith("- ")))


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--models", default="cloud,local")
    parser.add_argument("--step", type=int, default=2)
    parser.add_argument("--local-endpoint", default="http://127.0.0.1:11434")
    parser.add_argument("--local-model", default="happi-qwen35-9b")
    parser.add_argument("--local-think", default="false")
    parser.add_argument("--cloud-endpoint", default="https://api.deepseek.com/v1")
    parser.add_argument("--cloud-model", default="deepseek-flash")
    parser.add_argument("--judge-model", default="deepseek-flash", help="JUH-242 used the tested model; JUH-248 uses deepseek-v4-pro")
    args = parser.parse_args()
    rl.check_local(args.local_endpoint)
    rl.check_cloud(args.cloud_endpoint)

    fx = json.loads(rl.FIXTURES.read_text(encoding="utf-8"))
    key = rl.cloud_key()
    rl.subprocess.run(["dotnet", "build", str(rl.TOOL), "-nologo", "-v", "q"], check=True, capture_output=True)
    lines = rl.prompt_lines([f"Directness:{args.step}"])[f"Directness:{args.step}"]
    spec = fx["axes"]["Directness"]

    variants = {
        "app": dict(lines),
        "+manner": dict(lines),
        "-style": dict(lines, voice=strip_style(lines["voice"])),
    }
    rows = []
    for model in [m.strip() for m in args.models.split(",") if m.strip()]:
        for name, variant in variants.items():
            system = rl.system_prompt(fx, variant, True)
            if name == "+manner" and lines["manner"]:
                system = system.replace(fx["mood"].strip(), fx["mood"].strip() + "\n" + lines["manner"], 1)
            yes = 0
            total = 0
            for user in spec["cases"]:
                for seed in fx["sampling"]["seeds"]:
                    if model == "local":
                        rule = variant.get("local_turn", "")
                        reply = rl.ask_local(args, fx, system, user + ("\n\n" + rule if rule else ""), seed)
                    else:
                        reply = rl.ask_cloud(args, fx, key, system, user, seed)
                    answer, _ = rl.judge(args, key, fx, spec["question"], user, reply)
                    yes += answer == "yes"
                    total += 1
                    rows.append({"model": model, "variant": name, "user": user, "seed": seed, "reply": reply, "judge": answer})
            print(f"{model:5} {name:8} her take in the first sentence: {yes}/{total}", flush=True)

    out = rl.ROOT / "results" / "ablate-directness"
    out.mkdir(parents=True, exist_ok=True)
    (out / "replies.jsonl").write_text("\n".join(json.dumps(r, ensure_ascii=False) for r in rows) + "\n", encoding="utf-8")
    return 0


if __name__ == "__main__":
    sys.exit(main())
