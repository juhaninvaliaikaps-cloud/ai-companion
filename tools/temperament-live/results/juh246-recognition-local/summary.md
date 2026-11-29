# JUH-246 step 8: blind clash recognition (juh246-recognition-local)

Judge `deepseek-v4-pro`, temperature 0, gold markers removed. Local `happi-gemma12b-heretic`, cloud `deepseek-flash`.
Each clash: 5 messages x 4 seeds. The judge picks 1-10, or 0 for none.

## local

Recognised: **34%** of 200 replies (chance 10%). Replies with a gold marker: 33%; recognised among those: **58%** of 66.

Rows are the clash she was given; columns the judge's answer (0 = none).

| Clash | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | Correct | Marked |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 Hints, but wants her way | 0 | 11 | 1 | 4 | 0 | 0 | 0 | 0 | 0 | 4 | 0 | 55% | 12 |
| 2 Honest, never pushy | 0 | 0 | 3 | 2 | 0 | 0 | 0 | 0 | 0 | 15 | 0 | 15% | 4 |
| 3 Warm heart, closed book | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 20 | 0 | 0% | 3 |
| 4 Sharp tongue, playful eyes | 0 | 2 | 7 | 3 | 5 | 0 | 0 | 0 | 2 | 1 | 0 | 25% | 9 |
| 5 Fire with a steady core | 0 | 2 | 11 | 2 | 1 | 0 | 0 | 2 | 0 | 2 | 0 | 0% | 2 |
| 6 Bold step, nervous glance | 0 | 13 | 3 | 2 | 0 | 0 | 0 | 0 | 0 | 2 | 0 | 0% | 0 |
| 7 Heart on her sleeve | 0 | 2 | 0 | 0 | 0 | 0 | 3 | 15 | 0 | 0 | 0 | 75% | 14 |
| 8 Sleepy jokester | 0 | 0 | 0 | 1 | 4 | 0 | 0 | 0 | 15 | 0 | 0 | 75% | 16 |
| 9 All questions, no answers | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 20 | 0 | 100% | 1 |
| 10 Moods say what words don't | 0 | 7 | 6 | 4 | 0 | 0 | 0 | 0 | 0 | 3 | 0 | 0% | 5 |

Watched mix-ups: 1->6 0, 6->1 13; 3->9 20, 9->3 0.

