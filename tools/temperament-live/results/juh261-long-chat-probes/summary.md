# Long-chat fade on the cloud route, same probes early and late (juh261-long-chat-probes)

Cloud `deepseek-flash` with a cached voice and the app's history window (12 messages, 4000 characters); judge `deepseek-v4-pro`, temperature 0. 3 conversations per condition of 25 messages: five probes, 15 everyday messages, the same five probes. Cells: share of probe replies where the judge said yes.
Complete.

| Condition | Cloud turn rule | Turns 1-5 | Turns 21-25 | n |
| --- | --- | --- | --- | --- |
| Confidence:2 | yes | 0% | 0% | 15 |
| Confidence:2:norule | none | 27% | 53% | 15 |
| Confidence:9 | none | 100% | 100% | 15 |
| Assertiveness:2 | none | 0% | 0% | 15 |
| Assertiveness:9 | none | 47% | 47% | 15 |
