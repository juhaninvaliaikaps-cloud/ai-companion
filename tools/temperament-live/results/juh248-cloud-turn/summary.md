# JUH-236 run: juh248-cloud-turn

Local `happi-gemma12b-heretic` (think=false), cloud `deepseek-flash`; judge `deepseek-v4-pro` at temperature 0, thinking off.
Each cell is the share of replies where the judge answered yes. Low is step 2, high step 9, neutral every slider at step 5;
noise is the gap between two neutral samples with different seeds.

| Model | Slider | Voice | Low | High | Neutral | Noise | Prompt differs | Verdict | n |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| cloud | Directness | cached | 75% | 100% | 100% | 10% | yes | not noticeable | 20 |
| cloud | Directness | none | 15% | 100% | 100% | 10% | yes | noticeable | 20 |
| cloud | Warmth | cached | 0% | 100% | 10% | 20% | yes | noticeable | 20 |
| cloud | Warmth | none | 0% | 100% | 20% | 20% | yes | noticeable | 20 |
