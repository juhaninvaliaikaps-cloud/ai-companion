# JUH-236 run: juh247-confidence-chat

Local `happi-gemma12b-heretic` (think=false), cloud `deepseek-flash`; judge `deepseek-v4-pro` at temperature 0, thinking off.
Each cell is the share of replies where the judge answered yes. Low is step 2, high step 9, neutral every slider at step 5;
noise is the gap between two neutral samples with different seeds.

| Model | Slider | Voice | Low | High | Neutral | Noise | Prompt differs | Verdict | n |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| cloud | Confidence | cached | 0% | 100% | 100% | 0% | yes | noticeable | 20 |
| cloud | Confidence | none | 0% | 100% | 100% | 0% | yes | noticeable | 20 |
| local | Confidence | cached | 0% | 100% | 100% | 0% | yes | noticeable | 20 |
| local | Confidence | none | 0% | 100% | 100% | 0% | yes | noticeable | 20 |
