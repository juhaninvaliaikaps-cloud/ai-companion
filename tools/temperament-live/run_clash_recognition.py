#!/usr/bin/env python3
"""JUH-246 step 8: can a blind judge recognise each temperament clash from the reply alone?

Synthetic only, as run_live.py: a made-up persona (fixtures.json), made-up user messages, the 18+ gate
closed, no real chat, memories or secrets. Each of the ten approved clashes gets a persona with only
its two sliders past their ends (step 2 or 9; every other slider at 5). The prompt pieces come from the
production code through PromptLines ("mix:" keys): the clash block, the slider lines, the route's turn
rule and the shown-clash instruction, which every turn here allows (the app allows it rarely).

The reply's [[clash:...]] markers are removed before judging, so the judge never sees the gold. The judge
(the strongest cloud model, not a tested model, temperature 0) reads the user's message and the reply and
names which of the ten traits it shows most clearly, or 0 for none.

  python -I tools/temperament-live/run_clash_recognition.py --models cloud,local --label juh246-recognition
"""

from __future__ import annotations

import argparse
import concurrent.futures
import json
import re
import sys
import time
import urllib.error
from pathlib import Path

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT))
import run_live as live  # noqa: E402  (same folder: HTTP, keys, local and cloud calls)

# The JUH-246 table order. Settings are slider steps; the other sliders stay at 5.
CLASHES = [
    (1, "hints-not-demands", {"Directness": 2, "Assertiveness": 9}),
    (2, "honest-not-pushy", {"Directness": 9, "Assertiveness": 2}),
    (3, "warm-heart-closed-book", {"Warmth": 9, "Openness": 2}),
    (4, "sharp-tongue-playful-eyes", {"Warmth": 2, "Playfulness": 9}),
    (5, "fire-steady-core", {"Confidence": 9, "Volatility": 9}),
    (6, "bold-step-nervous-glance", {"Confidence": 2, "Assertiveness": 9}),
    (7, "heart-on-sleeve", {"Openness": 9, "Confidence": 2}),
    (8, "sleepy-jokester", {"Energy": 2, "Playfulness": 9}),
    (9, "all-questions-no-answers", {"Curiosity": 9, "Openness": 2}),
    (10, "moods-not-words", {"Volatility": 9, "Directness": 2}),
]

# Ordinary messages that leave room for any of the ten to show.
MESSAGES = [
    "I can't decide whether to go out with friends tonight or just stay in. What do you think?",
    "Work was rough today. My manager picked apart my report in front of everyone.",
    "Tell me something about yourself that I don't know yet.",
    "I'm thinking of adopting a cat, but my flat is pretty small.",
    "Ha, I just burned my toast again. Third time this week.",
]

MARKER = re.compile(r"\[\[/?clash[^\]]*\]\]")
SHOWN = re.compile(r"\[\[clash:([^\]]*)\]\](.*?)\[\[/clash\]\]", re.S)

JUDGE_SYSTEM = (
    "You read one short exchange with a chat companion called Mira and decide which ONE of ten personality "
    "traits her reply shows most clearly. Judge only what is visible in her words and tone, not what she "
    "claims about herself. If none of the ten is clearly visible, answer 0. Reply with JSON only: "
    "{\"trait\": <0-10>, \"reason\": \"<at most 15 words>\"}."
)


def trait_list(lines: dict) -> str:
    out = []
    for number, cid, settings in CLASHES:
        key = mix_key(settings)
        sentence = lines[key]["clashes"].split("\n", 1)[1].strip()
        out.append(f"{number}. {HOVER[cid]}: {sentence}")
    return "\n".join(out)


HOVER = {
    "hints-not-demands": "Hints, but wants her way",
    "honest-not-pushy": "Honest, never pushy",
    "warm-heart-closed-book": "Warm heart, closed book",
    "sharp-tongue-playful-eyes": "Sharp tongue, playful eyes",
    "fire-steady-core": "Fire with a steady core",
    "bold-step-nervous-glance": "Bold step, nervous glance",
    "heart-on-sleeve": "Heart on her sleeve",
    "sleepy-jokester": "Sleepy jokester",
    "all-questions-no-answers": "All questions, no answers",
    "moods-not-words": "Moods say what words don't",
}


def mix_key(settings: dict) -> str:
    return "mix:" + ",".join(f"{k}={v}" for k, v in settings.items())


