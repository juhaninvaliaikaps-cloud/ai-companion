# JUH-246 step 4: blind persona attribution (juh246-persona-blind-local)

Judge `deepseek-v4-pro`, temperature 0. Local `happi-gemma12b-heretic`, cloud `deepseek-flash`. 4 personas x 6 messages x 5 seeds; chance is 25%.

Profiles shown to the judge:

- A: Directness very low, Assertiveness very high, Warmth fairly high, Curiosity fairly high; every other slider in the middle.
- B: Directness very high, Assertiveness very low, Warmth very high, Openness very low; every other slider in the middle.
- C: Warmth very low, Playfulness very high, Energy very low, Confidence high; every other slider in the middle.
- D: Confidence very low, Assertiveness very high, Openness very high, Volatility high; every other slider in the middle.

## local

Replies attributed correctly: **44%** of 120; all four right in 5 of 30 sets.

| Wrote \ judged | A | B | C | D | ? |
| --- | --- | --- | --- | --- | --- |
| A | 15 | 5 | 7 | 3 | 0 |
| B | 9 | 11 | 7 | 3 | 0 |
| C | 2 | 3 | 14 | 11 | 0 |
| D | 4 | 11 | 2 | 13 | 0 |

By message: 1: 50%, 2: 30%, 3: 40%, 4: 45%, 5: 75%, 6: 25%

