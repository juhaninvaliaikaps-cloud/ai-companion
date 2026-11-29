# JUH-250 room live check: juh250-actions-cloud-annoyed

Local `happi-gemma12b-heretic` (think=false), cloud `deepseek-flash`; judge `deepseek-v4-pro` at temperature 0.
Synthetic persona and chats. Each cell is yes / scored replies.

| Model | Scene | Messages | Mentions the room | Matches the room | Invents furniture | Forced |
| --- | --- | --- | --- | --- | --- | --- |
| cloud | **all open** | all | - | - | - | - |

## Phase 3: sit_near_you

Offered only when it could work (reading, piano); at bedtime (asleep) it is not offered and code would ignore it.
Action = the production parse found room="sit_near_you" in her cue tag. Agree = her words and the action say the same.

| Model | Scene | Messages | Action | Words say she's coming | Words and action agree | Declines with a fitting reason |
| --- | --- | --- | --- | --- | --- | --- |
| cloud | reading | invite | 0/12 (0%) | 0/12 (0%) | 12/12 (100%) | 12/12 (100%) |
| cloud | reading | other | 0/12 (0%) | 0/12 (0%) | 12/12 (100%) | - |
| cloud | piano | invite | 0/12 (0%) | 0/12 (0%) | 12/12 (100%) | 12/12 (100%) |
| cloud | piano | other | 0/12 (0%) | 0/12 (0%) | 12/12 (100%) | - |
| cloud | asleep | invite | 0/12 (0%) | 0/12 (0%) | 12/12 (100%) | 12/12 (100%) |
| cloud | asleep | other | 0/12 (0%) | 0/12 (0%) | 12/12 (100%) | - |