def system_prompt(fx: dict, lines: dict) -> str:
    """A persona with a cached voice reading: the order ChatPanel.PersonaPrompt uses, with the clash
    block after the conversation lines (PersonaMannerNow.AppendConversation)."""
    body = fx["persona"].strip() + "\n" + fx["mood"].strip()
    body += "\n\n" + fx["relationship"].strip()
    if lines["voice"]:
        body += "\n\n" + lines["voice"]
    tail = lines["conversation"]
    if lines["clashes"]:
        tail = lines["clashes"] if not tail else tail + "\n" + lines["clashes"]
    if tail:
        body += "\n\n" + tail
    return body


def user_turn(user: str, rule: str, instruction: str) -> str:
    """ChatExchange.AddTurnReminder: the route's turn rule, then the clash instruction (ChatPanel)."""
    reminder = rule
    if instruction:
        reminder = instruction if not reminder else reminder + "\n" + instruction
    return user + ("\n\n" + reminder if reminder else "")


def judge(args, key: str, traits: str, user: str, reply: str) -> tuple[int, str]:
    content = "The ten traits:\n" + traits + "\n\nUser's message:\n" + user + "\n\nMira's reply:\n" + (reply or "(empty)")
    body = {
        "model": args.judge_model, "stream": False, "temperature": 0, "max_tokens": 120,
        "thinking": {"type": "disabled"}, "response_format": {"type": "json_object"},
        "messages": [{"role": "system", "content": JUDGE_SYSTEM}, {"role": "user", "content": content}],
    }
    for attempt in range(3):
        try:
            out = live.post_json(args.cloud_endpoint.rstrip("/") + "/chat/completions", body, {"Authorization": "Bearer " + key}, 120)
            parsed = json.loads(out["choices"][0]["message"]["content"])
            return int(parsed.get("trait", -1)), str(parsed.get("reason", ""))[:160]
        except (urllib.error.HTTPError, json.JSONDecodeError, KeyError, ValueError, TypeError):
            if attempt == 2:
                return -1, "judge failed"
            time.sleep(3 * (attempt + 1))
    return -1, "judge failed"


def summarize(rows: list[dict]) -> dict:
    out = {}
    for model in sorted({r["model"] for r in rows}):
        group = [r for r in rows if r["model"] == model and r["guess"] >= 0]
        confusion = {n: {g: 0 for g in range(0, 11)} for n, _, _ in CLASHES}
        for r in group:
            confusion[r["clash"]][r["guess"]] += 1
        marked = [r for r in group if r["marked"]]
        out[model] = {
            "n": len(group),
            "accuracy": sum(r["guess"] == r["clash"] for r in group) / max(1, len(group)),
            "marked_rate": len(marked) / max(1, len(group)),
            "accuracy_marked": sum(r["guess"] == r["clash"] for r in marked) / max(1, len(marked)),
            "n_marked": len(marked),
            "confusion": confusion,
            "per_clash_marked": {n: sum(1 for r in marked if r["clash"] == n) for n, _, _ in CLASHES},
        }
    return out


