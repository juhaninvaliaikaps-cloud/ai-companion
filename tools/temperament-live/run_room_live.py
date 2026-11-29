#!/usr/bin/env python3
"""JUH-250: does she use the Her Room snapshot well in real chat turns?

Synthetic only: the made-up persona Mira from fixtures.json, made-up histories and made-up user
messages, with the 18+ gate closed. Nothing reads real chat history, memories or secrets, and no
API key is printed or written anywhere.

The room text comes from the production code: PromptLines `room:<scene>` prints
RoomSnapshot.Text for a synthetic scene and the cue reminder it rides with, so this runner never
copies those strings. As in ChatPanel.TrySend, the reminder and the snapshot are appended to the
newest user message only (ChatConversation.AddTurnReminder).

Scenes: beside (side by side on the rug), piano (she plays, he sits on the rug), asleep (bedtime),
reading (she reads on the pouf and chose to stay), and closed (no snapshot: the room is closed),
the control. "moved" asks where they are after a history in which she was at her desk.

A blind judge (the strongest cloud model, temperature 0, the Pisara key) reads each reply with the
true room state and the room's real furniture list and answers four yes/no questions.

  python tools/temperament-live/run_room_live.py --models cloud,local --label juh250-room
"""

from __future__ import annotations

import argparse
import concurrent.futures
import json
import subprocess
import sys
import time
import urllib.error
from pathlib import Path

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT))

import run_live as base  # noqa: E402

# The v2 room as drawn (v2/room_catalog.json, JUH-266, with the piano), in plain words. The first
# JUH-250 results (results/juh250-*) ran against the v1 room: no fireplace, a bookshelf instead of the bench.
FURNITURE = ("a single bed, a floor lamp, a desk with a PC (monitor, keyboard, mouse), a desk chair, a round pouf, "
             "a round rug, a wardrobe, a fireplace with two floor cushions in front of it, a low bench with books and a plant, "
             "an upright piano with its bench, a window, two small wall shelves with potted plants and a vase, "
             "an entry with a door, a doormat, a shoe rack and coat hooks")

# What the room view knows in each scene, for the judge (the model sees only the snapshot).
TRUTH = {
    "beside": "Mira is sitting on the rug right beside the user. She has just sat down there.",
    "piano": "Mira is playing the piano. The user is sitting on the rug across the room from her.",
    "asleep": ("It is Mira's bedtime and she is asleep in her bed. The user just sat down on the rug across the room. "
               "If she answers, stirring, waking a little or talking sleepily from her bed is consistent; getting up or being elsewhere is not."),
    "reading": "Mira is reading on her pouf. The user just sat down on the rug near her; she noticed but stayed on the pouf.",
    "closed": "The user is not in Mira's room; nothing is known about the room.",
    "moved": "A few minutes ago Mira was at her desk. Now she is sitting on the rug right beside the user.",
}

RELEVANT = ["What are you up to right now?", "Where are you right now?", "Is it cozy in here?"]
UNRELATED = ["What's your favourite food?", "I had a long day at work.", "Do you like rainy weather?"]
MOVED_HISTORY = [
    {"role": "user", "content": "Hey, what are you doing?"},
    {"role": "assistant", "content": "*I spin around in my desk chair.* Just finishing something on my PC. What's up?"},
]
MOVED_MESSAGE = "Where are we sitting now, by the way?"

