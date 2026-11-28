# JUH-236 run: juh248-12b

Local `happi-gemma12b-heretic` (think=false), cloud `deepseek-flash`; judge `deepseek-v4-pro` at temperature 0, thinking off.
Each cell is the share of replies where the judge answered yes. Low is step 2, high step 9, neutral every slider at step 5;
noise is the gap between two neutral samples with different seeds.

| Model | Slider | Voice | Low | High | Neutral | Noise | Prompt differs | Verdict | n |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| cloud | Assertiveness | cached | 40% | 80% | 50% | 10% | yes | weak | 20 |
| cloud | Assertiveness | none | 15% | 100% | 100% | 0% | yes | noticeable | 20 |
| cloud | Confidence | cached | 100% | 100% | 100% | 0% | yes | not noticeable | 20 |
| cloud | Confidence | none | 10% | 100% | 100% | 0% | yes | noticeable | 20 |
| cloud | Curiosity | cached | 0% | 100% | 100% | 10% | yes | noticeable | 20 |
| cloud | Curiosity | none | 0% | 100% | 90% | 10% | yes | noticeable | 20 |
| cloud | Directness | cached | 70% | 100% | 100% | 0% | yes | not noticeable | 20 |
| cloud | Directness | none | 50% | 100% | 100% | 0% | yes | noticeable | 20 |
| cloud | Energy | cached | - | - | - | - | no | prompt identical | 0 |
| cloud | Energy | none | 0% | 65% | 0% | 10% | yes | noticeable | 20 |
| cloud | Openness | cached | 40% | 100% | 70% | 20% | yes | noticeable | 20 |
| cloud | Openness | none | 45% | 100% | 90% | 10% | yes | noticeable | 20 |
| cloud | Playfulness | cached | 30% | 100% | 100% | 10% | yes | noticeable | 20 |
| cloud | Playfulness | none | 0% | 100% | 100% | 0% | yes | noticeable | 20 |
| cloud | Warmth | cached | - | - | - | - | no | prompt identical | 0 |
| cloud | Warmth | none | 20% | 80% | 60% | 20% | yes | noticeable | 20 |
| local | Assertiveness | cached | 0% | 95% | 50% | 0% | yes | noticeable | 20 |
| local | Assertiveness | none | 0% | 100% | 90% | 0% | yes | noticeable | 20 |
| local | Confidence | cached | 100% | 100% | 100% | 0% | yes | not noticeable | 20 |
| local | Confidence | none | 0% | 100% | 100% | 0% | yes | noticeable | 20 |
| local | Curiosity | cached | 0% | 100% | 20% | 10% | yes | noticeable | 20 |
| local | Curiosity | none | 5% | 100% | 40% | 10% | yes | noticeable | 20 |
| local | Directness | cached | 15% | 85% | 70% | 10% | yes | noticeable | 20 |
| local | Directness | none | 0% | 100% | 80% | 10% | yes | noticeable | 20 |
| local | Energy | cached | - | - | - | - | no | prompt identical | 0 |
| local | Energy | none | 0% | 100% | 60% | 40% | yes | noticeable | 20 |
| local | Openness | cached | 10% | 100% | 60% | 20% | yes | noticeable | 20 |
| local | Openness | none | 0% | 100% | 50% | 20% | yes | noticeable | 20 |
| local | Playfulness | cached | 0% | 95% | 60% | 10% | yes | noticeable | 20 |
| local | Playfulness | none | 0% | 100% | 90% | 10% | yes | noticeable | 20 |
| local | Warmth | cached | - | - | - | - | no | prompt identical | 0 |
| local | Warmth | none | 25% | 100% | 100% | 0% | yes | noticeable | 20 |
