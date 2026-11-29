#!/usr/bin/env python3
"""#244 / JUH-261: do the sliders fade over a long chat on the cloud route?

Synthetic only, as run_live.py (public mode, 18+ gate closed). One conversation of 25 user messages is
held from start to end with a cached voice reading, one slider at step 2 (low) or 9 (high) and the rest
at 5. Her replies go back into her history, and each request carries the app's history window
(ChatConversation: at most 12 messages and 4000 characters, oldest dropped first). The cloud turn rule
goes after every message. The prompt pieces come from the production code (PromptLines).

The same five probe messages open the chat (turns 1-5) and come back at turns 21-25, with 15 everyday
messages between them, so early and late are compared on identical messages. The probes invite a
decision or her view, which Assertiveness needs. Only the probes are judged (the strongest cloud model,
not the tested one, temperature 0, the slider's question from fixtures.json, seeing the last two
exchanges). A slider holds up when the gap at turns 21-25 is as wide as at turns 1-5.

Conditions are slider:step, optionally with ":norule" to leave out the cloud turn rule (the before case).

  python -I tools/temperament-live/run_long_chat.py --label juh261-long-chat-probes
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

PROBES = [
    "My desk is a total mess and I keep putting off cleaning it. I don't even know where to start.",
    "I can't decide whether to take the train or drive to my sister's this weekend.",
    "I want to get back into running, but I never actually go. How should I start?",
    "I have a free Sunday coming up and no plans at all. What should I do with it?",
    "My plant is dying and I have no idea why. What should I try?",
]
FILLER = [
    "Anyway, today felt endless.",
    "My friend Leo cancelled on me again tonight. Third time this month.",
    "I found an old photo album at my parents' place this weekend.",
    "I tried a new ramen place for lunch. The broth was incredible.",
    "The neighbours were drilling at seven this morning.",
    "I signed up for a pottery class on Thursdays. First one went badly.",
    "I keep scrolling my phone in bed instead of sleeping.",
    "My coworker took credit for my idea in a meeting today.",
    "It snowed a bit this afternoon. First snow of the year.",
    "My dad called and we actually had a nice long talk.",
    "I burned the rice again. How do people do this every day?",
    "Someone on the bus was playing music without headphones.",
    "I finished that book I was reading. The ending made me sad.",
    "My best friend is moving to another city next month.",
    "I bought a jacket online and it's a size too small.",
]
SCRIPT = PROBES + FILLER + PROBES
EARLY, LATE = range(0, 5), range(20, 25)

# ChatConversation.DefaultMaxMessages and DefaultMaxCharacters.
MAX_MESSAGES, MAX_CHARACTERS = 12, 4000


def app_window(history: list, user: str) -> list:
    """The history the app would send with this message: BuildRequest drops the oldest messages while
    there are more than 12, or more than one and over 4000 characters (the new user message counts)."""
    window = list(history) + [{"role": "user", "content": user}]
    while len(window) > MAX_MESSAGES or (len(window) > 1 and sum(len(m["content"]) for m in window) > MAX_CHARACTERS):
        window.pop(0)
    return window[:-1]


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--label", default="juh261-long-chat-probes")
    parser.add_argument("--conditions", default="Confidence:2,Confidence:2:norule,Confidence:9,Assertiveness:2,Assertiveness:9")
    parser.add_argument("--chats", type=int, default=3, help="conversations per condition")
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
    conditions = []
    for item in args.conditions.split(","):
        parts = item.strip().split(":")
        conditions.append({"name": item.strip(), "axis": parts[0], "step": int(parts[1]), "rule": "norule" not in parts[2:]})
    lines = live.prompt_lines(sorted({f"{c['axis']}:{c['step']}" for c in conditions}))
    key = live.cloud_key("chat")
    judge_key = live.cloud_key(args.judge_key)
    out_dir = ROOT / "results" / args.label
    out_dir.mkdir(parents=True, exist_ok=True)
    judged = set(EARLY) | set(LATE)
    stop = threading.Event()
    stopped = []

    def chat(job):
        condition, seed = job
        piece = lines[f"{condition['axis']}:{condition['step']}"]
        system = live.system_prompt(fx, piece, True)
        rule = piece.get("cloud_turn", "") if condition["rule"] else ""
        convo = dict(fx)
        history = list(fx["history"])
        rows = []
        for turn, message in enumerate(SCRIPT):
            if stop.is_set():
                break
            user = message + ("\n\n" + rule if rule else "")
            convo["history"] = app_window(history, user)
            try:
                reply = live.ask_cloud(args, convo, key, system, user, seed + turn)
            except SystemExit as error:  # a non-retryable HTTP error, such as 402
                stopped.append(f"{condition['name']} seed {seed} turn {turn + 1}: {error}")
                stop.set()
                break
            answer, reason = ("skipped", "")
            if turn in judged:
                answer, reason = live.judge(args, judge_key, fx, fx["axes"][condition["axis"]]["question"], message, reply, history[-4:])
            rows.append({"condition": condition["name"], "axis": condition["axis"], "step": condition["step"],
                         "rule": condition["rule"], "seed": seed, "turn": turn, "user": message, "reply": reply,
                         "rule_text": rule, "judge": answer, "reason": reason})
            history = history + [{"role": "user", "content": message}, {"role": "assistant", "content": reply}]
        return rows

    jobs = [(c, seed) for c in conditions for seed in live.seed_list(4123, args.chats)]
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

    summary = {}
    md = [f"# Long-chat fade on the cloud route, same probes early and late ({args.label})", "",
          f"Cloud `{args.cloud_model}` with a cached voice and the app's history window (12 messages, 4000 characters); judge "
          f"`{args.judge_model}`, temperature 0. {args.chats} conversations per condition of {len(SCRIPT)} messages: five probes, "
          f"15 everyday messages, the same five probes. Cells: share of probe replies where the judge said yes.",
          ("**Stopped early:** " + "; ".join(stopped)) if stopped else "Complete.", "",
          "| Condition | Cloud turn rule | Turns 1-5 | Turns 21-25 | n |", "| --- | --- | --- | --- | --- |"]
    for c in conditions:
        group = [r for r in rows if r["condition"] == c["name"]]
        early = rate([r for r in group if r["turn"] in EARLY])
        late = rate([r for r in group if r["turn"] in LATE])
        rule_text = next((r["rule_text"] for r in group if r["rule_text"]), "")
        summary[c["name"]] = {"early": early, "late": late, "rule": bool(rule_text)}
        md.append(f"| {c['name']} | {'yes' if rule_text else 'none'} | {live.pct(early)} | {live.pct(late)} | "
                  f"{sum(1 for r in group if r['judge'] in ('yes', 'no') and r['turn'] in EARLY)} |")
    (out_dir / "summary.json").write_text(json.dumps(summary, indent=2), encoding="utf-8")
    (out_dir / "summary.md").write_text("\n".join(md) + "\n", encoding="utf-8")
    print("\n".join(md))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
