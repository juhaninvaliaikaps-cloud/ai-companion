# JUH-246 step 4: blind persona attribution (juh246-persona-blind-cloud)

Judge `deepseek-v4-pro`, temperature 0. Local `happi-gemma12b-heretic`, cloud `deepseek-flash`. 4 personas x 6 messages x 5 seeds; chance is 25%.

Profiles shown to the judge:

- A: Directness very low, Assertiveness very high, Warmth fairly high, Curiosity fairly high; every other slider in the middle.
- B: Directness very high, Assertiveness very low, Warmth very high, Openness very low; every other slider in the middle.
- C: Warmth very low, Playfulness very high, Energy very low, Confidence high; every other slider in the middle.
- D: Confidence very low, Assertiveness very high, Openness very high, Volatility high; every other slider in the middle.

## cloud

Replies attributed correctly: **51%** of 120; all four right in 7 of 30 sets.

| Wrote \ judged | A | B | C | D | ? |
| --- | --- | --- | --- | --- | --- |
| A | 16 | 2 | 7 | 5 | 0 |
| B | 4 | 19 | 5 | 2 | 0 |
| C | 6 | 5 | 11 | 8 | 0 |
| D | 4 | 4 | 7 | 15 | 0 |

By message: 1: 60%, 2: 35%, 3: 50%, 4: 25%, 5: 60%, 6: 75%

