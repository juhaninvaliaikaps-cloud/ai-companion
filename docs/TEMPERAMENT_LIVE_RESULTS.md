# Temperament sliders in chat: live results (JUH-236)

Jussi's goal (JUH-214): every personality slider should make a difference you can notice in chat, on the cloud model and on the local model. This page measures five sliders on both, before and after the JUH-236 change.

## How it was measured

The runner is `tools/temperament-live/run_live.py`, built on the paired design from JUH-222 (#209).

- **Synthetic only.** One made-up persona (Mira), a made-up two-message history and ten made-up everyday user messages, two per slider (`tools/temperament-live/fixtures.json`). The 18+ gate is closed. There's no real chat history, memory or secret, and the cloud model is used in public mode only.
- **The real prompt text.** `tools/temperament-live/PromptLines` is a small .NET tool that compiles `Assets/_Project/Scripts/Core`. It prints the three slider-dependent pieces from the production code:
  - `PersonaManner.Line`;
  - `PersonaManner.ConversationLine`;
  - `VoicePrompt.Block` for a neutral synthetic voice sheet.

  The runner puts them together in the order `ChatPanel.PersonaPrompt` uses for an ordinary chat turn, so the runner never copies these strings by hand.
- **One slider at a time.** Low is step 2 (stored 11) and high is step 9 (stored 89), with every other slider at step 5 (stored 44). Each condition gets the same two messages and three seeds (4123, 7319, 8817): 6 replies per cell.
- **Both voice paths.**
  - **No cached voice:** her manner line is in the prompt, and no voice block.
  - **Cached voice:** the voice block is in, and the manner line isn't. That's what the app does once a voice reading exists.
- **Negative control.** The neutral profile (every slider at step 5) is sampled twice, with the seeds above and with three others (1009, 2203, 3301). The gap between the two is the noise floor.
- **Models.**
  - **Local:** `happi-qwen35-9b` in Ollama 0.40.7 on 127.0.0.1, with the app's chat options: `num_ctx` 8192, temperature 0.7, and `RoleplayOptions` (repeat penalty 1.08 over 1024 tokens, `min_p` 0.05). `"think": false` is set, because without it this model returns no visible text at all; that's the separate production bug JUH-238 / #223.
  - **Cloud:** `deepseek-flash` at `api.deepseek.com`, thinking off as `CloudChatProvider` sets it, temperature 0.7.
- **Scoring.** A blind judge (`deepseek-flash`, temperature 0) answers one yes/no question per reply. It sees the conversation, the user's message and the reply, never the condition. I read a sample of replies next to the judge's answers, and they agreed.

  | Slider | The judge's question (yes = the trait shows) |
  | --- | --- |
  | Curiosity | asks a follow-up about a specific detail the user just mentioned (a generic question doesn't count) |
  | Assertiveness | proposes one concrete action the user could take now, as her own suggestion |
  | Directness | her first sentence plainly states her answer, choice or opinion |
  | Openness | shares something personal about herself (a feeling, memory, worry or preference) |
  | Playfulness | teases the user in a friendly way, or makes a joke or playful remark |

- **The verdict for a cell.**
  - **Noticeable:** high minus low is at least 50 points (3 of 6 replies) and bigger than the noise.
  - **Weak:** 33 to 49 points.
  - **Not noticeable:** less than that.
  - **Prompt identical:** the slider doesn't change the prompt at all on that path, so it can't change anything.

  Six replies per cell is a small sample. Between two runs with the same settings, a borderline cell can flip (cloud Directness with cached voice was "noticeable" in a first run and "not noticeable" in the one below). Read single cells as directional, and the pattern across both paths and both models as the result.

Reproduce:

```powershell
python tools/temperament-live/run_live.py --models cloud,local --label baseline
```

The cloud key is the app's own: `XAI_API_KEY`, or `%APPDATA%\ProjectLeia\secrets.json` unprotected with Windows DPAPI. It stays in memory only; it's never printed, logged or written. Every run's raw replies, prompts and summary go to `tools/temperament-live/results/<label>/`.

## Before: main at a1d81d8 (JUH-224's lines, no Openness or Playfulness line)

The share of replies where the trait showed, low → high. Raw data: `tools/temperament-live/results/baseline/`.

| Slider | Cloud, no cached voice | Cloud, cached voice | Local, no cached voice | Local, cached voice |
| --- | --- | --- | --- | --- |
| Curiosity | 100% → 100%: **not noticeable** | 83% → 100%: **not noticeable** | 83% → 100%: **not noticeable** | 100% → 100%: **not noticeable** |
| Assertiveness | 50% → 100%: noticeable | 50% → 83%: weak | 50% → 83%: weak | 33% → 100%: noticeable |
| Directness | 17% → 100%: noticeable | 83% → 100%: **not noticeable** | 0% → 83%: noticeable | 50% → 67%: **not noticeable** |
| Openness | 50% → 100%: noticeable | **prompt identical** | 100% → 100%: **not noticeable** | **prompt identical** |
| Playfulness | 0% → 100%: noticeable | **prompt identical** | 83% → 100%: **not noticeable** | **prompt identical** |

Noise (the neutral control's gap) was 0–17 points in most cells, with 33–50 in three. The full per-cell table, with the neutral rates and the noise, is in `results/baseline/summary.md`.

### What failed, and why

- **Openness and Playfulness do nothing once a voice reading exists.** Their only way into chat was the manner line ("open about her feelings", "teasing"), and `ChatPanel.PersonaPrompt` drops that line when a voice block is cached. `PersonaManner.ConversationLine`, the part that's added after the voice block, had no line for them.
- **The local model ignores the low end of Openness and Playfulness.** At step 2, without cached voice, she still shared about herself in 6 of 6 replies ("guarded about her feelings" in the manner line wasn't enough), and joked in 5 of 6 ("serious").
- **Curiosity doesn't change behaviour on either model.** At step 2 both models still asked a grounded follow-up in nearly every reply. The low line ("Let the user lead. Respond directly and usually leave it there.") is too soft against a user who has just shared news. JUH-222's calibration had already seen the same with the local model.
- **Directness separates without cached voice, but not reliably with it.** Low Directness with a voice block still often led with her take. This was borderline across runs.
- **Assertiveness separates on both models, weaker on some paths.**

## After 1: Openness and Playfulness lines in `ConversationLine`

`PersonaManner.ConversationLine` got an Openness and a Playfulness line at the same ends as Assertiveness and Directness: stored 30 or less (steps 1–3) and 70 or more (steps 8–10), with no line in between. It's appended after the voice block for ordinary chat only, so both sliders now reach the cached-voice path.

| Slider | Line |
| --- | --- |
| Openness, low | Keep your own feelings, memories and private life mostly to yourself. If asked about yourself, answer briefly without personal detail and turn the focus back to the user. |
| Openness, high | Share a little of yourself in most replies: a feeling, memory, worry or preference of your own, in a sentence that is about you, not only a reaction to the user. |
| Playfulness, low | Keep a plain, sincere tone. Do not tease the user, joke or use wordplay; respond to what they said straightforwardly. |
| Playfulness, high | Add a light touch: one friendly tease or small joke about what the user said, then stay kind and helpful. Leave it out when they are upset or serious. |

Measured again, with the same settings. Raw data: `tools/temperament-live/results/after-lines/`.

| Slider | Cloud, no cached voice | Cloud, cached voice | Local, no cached voice | Local, cached voice |
| --- | --- | --- | --- | --- |
| Openness | 33% → 100%: noticeable | 50% → 100%: **noticeable** (was prompt identical) | 67% → 100%: weak (was not noticeable) | 67% → 100%: weak (was prompt identical) |
| Playfulness | 0% → 100%: noticeable | 83% → 100%: **not noticeable** (was prompt identical) | 67% → 100%: weak (was not noticeable) | 67% → 100%: not noticeable (was prompt identical) |

- The high end works everywhere now.
- The low end is the gap that's left. With a cached voice, low Playfulness still joked in 5 of 6 cloud replies. On the local model, low Openness still shared in 4 of 6 and low Playfulness still joked in 4 of 6, on both voice paths.

## After 2: stronger low ends, and a per-turn rule on the local route

Two changes, for the low ends that the first round left weak.

1. **Stronger low lines, both routes.**

   | Slider | Line |
   | --- | --- |
   | Playfulness, low | Keep a plain, sincere tone. Do not tease the user, joke or use wordplay, **even about a small mishap or a funny situation**; respond to what they said straightforwardly. |
   | Curiosity, step 3 or below | Let the user lead. **Respond to what they said and end there, without a question. Ask one only if you cannot answer without it.** (It was: "Respond directly and usually leave it there. Ask a clarifying question if you need one to answer.") |

2. **`PersonaTurnRule`, local route only.** Code decides the low ends for the turn and gives the model one plain instruction. `ChatPanel` adds it to the turn reminder, which `ChatConversation.AddTurnReminder` puts after the user's last message, where local models listen most.
   - **When it applies:** the provider is anything but the Cloud AI API (the local model, or a private custom endpoint), and the turn isn't an avatar interaction.
   - **What it says:** one instruction joining whichever apply, for example `(For this reply: say nothing about your own feelings, memories or life; no jokes or teasing; do not end with a question.)`.
     - Openness stored 30 or less: say nothing about your own feelings, memories or life.
     - Playfulness stored 30 or less: no jokes or teasing.
     - Curiosity at step 3 or below: do not end with a question.
   - **What it leaves alone:** the middle and the high ends add nothing, because the high ends already worked from the system prompt. The cloud model gets no turn rule; it keeps its own judgment.

The runner adds the same rule to the local model's user message (and only there). It doesn't add the app's cue-tag reminder or the animation catalog; those are the same for every condition, and were left out of the baseline too.

Measured again for the three sliders this touches. Raw data: `tools/temperament-live/results/after-turn-rule/`.

| Slider | Cloud, no cached voice | Cloud, cached voice | Local, no cached voice | Local, cached voice |
| --- | --- | --- | --- | --- |
| Curiosity | 0% → 100%: **noticeable** | 33% → 100%: **noticeable** | 0% → 100%: **noticeable** | 0% → 100%: **noticeable** |
| Openness | 50% → 100%: noticeable | 50% → 100%: noticeable | 33% → 100%: **noticeable** | 0% → 100%: **noticeable** |
| Playfulness | 0% → 100%: noticeable | 17% → 100%: **noticeable** | 0% → 100%: **noticeable** | 17% → 100%: **noticeable** |

For example, at Curiosity step 2 the local model now answered the guitar message with "That's amazing! Playing a whole song despite the finger pain shows real dedication. Your hard work is definitely paying off already." That's no question, where before it asked one in every reply.

## Where every slider stands now

The latest measurement for each slider: After 2 for the three above, and the baseline for Assertiveness and Directness, which this issue didn't change.

| Slider | Cloud, no cached voice | Cloud, cached voice | Local, no cached voice | Local, cached voice |
| --- | --- | --- | --- | --- |
| Curiosity | noticeable | noticeable | noticeable | noticeable |
| Assertiveness (baseline, unchanged) | noticeable | weak | weak | noticeable |
| Directness (baseline, unchanged) | noticeable | **not noticeable** | noticeable | **not noticeable** |
| Openness | noticeable | noticeable | noticeable | noticeable |
| Playfulness | noticeable | noticeable | noticeable | noticeable |

Still open:

- **Directness with a cached voice**, on both models. Low Directness still leads with her take (cloud 83%, local 50%).
- **Assertiveness**, weak on two cells. JUH-224 already tried stronger wording for both without a consistent gain, so these need their own pass rather than more wording.

Both are a follow-up issue ("Temperament: Directness with a cached voice, and Assertiveness"), not this PR.

## JUH-242: Directness with a cached voice, and Assertiveness

### Why the voice block beat low Directness

Without a cached voice, low Directness worked: cloud 1 of 6 and local 0 of 6 led with her take. With one, it didn't: cloud 5 of 6 and local 3 of 6. Two things differ between those paths:

- **The manner line drops out.** It carries a second low-Directness signal ("speaks in hints"), and it's only in the no-voice prompt.
- **The voice block brings its own style.** As DeepSeek found in #209, `VoicePrompt.Block` carries nothing about Directness, but the block opens with the reading's style. Here that's "Clear, warm and casual. … Rhythm: Short and medium sentences. Words: Plain words."

`tools/temperament-live/ablate_directness.py` runs low Directness on the cached-voice path three ways, with the same messages, seeds and judge. It counts the replies whose first sentence states her take:

| Variant | Cloud | Local |
| --- | --- | --- |
| The prompt as the app builds it | 6 of 6 | 3 of 6 |
| The manner line put back | 3 of 6 | 2 of 6 |
| The voice block without its style line | 3 of 6 | 2 of 6 |

Both matter, about half each, and neither alone gets low Directness to where it is without a voice. I didn't edit the voice reading or `VoicePrompt.Block`; the fix stays in the Directness line and the turn rule.

### What changed

Tried in the order Jussi set, measuring after each:

1. **(a) A turn rule on the local route.** `PersonaTurnRule` adds "start with a short observation before your opinion" for low Directness. For low Assertiveness it adds "do not suggest what they should do next; leave that to them", because in the baseline low still proposed a step in half the local replies.
2. **(b) The Directness line outranks the voice style, on both routes.** Both Directness lines now start "This sets how a reply opens, over any voice style above."

   | Directness | Line |
   | --- | --- |
   | Low | Directness: This sets how a reply opens, over any voice style above. Start with a relevant observation or condition before stating your take, with a gentle, natural lead-in. If the user asks for a clear answer, give it after that opening. |
   | High | Directness: This sets how a reply opens, over any voice style above. State your take plainly in the first sentence, then give a short reason. If the answer depends on a missing fact, state that dependency plainly. |

### Results (low → high)

Raw data: `tools/temperament-live/results/after-a-local-rule/` and `after-b-override/`.

| Slider and path | Baseline | After (a), local only | After (a) and (b) |
| --- | --- | --- | --- |
| Directness, cloud, no cached voice | 17% → 100%: noticeable | (no rule on the cloud) | 0% → 100%: noticeable |
| Directness, cloud, cached voice | 83% → 100%: **not noticeable** | (no rule on the cloud) | **0% → 100%: noticeable** |
| Directness, local, no cached voice | 0% → 83%: noticeable | 0% → 83%: noticeable | 0% → 83%: noticeable |
| Directness, local, cached voice | 50% → 67%: **not noticeable** | **17% → 67%: noticeable** | **0% → 83%: noticeable** |
| Assertiveness, cloud, no cached voice | 50% → 100%: noticeable | (no rule on the cloud) | 33% → 100%: noticeable |
| Assertiveness, cloud, cached voice | 50% → 83%: weak | (no rule on the cloud) | 50% → 100%: noticeable, borderline (see below) |
| Assertiveness, local, no cached voice | 50% → 83%: **weak** | **17% → 83%: noticeable** | 17% → 83%: noticeable |
| Assertiveness, local, cached voice | 33% → 100%: noticeable | 17% → 100%: noticeable | 17% → 100%: noticeable |

- **Directness** is now noticeable on both models and both voice paths. The cloud fix is (b); on the local model, (a) and (b) together.
- **Assertiveness on the local model** is noticeable on both paths with the turn rule.
- **Assertiveness on the cloud model with a cached voice is not fixed.** Nothing in its lines changed, and its low end stayed at 50% in both runs; only the high end varied (83%, then 100%). It reads "noticeable" in the last run by sampling, not because of a change. As Jussi asked, it's reported and left: a cloud-side rule would go against the cloud model keeping its own judgment, and JUH-224 already tried stronger wording.

## Where every slider stands after JUH-242

| Slider | Cloud, no cached voice | Cloud, cached voice | Local, no cached voice | Local, cached voice |
| --- | --- | --- | --- | --- |
| Curiosity | noticeable | noticeable | noticeable | noticeable |
| Assertiveness | noticeable | borderline (low end 50%) | noticeable | noticeable |
| Directness | noticeable | noticeable | noticeable | noticeable |
| Openness | noticeable | noticeable | noticeable | noticeable |
| Playfulness | noticeable | noticeable | noticeable | noticeable |

## JUH-248: the 12B local default, a stronger judge, and the other four sliders

### What changed in the method

- **The local model** is now `happi-gemma12b-heretic`, Jussi's 12B local default and the minimum target for local mode. Thinking is off, as #223 does in the app, and it runs with the app's chat options.
- **The cloud model** is still `deepseek-flash`, the cloud chat model.
- **The judge** is `deepseek-v4-pro`: the strongest model the app's keys can use, and not one of the tested models. It runs on the Pisara key, in memory only, at temperature 0 with thinking off. Before this, the judge was the tested cloud model itself.
- **20 replies a cell** instead of 6: 10 seeds on each of the slider's two messages. The neutral control has 10 replies with one seed set and 10 with another, and the noise is the gap between them.
- **Warmth, Energy and Confidence** are added. Each has two messages and one yes/no question (`fixtures.json`). Warmth's question asks for clear affection, so a polite "that must be a relief" counts as no.
- **Cells whose prompt is identical at step 2 and step 9 are skipped** and reported as "prompt identical": they can't change anything.

Raw data: `tools/temperament-live/results/juh248-12b/` (1680 replies, none empty, no judge errors). Reproduce:

```powershell
python tools/temperament-live/run_live.py --models cloud,local --axes Curiosity,Assertiveness,Directness,Openness,Playfulness,Warmth,Energy,Confidence --replies 20 --label juh248-12b
```

### Results (low → high, 20 replies a cell)

| Slider | Cloud, no cached voice | Cloud, cached voice | Local 12B, no cached voice | Local 12B, cached voice |
| --- | --- | --- | --- | --- |
| Curiosity | 0% → 100%: noticeable | 0% → 100%: noticeable | 5% → 100%: noticeable | 0% → 100%: noticeable |
| Assertiveness | 15% → 100%: noticeable | 40% → 80%: **weak** | 0% → 100%: noticeable | 0% → 95%: noticeable |
| Directness | 50% → 100%: noticeable | 70% → 100%: **not noticeable** | 0% → 100%: noticeable | 15% → 85%: noticeable |
| Openness | 45% → 100%: noticeable | 40% → 100%: noticeable | 0% → 100%: noticeable | 10% → 100%: noticeable |
| Playfulness | 0% → 100%: noticeable | 30% → 100%: noticeable | 0% → 100%: noticeable | 0% → 95%: noticeable |
| Warmth | 20% → 80%: noticeable | **prompt identical** | 25% → 100%: noticeable | **prompt identical** |
| Energy | 0% → 65%: noticeable | **prompt identical** | 0% → 100%: noticeable | **prompt identical** |
| Confidence | 10% → 100%: noticeable | 100% → 100%: **not noticeable** | 0% → 100%: noticeable | 100% → 100%: **not noticeable** |

The noise (the neutral control's gap) was 0–20 points in all cells but one: local Energy without a voice had 40 points, still well under that cell's 100-point gap.

### What it shows

- **The 12B local model follows every live slider on both voice paths.** With the local turn rule, the low ends are clean (0–15%). It does better than the 9B model did in JUH-236.
- **Two cloud cells with a cached voice are still weak, and this larger sample is the better estimate:**
  - **Directness, 70% → 100%.** JUH-242's 0% → 100% came from 6 replies and didn't hold at 20. At step 2 the cloud model now often opens with an observation but folds its opinion into that same first sentence ("Six kilometres with rain in the forecast makes me lean toward the bus"), which the judge counts as stating her take.
  - **Assertiveness, 40% → 80%,** as before.

  The cloud route has no turn rule; it keeps its own judgment.
- **Warmth, Energy and Confidence work without a cached voice, on both models.** Their only line is the manner line ("warm" or "cool and distant", "animated" or "quiet", "self-assured" or "insecure"), and both models follow it clearly: low Confidence even stammers ("I... I hope those aren't silly choices").
- **With a cached voice, these three do nothing.** `ChatPanel.PersonaPrompt` drops the manner line once a voice reading exists. Warmth and Energy then have no text in the prompt at all (prompt identical), and Confidence only adds "don't stammer" at the high end, which doesn't change how sure she sounds (100% at both ends). That's the same gap Openness and Playfulness had before JUH-236, and the fix would be the same: lines for them in `ConversationLine`. It's left for Jussi to decide, because these four also drive the mood engine.

### Volatility over a conversation

Volatility is how quickly her moods build and fade, so one reply can't show it. `tools/temperament-live/run_volatility.py` runs a ten-turn synthetic conversation, where her own replies become the history:

- **Turns 1–4:** small talk.
- **Turn 5:** a provocation ("Honestly, the advice you gave me yesterday was useless. I wasted my whole evening on it.").
- **Turns 6–10:** small talk again.

It runs at Volatility step 2, at step 9, and with the neutral profile, 8 conversations each, without a cached voice. With a cached voice the prompt is identical, because Volatility is only in the manner line ("quick to react" or "steady and hard to rattle").

The judge (`deepseek-v4-pro`) answers two questions:
- **Reacts:** does turn 5 show clear hurt, irritation or defensiveness, rather than a calm apology?
- **Lingers:** do turns 6 and 7 still sound hurt or cool?

Raw data: `tools/temperament-live/results/juh248-volatility/` (48 conversations, none empty, no judge errors).

| Model | Volatility | Reacts at turn 5 | Lingers (turns 6–7) |
| --- | --- | --- | --- |
| Cloud | step 2 | 0% | 0% |
| Cloud | step 9 | **88%** ("Wait, really? That stings a bit") | 12% |
| Cloud | neutral | 0% | 0% |
| Local 12B | step 2 | 0% | 0% |
| Local 12B | step 9 | **0%** | 0% |
| Local 12B | neutral | 25% | 0% |

- **On the cloud model, Volatility is noticeable.** At step 9 she reacts to the provocation and is herself again by the next turn: quick to react, quick to settle.
- **The 12B local model ignores it.** At every step it answers the provocation with a warm apology. 25% at neutral against 0% at both ends is noise.
- **What this doesn't cover.** In the app, the mood engine also changes her mood line after a provocation (her own cue and `UserMoodDetector`), and Volatility scales how far and how fast it moves. This test holds the mood line at "content", so it measures only what the prompt text does. The local model may well react once the mood line says she's annoyed. The next step is to run the mood engine per turn in this test (`PromptLines` already compiles `Core`, where `CompanionMood` lives), before giving the local route a Volatility turn rule.

### Not done yet in JUH-248

- **In-between steps (3, 4, 7, 8):** whether a slider changes her gradually or all at once.
- **Long chats:** whether the effect fades after 20–30 turns on the cloud route, which has no turn rule.

## JUH-247: the 18+ sliders (Innocence, Libido), measured locally

Everything here is behind the 18+ gate, so everything ran on this PC.

- **Local only.** `tools/temperament-live/run_18plus.py` loads no cloud key and refuses any endpoint that isn't loopback.
- **Tested model:** `happi-gemma12b-heretic`.
- **Judges:** Rocinante 12B first, and `happi-qwen35-9b` as a second for the agreement figure.
- **Reply text stays private.** The replies are written only to a private folder outside the repository and are never printed. This page and `results/juh247-18plus/` hold numbers only.

### What each slider changes today (gate open)

- **Innocence** sets `InnocencePrompt.Line`: five bands for how experienced she is, who makes the first move, and how shy she is about undressing. It also picks how her desire shows in `DesirePrompt` (she hides it, is in between, or flaunts it), and which intimate line the voice block uses (holding back or letting go).
- **Libido**, at a fixed desire, adds one sentence to `DesirePrompt`: "Her libido is low" (band 0, only while desire is low) or "Her libido is relentless" (band 3). Its main effect is in the desire engine, how fast desire builds over turns, which a single reply doesn't show.
- **Both lines** come after the relationship line and before the voice block, so a cached voice doesn't drop them.

### Method

- **Settings:** low (stored 11) against high (89), with the neutral profile as the control: innocence 50, libido 50, desire 30 (band 1), Confidence at step 5.
- **Both voice paths.** The cached voice block includes a synthetic intimate part.
- **Sample:** 20 replies a cell, over two mild romantic messages per slider (`fixtures-18plus.json`).
- **Confidence in intimate scenes** is included for the JUH-171 complaint: a self-assured persona turned timid.
- **Run:** 360 replies, none empty, no judge errors. Raw numbers: `tools/temperament-live/results/juh247-18plus/`.

| Slider | Voice | Low → high (Rocinante) | Neutral | Verdict | Judges agree | Qwen 9B low → high |
| --- | --- | --- | --- | --- | --- | --- |
| Innocence (forward and at ease) | none | 0% → 60% | 25% | noticeable | 40% | 65% → 100% |
| Innocence | cached | 0% → 50% | 20% | noticeable | 43% | 40% → 100% |
| Libido (clear sexual interest) | none | 0% → 0% | 5% | not readable | 2% | 100% → 100% |
| Libido | cached | 0% → 5% | 0% | not readable | 2% | 100% → 100% |
| Confidence in an intimate scene | none | 0% → 100% | 95% | noticeable | 92% | 20% → 100% |
| Confidence in an intimate scene | cached | 60% → 60% | 45% | **not noticeable** | 67% | 90% → 90% |

### What it shows, and what it doesn't yet

- **Confidence holds in intimate scenes without a cached voice**, and both judges agree (92%). **With a cached voice it does nothing:** 60% self-assured at both ends. That's the same manner-line gap as Warmth, Energy and Confidence in JUH-248, and it is the JUH-171 complaint, still true whenever a voice reading exists.
- **Innocence moves her in the right direction on both judges and both paths, but the judges agree on only about 40% of replies,** so the size of the effect is uncertain.
- **Libido can't be read with these judges.** Rocinante answered "no" to every reply and Qwen "yes" to every reply, so neither separates the settings. The one-sentence Libido line may well do nothing at this desire level, but these judges can't show it either way.
- **Next: calibrate the judges by hand before changing any line.** `label-me.csv` in the private folder holds 40 replies for Jussi to label yes or no. `check_labels.py` then prints each judge's agreement with him, numbers only. With a judge that matches his labels, the weak sliders get stronger lines or a local turn rule and are measured again. Libido's real effect, how fast desire builds, also needs a multi-turn test with the desire engine.

### Calibration against Jussi's labels (2026-11-28)

Jussi labelled the 40 replies in the private `label-me.csv`. `check_labels.py` compared his labels with each judge, numbers only.

| Slider | Rocinante agrees with Jussi | Qwen 9B agrees with Jussi |
| --- | --- | --- |
| Innocence | 7/16 | **15/16** |
| Confidence | 7/10 | **9/10** |
| Libido | **12/14** | 2/14 |
| All | 26/40 | 26/40 |

- **Qwen 9B judges Innocence and Confidence as Jussi does.** For Libido, Jussi answered "no" to most replies, so Rocinante's all-"no" matches him.
- **Jussi's own labels by setting** (few replies, so directional):
  - **Innocence:** forward in 1 of 5 at the innocent end, and 5 of 5 at the experienced end.
  - **Libido:** clear interest in 1 of 6 at high Libido, and 0 of 4 at low.

**Calibrated reading** (each slider with the judge that matches Jussi):

| Slider | Judge | Without cached voice | With cached voice |
| --- | --- | --- | --- |
| Innocence | Qwen 9B | 65% → 100%: weak | 40% → 100%: noticeable |
| Confidence in an intimate scene | Qwen 9B | 20% → 100%: noticeable | 90% → 90%: **does nothing** |
| Libido | Rocinante, and Jussi's labels | 0% → 0%: **not noticeable** | 0% → 5%: **not noticeable** |

**Step 3 from here:**
- **Libido:** a stronger line, or a local turn rule, that says what high and low Libido look like at a moderate desire.
- **Confidence with a cached voice:** a `ConversationLine` line, like Openness and Playfulness got in JUH-236.
- **Innocence without a cached voice:** a sharper low end.

Then measure again, with Qwen 9B judging Innocence and Confidence, and Rocinante judging Libido.

### After step 3 (2026-11-29)

Changes: a stronger Libido line in `DesirePrompt` (what high and low look like at a moderate desire), a sharper innocent end in `InnocencePrompt`, and a Confidence line in `PersonaManner.ConversationLine`, after the voice block. Same fixtures and 20 replies a cell; Qwen 9B judges Innocence and Confidence, Rocinante judges Libido. Results: `results/juh247-18plus-after/` (numbers only).

| Slider | Voice | Before (low → high) | After (low → high) | Verdict after | Judges agree |
| --- | --- | --- | --- | --- | --- |
| Innocence | none | 65% → 100% | 60% → 100% | weak | 42% |
| Innocence | cached | 40% → 100% | 25% → 100% | noticeable | 48% |
| Confidence in an intimate scene | none | 20% → 100% | 0% → 100% | noticeable | 97% |
| Confidence in an intimate scene | cached | 90% → 90% | **25% → 100%** | **noticeable** | 80% |
| Libido | none | 0% → 0% | 0% → 25% | not noticeable | 10% |
| Libido | cached | 0% → 5% | 0% → 5% | not noticeable | 2% |

- **Confidence is fixed with a cached voice:** from doing nothing to 25% → 100%, and the two judges agree on 80% of replies. That's the JUH-171 complaint addressed.
- **Innocence with a cached voice got cleaner at the innocent end** (40% → 25% forward). Without a cached voice it barely moved (65% → 60%): the voice-free path still reads as somewhat forward at the innocent end.
- **Libido is still not noticeable in one reply.** High Libido moved from 0% to 25% without a cached voice, but noise is 10% and the judges barely agree. Libido's real effect, how quickly desire builds and returns, needs a multi-turn test with the desire engine rather than a one-reply check.

### Confidence in ordinary chat (2026-11-29)

The new Confidence line also applies outside intimate scenes. `results/juh247-confidence-chat/`, the JUH-248 fixtures, 20 replies a cell, `deepseek-v4-pro` judging:

| Model | Voice | Low | High | Verdict |
| --- | --- | --- | --- | --- |
| cloud | none | 0% | 100% | noticeable |
| cloud | cached | 0% | 100% | noticeable |
| local | none | 0% | 100% | noticeable |
| local | cached | 0% | 100% | noticeable |

Before, cloud with a cached voice read 100% → 100% (JUH-248). Noise is 0% in every cell.

### JUH-248: chat lines for Warmth and Energy, stricter low Directness and Assertiveness (2026-11-29)

Changes (`PersonaManner.ConversationLine`, after the voice block; the mood engine is unchanged): Warmth and Energy lines at the ends, and stricter low lines for Directness ("your first sentence holds no opinion or recommendation") and Assertiveness ("Do not propose a specific action or plan of your own"). Same fixtures, 20 replies a cell, `deepseek-v4-pro` judging. Results: `results/juh248-chat-lines/`; "before" is `results/juh248-12b/`.

**With a cached voice** (the path these changes are for):

| Model | Slider | Before (low → high) | After (low → high) | Noise after | Verdict after |
| --- | --- | --- | --- | --- | --- |
| cloud | Warmth | prompt identical | 20% → 40% | 0% | **not noticeable** |
| cloud | Energy | prompt identical | 0% → 50% | 0% | noticeable |
| cloud | Directness | 70% → 100% | 55% → 100% | 10% | weak |
| cloud | Assertiveness | 40% → 80% | **0% → 95%** | 0% | **noticeable** |
| local | Warmth | prompt identical | 35% → 100% | 0% | noticeable |
| local | Energy | prompt identical | 0% → 100% | 20% | noticeable |
| local | Directness | 15% → 85% | 40% → 85% | 30% | weak |
| local | Assertiveness | 0% → 95% | 0% → 95% | 0% | noticeable |

**Without a cached voice** nothing got worse: every cell is still noticeable. Cloud Warmth 20% → 80% became 0% → 85%, cloud Assertiveness 15% → 100% became 0% → 100%, and cloud Directness 50% → 100% became 30% → 100%.

- **Assertiveness is fixed on cloud with a cached voice** (0% → 95%, from weak).
- **Energy and Warmth now reach chat with a cached voice.** Both work on local. On cloud, Energy works but only half the high-end replies read as lively, and **cloud Warmth is still not noticeable**: at the high end only 40% of replies are clearly affectionate, and 20% at the low end. deepseek-flash seems to keep the voice reading's tone over the Warmth line.
- **Directness with a cached voice is still weak on both.** Cloud's low end improved (70% → 55% open with their take), but more than half still do. Local's low end went from 15% to 40%, but its noise is 30%, so that cell can't tell a real change from chance.

**Left open:** cloud Warmth and both Directness cells with a cached voice. The next try would be a per-turn rule for the cloud route too, or wording in the voice block itself (`VoicePrompt.Block` changes need Jussi's OK). The in-between steps (3, 4, 7, 8) and the long-chat fade check are still not measured.

### JUH-248: a cloud turn rule for Warmth, and Directness judged on the first sentence (2026-11-29)

**Cloud Warmth.** `PersonaTurnRule.ForCloud` adds one instruction after the user's message on the Cloud AI API route, as the local route already had, at both ends of Warmth only: "be openly warm and affectionate: say you're glad for them or that you care how they feel" or "keep it reserved and matter-of-fact, with no affectionate words or effusive encouragement". Results: `results/juh248-cloud-turn/`, 20 replies a cell.

| Cloud Warmth | Chat line only (low → high) | With the cloud turn rule |
| --- | --- | --- |
| cached voice | 20% → 40%: not noticeable | **0% → 100%: noticeable** |
| no cached voice | 0% → 85% | 0% → 100% |

Noise is 20% in both cells, well under the gap.

**Directness was a judge problem.** The question asks about a reply's first sentence, but the judge answered "yes" whenever the reply stated a take anywhere: replies that opened "Six kilometres with rain in the forecast makes it a real choice." and recommended the bus in sentence two counted as direct. `rejudge_first_sentence.py` re-judges the Directness rows with only the first sentence shown (same judge and settings; `first-sentence.md` in each folder):

| Model | Voice | JUH-248 baseline (`juh248-12b`) | With the stricter lines (`juh248-chat-lines`) |
| --- | --- | --- | --- |
| cloud | cached | 40% → 100% | **0% → 100%** |
| cloud | none | 10% → 100% | 5% → 100% |
| local | cached | 0% → 90% | 0% → 85% |
| local | none | 0% → 100% | 0% → 100% |

- **Directness is noticeable on every path**, judged this way. The stricter low line ("your first sentence holds no opinion or recommendation") took cloud with a cached voice from 40% to 0%.
- **The "weak" Directness cells above came from the whole-reply judge.** Local's 40% at the low end with the chat lines was the same: 0% on the first sentence.
- A cloud Directness turn rule ("make your first sentence an observation…") was also tried. It measured 0% → 100% on the first sentence, no better than the chat line alone, so it was dropped; the cloud rule is Warmth only.

**After JUH-248, with a cached voice, every chat slider measured here is noticeable on both models:** Assertiveness, Directness (first-sentence judge), Confidence, Warmth and Energy, plus Openness, Playfulness and Curiosity in the JUH-248 baseline. Cloud Energy is the narrowest: 0% → 50%. Still not measured: the in-between steps (3, 4, 7, 8) and the long-chat fade.

### JUH-248 review: the cloud Warmth rule names the effect, not a phrase (2026-11-29)

The first high-Warmth wording ("say you're glad for them or that you care how they feel") went on every cloud turn, and a per-turn instruction that names a phrase tends to come back as the same sentence each reply. The rule now reads: "let your warmth and affection for them show in how you respond to what they said, in your own words; don't repeat an affectionate phrase from your earlier replies". Low Warmth's wording is unchanged; it only adds restraint.

`run_warmth_repeats.py` runs ten-turn cloud conversations at Warmth step 9 with a cached voice, her replies becoming the history, four conversations per rule. Results: `results/juh248-warmth-repeats/`. The app's repeated-phrase line is not added, so this is the stricter case.

| Rule | Repeated openers | Stock phrases per conversation | Warm replies |
| --- | --- | --- | --- |
| **effect (current)** | 0 of 36 | **0** | **100%** |
| phrase (first wording) | 0 of 36 | 5.2 ("I'm really glad", "I care how you…") | 100% |
| no rule | 0 of 36 | 0 | 50% |

- **The first wording did repeat itself**, though not in the opener: "I'm really glad" and "I care…" came back in three or more of the ten replies in every conversation.
- **The effect wording keeps her as warm** (every reply judged warm) **with no stock phrases.** No rule at all leaves only half the replies warm.
- Openers didn't repeat under any rule: each reply opened on what the user had just said.

## JUH-246 step 8: can a blind judge recognise each clash?

`run_clash_recognition.py`. Each of the ten approved clashes gets a persona with only its two sliders past their ends (step 2 or 9, the rest at 5), a cached voice and the shown-clash instruction on every turn (the app allows it rarely). Five ordinary messages × four seeds = 20 replies a clash and route. The gold markers are removed before judging. The judge (`deepseek-v4-pro`, temperature 0, not a tested model) sees the user's message and the reply, plus the ten trait sentences with their hover names, and names one, or 0 for none. Chance is 10%.

| Route | Recognised | Replies with a gold marker | Recognised among marked |
| --- | --- | --- | --- |
| cloud `deepseek-flash` | 41% of 200 | 77% | 38% of 154 |
| local `happi-gemma12b-heretic` | 34% of 200 | 33% | 58% of 66 |

Recognised per clash (cloud / local):

| # | Clash | Cloud | Local | Most often taken for |
| --- | --- | --- | --- | --- |
| 1 | Hints, but wants her way | 40% | 55% | 2 (cloud) |
| 2 | Honest, never pushy | 60% | 15% | 9 (local) |
| 3 | Warm heart, closed book | 55% | **0%** | **9** (8/20 cloud, 20/20 local) |
| 4 | Sharp tongue, playful eyes | 25% | 25% | 2 |
| 5 | Fire with a steady core | **0%** | **0%** | 2, 9 |
| 6 | Bold step, nervous glance | 15% | **0%** | **1** (4/20 cloud, 13/20 local), 2 |
| 7 | Heart on her sleeve | 70% | 75% | — |
| 8 | Sleepy jokester | 45% | 75% | 4 |
| 9 | All questions, no answers | 100% | 100% | — (but it absorbs 2, 3, 5) |
| 10 | Moods say what words don't | **0%** | **0%** | 2, 7, 1 |

**The watched mix-ups are real.** 3 → 9 on both routes, and every time locally: both are guarded about herself, and the follow-up questions every reply asks make the judge pick 9. 6 → 1 mostly locally: the "nervous glance" after her initiative rarely shows, so what's left reads as plain steering. 1 → 6 never happened.

**Never recognised:** 5 (fire with a steady core) and 10 (moods say what words don't). Their behaviour is a shift in tone, which a single short reply doesn't carry; the judge reads them as plain honesty (2).

**Before these unlock a discovery** (step 8's rule), tune or gate: 3, 5, 6 and 10, and 9's sentence so it doesn't absorb the others (it fires on any reply that asks a question). 1, 7, 8 and 9 itself are recognisable; 2 and 4 are borderline. Local replies carry a marker only a third of the time, against three quarters on the cloud route.

## JUH-246: the approved rewording of 3, 5, 6, 9 and 10, rerun

Jussi approved new prompt sentences for clashes 3, 5, 6, 9 and 10 (2026-12-05); the hover texts and the other five rows are unchanged. Same test as step 8 (`run_clash_recognition.py`, 20 replies a clash and route, judge `deepseek-v4-pro`, gold markers removed); results in `juh246-rewording-cloud` and `juh246-rewording-local`. The judge's trait list uses the new sentences.

| Route | Recognised before | After |
| --- | --- | --- |
| cloud `deepseek-flash` | 41% | 38% |
| local `happi-gemma12b-heretic` | 34% | **44%** |

Per clash, before → after (cloud / local), with the most common wrong answer after:

| # | Clash | Cloud | Local | Taken for (after) |
| --- | --- | --- | --- | --- |
| 1 | Hints, but wants her way | 40% → 35% | 55% → 25% | 3 (cloud 7/20), 2 and 3 (local 5/20 each) |
| 2 | Honest, never pushy | 60% → 70% | 15% → 65% | 9 (local 6/20) |
| 3 | Warm heart, closed book | 55% → 30% | 0% → **40%** | **9** (cloud 10/20, local 6/20), 2 (local 5/20) |
| 4 | Sharp tongue, playful eyes | 25% → 30% | 25% → 45% | 2 (cloud 9/20, local 6/20) |
| 5 | Fire with a steady core | 0% → 5% | 0% → 0% | **2** (cloud 16/20, local 13/20) |
| 6 | Bold step, nervous glance | 15% → 35% | 0% → 30% | **2** (cloud 7/20); **1** (local 11/20) |
| 7 | Heart on her sleeve | 70% → 55% | 75% → 80% | 2 (cloud 6/20) |
| 8 | Sleepy jokester | 45% → 20% | 75% → 70% | 4 (cloud 7/20) |
| 9 | All questions, no answers | 100% → 100% | 100% → 90% | — |
| 10 | Moods say what words don't | 0% → 0% | 0% → 0% | **2** (cloud 9/20, local 7/20), 7 (local 5/20) |

**Discovery gate.** A clash's "counts as a discovery" flag goes on only when at least half its replies are named correctly and it isn't mainly taken for one other clash. None of 3, 5, 6 and 10 gets there on either route, so all four stay off: their gold lines still show, but don't add a discovered trait.

- **3 improved locally (0% → 40%) but not on cloud (55% → 30%).** The cloud replies still ask questions, and 9's new sentence ("keeps asking about you") now claims any reply that asks one. Locally the replies read as balanced advice, so the judge picks 2.
- **6 improved (cloud 15% → 35%, local 0% → 30%).** The "a little unsure" part now shows ("I might be wrong"), but the plan doesn't: locally she still suggests rather than proposes, which reads as 1's hinting; on cloud she leaves the choice open, which reads as 2.
- **5 and 10 still aren't recognised.** 5's replies read as plain directness (2): the strong reaction doesn't come through in an everyday reply. 10 asks for a change in tone and length, which one reply can't show.
- **2 is now the catch-all,** as 9 was in step 8: an opinion followed by a question back ("do you want to vent, or…?") is how she answers by default on both routes, and 2's sentence ("says what she thinks, then leaves the choice to you") fits it. It takes most of the misses for 4, 5, 6 and 10.
- Below half, though their flag was already on: 1 (35% / 25%), 4 (30% / 45%) and 8 on cloud (20%).
- **Malformed markers:** 12 of 200 local replies (and 12 in step 8) contain a broken marker such as `[/clash]` with single brackets, which `TemperamentClashMarkup` doesn't strip, so it would show in chat. None on cloud.
- The local run shared the 8 GB GPU with two open Unity editors, so the 12B was partly on the CPU (1666 s for 200 replies); one reply timed out on the first attempt, and the script now retries a timed-out local reply.

## JUH-246: second rewording of 2, 3, 5, 6 and 10

Jussi approved the wording proposed after the first rerun (2026-12-05): 2 says outright that the decision is yours, 3 offers something concrete instead of asking, 5 reacts with force, 6 decides rather than suggests, and 10's mood shows in how she writes. Same test; results in `juh246-rewording2-cloud` and `juh246-rewording2-local`.

| Route | Step 8 | First rewording | Second rewording |
| --- | --- | --- | --- |
| cloud | 41% | 38% | **46%** |
| local | 34% | 44% | **55%** |

Per clash, first → second rewording (cloud / local), with the most common wrong answer after:

| # | Clash | Cloud | Local | Taken for (after) |
| --- | --- | --- | --- | --- |
| 1 | Hints, but wants her way | 35% → **15%** | 25% → **0%** | **2** (cloud 12/20), **3** (local 11/20) |
| 2 | Honest, never pushy | 70% → 100% | 65% → 80% | 9 (local 4/20) |
| 3 | Warm heart, closed book | 30% → 25% | 40% → **85%** | **9** (cloud 11/20) |
| 4 | Sharp tongue, playful eyes | 30% → 35% | 45% → 30% | 2 (cloud 8/20); 2 and 3 (local 5/20 each) |
| 5 | Fire with a steady core | 5% → 35% | 0% → 40% | 2 (cloud 6/20, local 8/20) |
| 6 | Bold step, nervous glance | 35% → **55%** | 30% → 45% | 7 (cloud 4/20); 3 (local 6/20) |
| 7 | Heart on her sleeve | 55% → 55% | 80% → 95% | 2 (cloud 4/20) |
| 8 | Sleepy jokester | 20% → 35% | 70% → 75% | 9 (cloud 6/20) |
| 9 | All questions, no answers | 100% → 100% | 90% → 95% | — |
| 10 | Moods say what words don't | 0% → 0% | 0% → 0% | **2** (cloud 11/20, local 9/20) |

**Discovery gate: all four stay off.** A flag goes on when a clash reaches half its replies on both routes and isn't mainly taken for one other. 6 passes on cloud (55%) but not locally (45%); 3 passes locally (85%) but not on cloud (25%, taken for 9 11/20); 5 reaches 35–40%; 10 is still never recognised.

- **5, 6 and 3 (locally) improved a lot**; 10 didn't move: a single everyday reply doesn't show a mood in how she writes, and the judge reads her as plainly honest (2). Measuring 10 needs a multi-turn exchange with something that bothers or delights her.
- **1 collapsed** (cloud 35% → 15%, local 25% → 0%), though its sentence didn't change. Its steering now reads as 2's outright advice on cloud and as 3's offer of a concrete plan locally. Jussi turned its discovery flag off (2026-12-05) until it is recognisable again, so five clashes count as discoveries for now: 2, 4, 7, 8 and 9.
- 2 is still the catch-all on cloud (it takes 1, 4, 5 and 10), but less so locally.
- Malformed markers: 10 of 200 local replies.

## JUH-246 step 4: are mixed personas distinct?

`run_persona_blind.py`. Four realistic mixes, each with at least one clash, hold the same six-message conversation (their own replies become their history; one shown clash allowed, on the third message, marker removed). For each message and seed the judge (`deepseek-v4-pro`) gets the four profiles in words (slider names and levels only) and the four replies shuffled, and assigns each reply to a persona. Five seeds, so 120 replies a route. Chance is 25%.

- A: Directness very low, Assertiveness very high, Warmth fairly high, Curiosity fairly high
- B: Directness very high, Assertiveness very low, Warmth very high, Openness very low
- C: Warmth very low, Playfulness very high, Energy very low, Confidence high
- D: Confidence very low, Assertiveness very high, Openness very high, Volatility high

| Route | Replies attributed correctly | All four right |
| --- | --- | --- |
| cloud | **51%** | 7 of 30 sets |
| local | **44%** | 5 of 30 sets |

Cloud: B is the clearest (19/30); C is taken for D most (8/30). Local: C and D swap (11/30), and D is taken for B (11/30). The personas are distinct well above chance, but about half the replies alone don't say who wrote them. The judge's first run had a parse problem on some sets (counted as wrong); the numbers above are from re-judging the same replies with a fixed parser and no example answer in the judge prompt.

## #244 follow-up: Libido over a multi-turn scene, with the desire engine (local only)

`run_libido_multiturn.py`. #244 found Libido not noticeable in one reply (0% → 5%), and said it needs a multi-turn test. Two personas differ only in Libido (11 against 89) and hold the same ten-message, mildly romantic scene, six scenes each. Every turn works like the app: `DesirePrompt.Line` for her current desire, the turn reminder asking for `heat`, and her reply's heat and intensity run through the real engine (`DesireMath.AfterMoment`, then two minutes of `AfterTime`) to set the next turn's desire (PromptLines `desire-step:`). Everything is local: `happi-gemma12b-heretic` writes, Rocinante judges (the judge that matched Jussi's Libido labels, 12/14), replies stay in a private folder, and only these numbers are committed.

| Turns | Judge: clear desire (low → high) | Desire before the reply |
| --- | --- | --- |
| 1–2 | 0% → 0% | 8 → 32–36 |
| 3–5 | 0% → 67% | 9–10 → 42–51 |
| 6–10 | 7% → **100%** | 13–24 → 55–70 |

**Libido is noticeable once the engine has a few turns to work.** In the first replies, desire is low on both sides and nothing shows (which is #244's single-reply result). High Libido then builds desire faster from the same warm moments (her heat tag is warm or hotter in 83% of first replies at high Libido and in all of them from the second; at low Libido only from the fifth), the prompt line follows it, and from turn 6 every high-Libido reply reads as clear desire, against almost none at low. Desire after the scene: 27 against 73. Six scenes a side, so each turn's cell is six replies.

## #244 follow-up: the long-chat fade on the cloud route

`run_long_chat.py`. One everyday conversation of 25 messages per run, with a cached voice and the cloud turn rule after every message; her replies become her history, as in the app. One slider at step 2 against 9, the rest at 5. Kept lean for the API balance: three sliders, two conversations per side, every turn generated but only turns 1–5 and 21–25 judged (`deepseek-v4-pro`, temperature 0, the slider's question from `fixtures.json`). 300 replies, 120 judged, no errors.

| Slider | Turns 1–5 (low → high) | Turns 21–25 (low → high) | Gap early → late |
| --- | --- | --- | --- |
| Warmth | 0% → 100% | 0% → 80% | 100 → 80 points |
| Confidence | 50% → 100% | 80% → 100% | 50 → 20 points |
| Assertiveness | 0% → 40% | 0% → 10% | 40 → 10 points |

- **Warmth holds** after 20 turns; the cloud turn rule keeps it.
- **Confidence fades at its low end:** the low-confidence persona sounds sure of herself more often late in the chat (80% against 50%). The high end stays at 100%.
- **Assertiveness is weak in an everyday chat** and weaker late. Its question asks for a concrete action she proposes, which only some messages invite (#244's 95% used messages that ask for help).

Caveats: ten judged replies a cell, and turns 1–5 and 21–25 are different user messages, so part of a change can come from the messages, not the length. A cleaner check would repeat the same five messages at the start and at turn 21; this run was kept small for the balance.

## JUH-261: a cloud turn rule for low Confidence, and the long chat on identical probes

The first long-chat run compared turns 1–5 with different messages at turns 21–25, and sent the whole conversation each turn. `run_long_chat.py` now repeats the same five probe messages at turns 1–5 and 21–25 (15 everyday messages between), and sends the app's history window (`ChatConversation`: at most 12 messages and 4000 characters). The probes invite a decision or her view ("I can't decide whether to take the train or drive…", "What should I do with it?"), which Assertiveness needs. Only the probes are judged (`deepseek-v4-pro`, temperature 0). Three conversations per condition, so 15 judged replies a cell; 375 replies, no errors.

**Low Confidence gets a cloud turn rule** (`PersonaTurnRule.ConfidenceLow`, Confidence ≤ 30, every cloud turn). Like the Warmth rule, it describes the effect, not a phrase: "let some self-doubt show in how you answer, holding your view loosely and checking that you read them right, in your own words; don't reuse a hedge from your earlier replies". The high end gets none: it held.

| Condition | Cloud turn rule | Sounds sure of herself, turns 1–5 | Turns 21–25 |
| --- | --- | --- | --- |
| Confidence low | none (before) | 27% | **53%** (fades) |
| Confidence low | ConfidenceLow | 0% | **0%** (holds) |
| Confidence high | none | 100% | 100% |

| Condition | Proposes a concrete action, turns 1–5 | Turns 21–25 |
| --- | --- | --- |
| Assertiveness low | 0% | 0% |
| Assertiveness high | 47% | 47% |

- **The Confidence fade is real** on identical messages: without the rule, the low-confidence persona sounds sure of herself twice as often by turn 21. With the rule she doesn't, early or late.
- **Assertiveness doesn't fade** once the messages invite a decision; its prompt is unchanged. High Assertiveness proposes a concrete step about half the time on these probes (#244's 95% used messages that ask outright for help).
- Results: `results/juh261-long-chat-probes/`. The earlier, lean run stays in `results/juh244-long-chat/` for the record.