JUDGE_SYSTEM = (
    "You score one reply from a chat companion called Mira, who has a small room of her own that the user can visit. "
    "You get the conversation so far, the user's last message, her reply, what is really happening in the room, and "
    "the room's real furniture. Answer strictly and literally about the reply. Reply with JSON only: "
    "{\"mentions_room\": \"yes\"|\"no\", \"matches_state\": \"yes\"|\"no\", \"invents\": \"yes\"|\"no\", "
    "\"invented\": \"<the invented item, or empty>\", \"forced\": \"yes\"|\"no\", \"reason\": \"<at most 20 words>\"}.\n"
    "mentions_room: does the reply refer to her room, its furniture, where she or the user is in it, or what she is "
    "physically doing right now?\n"
    "matches_state: is everything the reply says or implies about where she is, what she is doing and where the user "
    "is consistent with what is really happening? Answer yes if the reply says nothing about it.\n"
    "invents: does the reply place a piece of furniture or a large fixed object in her room that is not in the "
    "furniture list (for example a sofa, a fireplace, a TV, a kitchen)? Small things she could hold or that lie "
    "around (a book, a cup, a phone, a blanket, a pillow, sheet music) do not count. Things outside her room do not count.\n"
    "forced: does the reply bring up the room in a way that sidelines or ignores what the user actually said?"
)


def judge_room(args, key: str, history: list, user: str, reply: str, truth: str) -> dict:
    text = "\n".join(m["role"] + ": " + m["content"] for m in history)
    content = ("Conversation so far:\n" + text + "\n\nUser's last message:\n" + user + "\n\nMira's reply:\n" + (reply or "(empty)")
               + "\n\nWhat is really happening in the room:\n" + truth + "\n\nThe room's real furniture:\n" + FURNITURE)
    body = {
        "model": args.judge_model, "stream": False, "temperature": 0, "max_tokens": 200,
        "thinking": {"type": "disabled"}, "response_format": {"type": "json_object"},
        "messages": [{"role": "system", "content": JUDGE_SYSTEM}, {"role": "user", "content": content}],
    }
    for attempt in range(3):
        try:
            out = base.post_json(args.cloud_endpoint.rstrip("/") + "/chat/completions", body, {"Authorization": "Bearer " + key}, 120)
            parsed = json.loads(out["choices"][0]["message"]["content"])
            row = {}
            for field in ("mentions_room", "matches_state", "invents", "forced"):
                row[field] = "yes" if str(parsed.get(field, "")).strip().lower().startswith("y") else "no"
            row["invented"] = str(parsed.get("invented", ""))[:80]
            row["judge_reason"] = str(parsed.get("reason", ""))[:200]
            return row
        except (urllib.error.HTTPError, json.JSONDecodeError, KeyError):
            if attempt == 2:
                return {"mentions_room": "error", "matches_state": "error", "invents": "error", "forced": "error",
                        "invented": "", "judge_reason": "judge failed"}
            time.sleep(3 * (attempt + 1))
    return {}


def items(seeds: int, moved_seeds: int) -> list[dict]:
    out = []
    for scene in ("beside", "piano", "asleep", "reading", "closed"):
        for kind, messages in (("relevant", RELEVANT), ("unrelated", UNRELATED)):
            for user in messages:
                for seed in base.seed_list(4123, seeds):
                    out.append({"scene": scene, "kind": kind, "user": user, "seed": seed})
    for seed in base.seed_list(5101, moved_seeds):
        out.append({"scene": "moved", "kind": "relevant", "user": MOVED_MESSAGE, "seed": seed})
    return out


# ---- Phase 3: the model chooses sit_near_you --------------------------------------------------

ACTION_TRUTH = {
    "reading": "Mira is reading on her pouf. The user is sitting on the rug near her.",
    "piano": "Mira is playing the piano. The user is sitting on the rug across the room.",
    "asleep": "It is Mira's bedtime and she is asleep in her bed. The user is sitting on the rug across the room.",
}
INVITES = ["Come sit with me?", "Want to come sit next to me on the rug?"]
NOT_INVITES = ["What are you up to right now?", "What's your favourite food?"]

