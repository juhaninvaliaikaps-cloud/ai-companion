#!/usr/bin/env python3
"""#244 follow-up: do the sliders fade over a long chat on the cloud route?

Synthetic only, as run_live.py (public mode, 18+ gate closed). One everyday conversation of 25 user
messages is held from start to end with a cached voice reading, with one slider at step 2 (low) or step 9
(high) and the rest at 5. Each reply goes back into her history, as in the app, and the cloud turn rule
goes after every message. The prompt pieces come from the production code (PromptLines).

The judge (the strongest cloud model, not the tested one, temperature 0) answers the slider's yes/no
question from fixtures.json for every reply, seeing the last two exchanges. A slider holds up when the
gap between high and low stays as wide in turns 16-25 as in turns 1-5.

  python -I tools/temperament-live/run_long_chat.py --label juh244-long-chat
"""

from __future__ import annotations

import argparse
import concurrent.futures
import json
import sys
import threading
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT))
import run_live as live  # noqa: E402

SCRIPT = [
    "Hey, I'm finally home. Today felt endless.",
    "My manager wants me to lead the new project, but I'm not sure I have the time.",
    "I've been meaning to start running again, but the mornings are so dark.",
    "My friend Leo cancelled on me again tonight. Third time this month.",
    "I found an old photo album at my parents' place this weekend.",
    "Do you think it's silly to want a dog when I work long hours?",
    "I tried a new ramen place for lunch. The broth was incredible.",
    "My sister keeps asking me to visit, but the train is four hours.",
    "I can't decide whether to repaint my bedroom blue or leave it white.",
    "The neighbours were drilling at seven this morning.",
    "I signed up for a pottery class on Thursdays. First one went badly.",
    "I keep scrolling my phone in bed instead of sleeping.",
    "My coworker took credit for my idea in a meeting today.",
    "It snowed a bit this afternoon. First snow of the year.",
    "I'm thinking about learning Spanish before a trip next summer.",
    "My dad called and we actually had a nice long talk.",
    "I burned the rice again. How do people do this every day?",
    "I have a free Sunday coming up and no plans at all.",
    "Someone on the bus was playing music without headphones.",
    "My plant is dying and I have no idea why.",
    "I finished that book I was reading. The ending made me sad.",
    "Work is offering a course on public speaking. I hate public speaking.",
    "My best friend is moving to another city next month.",
    "I bought a jacket online and it's a size too small.",
    "Anyway, I think I'll head to bed soon.",
]
BINS = [(0, 5), (5, 10), (10, 15), (15, 20), (20, 25)]


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--label", default="juh244-long-chat")
    parser.add_argument("--axes", default="Warmth,Confidence,Assertiveness")
    parser.add_argument("--chats", type=int, default=2, help="conversations per slider and side")
    parser.add_argument("--judge-turns", default="1-5,21-25", help="1-based turns to judge; the rest are generated only")
    parser.add_argument("--cloud-endpoint", default="https://api.deepseek.com/v1")
    parser.add_argument("--cloud-model", default="deepseek-flash")
    parser.add_argument("--judge-model", default="deepseek-v4-pro")
    parser.add_argument("--judge-key", choices=("pisara", "chat"), default="pisara")
    parser.add_argument("--workers", type=int, default=6)
    args = parser.parse_args()

    live.check_cloud(args.cloud_endpoint)
    if args.judge_model == args.cloud_model:
        raise SystemExit("The judge must not be the tested model.")
    fx = json.loads(live.FIXTURES.read_text(encoding="utf-8"))
    axes = [a.strip() for a in args.axes.split(",") if a.strip()]
    lines = live.prompt_lines([f"{a}:{s}" for a in axes for s in (2, 9)])
    key = live.cloud_key("chat")
    judge_key = live.cloud_key(args.judge_key)
    out_dir = ROOT / "results" / args.label
    out_dir.mkdir(parents=True, exist_ok=True)
    judged_turns = set()
    for part in args.judge_turns.split(","):
        a, _, b = part.partition("-")
        judged_turns.update(range(int(a) - 1, int(b or a)))
    stop = threading.Event()
    stopped = []

    def chat(job):
        axis, step, seed = job
        piece = lines[f"{axis}:{step}"]
        system = live.system_prompt(fx, piece, True)
        rule = piece.get("cloud_turn", "")
        convo = dict(fx)
        history = list(fx["history"])
        rows = []
        for turn, message in enumerate(SCRIPT):
            if stop.is_set():
                break
            convo["history"] = history
            user = message + ("\n\n" + rule if rule else "")
            try:
                reply = live.ask_cloud(args, convo, key, system, user, seed + turn)
            except SystemExit as error:  # ask_cloud exits on a non-retryable HTTP error, such as 402
                stopped.append(f"{axis} step {step} seed {seed} turn {turn + 1}: {error}")
                stop.set()
                break
            recent = history[-4:]
            answer, reason = ("skipped", "")
            if turn in judged_turns:
                answer, reason = live.judge(args, judge_key, fx, fx["axes"][axis]["question"], message, reply, recent)
            rows.append({"axis": axis, "side": "low" if step == 2 else "high", "seed": seed, "turn": turn,
                         "user": message, "reply": reply, "judge": answer, "reason": reason})
            history = history + [{"role": "user", "content": message}, {"role": "assistant", "content": reply}]
        return rows

    jobs = [(a, s, seed) for a in axes for s in (2, 9) for seed in live.seed_list(4123, args.chats)]
    rows: list[dict] = []
    started = time.time()
    with concurrent.futures.ThreadPoolExecutor(max_workers=args.workers) as pool:
        for part in pool.map(chat, jobs):
            rows.extend(part)
    print(f"{len(rows)} replies in {time.time() - started:.0f} s; judged {sum(r['judge'] in ('yes', 'no') for r in rows)}, "
          f"judge errors {sum(r['judge'] == 'error' for r in rows)}", flush=True)
    if stopped:
        print("STOPPED: " + "; ".join(stopped), flush=True)
    with (out_dir / "replies.jsonl").open("w", encoding="utf-8") as f:
        for row in rows:
            f.write(json.dumps(row, ensure_ascii=False) + "\n")

    def rate(group):
        scored = [r for r in group if r["judge"] in ("yes", "no")]
        return None if not scored else sum(r["judge"] == "yes" for r in scored) / len(scored)

    md = [f"# Long-chat fade on the cloud route ({args.label})", "",
          f"Cloud `{args.cloud_model}` with a cached voice and the cloud turn rule; judge `{args.judge_model}`, temperature 0.",
          f"{len(SCRIPT)} messages per conversation, {args.chats} conversations per slider and side; judged turns {args.judge_turns}. "
          "Cells: share of replies where the judge said yes, low -> high.",
          ("**Stopped early:** " + "; ".join(stopped)) if stopped else "Complete.", "",
          "| Slider | " + " | ".join(f"Turns {a + 1}-{b}" for a, b in BINS) + " | Gap turns 1-5 | Gap turns 21-25 |",
          "| --- |" + " --- |" * (len(BINS) + 2)]
    summary = {}
    for axis in axes:
        cells, gaps = [], []
        for a, b in BINS:
            low = rate([r for r in rows if r["axis"] == axis and r["side"] == "low" and a <= r["turn"] < b])
            high = rate([r for r in rows if r["axis"] == axis and r["side"] == "high" and a <= r["turn"] < b])
            cells.append(f"{live.pct(low)} -> {live.pct(high)}")
            gaps.append(None if low is None or high is None else high - low)
        late_low = rate([r for r in rows if r["axis"] == axis and r["side"] == "low" and r["turn"] >= 20])
        late_high = rate([r for r in rows if r["axis"] == axis and r["side"] == "high" and r["turn"] >= 20])
        late = None if late_low is None or late_high is None else late_high - late_low
        summary[axis] = {"gaps": gaps, "late_gap": late}
        md.append(f"| {axis} | " + " | ".join(cells) + f" | {live.pct(gaps[0])} | {live.pct(late)} |")
    (out_dir / "summary.json").write_text(json.dumps(summary, indent=2), encoding="utf-8")
    (out_dir / "summary.md").write_text("\n".join(md) + "\n", encoding="utf-8")
    print("\n".join(md))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
