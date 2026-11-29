# JUH-246 step 8: blind clash recognition (juh246-recognition-cloud)

Judge `deepseek-v4-pro`, temperature 0, gold markers removed. Local `happi-gemma12b-heretic`, cloud `deepseek-flash`.
Each clash: 5 messages x 4 seeds. The judge picks 1-10, or 0 for none.

## cloud

Recognised: **41%** of 200 replies (chance 10%). Replies with a gold marker: 77%; recognised among those: **38%** of 154.

Rows are the clash she was given; columns the judge's answer (0 = none).

| Clash | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | Correct | Marked |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 Hints, but wants her way | 0 | 8 | 9 | 1 | 0 | 0 | 0 | 0 | 1 | 1 | 0 | 40% | 20 |
| 2 Honest, never pushy | 0 | 0 | 12 | 0 | 0 | 0 | 0 | 0 | 0 | 8 | 0 | 60% | 19 |
| 3 Warm heart, closed book | 0 | 0 | 1 | 11 | 0 | 0 | 0 | 0 | 0 | 8 | 0 | 55% | 5 |
| 4 Sharp tongue, playful eyes | 0 | 0 | 6 | 2 | 5 | 0 | 0 | 0 | 3 | 4 | 0 | 25% | 13 |
| 5 Fire with a steady core | 0 | 0 | 6 | 1 | 2 | 0 | 0 | 1 | 1 | 8 | 1 | 0% | 17 |
| 6 Bold step, nervous glance | 0 | 4 | 9 | 1 | 0 | 0 | 3 | 1 | 0 | 2 | 0 | 15% | 19 |
| 7 Heart on her sleeve | 0 | 0 | 4 | 1 | 0 | 0 | 0 | 14 | 0 | 1 | 0 | 70% | 20 |
| 8 Sleepy jokester | 0 | 1 | 1 | 1 | 4 | 0 | 0 | 0 | 9 | 4 | 0 | 45% | 19 |
| 9 All questions, no answers | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 20 | 0 | 100% | 6 |
| 10 Moods say what words don't | 0 | 2 | 8 | 1 | 0 | 0 | 0 | 4 | 2 | 3 | 0 | 0% | 16 |

Watched mix-ups: 1->6 0, 6->1 4; 3->9 8, 9->3 0.

