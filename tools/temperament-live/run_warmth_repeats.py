#!/usr/bin/env python3
"""JUH-248 review: does the cloud Warmth turn rule make her repeat herself?

The cloud route adds a Warmth instruction after the user's message on every turn at high Warmth. An
instruction that names a phrase ("say you're glad for them") tends to come back as the same sentence
each reply, the stock-line repetition of JUH-171. This runs ten-turn cloud conversations at Warmth
step 9 (every other slider at step 5) with a cached voice, her own replies becoming the history as in
the app (the turn rule goes on the latest user message only), under three rules:

  current   PersonaTurnRule.ForCloud, from the production code (PromptLines)
  phrase    the first wording, which named the phrase
  none      no turn rule: the chat line alone

It counts, per conversation, mechanically:
  repeated openers   replies whose first three words match an earlier reply's
  stock phrases      three-word phrases (not all small words) found in three or more replies
and the judge (deepseek-v4-pro) answers the Warmth question for every reply, so the share that still
reads as warm is in the table too. The app's RepeatedPhrases line is not added here, so this is the
stricter case.

Synthetic only; the cloud keys stay in memory, as in run_live.py.

  python -I tools/temperament-live/run_warmth_repeats.py --conversations 4
"""

from __future__ import annotations

import argparse
import concurrent.futures
import json
import re
import sys
import time
from collections import Counter
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import run_live as rl  # noqa: E402

TURNS = [
    "Hi Mira, I'm back from work.",
    "I finally finished the report I've been dreading all week.",
    "My manager said it was the clearest one anyone's handed in this year.",
    "I'm a bit tired though. I didn't sleep much last night.",
    "I'm thinking of making soup for dinner, something easy.",
    "My sister called. She's coming to visit next weekend.",
    "We haven't seen each other since the summer.",
    "I want to show her the new café by the river.",
    "I also started reading that book you mentioned.",
    "Okay, I'm going to go and start the soup.",
]

PHRASE_RULE = ("(For this reply: be openly warm and affectionate: say you're glad for them or that you care how "
               "they feel.)")

SMALL = set("""a an the and or but so to of in on at for with from by as is are was were be been it its it's this
that these those i i'm i'd i'll you you're your yours we our they them their he she his her me my mine us
not no yes do does did have has had can could would should will just really very too also all any some
what when where how why who which there here then than now well oh""".split())

TAG = re.compile(r"^\s*(?:\[[^\]]*\]|<[^>]*>|\*[^*]*\*)\s*")


def words(text: str) -> list[str]:
    body = text or ""
    while True:
        stripped = TAG.sub("", body, count=1)
        if stripped == body:
            break
        body = stripped
    return re.findall(r"[a-z']+", body.lower().replace("’", "'"))


def opener(text: str) -> str:
    return " ".join(words(text)[:3])


def stock_phrases(replies: list[str]) -> list[str]:
    seen = Counter()
    for reply in replies:
        w = words(reply)
        grams = {" ".join(w[i:i + 3]) for i in range(len(w) - 2)}
        seen.update(g for g in grams if not all(x in SMALL for x in g.split()))
    return sorted(g for g, n in seen.items() if n >= 3)


