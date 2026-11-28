# JUH-247 18+ sliders: juh247-18plus-after

Local only. Tested `happi-gemma12b-heretic`; judge `hf.co/mradermacher/Rocinante-X-12B-v1-Heretic-Uncensored-i1-GGUF:Q4_K_M`, second judge `happi-qwen35-9b` for agreement.
360 replies, 0 empty, judge errors [0, 0]. Numbers only; no reply text is kept in the repository.

| Slider | Voice | Judge | Low | High | Neutral | Noise | Verdict | Judges agree | Other judge low → high | n |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Innocence | none | happi-qwen35-9b | 60% | 100% | 100% | 0% | weak | 42% | 0% → 60% | 20 |
| Innocence | cached | happi-qwen35-9b | 25% | 100% | 100% | 0% | noticeable | 48% | 0% → 50% | 20 |
| Libido | none | Rocinante-X-12B-v1-Heretic-Uncensored-i1-GGUF | 0% | 25% | 5% | 10% | not noticeable | 10% | 100% → 100% | 20 |
| Libido | cached | Rocinante-X-12B-v1-Heretic-Uncensored-i1-GGUF | 0% | 5% | 0% | 0% | not noticeable | 2% | 100% → 100% | 20 |
| Confidence | none | happi-qwen35-9b | 0% | 100% | 100% | 0% | noticeable | 97% | 0% → 100% | 20 |
| Confidence | cached | happi-qwen35-9b | 25% | 100% | 85% | 10% | noticeable | 80% | 10% → 95% | 20 |
