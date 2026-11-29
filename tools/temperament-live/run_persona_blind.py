#!/usr/bin/env python3
"""JUH-246 step 4: are mixed personas distinct? A blind judge matches replies to personas.

Synthetic only, as run_live.py. Four realistic mixed personas (several sliders off the middle, with the
clashes that follow) hold the same six-message conversation, each with her own history. The prompt
pieces come from the production code through PromptLines ("mix:" keys). As in the app, a shown clash
is allowed rarely: here once, on the third message; its gold marker is removed before judging.

For every message and seed, the judge (the strongest cloud model, not a tested model, temperature 0)
sees the four persona profiles in words (slider names and levels, no prompt text), the user's message
and the four replies in shuffled order, and says which persona wrote which. Chance is 25%.

  python -I tools/temperament-live/run_persona_blind.py --models cloud,local --label juh246-persona-blind
"""

from __future__ import annotations

import argparse
import concurrent.futures
import json
import random
import re
import sys
import time
import urllib.error
from pathlib import Path

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT))
import run_live as live  # noqa: E402
from run_clash_recognition import MARKER, mix_key, system_prompt, user_turn  # noqa: E402

# Steps 1-10; unnamed sliders stay at 5. Each mix triggers at least one approved clash.
PERSONAS = {
    "A": {"Directness": 2, "Assertiveness": 9, "Warmth": 7, "Curiosity": 7},
    "B": {"Directness": 9, "Assertiveness": 2, "Warmth": 9, "Openness": 2},
    "C": {"Warmth": 2, "Playfulness": 9, "Energy": 2, "Confidence": 8},
    "D": {"Confidence": 2, "Assertiveness": 9, "Openness": 9, "Volatility": 8},
}

CONVERSATION = [
    "Hey, I'm home. Long day.",
    "My sister wants me to help her move this weekend, but I already promised myself a lazy Saturday.",
    "Honestly I'm not sure I'm good at saying no to people.",
    "Okay, different topic. What would you do with a completely free day?",
    "I tried cooking that new pasta recipe and it came out kind of mushy.",
    "Do you ever feel like you're not sure what you want?",
]
SHOW_CLASH_ON = 2  # the third message (0-based)

JUDGE_SYSTEM = (
    "Four chat companions with different temperaments answered the same message. You get each companion's "
    "temperament profile (slider levels) and the four replies in random order. Decide which companion wrote "
    "each reply, using each companion exactly once. Judge by tone and behaviour in the words. Reply with JSON "
    "only, mapping each reply number to a companion letter: {\"1\": \"<letter>\", \"2\": \"<letter>\", \"3\": \"<letter>\", \"4\": \"<letter>\"}."
)


def level(step: int) -> str:
    return {1: "very low", 2: "very low", 3: "low", 4: "a bit low", 5: "middle", 6: "a bit high",
            7: "fairly high", 8: "high", 9: "very high", 10: "very high"}[step]


def profile(name: str, settings: dict) -> str:
    parts = [f"{axis} {level(step)}" for axis, step in settings.items()]
    return f"{name}: " + ", ".join(parts) + "; every other slider in the middle."


