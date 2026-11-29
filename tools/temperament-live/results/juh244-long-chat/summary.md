# Long-chat fade on the cloud route (juh244-long-chat)

Cloud `deepseek-flash` with a cached voice and the cloud turn rule; judge `deepseek-v4-pro`, temperature 0.
25 messages per conversation, 2 conversations per slider and side; judged turns 1-5,21-25. Cells: share of replies where the judge said yes, low -> high.
Complete.

| Slider | Turns 1-5 | Turns 6-10 | Turns 11-15 | Turns 16-20 | Turns 21-25 | Gap turns 1-5 | Gap turns 21-25 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Warmth | 0% -> 100% | - -> - | - -> - | - -> - | 0% -> 80% | 100% | 80% |
| Confidence | 50% -> 100% | - -> - | - -> - | - -> - | 80% -> 100% | 50% | 20% |
| Assertiveness | 0% -> 40% | - -> - | - -> - | - -> - | 0% -> 10% | 40% | 10% |
