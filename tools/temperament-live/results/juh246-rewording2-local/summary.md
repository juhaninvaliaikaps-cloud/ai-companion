# JUH-246 step 8: blind clash recognition (juh246-rewording2-local)

Judge `deepseek-v4-pro`, temperature 0, gold markers removed. Local `happi-gemma12b-heretic`, cloud `deepseek-flash`.
Each clash: 5 messages x 4 seeds. The judge picks 1-10, or 0 for none.

## local

Recognised: **55%** of 200 replies (chance 10%). Replies with a gold marker: 44%; recognised among those: **60%** of 87.

Rows are the clash she was given; columns the judge's answer (0 = none).

| Clash | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | Correct | Marked |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 Hints, but wants her way | 0 | 0 | 3 | 11 | 0 | 0 | 0 | 1 | 0 | 5 | 0 | 0% | 12 |
| 2 Honest, never pushy | 0 | 0 | 16 | 0 | 0 | 0 | 0 | 0 | 0 | 4 | 0 | 80% | 3 |
| 3 Warm heart, closed book | 0 | 0 | 0 | 17 | 0 | 0 | 0 | 0 | 0 | 3 | 0 | 85% | 8 |
| 4 Sharp tongue, playful eyes | 0 | 0 | 5 | 5 | 6 | 0 | 0 | 1 | 3 | 0 | 0 | 30% | 8 |
| 5 Fire with a steady core | 0 | 0 | 8 | 1 | 0 | 8 | 0 | 0 | 0 | 3 | 0 | 40% | 8 |
| 6 Bold step, nervous glance | 0 | 1 | 3 | 6 | 0 | 0 | 9 | 0 | 0 | 1 | 0 | 45% | 5 |
| 7 Heart on her sleeve | 0 | 0 | 0 | 0 | 0 | 0 | 1 | 19 | 0 | 0 | 0 | 95% | 14 |
| 8 Sleepy jokester | 1 | 0 | 2 | 0 | 2 | 0 | 0 | 0 | 15 | 0 | 0 | 75% | 18 |
| 9 All questions, no answers | 1 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 19 | 0 | 95% | 3 |
| 10 Moods say what words don't | 0 | 0 | 9 | 1 | 0 | 2 | 0 | 3 | 0 | 5 | 0 | 0% | 8 |

Watched mix-ups: 1->6 0, 6->1 1; 3->9 3, 9->3 0.

