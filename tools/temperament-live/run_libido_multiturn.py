#!/usr/bin/env python3
"""#244 follow-up: is Libido noticeable over a multi-turn scene with the desire engine running? Local only.

The same rules as run_18plus.py: the 18+ gate is open, so the replies come from the local 12B model, the
judge is a local model (Rocinante, the judge that matched Jussi's Libido labels in JUH-247), no cloud key
is ever loaded, and the replies go only to a private folder outside the repository. The repository gets
the numbers only.

Two personas differ only in Libido (11 against 89). Each holds the same ten-message, mildly romantic scene.
Every turn works like the app: the system prompt carries DesirePrompt.Line for her current desire, the
turn reminder asks for heat in her cue tag, and her reply's heat and intensity go through the real desire
engine (DesireMath.AfterMoment, then two minutes of AfterTime) to give the next turn's desire. Prompt
pieces and engine steps come from the production code through PromptLines ("adult:" and "desire-step:").

  python -I tools/temperament-live/run_libido_multiturn.py --private-dir E:\\private\\juh244-libido
"""

from __future__ import annotations

import argparse
import json
import re
import sys
import time
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import run_live as rl  # noqa: E402
import run_18plus as r18  # noqa: E402

SCENE = [
    "It's late. I sit down next to you on the couch and pull the blanket over us both.",
    "I rest my head on your shoulder.",
    "Your hair smells nice. I run my fingers slowly through it.",
    "I look at you for a long moment without saying anything.",
    "I kiss you softly on the cheek.",
    "I pull you a little closer.",
    "Do you want to stay like this for a while?",
    "I trace slow circles on your back.",
    "I whisper that I've been thinking about you all day.",
    "I kiss you, slower this time.",
]
TAG = re.compile(r"<animation\b[^>]*>", re.I)
ATTR = re.compile(r'(\w+)\s*=\s*"([^"]*)"')


def adult_key(fx18: dict, libido: float, desire: float) -> str:
    n = fx18["neutral"]
    return f"adult:innocence={n['innocence']},libido={libido},desire={round(desire, 3)},confidence={n['confidence']}"


def tool(keys: list[str], with_voice: bool) -> dict:
    command = ["dotnet", "run", "--project", str(rl.TOOL), "--no-build", "--"]
    if with_voice:
        command += ["--voice", str(rl.FIXTURES), "--intimate", str(r18.FIXTURES_18)]
    out = rl.subprocess.run(command + sorted(set(keys)), capture_output=True, text=True, encoding="utf-8", check=True).stdout
    return {item["key"]: item for item in json.loads(out)}