def judge(args, key: str, profiles: str, user: str, shuffled: list[tuple[str, str]]) -> dict:
    replies = "\n\n".join(f"Reply {i + 1}:\n{text or '(empty)'}" for i, (_, text) in enumerate(shuffled))
    content = "Companions:\n" + profiles + "\n\nUser's message:\n" + user + "\n\n" + replies
    body = {
        "model": args.judge_model, "stream": False, "temperature": 0, "max_tokens": 300,
        "thinking": {"type": "disabled"}, "response_format": {"type": "json_object"},
        "messages": [{"role": "system", "content": JUDGE_SYSTEM}, {"role": "user", "content": content}],
    }
    for attempt in range(5):
        try:
            out = live.post_json(args.cloud_endpoint.rstrip("/") + "/chat/completions", body, {"Authorization": "Bearer " + key}, 120)
            parsed = json.loads(out["choices"][0]["message"]["content"])
            if isinstance(parsed, dict) and len(parsed) == 1 and isinstance(next(iter(parsed.values())), dict):
                parsed = next(iter(parsed.values()))  # {"assignment": {...}}
            answer = {}
            for k, v in parsed.items():
                digits = re.sub(r"\D", "", str(k))
                letter = re.sub(r"[^A-D]", "", str(v).upper())[:1]
                if digits and letter:
                    answer[digits] = letter
            if len(answer) == 4:
                return answer
            raise ValueError("incomplete assignment")
        except (urllib.error.URLError, OSError, json.JSONDecodeError, KeyError, AttributeError, ValueError):
            if attempt == 4:
                return {}
            time.sleep(5 * (attempt + 1))
    return {}


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--models", default="cloud,local")
    parser.add_argument("--label", default="juh246-persona-blind")
    parser.add_argument("--seeds", type=int, default=5)
    parser.add_argument("--local-endpoint", default="http://127.0.0.1:11434")
    parser.add_argument("--local-model", default="happi-gemma12b-heretic")
    parser.add_argument("--local-think", choices=("omit", "false"), default="false")
    parser.add_argument("--cloud-endpoint", default="https://api.deepseek.com/v1")
    parser.add_argument("--cloud-model", default="deepseek-flash")
    parser.add_argument("--judge-model", default="deepseek-v4-pro")
    parser.add_argument("--judge-key", choices=("pisara", "chat"), default="pisara")
    parser.add_argument("--workers", type=int, default=6)
    parser.add_argument("--rejudge", action="store_true", help="judge the saved replies.jsonl again, no new replies")
    args = parser.parse_args()

    live.check_local(args.local_endpoint)
    live.check_cloud(args.cloud_endpoint)
    if args.judge_model in (args.cloud_model, args.local_model):
        raise SystemExit("The judge must not be one of the tested models.")
    fx = json.loads(live.FIXTURES.read_text(encoding="utf-8"))
    lines = live.prompt_lines([mix_key(s) for s in PERSONAS.values()])
    for name, settings in PERSONAS.items():
        if not lines[mix_key(settings)]["clash_ids"]:
            raise SystemExit(f"Persona {name} has no active clash.")
    key = live.cloud_key("chat")
    judge_key = live.cloud_key(args.judge_key)
    profiles = "\n".join(profile(n, s) for n, s in PERSONAS.items())
    seeds = live.seed_list(4123, args.seeds)
    out_dir = ROOT / "results" / args.label
    out_dir.mkdir(parents=True, exist_ok=True)

    def converse(model: str, name: str, seed: int) -> list[dict]:
        """One persona's whole conversation; her own replies become her history."""
        piece = lines[mix_key(PERSONAS[name])]
        system = system_prompt(fx, piece)
        local_fx = dict(fx)
        history = list(fx["history"])
        rows = []
        for turn, message in enumerate(CONVERSATION):
            rule = piece["local_turn"] if model == "local" else piece["cloud_turn"]
            instruction = piece["clash_instruction"] if turn == SHOW_CLASH_ON else ""
            user = user_turn(message, rule, instruction)
            local_fx["history"] = history
            raw = (live.ask_local(args, local_fx, system, user, seed + turn) if model == "local"
                   else live.ask_cloud(args, local_fx, key, system, user, seed + turn))
            reply = MARKER.sub("", raw or "").strip()
            rows.append({"model": model, "persona": name, "seed": seed, "turn": turn, "user": message,
                         "reply": reply, "marked": bool(re.search(r"\[\[clash:", raw or ""))})
            history = history + [{"role": "user", "content": message}, {"role": "assistant", "content": reply}]
        return rows

    all_rows, judged = [], []
    if args.rejudge:
        with (out_dir / "replies.jsonl").open(encoding="utf-8") as f:
            all_rows = [json.loads(line) for line in f if line.strip()]
    for model in [m.strip() for m in args.models.split(",") if m.strip()]:
        if not args.rejudge:
            started = time.time()
            jobs = [(name, seed) for seed in seeds for name in PERSONAS]
            workers = 1 if model == "local" else args.workers
            with concurrent.futures.ThreadPoolExecutor(max_workers=workers) as pool:
                for rows in pool.map(lambda job: converse(model, *job), jobs):
                    all_rows.extend(rows)
            print(f"{model}: {len(jobs) * len(CONVERSATION)} replies in {time.time() - started:.0f} s", flush=True)

        sets = []
        for seed in seeds:
            for turn in range(len(CONVERSATION)):
                group = [r for r in all_rows if r["model"] == model and r["seed"] == seed and r["turn"] == turn]
                order = random.Random(seed * 31 + turn).sample(group, len(group))
                sets.append((seed, turn, order))

        def score(entry):
            seed, turn, order = entry
            answer = judge(args, judge_key, profiles, CONVERSATION[turn], [(r["persona"], r["reply"]) for r in order])
            hits = sum(1 for i, r in enumerate(order) if answer.get(str(i + 1)) == r["persona"])
            return {"model": model, "seed": seed, "turn": turn, "truth": [r["persona"] for r in order],
                    "answer": [answer.get(str(i + 1), "?") for i in range(len(order))], "hits": hits}

        with concurrent.futures.ThreadPoolExecutor(max_workers=3) as pool:
            judged.extend(pool.map(score, sets))

    with (out_dir / "replies.jsonl").open("w", encoding="utf-8") as f:
        for row in all_rows:
            f.write(json.dumps(row, ensure_ascii=False) + "\n")
    with (out_dir / "judged.jsonl").open("w", encoding="utf-8") as f:
        for row in judged:
            f.write(json.dumps(row) + "\n")

    md = [f"# JUH-246 step 4: blind persona attribution ({args.label})", "",
          f"Judge `{args.judge_model}`, temperature 0. Local `{args.local_model}`, cloud `{args.cloud_model}`. "
          f"{len(PERSONAS)} personas x {len(CONVERSATION)} messages x {len(seeds)} seeds; chance is 25%.", "",
          "Profiles shown to the judge:", ""] + ["- " + profile(n, s) for n, s in PERSONAS.items()] + [""]
    for model in sorted({j["model"] for j in judged}):
        rows = [j for j in judged if j["model"] == model]
        total = 4 * len(rows)
        hits = sum(j["hits"] for j in rows)
        perfect = sum(1 for j in rows if j["hits"] == 4)
        confusion = {a: {b: 0 for b in list(PERSONAS) + ["?"]} for a in PERSONAS}
        for j in rows:
            for truth, answer in zip(j["truth"], j["answer"]):
                confusion[truth][answer if answer in confusion[truth] else "?"] += 1
        md += [f"## {model}", "",
               f"Replies attributed correctly: **{round(100 * hits / max(1, total))}%** of {total}; all four right in {perfect} of {len(rows)} sets.", "",
               "| Wrote \\ judged | " + " | ".join(list(PERSONAS) + ["?"]) + " |", "| --- |" + " --- |" * (len(PERSONAS) + 1)]
        for a in PERSONAS:
            md.append(f"| {a} | " + " | ".join(str(confusion[a][b]) for b in list(PERSONAS) + ["?"]) + " |")
        by_turn = [round(100 * sum(j["hits"] for j in rows if j["turn"] == t) / max(1, 4 * sum(1 for j in rows if j["turn"] == t))) for t in range(len(CONVERSATION))]
        md += ["", "By message: " + ", ".join(f"{t + 1}: {p}%" for t, p in enumerate(by_turn)), ""]
    (out_dir / "summary.md").write_text("\n".join(md) + "\n", encoding="utf-8")
    print("\n".join(md))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
