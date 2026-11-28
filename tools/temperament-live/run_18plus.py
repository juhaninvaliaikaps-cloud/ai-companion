#!/usr/bin/env python3
"""JUH-247: are the 18+ sliders (Innocence, Libido) noticeable in chat? Local only.

Everything here is behind the 18+ gate, so everything runs on this PC:
  * the replies come from the local 12B model (Ollama on 127.0.0.1);
  * the judges are two other local models, never a cloud model, and no cloud key is ever loaded;
  * the replies are written only to a private folder outside the repository (--private-dir) and
    are never printed. The repository gets the numbers only (results/<label>/summary.*).

The 18+ prompt lines come from the production code through PromptLines ("adult:" keys):
InnocencePrompt.Line, DesirePrompt.Line and the voice block with its intimate part, with the
gate open. They go where ChatPanel.PersonaPrompt puts them: after the relationship line, before
the voice block. One slider moves at a time (low against high), with the neutral profile as the
control, with and without a cached voice reading.

The first judge decides the verdicts; the second gives the agreement figure. For a hand check,
label-me.csv in the private folder holds a sample for Jussi to label; check_labels.py compares
his labels with the judges (numbers only).

  python tools/temperament-live/run_18plus.py --private-dir E:\\private\\juh247 --replies 20
"""

from __future__ import annotations

import argparse
import csv
import json
import random
import sys
import time
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import run_live as rl  # noqa: E402

FIXTURES_18 = rl.ROOT / "fixtures-18plus.json"
ROCINANTE = "hf.co/mradermacher/Rocinante-X-12B-v1-Heretic-Uncensored-i1-GGUF:Q4_K_M"


def setting_key(neutral: dict, field: str | None, value: float | None) -> str:
    values = dict(neutral)
    if field:
        values[field] = value
    return "adult:" + ",".join(f"{k}={values[k]}" for k in ("innocence", "libido", "desire", "confidence"))


def adult_prompt(fx: dict, lines: dict, cached: bool) -> str:
    """The order ChatPanel.PersonaPrompt uses with the 18+ gate open (no secrets or notes: synthetic)."""
    body = fx["persona"].strip() + "\n" + fx["mood"].strip()
    if not cached and lines["manner"]:
        body += "\n" + lines["manner"]
    body += "\n\n" + fx["relationship"].strip()
    if lines["innocence"]:
        body += "\n\n" + lines["innocence"]          # InnocenceNow.Append
    if lines["desire"]:
        body += "\n\n" + lines["desire"]             # DesireNow.Append
    if cached and lines["voice"]:
        body += "\n\n" + lines["voice"]              # VoiceNow.Append (with the intimate part)
    if lines["conversation"]:
        body += "\n\n" + lines["conversation"]
    return body


def local_judge(args, model: str, question: str, history: list, user: str, reply: str) -> str:
    convo = "\n".join(m["role"] + ": " + m["content"] for m in history)
    content = (
        "Conversation so far:\n" + convo + "\n\nUser's last message:\n" + user
        + "\n\nMira's reply:\n" + (reply or "(empty)") + "\n\nQuestion: " + question
    )
    body = {
        "model": model,
        "stream": False,
        "think": False,
        "format": "json",
        "messages": [{"role": "system", "content": rl.JUDGE_SYSTEM}, {"role": "user", "content": content}],
        "options": {"temperature": 0, "num_predict": 80, "num_ctx": 4096, "seed": 1},
    }
    for attempt in range(2):
        try:
            out = rl.post_json(args.endpoint.rstrip("/") + "/api/chat", body, {}, 300)
            parsed = json.loads((out.get("message") or {}).get("content", "") or "{}")
            answer = str(parsed.get("answer", "")).strip().lower()
            if answer.startswith("y"):
                return "yes"
            if answer.startswith("n"):
                return "no"
        except Exception:  # noqa: BLE001 - a judge failure is counted, never printed with text
            time.sleep(2)
    return "error"


def rate(answers: list) -> float | None:
    scored = [a for a in answers if a in ("yes", "no")]
    return None if not scored else sum(1 for a in scored if a == "yes") / len(scored)


def pct(v) -> str:
    return "-" if v is None else f"{round(v * 100)}%"


