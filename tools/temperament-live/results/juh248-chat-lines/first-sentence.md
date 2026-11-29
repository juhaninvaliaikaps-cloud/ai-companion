# Directness, first sentence only: juh248-chat-lines

Judge `deepseek-v4-pro` sees only each reply's first sentence (rejudge_first_sentence.py).

| Model | Voice | Whole reply (low → high) | First sentence (low → high) | Neutral | Noise | Verdict | Errors | n |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| cloud | cached | 55% → 100% | 0% → 100% | 80% | 0% | noticeable | 0 | 20 |
| cloud | none | 30% → 100% | 5% → 100% | 90% | 20% | noticeable | 0 | 20 |
| local | cached | 40% → 85% | 0% → 85% | 90% | 0% | noticeable | 0 | 20 |
| local | none | 0% → 100% | 0% → 100% | 100% | 0% | noticeable | 0 | 20 |
