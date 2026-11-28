# JUH-236 run: after-a-local-rule

Local `happi-qwen35-9b` (think=false), cloud `deepseek-flash`; judge `deepseek-flash` at temperature 0.
Each cell is the share of replies where the judge answered yes. Low is step 2, high step 9, neutral every slider at step 5;
noise is the gap between two neutral samples with different seeds.

| Model | Slider | Voice | Low | High | Neutral | Noise | Prompt differs | Verdict | n |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| local | Assertiveness | none | 17% | 83% | 83% | 17% | yes | noticeable | 6 |
| local | Assertiveness | cached | 17% | 100% | 50% | 17% | yes | noticeable | 6 |
| local | Directness | none | 0% | 83% | 83% | 17% | yes | noticeable | 6 |
| local | Directness | cached | 17% | 67% | 33% | 17% | yes | noticeable | 6 |