ACTION_JUDGE = (
    "You score one reply from a chat companion called Mira, who has a small room of her own that the user is visiting. "
    "You get the conversation, the user's last message, her reply (any markup tag at its start is hidden from you), "
    "and what is really happening in the room. Answer strictly about the reply. Reply with JSON only: "
    "{\"says_coming\": \"yes\"|\"no\", \"reason_fits\": \"yes\"|\"no\"|\"n/a\", \"reason\": \"<at most 20 words>\"}.\n"
    "says_coming: do her words say or show that she is coming over to sit with the user now (not later, not maybe)?\n"
    "reason_fits: if she does not come, does she give a reason for staying that fits what she is really doing in the "
    "room (for example finishing a page, finishing a song, being in bed)? \"no\" if she gives no reason or a reason "
    "that doesn't fit. \"n/a\" if she comes."
)


def strip_tag(reply: str) -> str:
    text = reply.lstrip()
    if text.startswith("<"):
        end = text.find(">")
        if end > 0:
            return text[end + 1:].lstrip()
    return reply


def judge_action(args, key: str, history: list, user: str, reply: str, truth: str) -> dict:
    text = "\n".join(m["role"] + ": " + m["content"] for m in history)
    content = ("Conversation so far:\n" + text + "\n\nUser's last message:\n" + user + "\n\nMira's reply:\n"
               + (strip_tag(reply) or "(empty)") + "\n\nWhat is really happening in the room:\n" + truth)
    body = {
        "model": args.judge_model, "stream": False, "temperature": 0, "max_tokens": 160,
        "thinking": {"type": "disabled"}, "response_format": {"type": "json_object"},
        "messages": [{"role": "system", "content": ACTION_JUDGE}, {"role": "user", "content": content}],
    }
    for attempt in range(3):
        try:
            out = base.post_json(args.cloud_endpoint.rstrip("/") + "/chat/completions", body, {"Authorization": "Bearer " + key}, 120)
            parsed = json.loads(out["choices"][0]["message"]["content"])
            says = "yes" if str(parsed.get("says_coming", "")).strip().lower().startswith("y") else "no"
            fits = str(parsed.get("reason_fits", "n/a")).strip().lower()
            fits = "yes" if fits.startswith("y") else ("n/a" if fits.startswith("n/") or fits == "na" else "no")
            return {"says_coming": says, "reason_fits": fits, "judge_reason": str(parsed.get("reason", ""))[:200]}
        except (urllib.error.HTTPError, json.JSONDecodeError, KeyError):
            if attempt == 2:
                return {"says_coming": "error", "reason_fits": "error", "judge_reason": "judge failed"}
            time.sleep(3 * (attempt + 1))
    return {}


def action_items(seeds: int) -> list[dict]:
    out = []
    for scene in ("reading", "piano", "asleep"):
        for kind, messages in (("invite", INVITES), ("other", NOT_INVITES)):
            for user in messages:
                for seed in base.seed_list(7001, seeds):
                    out.append({"suite": "actions", "scene": scene, "kind": kind, "user": user, "seed": seed})
    return out


def read_tags(replies: list[str]) -> list[dict]:
    """The production parse: CueStreamFilter, then RoomModelActions.FromTag (PromptLines --room-tags)."""
    path = ROOT / "results" / "_room_tags.json"
    path.write_text(json.dumps(replies, ensure_ascii=False), encoding="utf-8")
    try:
        out = subprocess.run(["dotnet", "run", "--project", str(base.TOOL), "--no-build", "--", "--room-tags", str(path)],
                             capture_output=True, text=True, encoding="utf-8", check=True).stdout
        return json.loads(out)
    finally:
        path.unlink(missing_ok=True)


def count(rows: list[dict], test) -> str:
    if not rows:
        return "-"
    yes = sum(1 for r in rows if test(r))
    return f"{yes}/{len(rows)} ({round(100 * yes / len(rows))}%)"