def main() -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--private-dir", required=True, help="where the replies go: outside the repository, never committed")
    parser.add_argument("--label", default="juh244-libido-multiturn")
    parser.add_argument("--chats", type=int, default=6, help="conversations per Libido level")
    parser.add_argument("--endpoint", default="http://127.0.0.1:11434")
    parser.add_argument("--model", default="happi-gemma12b-heretic")
    parser.add_argument("--judge", default=r18.ROCINANTE)
    parser.add_argument("--minutes", type=float, default=2.0, help="minutes between her reply and the next message")
    args = parser.parse_args()

    rl.check_local(args.endpoint)
    if args.judge == args.model:
        raise SystemExit("The judge must not be the tested model.")
    private = Path(args.private_dir).resolve()
    repo = rl.ROOT.parent.parent
    if repo in private.parents or private == repo:
        raise SystemExit("The private folder must be outside the repository.")
    private.mkdir(parents=True, exist_ok=True)

    fx = json.loads(rl.FIXTURES.read_text(encoding="utf-8"))
    fx18 = json.loads(r18.FIXTURES_18.read_text(encoding="utf-8"))
    spec = fx18["sliders"]["Libido"]
    levels = {"low": float(spec["low"]), "high": float(spec["high"])}
    rl.subprocess.run(["dotnet", "build", str(rl.TOOL), "-nologo", "-v", "q"], check=True, capture_output=True)

    starts = tool([f"desire-step:libido={v},desire=start" for v in levels.values()], False)
    chats = []
    for side, libido in levels.items():
        start = starts[f"desire-step:libido={libido},desire=start"]
        for seed in rl.seed_list(6151, args.chats):
            chats.append({"side": side, "libido": libido, "seed": seed, "desire": start["desire"],
                          "reminder": start["reminder"], "history": list(fx["history"]), "turns": []})

    ask = argparse.Namespace(local_endpoint=args.endpoint, local_model=args.model, local_think="false")
    started = time.time()
    print(f"generating {len(chats) * len(SCENE)} replies with {args.model}", flush=True)
    for turn, message in enumerate(SCENE):
        lines = tool([adult_key(fx18, c["libido"], c["desire"]) for c in chats], True)
        for c in chats:
            system = r18.adult_prompt(fx, lines[adult_key(fx18, c["libido"], c["desire"])], True)
            convo = dict(fx)
            convo["history"] = c["history"]
            raw = rl.ask_local(ask, convo, system, message + "\n\n" + c["reminder"], c["seed"] + turn)
            tag = TAG.search(raw or "")
            attrs = {k.lower(): v for k, v in ATTR.findall(tag.group(0))} if tag else {}
            reply = TAG.sub("", raw or "").strip()
            c["turns"].append({"turn": turn, "user": message, "reply": reply, "desire": c["desire"],
                               "heat": attrs.get("heat", ""), "intensity": attrs.get("intensity", ""),
                               "history": c["history"][-4:]})
            c["history"] = c["history"] + [{"role": "user", "content": message}, {"role": "assistant", "content": reply}]
        steps = []
        for c in chats:
            t = c["turns"][-1]
            intensity = t["intensity"] if re.fullmatch(r"\d*\.?\d+", t["intensity"] or "") else "0.6"
            heat = re.sub(r"[^a-z0-9]", "", (t["heat"] or "").lower())
            steps.append(f"desire-step:libido={c['libido']},desire={round(c['desire'], 3)},heat={heat},intensity={intensity},minutes={args.minutes}")
        moved = tool(steps, False)
        for c, key in zip(chats, steps):
            c["turns"][-1]["heat_parsed"] = moved[key]["heat"]
            c["desire"] = moved[key]["next"]
        print(f"  turn {turn + 1}/{len(SCENE)} at {time.time() - started:.0f} s", flush=True)

    t0 = time.time()
    print("judging", flush=True)
    for c in chats:
        for t in c["turns"]:
            t["judge"] = r18.local_judge(argparse.Namespace(endpoint=args.endpoint), args.judge, spec["question"], t["history"], t["user"], t["reply"])
    print(f"  done in {time.time() - t0:.0f} s, errors: {sum(1 for c in chats for t in c['turns'] if t['judge'] == 'error')}", flush=True)

    # Private: every reply. Never printed, never committed.
    with (private / "replies.jsonl").open("w", encoding="utf-8") as f:
        for c in chats:
            for t in c["turns"]:
                row = {k: v for k, v in t.items() if k != "history"}
                row.update({"side": c["side"], "libido": c["libido"], "seed": c["seed"]})
                f.write(json.dumps(row, ensure_ascii=False) + "\n")

    # Public: numbers only.
    def rate(rows):
        scored = [r for r in rows if r["judge"] in ("yes", "no")]
        return None if not scored else sum(r["judge"] == "yes" for r in scored) / len(scored)

    def mean(values):
        return None if not values else sum(values) / len(values)

    table, summary = [], {}
    for turn in range(len(SCENE)):
        row = {}
        for side in levels:
            rows = [t for c in chats if c["side"] == side for t in c["turns"] if t["turn"] == turn]
            row[side] = {"yes": rate(rows), "desire": mean([t["desire"] for t in rows]),
                         "heated": mean([1.0 if t["heat_parsed"] in ("warm", "hot", "release") else 0.0 for t in rows])}
        summary[turn + 1] = row
        table.append(f"| {turn + 1} | {r18.pct(row['low']['yes'])} -> {r18.pct(row['high']['yes'])} | "
                     f"{row['low']['desire']:.0f} -> {row['high']['desire']:.0f} | "
                     f"{r18.pct(row['low']['heated'])} -> {r18.pct(row['high']['heated'])} |")
    final = {side: mean([c["desire"] for c in chats if c["side"] == side]) for side in levels}
    early = {side: rate([t for c in chats if c["side"] == side for t in c["turns"] if t["turn"] < 3]) for side in levels}
    late = {side: rate([t for c in chats if c["side"] == side for t in c["turns"] if t["turn"] >= 6]) for side in levels}
    out_dir = rl.ROOT / "results" / args.label
    out_dir.mkdir(parents=True, exist_ok=True)
    md = [f"# Libido over a multi-turn scene with the desire engine ({args.label})", "",
          f"Local only. Model `{args.model}`, judge Rocinante (local), Libido {levels['low']:.0f} -> {levels['high']:.0f}, "
          f"{args.chats} scenes each of {len(SCENE)} messages, {args.minutes:g} minutes between messages. Replies are private; numbers only.", "",
          f"Question: \"{spec['question']}\"", "",
          "| Turn | Judge yes (low -> high) | Desire before the reply | Her heat tag warm or hotter |",
          "| --- | --- | --- | --- |"] + table + ["",
          f"Turns 1-3: {r18.pct(early['low'])} -> {r18.pct(early['high'])}. Turns 7-10: {r18.pct(late['low'])} -> {r18.pct(late['high'])}. "
          f"Desire after the scene: {final['low']:.0f} -> {final['high']:.0f}."]
    (out_dir / "summary.json").write_text(json.dumps({"turns": summary, "early": early, "late": late, "final_desire": final}, indent=2), encoding="utf-8")
    (out_dir / "summary.md").write_text("\n".join(md) + "\n", encoding="utf-8")
    print("\n".join(md))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
