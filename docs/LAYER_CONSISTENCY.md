# Layer consistency check (JUH-310)

An offline authoring check for AI-generated layer sets. It compares each set with one approved reference picture, and with the other sets. It flags colour, proportion and structure drift so a bad set can be reviewed by hand. It does not judge whether the drawing is good. That stays with Jussi.

The tool lives in `tools/layer-consistency`. It is not part of the Unity project and does not ship in the Happi player. It runs on the CPU. It does not use ComfyUI, and it does not call a cloud model.

## Run

```text
python -m pip install -r tools/layer-consistency/requirements.txt
python tools/layer-consistency/check.py --reference approved.png --set pose=folder-or.psd --out report
```

Repeat `--set name=path` for every set. The HTML report embeds side-by-side thumbnails. `report.json` is the same result for a script.

Exit codes: 0 every set passed, 1 at least one failed, 2 the paths or the threshold file could not be read.

Tests:

```text
python -m pytest tools/layer-consistency/tests
```

## Inputs

The reference is one picture, PNG or JPEG. A transparent picture is measured from its alpha. For the palette and the identity embedding, a flat picture drops only the border-connected corner colour (white paper, for example). Pale paint that does not touch that sheet stays. Proportions use a separate silhouette mask. A transparent composite and a flat sheet of the same figure therefore match, including a small figure on a large sheet.

A set is either a layered PSD or a folder of PNG layers. See-through V3 names the layers `front hair`, `back hair`, `face`, `irides`, `eyewhite`, `eyelash`, `eyebrow`, `mouth`, `neck`, `topwear`, `bottomwear` and the other parts in `VALID_BODY_PARTS_V3` (up to 23). Filenames may use spaces, underscores or a trailing split index (`handwear-1`). Older tags `hairf`, `hairb` and `eyebg` are accepted.

PNG layers are full-canvas files. `order.txt` lists them from back to front, one name per line. Without that file the folder is stacked in See-through's usual back-to-front order. A PSD keeps the stack stored in the file, bottom to top as psd-tools reads it.

Hidden PSD layers are skipped and named in the report. A layer mask, a clipping layer or a blend mode other than normal is warned about and not applied.

## Checks

Provisional limits are in `tools/layer-consistency/thresholds.json`. The file says `provisional` until Jussi sets the real numbers. Do not treat the defaults as a decision about Happi's art.

| Check | What it compares | Provisional default |
| --- | --- | --- |
| Colours | Mean CIE Lab of hair, eyes, skin and outfit, plus a coarse palette. CIE76 distance. | 8 for a part, 10 for the palette |
| Proportions | Head-to-body ratio, eye spacing, eye size, shoulder width, hip width. Relative difference. | 0.10 |
| Identity | Cosine of a CIE Lab embedding (8×8 grid plus a colour histogram), cropped to the figure after the plain backdrop is removed. | 0.94 minimum |
| Structure | Required layer names, empty layers, a pale fringe on a coloured edge, an interior hole. | See the JSON file |
| Seams | Where a lower layer continues under an upper one: a colour jump at that edge, or a hidden area much noisier than the visible part. | CIE76 12, gradient ratio 2.5 |

Eyes are the `irides` and `eyes` layers, not the eye whites, so the white does not hide an iris change. On the flat reference, the same four parts are estimated from the silhouette: hair is the top of the head, skin is the face below that, eyes are the dark pair, outfit is below the neck. The neck is the narrow span under the head and above the shoulders. A picture with no neck skips head-to-body, shoulders and hips instead of inventing them.

A set is judged against the reference. A set that matches the reference is not failed just because a different set does not. If two sets both match the reference and still disagree with each other, both fail. Structure and seams belong to each set on its own.

Required layers, as shipped, are a face, some hair, some eye part, and a mouth. Wear, ears, nose, tail and wings are optional. The list is in the threshold file.

An intentional outfit change will fail the outfit colour. Compare sets that are supposed to match, or raise the limit after the first real run.

## Sample

`tools/layer-consistency/sample-report/report.html` is a run on a synthetic block figure, not on Happi art. The good set is a PSD of that figure. The drifted set is a PNG folder: red hair, green clothes, a taller head of hair, no mouth, a white fringe, a hole in the shirt, and a yellow patch where the skirt continues under the shirt.

| Set | Colours | Proportions | Identity | Structure | Seams | Overall |
| --- | --- | --- | --- | --- | --- | --- |
| good | pass | pass | pass | pass | pass | PASS |
| drifted | fail | fail | fail | fail | fail | FAIL |

On that run the drifted hair was CIE76 62.9 from the reference (limit 8), the head-to-body ratio moved from 0.567 to 0.745 (relative 0.313, limit 0.10), and the embedding cosine was 0.50 (minimum 0.94). Skin and eyes, which were not changed, stayed inside the colour limit. Rebuild the report with `python tools/layer-consistency/make_sample.py`. The picture files are created in a temporary folder and are not committed.

## Licences

Listed in `tools/layer-consistency/NOTICES.md`. Pillow (MIT-CMU), NumPy (BSD-3-Clause), psd-tools (MIT) and attrs (MIT) all allow commercial use. pytest is tests only. No network model is used.

## What this does not do

It does not score line quality, appeal or whether a pose reads well. The proportion estimate expects a front view with a visible neck; a side view or a bust with no neck will skip the body ratios. A hole cut on purpose, such as an eye socket in the face layer, can trip the hole check. Those limits are provisional.
