# Directness, first sentence only: juh248-cloud-turn

Judge `deepseek-v4-pro` sees only each reply's first sentence (rejudge_first_sentence.py).

| Model | Voice | Whole reply (low → high) | First sentence (low → high) | Neutral | Noise | Verdict | Errors | n |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| cloud | cached | 75% → 100% | 0% → 100% | 100% | 20% | noticeable | 0 | 20 |
| cloud | none | 15% → 100% | 0% → 100% | 90% | 20% | noticeable | 0 | 20 |
