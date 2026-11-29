# JUH-248 review: cloud Warmth repeats (juh248-warmth-repeats)

Cloud `deepseek-flash`, ten-turn conversations at Warmth step 9 with a cached voice; judge `deepseek-v4-pro`.
Repeated openers: replies whose first three words match an earlier reply in the same conversation.
Stock phrases: three-word phrases in three or more of a conversation's ten replies.

| Rule | Conversations | Repeated openers | Stock phrases per conversation | Warm replies | Judge errors |
| --- | --- | --- | --- | --- | --- |
| current | 4 | 0 of 36 | 0.0 | 100% | 0 |
| phrase | 4 | 0 of 36 | 5.2 | 100% | 0 |
| none | 4 | 0 of 36 | 0.0 | 50% | 0 |

Rules:

- **current:** (For this reply: let your warmth and affection for them show in how you respond to what they said, in your own words; don't repeat an affectionate phrase from your earlier replies.)
- **phrase:** (For this reply: be openly warm and affectionate: say you're glad for them or that you care how they feel.)
- **none:** (none)
