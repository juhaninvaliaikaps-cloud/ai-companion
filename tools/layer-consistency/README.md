# Layer consistency check (JUH-310)

Offline check for AI layer sets. It does not ship in Happi, it does not use the GPU, and it does not call ComfyUI.

The full note, including licences and the provisional thresholds, is [docs/LAYER_CONSISTENCY.md](../../docs/LAYER_CONSISTENCY.md). Licences are also in [NOTICES.md](NOTICES.md).

## Run

From the repository root, after `python -m pip install -r tools/layer-consistency/requirements.txt`:

```text
python tools/layer-consistency/check.py --reference approved.png --set pose=layers/ --set other=set.psd --out report
```

`approved.png` is the reference picture. Each `--set` is `name=path`, and the path is a layered PSD or a folder of PNG layers named the way [See-through](https://github.com/shitagaki-lab/see-through) names them. The command writes `report/report.html` and `report/report.json`. Exit 0 means every set passed, 1 means at least one failed, 2 means the inputs or the config could not be read.

Thresholds live in `thresholds.json`. They are provisional until Jussi replaces them after a real run.

```text
python -m pytest tools/layer-consistency/tests
```

The checked-in sample is `sample-report/report.html`. Rebuild it with `python tools/layer-consistency/make_sample.py`.
