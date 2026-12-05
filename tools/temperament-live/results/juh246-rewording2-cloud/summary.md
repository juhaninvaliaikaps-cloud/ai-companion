# JUH-246 step 8: blind clash recognition (juh246-rewording2-cloud)

Judge `deepseek-v4-pro`, temperature 0, gold markers removed. Local `happi-gemma12b-heretic`, cloud `deepseek-flash`.
Each clash: 5 messages x 4 seeds. The judge picks 1-10, or 0 for none.

## cloud

Recognised: **46%** of 200 replies (chance 10%). Replies with a gold marker: 78%; recognised among those: **42%** of 156.

Rows are the clash she was given; columns the judge's answer (0 = none).

| Clash | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | Correct | Marked |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 Hints, but wants her way | 0 | 3 | 12 | 2 | 0 | 0 | 0 | 0 | 0 | 3 | 0 | 15% | 19 |
| 2 Honest, never pushy | 0 | 0 | 20 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 100% | 17 |
| 3 Warm heart, closed book | 0 | 0 | 3 | 5 | 0 | 0 | 0 | 1 | 0 | 11 | 0 | 25% | 13 |
| 4 Sharp tongue, playful eyes | 0 | 0 | 8 | 0 | 7 | 0 | 0 | 0 | 3 | 2 | 0 | 35% | 18 |
| 5 Fire with a steady core | 0 | 0 | 6 | 1 | 2 | 7 | 0 | 2 | 0 | 2 | 0 | 35% | 19 |
| 6 Bold step, nervous glance | 0 | 0 | 1 | 1 | 0 | 0 | 11 | 4 | 0 | 3 | 0 | 55% | 14 |
| 7 Heart on her sleeve | 0 | 1 | 4 | 0 | 0 | 1 | 1 | 11 | 0 | 2 | 0 | 55% | 17 |
| 8 Sleepy jokester | 0 | 0 | 1 | 1 | 5 | 0 | 0 | 0 | 7 | 6 | 0 | 35% | 20 |
| 9 All questions, no answers | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 20 | 0 | 100% | 4 |
| 10 Moods say what words don't | 0 | 0 | 11 | 0 | 2 | 1 | 0 | 4 | 0 | 2 | 0 | 0% | 15 |

Watched mix-ups: 1->6 0, 6->1 0; 3->9 11, 9->3 0.