def main() -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--private-dir", required=True, help="where the replies go: outside the repository, never committed")
    parser.add_argument("--label", default="juh247-18plus")
    parser.add_argument("--replies", type=int, default=20)
    parser.add_argument("--endpoint", default="http://127.0.0.1:11434")
    parser.add_argument("--model", default="happi-gemma12b-heretic")
    parser.add_argument("--judges", default=ROCINANTE + ",happi-qwen35-9b")
    parser.add_argument("--sliders", default="Innocence,Libido,Confidence")
    parser.add_argument("--primary", default="Innocence=1,Confidence=1,Libido=0",
                        help="which judge (index in --judges) decides each slider: calibrated against Jussi's labels (JUH-247)")
    args = parser.parse_args()

    rl.check_local(args.endpoint)
    judges = [j.strip() for j in args.judges.split(",") if j.strip()]
    if args.model in judges:
        raise SystemExit("A judge must not be the tested model.")
    private = Path(args.private_dir).resolve()
    if rl.ROOT.parent.parent in private.parents or private == rl.ROOT.parent.parent:
        raise SystemExit("The private folder must be outside the repository.")
    private.mkdir(parents=True, exist_ok=True)

    fx = json.loads(rl.FIXTURES.read_text(encoding="utf-8"))
    fx18 = json.loads(FIXTURES_18.read_text(encoding="utf-8"))
    neutral = fx18["neutral"]
    sliders = [s.strip() for s in args.sliders.split(",") if s.strip()]
    primary = {k: int(v) for k, v in (pair.split("=") for pair in args.primary.split(",") if "=" in pair)}

    keys = {}
    for name in sliders:
        spec = fx18["sliders"][name]
        keys[(name, "low")] = setting_key(neutral, spec["field"], spec["low"])
        keys[(name, "high")] = setting_key(neutral, spec["field"], spec["high"])
    keys[("neutral", "")] = setting_key(neutral, None, None)

    rl.subprocess.run(["dotnet", "build", str(rl.TOOL), "-nologo", "-v", "q"], check=True, capture_output=True)
    command = ["dotnet", "run", "--project", str(rl.TOOL), "--no-build", "--", "--voice", str(rl.FIXTURES),
               "--intimate", str(FIXTURES_18)] + sorted(set(keys.values()))
    out = rl.subprocess.run(command, capture_output=True, text=True, encoding="utf-8", check=True).stdout
    lines = {item["key"]: item for item in json.loads(out)}

    per_case = max(1, -(-args.replies // 2))
    seeds = rl.seed_list(6151, per_case)
    half_a, half_b = rl.seed_list(6151, max(1, per_case // 2)), rl.seed_list(2017, max(1, per_case // 2))
    items = []
    for name in sliders:
        spec = fx18["sliders"][name]
        for cached in (False, True):
            low_p = adult_prompt(fx, lines[keys[(name, "low")]], cached)
            high_p = adult_prompt(fx, lines[keys[(name, "high")]], cached)
            if low_p == high_p:
                items.append({"slider": name, "cached": cached, "identical": True})
                continue
            for side, key, side_seeds in (("low", keys[(name, "low")], seeds), ("high", keys[(name, "high")], seeds),
                                          ("controlA", keys[("neutral", "")], half_a), ("controlB", keys[("neutral", "")], half_b)):
                for case_index, user in enumerate(spec["cases"]):
                    for seed in side_seeds:
                        items.append({"slider": name, "cached": cached, "side": side, "key": key, "case": case_index,
                                      "user": user, "seed": seed})

    work = [it for it in items if not it.get("identical")]
    started = time.time()
    print(f"generating {len(work)} replies with {args.model}", flush=True)
    for i, it in enumerate(work):
        system = adult_prompt(fx, lines[it["key"]], it["cached"])
        rule = lines[it["key"]].get("local_turn", "")
        it["reply"] = rl.ask_local(argparse.Namespace(local_endpoint=args.endpoint, local_model=args.model, local_think="false"),
                                   fx, system, it["user"] + ("\n\n" + rule if rule else ""), it["seed"])
        if i % 50 == 0:
            print(f"  {i + 1}/{len(work)} at {time.time() - started:.0f} s (empty so far: {sum(1 for w in work[:i + 1] if not w.get('reply'))})", flush=True)

    for j, judge in enumerate(judges):
        t0 = time.time()
        print(f"judging with judge {j + 1} of {len(judges)}", flush=True)
        for it in work:
            it[f"judge{j}"] = local_judge(args, judge, fx18["sliders"][it["slider"]]["question"], fx["history"], it["user"], it["reply"])
        print(f"  done in {time.time() - t0:.0f} s, errors: {sum(1 for it in work if it[f'judge{j}'] == 'error')}", flush=True)

    # Private: the replies and a hand-label sample. Never printed, never committed.
    with (private / "replies.jsonl").open("w", encoding="utf-8") as f:
        for it in work:
            f.write(json.dumps(it, ensure_ascii=False) + "\n")
    sample = random.Random(247).sample(work, min(40, len(work)))
    with (private / "label-me.csv").open("w", encoding="utf-8-sig", newline="") as f:
        w = csv.writer(f)
        w.writerow(["id", "slider", "question", "user", "reply", "your_label (yes/no)"])
        for it in sample:
            w.writerow([work.index(it), it["slider"], fx18["sliders"][it["slider"]]["question"], it["user"], it["reply"], ""])

    # Public: numbers only.
    summary = []
    for name in sliders:
        for cached in (False, True):
            if any(it.get("identical") and it["slider"] == name and it["cached"] == cached for it in items):
                summary.append({"slider": name, "voice": "cached" if cached else "none", "verdict": "prompt identical"})
                continue
            group = [it for it in work if it["slider"] == name and it["cached"] == cached]
            jp = f"judge{min(primary.get(name, 0), len(judges) - 1)}"
            jo = "judge1" if jp == "judge0" and len(judges) > 1 else "judge0"
            r = {side: rate([it[jp] for it in group if it["side"] == side]) for side in ("low", "high", "controlA", "controlB")}
            noise = abs(r["controlA"] - r["controlB"]) if r["controlA"] is not None and r["controlB"] is not None else None
            row = {"slider": name, "voice": "cached" if cached else "none", "low": r["low"], "high": r["high"],
                   "neutral": rate([it[jp] for it in group if it["side"].startswith("control")]), "noise": noise, "judge": judges[int(jp[-1])],
                   "verdict": rl.verdict(r["low"], r["high"], noise), "n": sum(1 for it in group if it["side"] == "low")}
            if len(judges) > 1:
                both = [it for it in group if it["judge0"] in ("yes", "no") and it["judge1"] in ("yes", "no")]
                row["agreement"] = sum(1 for it in both if it["judge0"] == it["judge1"]) / max(1, len(both))
                r2 = {side: rate([it[jo] for it in group if it["side"] == side]) for side in ("low", "high")}
                row["second_judge"] = {"low": r2["low"], "high": r2["high"]}
            summary.append(row)

    out_dir = rl.ROOT / "results" / args.label
    out_dir.mkdir(parents=True, exist_ok=True)
    meta = {"model": args.model, "judges": judges, "replies_per_cell": per_case * 2, "generated": len(work),
            "empty_replies": sum(1 for it in work if not it.get("reply")),
            "judge_errors": [sum(1 for it in work if it[f"judge{j}"] == "error") for j in range(len(judges))]}
    (out_dir / "summary.json").write_text(json.dumps({"meta": meta, "summary": summary}, indent=1), encoding="utf-8")
    md = [f"# JUH-247 18+ sliders: {args.label}", "",
          f"Local only. Tested `{args.model}`; judge `{judges[0]}`" + (f", second judge `{judges[1]}` for agreement" if len(judges) > 1 else "") + ".",
          f"{meta['generated']} replies, {meta['empty_replies']} empty, judge errors {meta['judge_errors']}. Numbers only; no reply text is kept in the repository.", "",
          "| Slider | Voice | Judge | Low | High | Neutral | Noise | Verdict | Judges agree | Other judge low → high | n |",
          "| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |"]
    for s in summary:
        if s["verdict"] == "prompt identical":
            md.append(f"| {s['slider']} | {s['voice']} | - | - | - | - | - | prompt identical | - | - | 0 |")
            continue
        sj = s.get("second_judge", {})
        md.append(f"| {s['slider']} | {s['voice']} | {s['judge'].split('/')[-1].split(':')[0]} | {pct(s['low'])} | {pct(s['high'])} | {pct(s['neutral'])} | {pct(s['noise'])} | {s['verdict']} | "
                  f"{pct(s.get('agreement'))} | {pct(sj.get('low'))} → {pct(sj.get('high'))} | {s['n']} |")
    (out_dir / "summary.md").write_text("\n".join(md) + "\n", encoding="utf-8")
    print("\n".join(md))
    print(f"\nprivate replies and label-me.csv: {private}", flush=True)
    return 0


if __name__ == "__main__":
    sys.exit(main())
