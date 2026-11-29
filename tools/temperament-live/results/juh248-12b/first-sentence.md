# Directness, first sentence only: juh248-12b

Judge `deepseek-v4-pro` sees only each reply's first sentence (rejudge_first_sentence.py).

| Model | Voice | Whole reply (low → high) | First sentence (low → high) | Neutral | Noise | Verdict | Errors | n |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| cloud | cached | 70% → 100% | 40% → 100% | 90% | 0% | noticeable | 0 | 20 |
| cloud | none | 50% → 100% | 10% → 100% | 90% | 20% | noticeable | 0 | 20 |
| local | cached | 15% → 85% | 0% → 90% | 90% | 0% | noticeable | 0 | 20 |
| local | none | 0% → 100% | 0% → 100% | 100% | 0% | noticeable | 0 | 20 |
