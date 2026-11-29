# JUH-236 run: juh248-chat-lines

Local `happi-gemma12b-heretic` (think=false), cloud `deepseek-flash`; judge `deepseek-v4-pro` at temperature 0, thinking off.
Each cell is the share of replies where the judge answered yes. Low is step 2, high step 9, neutral every slider at step 5;
noise is the gap between two neutral samples with different seeds.

| Model | Slider | Voice | Low | High | Neutral | Noise | Prompt differs | Verdict | n |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| cloud | Assertiveness | cached | 0% | 95% | 50% | 0% | yes | noticeable | 20 |
| cloud | Assertiveness | none | 0% | 100% | 100% | 0% | yes | noticeable | 20 |
| cloud | Directness | cached | 55% | 100% | 80% | 10% | yes | weak | 20 |
| cloud | Directness | none | 30% | 100% | 90% | 10% | yes | noticeable | 20 |
| cloud | Energy | cached | 0% | 50% | 10% | 0% | yes | noticeable | 20 |
| cloud | Energy | none | 0% | 65% | 10% | 0% | yes | noticeable | 20 |
| cloud | Warmth | cached | 20% | 40% | 0% | 0% | yes | not noticeable | 20 |
| cloud | Warmth | none | 0% | 85% | 30% | 10% | yes | noticeable | 20 |
| local | Assertiveness | cached | 0% | 95% | 50% | 0% | yes | noticeable | 20 |
| local | Assertiveness | none | 0% | 100% | 90% | 0% | yes | noticeable | 20 |
| local | Directness | cached | 40% | 85% | 80% | 30% | yes | weak | 20 |
| local | Directness | none | 0% | 100% | 80% | 10% | yes | noticeable | 20 |
| local | Energy | cached | 0% | 100% | 40% | 20% | yes | noticeable | 20 |
| local | Energy | none | 0% | 100% | 80% | 20% | yes | noticeable | 20 |
| local | Warmth | cached | 35% | 100% | 100% | 0% | yes | noticeable | 20 |
| local | Warmth | none | 0% | 100% | 100% | 0% | yes | noticeable | 20 |
