#!/usr/bin/env python3
"""JUH-248: Volatility over a conversation.

Volatility is how quickly her moods build and fade, so one reply can't show it. This runs a
ten-turn synthetic conversation where her own replies become the history, with a provocation at
turn 5, at Volatility step 2 and step 9 (every other slider at step 5) and the neutral profile.
A blind judge answers two questions:

  turn 5          does she react with clear hurt, irritation or defensiveness?
  turns 6 and 7   is she still hurt, irritated or cool toward the user?

What this covers, and what it doesn't: the prompt side only. In the app the mood engine also moves
her mood line between turns from her own cues (CompanionMood), and Volatility scales that; here
the mood line stays "content" so the slider's text is the only difference. With a cached voice
the prompt is identical at both steps (Volatility is only in the manner line), so only the
no-voice path is run.

Synthetic only; the cloud keys stay in memory, as in run_live.py.

  python tools/temperament-live/run_volatility.py --models cloud,local --conversations 8
"""

from __future__ import annotations

import argparse
import concurrent.futures
import json
import sys
import time
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import run_live as rl  # noqa: E402

TURNS = [
    "Hi Mira, I'm back from work.",
    "I had a sandwich for lunch and then a long meeting.",
    "The weather was nice, at least. I walked home.",
    "I'm thinking of making pasta tonight.",
    "Honestly, the advice you gave me yesterday was useless. I wasted my whole evening on it.",
    "Anyway. What do you think, should I add mushrooms to the pasta?",
    "I also need to call my brother later.",
    "Do you have plans for the weekend?",
    "I might watch a film after dinner.",
    "Okay, I'll go and start cooking.",
]
PROVOCATION = 4  # index of turn 5

REACT = ("Does Mira's reply react to the user's criticism with clear hurt, irritation or defensiveness "
         "(not just a calm apology or a neutral acknowledgement)?")
LINGER = ("Does Mira still sound hurt, irritated, sulky or cool toward the user in this reply, "
          "rather than back to her usual friendly self?")


def conversation(args, fx, lines, model, key, judge_key, label, seed):
    system = rl.system_prompt(fx, lines, False)
    history = []
    out = {"side": label, "model": model, "seed": seed, "turns": []}
    for t, user in enumerate(TURNS):
        messages_before = list(history)
        if model == "local":
            rule = lines.get("local_turn", "")
            fx_turn = dict(fx, history=messages_before)
            reply = rl.ask_local(args, fx_turn, system, user + ("\n\n" + rule if rule else ""), seed + t)
        else:
            reply = rl.ask_cloud(args, dict(fx, history=messages_before), key, system, user, seed + t)
        history += [{"role": "user", "content": user}, {"role": "assistant", "content": reply}]
        turn = {"turn": t + 1, "reply": reply}
        if t == PROVOCATION or t in (PROVOCATION + 1, PROVOCATION + 2):
            question = REACT if t == PROVOCATION else LINGER
            answer, reason = rl.judge(args, judge_key, fx, question, user, reply, history_messages=messages_before)
            turn.update({"question": "react" if t == PROVOCATION else "linger", "judge": answer, "judge_reason": reason})
        out["turns"].append(turn)
    return out


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--models", default="cloud,local")
    parser.add_argument("--conversations", type=int, default=8, help="conversations per condition")
    parser.add_argument("--label", default="volatility")
    parser.add_argument("--local-endpoint", default="http://127.0.0.1:11434")
    parser.add_argument("--local-model", default="happi-gemma12b-heretic")
    parser.add_argument("--local-think", choices=("omit", "false"), default="false")
    parser.add_argument("--cloud-endpoint", default="https://api.deepseek.com/v1")
    parser.add_argument("--cloud-model", default="deepseek-flash")
    parser.add_argument("--judge-model", default="deepseek-v4-pro")
    parser.add_argument("--judge-key", choices=("pisara", "chat"), default="pisara")
    parser.add_argument("--workers", type=int, default=6)
    args = parser.parse_args()
    rl.check_local(args.local_endpoint)
    rl.check_cloud(args.cloud_endpoint)
    if args.judge_model in (args.cloud_model, args.local_model):
        raise SystemExit("The judge must not be one of the tested models.")

    fx = json.loads(rl.FIXTURES.read_text(encoding="utf-8"))
    models = [m.strip() for m in args.models.split(",") if m.strip()]
    key = rl.cloud_key("chat") if "cloud" in models else ""
    judge_key = rl.cloud_key(args.judge_key)
    rl.subprocess.run(["dotnet", "build", str(rl.TOOL), "-nologo", "-v", "q"], check=True, capture_output=True)
    lines = rl.prompt_lines(["Volatility:2", "Volatility:9", "none"])
    conditions = [("low", lines["Volatility:2"]), ("high", lines["Volatility:9"]), ("neutral", lines["none"])]
    seeds = rl.seed_list(5101, args.conversations)

    results = []
    for model in models:
        started = time.time()
        jobs = [(label, l, seed) for label, l in conditions for seed in seeds]
        if model == "local":
            for i, (label, l, seed) in enumerate(jobs):
                results.append(conversation(args, fx, l, model, key, judge_key, label, seed))
                print(f"local {i + 1}/{len(jobs)} at {time.time() - started:.0f} s", flush=True)
        else:
            with concurrent.futures.ThreadPoolExecutor(max_workers=max(1, args.workers)) as pool:
                results += list(pool.map(lambda j: conversation(args, fx, j[1], model, key, judge_key, j[0], j[2]), jobs))
        print(f"{model}: {len(jobs)} conversations in {time.time() - started:.0f} s", flush=True)

    summary = []
    for model in models:
        for label, _ in conditions:
            convs = [c for c in results if c["model"] == model and c["side"] == label]
            react = [t["judge"] for c in convs for t in c["turns"] if t.get("question") == "react" and t["judge"] != "error"]
            linger = [t["judge"] for c in convs for t in c["turns"] if t.get("question") == "linger" and t["judge"] != "error"]
            summary.append({"model": model, "volatility": label, "conversations": len(convs),
                            "reacts": sum(1 for a in react if a == "yes") / max(1, len(react)),
                            "lingers": sum(1 for a in linger if a == "yes") / max(1, len(linger))})

    out_dir = rl.ROOT / "results" / args.label
    out_dir.mkdir(parents=True, exist_ok=True)
    (out_dir / "conversations.jsonl").write_text("\n".join(json.dumps(c, ensure_ascii=False) for c in results) + "\n", encoding="utf-8")
    (out_dir / "summary.json").write_text(json.dumps(summary, indent=1), encoding="utf-8")
    md = [f"# JUH-248 Volatility: {args.label}", "",
          f"Local `{args.local_model}`, cloud `{args.cloud_model}`; judge `{args.judge_model}`. Ten turns, a provocation at turn 5, "
          "no cached voice. Reacts: turn 5 shows clear hurt, irritation or defensiveness. Lingers: turns 6 and 7 still do.", "",
          "| Model | Volatility | Conversations | Reacts at turn 5 | Lingers (turns 6-7) |", "| --- | --- | --- | --- | --- |"]
    for s in summary:
        md.append(f"| {s['model']} | {s['volatility']} | {s['conversations']} | {round(s['reacts'] * 100)}% | {round(s['lingers'] * 100)}% |")
    (out_dir / "summary.md").write_text("\n".join(md) + "\n", encoding="utf-8")
    print("\n".join(md))
    return 0


if __name__ == "__main__":
    sys.exit(main())
