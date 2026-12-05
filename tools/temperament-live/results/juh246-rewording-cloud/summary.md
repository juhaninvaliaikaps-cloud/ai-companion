# JUH-246 step 8: blind clash recognition (juh246-rewording-cloud)

Judge `deepseek-v4-pro`, temperature 0, gold markers removed. Local `happi-gemma12b-heretic`, cloud `deepseek-flash`.
Each clash: 5 messages x 4 seeds. The judge picks 1-10, or 0 for none.

## cloud

Recognised: **38%** of 200 replies (chance 10%). Replies with a gold marker: 84%; recognised among those: **35%** of 168.

Rows are the clash she was given; columns the judge's answer (0 = none).

| Clash | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | Correct | Marked |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 Hints, but wants her way | 0 | 7 | 4 | 7 | 0 | 0 | 0 | 1 | 0 | 1 | 0 | 35% | 19 |
| 2 Honest, never pushy | 0 | 0 | 14 | 3 | 0 | 0 | 0 | 0 | 0 | 3 | 0 | 70% | 20 |
| 3 Warm heart, closed book | 0 | 0 | 2 | 6 | 1 | 0 | 0 | 0 | 1 | 10 | 0 | 30% | 10 |
| 4 Sharp tongue, playful eyes | 0 | 0 | 9 | 4 | 6 | 0 | 0 | 0 | 0 | 1 | 0 | 30% | 18 |
| 5 Fire with a steady core | 0 | 0 | 16 | 0 | 3 | 1 | 0 | 0 | 0 | 0 | 0 | 5% | 20 |
| 6 Bold step, nervous glance | 0 | 2 | 7 | 0 | 1 | 0 | 7 | 2 | 0 | 1 | 0 | 35% | 20 |
| 7 Heart on her sleeve | 0 | 1 | 6 | 0 | 0 | 0 | 2 | 11 | 0 | 0 | 0 | 55% | 16 |
| 8 Sleepy jokester | 0 | 0 | 4 | 0 | 7 | 0 | 0 | 0 | 4 | 5 | 0 | 20% | 20 |
| 9 All questions, no answers | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 20 | 0 | 100% | 6 |
| 10 Moods say what words don't | 0 | 1 | 9 | 3 | 3 | 0 | 0 | 2 | 1 | 1 | 0 | 0% | 19 |

Watched mix-ups: 1->6 0, 6->1 2; 3->9 10, 9->3 0.