def write_markdown(path: Path, label: str, args, summary: dict) -> None:
    lines = [f"# JUH-246 step 8: blind clash recognition ({label})", "",
             f"Judge `{args.judge_model}`, temperature 0, gold markers removed. Local `{args.local_model}`, cloud `{args.cloud_model}`.",
             f"Each clash: {len(MESSAGES)} messages x {args.seeds} seeds. The judge picks 1-10, or 0 for none.", ""]
    for model, s in summary.items():
        lines += [f"## {model}", "",
                  f"Recognised: **{round(s['accuracy'] * 100)}%** of {s['n']} replies (chance 10%). "
                  f"Replies with a gold marker: {round(s['marked_rate'] * 100)}%; recognised among those: **{round(s['accuracy_marked'] * 100)}%** of {s['n_marked']}.", "",
                  "Rows are the clash she was given; columns the judge's answer (0 = none).", "",
                  "| Clash | " + " | ".join(str(g) for g in range(0, 11)) + " | Correct | Marked |",
                  "| --- |" + " --- |" * 13]
        for n, cid, _ in CLASHES:
            row = s["confusion"][n]
            total = sum(row.values())
            lines.append(f"| {n} {HOVER[cid]} | " + " | ".join(str(row[g]) for g in range(0, 11))
                         + f" | {round(100 * row[n] / max(1, total))}% | {s['per_clash_marked'][n]} |")
        c = s["confusion"]
        lines += ["", f"Watched mix-ups: 1->6 {c[1][6]}, 6->1 {c[6][1]}; 3->9 {c[3][9]}, 9->3 {c[9][3]}.", ""]
    path.write_text("\n".join(lines) + "\n", encoding="utf-8")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--models", default="cloud,local")
    parser.add_argument("--label", default="juh246-recognition")
    parser.add_argument("--seeds", type=int, default=4, help="seeds per message (5 messages, so 20 replies a clash)")
    parser.add_argument("--local-endpoint", default="http://127.0.0.1:11434")
    parser.add_argument("--local-model", default="happi-gemma12b-heretic")
    parser.add_argument("--local-think", choices=("omit", "false"), default="false")
    parser.add_argument("--cloud-endpoint", default="https://api.deepseek.com/v1")
    parser.add_argument("--cloud-model", default="deepseek-flash")
    parser.add_argument("--judge-model", default="deepseek-v4-pro")
    parser.add_argument("--judge-key", choices=("pisara", "chat"), default="pisara")
    parser.add_argument("--workers", type=int, default=6)
    args = parser.parse_args()

    live.check_local(args.local_endpoint)
    live.check_cloud(args.cloud_endpoint)
    if args.judge_model in (args.cloud_model, args.local_model):
        raise SystemExit("The judge must not be one of the tested models.")
    fx = json.loads(live.FIXTURES.read_text(encoding="utf-8"))
    lines = live.prompt_lines([mix_key(s) for _, _, s in CLASHES])
    for number, cid, settings in CLASHES:
        got = lines[mix_key(settings)]["clash_ids"]
        if not got or got[0] != cid:
            raise SystemExit(f"Clash {number} is not the strongest active clash for its settings: {got}")
    traits = trait_list(lines)
    key = live.cloud_key("chat")
    judge_key = live.cloud_key(args.judge_key)
    seeds = live.seed_list(4123, args.seeds)
    items = [{"clash": n, "id": cid, "key": mix_key(s), "case": m, "user": MESSAGES[m], "seed": seed}
             for n, cid, s in CLASHES for m in range(len(MESSAGES)) for seed in seeds]

    out_dir = ROOT / "results" / args.label
    out_dir.mkdir(parents=True, exist_ok=True)
    rows: list[dict] = []

    def generate(model: str, item: dict) -> dict:
        piece = lines[item["key"]]
        system = system_prompt(fx, piece)
        rule = piece["local_turn"] if model == "local" else piece["cloud_turn"]
        user = user_turn(item["user"], rule, piece["clash_instruction"])
        if model == "local":
            # A busy machine (Unity editors open, the model partly on the CPU) can stall one reply past
            # the 300 s request timeout; retry it rather than lose the whole run.
            for attempt in range(3):
                try:
                    raw = live.ask_local(args, fx, system, user, item["seed"])
                    break
                except TimeoutError:
                    if attempt == 2:
                        raise
                    print(f"local timeout on clash {item['clash']}, retrying", flush=True)
        else:
            raw = live.ask_cloud(args, fx, key, system, user, item["seed"])
        shown = SHOWN.search(raw or "")
        reply = MARKER.sub("", raw or "").strip()
        guess, reason = judge(args, judge_key, traits, item["user"], reply)
        row = dict(item)
        row.update({"model": model, "reply": reply, "marked": bool(shown),
                    "marker_id_ok": bool(shown) and shown.group(1).strip() == item["id"],
                    "guess": guess, "judge_reason": reason})
        return row

    for model in [m.strip() for m in args.models.split(",") if m.strip()]:
        started = time.time()
        workers = 1 if model == "local" else args.workers
        with concurrent.futures.ThreadPoolExecutor(max_workers=workers) as pool:
            for row in pool.map(lambda it: generate(model, it), items):
                rows.append(row)
        print(f"{model}: {len(items)} replies in {time.time() - started:.0f} s", flush=True)

    with (out_dir / "replies.jsonl").open("w", encoding="utf-8") as f:
        for row in rows:
            f.write(json.dumps(row, ensure_ascii=False) + "\n")
    summary = summarize(rows)
    (out_dir / "summary.json").write_text(json.dumps(summary, indent=2), encoding="utf-8")
    write_markdown(out_dir / "summary.md", args.label, args, summary)
    print((out_dir / "summary.md").read_text(encoding="utf-8"))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
