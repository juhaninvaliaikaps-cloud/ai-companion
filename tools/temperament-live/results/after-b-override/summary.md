# JUH-236 run: after-b-override

Local `happi-qwen35-9b` (think=false), cloud `deepseek-flash`; judge `deepseek-flash` at temperature 0.
Each cell is the share of replies where the judge answered yes. Low is step 2, high step 9, neutral every slider at step 5;
noise is the gap between two neutral samples with different seeds.

| Model | Slider | Voice | Low | High | Neutral | Noise | Prompt differs | Verdict | n |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| cloud | Assertiveness | none | 33% | 100% | 100% | 0% | yes | noticeable | 6 |
| cloud | Assertiveness | cached | 50% | 100% | 50% | 0% | yes | noticeable | 6 |
| cloud | Directness | none | 0% | 100% | 50% | 17% | yes | noticeable | 6 |
| cloud | Directness | cached | 0% | 100% | 67% | 33% | yes | noticeable | 6 |
| local | Assertiveness | none | 17% | 83% | 83% | 17% | yes | noticeable | 6 |
| local | Assertiveness | cached | 17% | 100% | 50% | 17% | yes | noticeable | 6 |
| local | Directness | none | 0% | 83% | 83% | 17% | yes | noticeable | 6 |
| local | Directness | cached | 0% | 83% | 33% | 17% | yes | noticeable | 6 |