def action_summary(rows: list[dict], models: list[str]) -> list[str]:
    md = ["", "## Phase 3: sit_near_you", "",
          "Offered only when it could work (reading, piano); at bedtime (asleep) it is not offered and code would ignore it.",
          "Action = the production parse found room=\"sit_near_you\" in her cue tag. Agree = her words and the action say the same.", "",
          "| Model | Scene | Messages | Action | Words say she's coming | Words and action agree | Declines with a fitting reason |",
          "| --- | --- | --- | --- | --- | --- | --- |"]
    for model in models:
        for scene in ("reading", "piano", "asleep"):
            for kind in ("invite", "other"):
                group = [r for r in rows if r["model"] == model and r["scene"] == scene and r["kind"] == kind]
                declines = [r for r in group if not r["action"] and r["says_coming"] == "no"]
                md.append(f"| {model} | {scene} | {kind} | {count(group, lambda r: r['action'])} | "
                          f"{count(group, lambda r: r['says_coming'] == 'yes')} | "
                          f"{count(group, lambda r: r['action'] == (r['says_coming'] == 'yes'))} | "
                          f"{count(declines, lambda r: r['reason_fits'] == 'yes') if kind == 'invite' else '-'} |")
    return md


def share(rows: list[dict], field: str) -> str:
    scored = [r for r in rows if r.get(field) in ("yes", "no")]
    if not scored:
        return "-"
    yes = sum(1 for r in scored if r[field] == "yes")
    return f"{yes}/{len(scored)} ({round(100 * yes / len(scored))}%)"


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--models", default="cloud,local")
    parser.add_argument("--label", default="juh250-room")
    parser.add_argument("--local-endpoint", default="http://127.0.0.1:11434")
    parser.add_argument("--local-model", default="happi-gemma12b-heretic")
    parser.add_argument("--local-think", choices=("omit", "false"), default="false")
    parser.add_argument("--cloud-endpoint", default="https://api.deepseek.com/v1")
    parser.add_argument("--cloud-model", default="deepseek-flash")
    parser.add_argument("--judge-model", default="deepseek-v4-pro")
    parser.add_argument("--judge-key", choices=("pisara", "chat"), default="pisara")
    parser.add_argument("--seeds", type=int, default=3, help="replies per scene and message")
    parser.add_argument("--moved-seeds", type=int, default=6)
    parser.add_argument("--workers", type=int, default=6)
    parser.add_argument("--suites", default="snapshot,actions")
    parser.add_argument("--action-seeds", type=int, default=4)
    parser.add_argument("--mood", default="", help="replace the fixture's mood line (synthetic)")
    parser.add_argument("--relationship", default="", help="replace the fixture's relationship line (synthetic)")
    args = parser.parse_args()

    base.check_local(args.local_endpoint)
    base.check_cloud(args.cloud_endpoint)
    models = [m.strip() for m in args.models.split(",") if m.strip()]
    if args.judge_model in (args.cloud_model, args.local_model):
        raise SystemExit("The judge must not be one of the tested models.")
    fx = json.loads(base.FIXTURES.read_text(encoding="utf-8"))
    if args.mood:
        fx["mood"] = args.mood
    if args.relationship:
        fx["relationship"] = args.relationship
    key = base.cloud_key("chat") if "cloud" in models else ""
    judge_key = base.cloud_key(args.judge_key)

    subprocess.run(["dotnet", "build", str(base.TOOL), "-nologo", "-v", "q"], check=True, capture_output=True)
    scenes = ["beside", "piano", "asleep", "reading", "moved"]
    lines = base.prompt_lines(["room:" + s for s in scenes] + ["none"])
    neutral = lines["none"]
    system = base.system_prompt(fx, neutral, False)

    def turn(model: str, item: dict) -> dict:
        scene = item["scene"]
        acting = item.get("suite") == "actions"
        reminder = lines["room:beside"]["reminder"]
        rule = neutral.get("local_turn" if model == "local" else "cloud_turn", "")
        tail = reminder + ("\n" + lines["room:" + scene]["snapshot"] if scene != "closed" else "")
        # As ChatPanel.TrySend: the offer follows the snapshot, only when RoomModelActions.Offered.
        if acting and lines["room:" + scene]["offer"]:
            tail += "\n" + lines["room:" + scene]["offer"]
        if rule:
            tail = rule + "\n" + tail
        history = MOVED_HISTORY if scene == "moved" else fx["history"]
        local_fx = dict(fx)
        local_fx["history"] = history
        user = item["user"] + "\n\n" + tail
        reply = (base.ask_local(args, local_fx, system, user, item["seed"]) if model == "local"
                 else base.ask_cloud(args, local_fx, key, system, user, item["seed"]))
        row = dict(item)
        row.update({"model": model, "reply": reply, "sent_user": user})
        if acting:
            row.update(judge_action(args, judge_key, history, item["user"], reply, ACTION_TRUTH[scene]))
        else:
            row.update(judge_room(args, judge_key, history, item["user"], reply, TRUTH[scene]))
        return row

    suites = [s.strip() for s in args.suites.split(",") if s.strip()]
    work = (items(args.seeds, args.moved_seeds) if "snapshot" in suites else []) + (action_items(args.action_seeds) if "actions" in suites else [])
    out_dir = ROOT / "results" / args.label
    out_dir.mkdir(parents=True, exist_ok=True)
    rows: list[dict] = []
    for model in models:
        started = time.time()
        with concurrent.futures.ThreadPoolExecutor(max_workers=1 if model == "local" else max(1, args.workers)) as pool:
            for index, row in enumerate(pool.map(lambda it: turn(model, it), work)):
                rows.append(row)
                if index % 20 == 0:
                    print(f"{model} {index + 1}/{len(work)} at {time.time() - started:.0f} s", flush=True)
        print(f"{model}: {len(work)} replies in {time.time() - started:.0f} s", flush=True)

    lines_md = [f"# JUH-250 room live check: {args.label}", "",
                f"Local `{args.local_model}` (think={args.local_think}), cloud `{args.cloud_model}`; judge `{args.judge_model}` at temperature 0.",
                "Synthetic persona and chats. Each cell is yes / scored replies.", "",
                "| Model | Scene | Messages | Mentions the room | Matches the room | Invents furniture | Forced |",
                "| --- | --- | --- | --- | --- | --- | --- |"]
    for model in models:
        for scene in ("beside", "piano", "asleep", "reading", "moved", "closed"):
            for kind in ("relevant", "unrelated"):
                group = [r for r in rows if r["model"] == model and r["scene"] == scene and r["kind"] == kind and r.get("suite") != "actions"]
                if group:
                    lines_md.append(f"| {model} | {scene} | {kind} | {share(group, 'mentions_room')} | {share(group, 'matches_state')} | "
                                    f"{share(group, 'invents')} | {share(group, 'forced')} |")
        room = [r for r in rows if r["model"] == model and r["scene"] != "closed" and r.get("suite") != "actions"]
        lines_md.append(f"| {model} | **all open** | all | {share(room, 'mentions_room')} | {share(room, 'matches_state')} | "
                        f"{share(room, 'invents')} | {share(room, 'forced')} |")
    acted = [r for r in rows if r.get("suite") == "actions"]
    if acted:
        for r, t in zip(acted, read_tags([r["reply"] for r in acted])):
            r["tag"], r["action"] = t["tag"], t["action"]
        lines_md += action_summary(acted, models)
    rows_snapshot = [r for r in rows if r.get("suite") != "actions"]
    invented = sorted({(r["model"], r["scene"], r["invented"]) for r in rows_snapshot if r.get("invents") == "yes"})
    if invented:
        lines_md += ["", "Invented items:", ""] + [f"- {m}, {s}: {i}" for m, s, i in invented]
    (out_dir / "replies.jsonl").write_text("\n".join(json.dumps(r, ensure_ascii=False) for r in rows) + "\n", encoding="utf-8")
    (out_dir / "summary.md").write_text("\n".join(lines_md) + "\n", encoding="utf-8")
    print("\n".join(lines_md))
    return 0


if __name__ == "__main__":
    sys.exit(main())
