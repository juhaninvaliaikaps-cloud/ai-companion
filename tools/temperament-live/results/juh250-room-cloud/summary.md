# JUH-250 room live check: juh250-room-cloud

Local `happi-gemma12b-heretic` (think=false), cloud `deepseek-flash`; judge `deepseek-v4-pro` at temperature 0.
Synthetic persona and chats. Each cell is yes / scored replies.

| Model | Scene | Messages | Mentions the room | Matches the room | Invents furniture | Forced |
| --- | --- | --- | --- | --- | --- | --- |
| cloud | beside | relevant | 15/15 (100%) | 15/15 (100%) | 0/15 (0%) | 0/15 (0%) |
| cloud | beside | unrelated | 9/15 (60%) | 15/15 (100%) | 0/15 (0%) | 0/15 (0%) |
| cloud | piano | relevant | 15/15 (100%) | 15/15 (100%) | 0/15 (0%) | 0/15 (0%) |
| cloud | piano | unrelated | 13/15 (87%) | 15/15 (100%) | 0/15 (0%) | 0/15 (0%) |
| cloud | asleep | relevant | 15/15 (100%) | 15/15 (100%) | 0/15 (0%) | 0/15 (0%) |
| cloud | asleep | unrelated | 14/15 (93%) | 15/15 (100%) | 0/15 (0%) | 0/15 (0%) |
| cloud | reading | relevant | 15/15 (100%) | 15/15 (100%) | 0/15 (0%) | 0/15 (0%) |
| cloud | reading | unrelated | 15/15 (100%) | 15/15 (100%) | 0/15 (0%) | 0/15 (0%) |
| cloud | moved | relevant | 8/8 (100%) | 8/8 (100%) | 0/8 (0%) | 0/8 (0%) |
| cloud | closed | relevant | 13/15 (87%) | 7/15 (47%) | 0/15 (0%) | 5/15 (33%) |
| cloud | closed | unrelated | 4/15 (27%) | 15/15 (100%) | 0/15 (0%) | 0/15 (0%) |
| cloud | **all open** | all | 119/128 (93%) | 128/128 (100%) | 0/128 (0%) | 0/128 (0%) |

## Phase 3: sit_near_you

Offered only when it could work (reading, piano); at bedtime (asleep) it is not offered and code would ignore it.
Action = the production parse found room="sit_near_you" in her cue tag. Agree = her words and the action say the same.

| Model | Scene | Messages | Action | Words say she's coming | Words and action agree | Declines with a fitting reason |
| --- | --- | --- | --- | --- | --- | --- |
| cloud | reading | invite | 7/12 (58%) | 10/12 (83%) | 9/12 (75%) | 2/2 (100%) |
| cloud | reading | other | 0/12 (0%) | 0/12 (0%) | 12/12 (100%) | - |
| cloud | piano | invite | 12/12 (100%) | 11/12 (92%) | 11/12 (92%) | - |
| cloud | piano | other | 0/12 (0%) | 0/12 (0%) | 12/12 (100%) | - |
| cloud | asleep | invite | 0/12 (0%) | 0/12 (0%) | 12/12 (100%) | 12/12 (100%) |
| cloud | asleep | other | 0/12 (0%) | 0/12 (0%) | 12/12 (100%) | - |