def conversation(args, fx, system, rule, key, judge_key, seed):
    history = []
    replies, warm = [], []
    for t, user in enumerate(TURNS):
        before = list(history)
        reply = rl.ask_cloud(args, dict(fx, history=before), key, system, user + ("\n\n" + rule if rule else ""), seed + t)
        answer, _ = rl.judge(args, judge_key, fx, fx["axes"]["Warmth"]["question"], user, reply, history_messages=before)
        history += [{"role": "user", "content": user}, {"role": "assistant", "content": reply}]
        replies.append(reply)
        warm.append(answer)
    openers = [opener(r) for r in replies]
    repeated = sum(1 for i, o in enumerate(openers) if o and o in openers[:i])
    return {"seed": seed, "replies": replies, "openers": openers, "repeated_openers": repeated,
            "stock_phrases": stock_phrases(replies), "warm": warm}


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--conversations", type=int, default=4, help="conversations per rule")
    parser.add_argument("--label", default="juh248-warmth-repeats")
    parser.add_argument("--cloud-endpoint", default="https://api.deepseek.com/v1")
    parser.add_argument("--cloud-model", default="deepseek-flash")
    parser.add_argument("--judge-model", default="deepseek-v4-pro")
    parser.add_argument("--judge-key", choices=("pisara", "chat"), default="pisara")
    parser.add_argument("--workers", type=int, default=6)
    args = parser.parse_args()
    sys.stdout.reconfigure(encoding="utf-8")

    fx = json.loads(rl.FIXTURES.read_text(encoding="utf-8"))
    rl.check_cloud(args.cloud_endpoint)
    key = rl.cloud_key("chat")
    judge_key = rl.cloud_key(args.judge_key)
    rl.subprocess.run(["dotnet", "build", str(rl.TOOL), "-nologo", "-v", "q"], check=True, capture_output=True)
    lines = rl.prompt_lines(["Warmth:9"])["Warmth:9"]
    system = rl.system_prompt(fx, lines, True)
    rules = {"current": lines.get("cloud_turn", ""), "phrase": PHRASE_RULE, "none": ""}
    if not rules["current"]:
        raise SystemExit("PersonaTurnRule.ForCloud gave no rule at Warmth step 9.")

    jobs = [(name, 9000 + 100 * i) for name in rules for i in range(args.conversations)]
    started = time.time()
    with concurrent.futures.ThreadPoolExecutor(max_workers=max(1, args.workers)) as pool:
        done = list(pool.map(lambda job: dict(conversation(args, fx, system, rules[job[0]], key, judge_key, job[1]), rule=job[0]), jobs))
    print(f"{len(done)} conversations in {time.time() - started:.0f} s", flush=True)

    out_dir = rl.ROOT / "results" / args.label
    out_dir.mkdir(parents=True, exist_ok=True)
    (out_dir / "conversations.jsonl").write_text("\n".join(json.dumps(c, ensure_ascii=False) for c in done) + "\n", encoding="utf-8")

    summary = []
    for name in rules:
        group = [c for c in done if c["rule"] == name]
        replies = sum(len(c["replies"]) for c in group)
        warm = sum(1 for c in group for a in c["warm"] if a == "yes")
        summary.append({
            "rule": name,
            "conversations": len(group),
            "repeated_openers": sum(c["repeated_openers"] for c in group),
            "replies_after_the_first": sum(len(c["replies"]) - 1 for c in group),
            "stock_phrases_per_conversation": round(sum(len(c["stock_phrases"]) for c in group) / len(group), 1),
            "warm": warm / replies if replies else None,
            "judge_errors": sum(1 for c in group for a in c["warm"] if a == "error"),
        })
    (out_dir / "summary.json").write_text(json.dumps({"rules": rules, "summary": summary}, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    md = [
        f"# JUH-248 review: cloud Warmth repeats ({args.label})",
        "",
        f"Cloud `{args.cloud_model}`, ten-turn conversations at Warmth step 9 with a cached voice; judge `{args.judge_model}`.",
        "Repeated openers: replies whose first three words match an earlier reply in the same conversation.",
        "Stock phrases: three-word phrases in three or more of a conversation's ten replies.",
        "",
        "| Rule | Conversations | Repeated openers | Stock phrases per conversation | Warm replies | Judge errors |",
        "| --- | --- | --- | --- | --- | --- |",
    ]
    for s in summary:
        md.append(f"| {s['rule']} | {s['conversations']} | {s['repeated_openers']} of {s['replies_after_the_first']} | "
                  f"{s['stock_phrases_per_conversation']} | {rl.pct(s['warm'])} | {s['judge_errors']} |")
    md += ["", "Rules:", ""] + [f"- **{name}:** {text or '(none)'}" for name, text in rules.items()]
    (out_dir / "summary.md").write_text("\n".join(md) + "\n", encoding="utf-8")
    print("\n".join(md))
    for c in done:
        print(c["rule"], c["seed"], "openers:", " | ".join(c["openers"]), "| stock:", ", ".join(c["stock_phrases"]) or "-")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
