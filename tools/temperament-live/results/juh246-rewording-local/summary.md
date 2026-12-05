# JUH-246 step 8: blind clash recognition (juh246-rewording-local)

Judge `deepseek-v4-pro`, temperature 0, gold markers removed. Local `happi-gemma12b-heretic`, cloud `deepseek-flash`.
Each clash: 5 messages x 4 seeds. The judge picks 1-10, or 0 for none.

## local

Recognised: **44%** of 200 replies (chance 10%). Replies with a gold marker: 42%; recognised among those: **48%** of 83.

Rows are the clash she was given; columns the judge's answer (0 = none).

| Clash | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | Correct | Marked |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 Hints, but wants her way | 0 | 5 | 5 | 5 | 0 | 0 | 0 | 1 | 0 | 4 | 0 | 25% | 12 |
| 2 Honest, never pushy | 0 | 0 | 13 | 1 | 0 | 0 | 0 | 0 | 0 | 6 | 0 | 65% | 5 |
| 3 Warm heart, closed book | 0 | 0 | 5 | 8 | 0 | 0 | 0 | 1 | 0 | 6 | 0 | 40% | 4 |
| 4 Sharp tongue, playful eyes | 0 | 0 | 6 | 4 | 9 | 0 | 0 | 0 | 1 | 0 | 0 | 45% | 8 |
| 5 Fire with a steady core | 0 | 1 | 13 | 3 | 1 | 0 | 0 | 0 | 0 | 2 | 0 | 0% | 2 |
| 6 Bold step, nervous glance | 0 | 11 | 0 | 1 | 0 | 0 | 6 | 0 | 0 | 2 | 0 | 30% | 5 |
| 7 Heart on her sleeve | 0 | 0 | 0 | 0 | 0 | 0 | 4 | 16 | 0 | 0 | 0 | 80% | 14 |
| 8 Sleepy jokester | 0 | 1 | 2 | 1 | 2 | 0 | 0 | 0 | 14 | 0 | 0 | 70% | 18 |
| 9 All questions, no answers | 0 | 0 | 2 | 0 | 0 | 0 | 0 | 0 | 0 | 18 | 0 | 90% | 3 |
| 10 Moods say what words don't | 0 | 4 | 7 | 1 | 0 | 0 | 0 | 5 | 0 | 3 | 0 | 0% | 12 |

Watched mix-ups: 1->6 0, 6->1 11; 3->9 6, 9->3 0.

