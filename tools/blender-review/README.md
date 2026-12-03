# Blender face review

Headless review tooling for Happi's Blender facial rig (JUH-272). The first
pass covers the **review command** and the **pose/rig validation matrix**. The
Unity preview binding is the next pass and is intentionally not wired here.

## What it does

`review_face.py`:

- opens an explicit local `.blend` and never saves it;
- resolves the face object, armature, control empty, eye objects and camera
  from a small JSON mapping;
- applies independent left/right blink, gaze, flustered, jaw and optional
  smile/laugh/speech states;
- validates independent blinks, front/turned gaze and flustered mixed with a
  blink;
- renders the same **front** and **three-quarter** orthographic cameras for
  every available state;
- writes `manifest.json` with the requested values, the values actually read
  back from Blender, the render paths, missing objects/controls and an overall
  `ok` flag.

The input and output stay local. Do not commit a private `.blend`, its renders,
or a manifest that contains private material. The tool only records the input
file's basename in the manifest.

## Commands

From the repository root, with Blender 5.3 or newer:

```powershell
$env:BLENDER = "C:\path\to\blender.exe"
& $env:BLENDER --background --python tools/blender-review/review_face.py -- `
    --input "C:\local\face.blend" `
    --output "C:\local\face-review"
```

No-render validation:

```powershell
& $env:BLENDER --background --python tools/blender-review/review_face.py -- `
    --input "C:\local\face.blend" --output "C:\local\face-review" --no-render
```

A private mapping file can override names without editing the tool:

```json
{
  "objects": {
    "face": ["Happi Body"],
    "armature": ["Happi Face Rig"],
    "controls": ["Facial Shape Controls"],
    "eyes": ["Happi EyeLeft", "Happi EyeRight"],
    "reference_camera": ["Face Study Camera"]
  },
  "channels": {
    "blink_left": { "shape_keys": ["eyeBlinkLeft"] },
    "blink_right": { "shape_keys": ["eyeBlinkRight"] }
  }
}
```

```powershell
& $env:BLENDER --background --python tools/blender-review/review_face.py -- `
    --input "C:\local\face.blend" --output "C:\local\face-review" `
    --mapping "C:\local\face-mapping.json"
```

`--allow-incomplete` writes the manifest and returns `0` even when required
controls are missing. Without it, missing required controls return `2` after
the manifest is written.

## Current default mapping

| Contract channel | Current Blender target |
| --- | --- |
| `blink_left` | `Happi Body:eyeBlinkLeft` |
| `blink_right` | `Happi Body:eyeBlinkRight` |
| `gaze_left` | `eyeLookInLeft`, `eyeLookOutRight` |
| `gaze_right` | `eyeLookOutLeft`, `eyeLookInRight` |
| `gaze_up` / `gaze_down` | `eyeLookUp*`, `eyeLookDown*` |
| `flustered` | `flusteredFbxTransfer` + `Happi Face Rig["Flustered"]` |
| `jaw_open` | `jawOpenLips` + `Facial Shape Controls["Jaw Open"]` |
| `smile_left/right` | `lipCornerSmileLeft/Right` |
| `laugh` | `cheekLiftLeft/Right` |
| `speech` | `lipSpread` |

The shape-key targets are shared by the body and lip meshes where the same key
exists. The mapping is deliberately data, not code, so the final contract names
can change without rewriting the review command.

## Synthetic fixture and tests

The fixture is generated, not committed:

```powershell
& $env:BLENDER --background --python tools/blender-review/make_fixture.py -- `
    --output "$env:TEMP\synthetic-face.blend"

& $env:BLENDER --background --python tools/blender-review/review_face.py -- `
    --input "$env:TEMP\synthetic-face.blend" `
    --output "$env:TEMP\synthetic-face-review"
```

Run the integration tests:

```powershell
$env:BLENDER = "C:\path\to\blender.exe"
python tools/blender-review/tests/test_review.py
```

The tests cover the complete synthetic rig, the open/half/full blink matrix,
independent left/right blink, front/turned gaze, flustered + blink mixing,
rendered front and three-quarter files, and the missing-control path.

## Manifest

The `ok` flag is true only when:

- the face and armature objects resolve;
- left and right blink, left/right gaze and flustered controls resolve;
- left-only and right-only blinks read back independently;
- front and turned gaze read back distinctly;
- flustered and a half blink can be applied together;
- no required state is unavailable.

Optional states (`smile`, `laugh`, `speech`) are marked `unavailable` when their
channels are not supplied and do not fail the current stage.

## Limits / next pass

- Gaze validation is an authoring-value check, not a pixel-level eye-tracking
  assertion. The render is the visual check.
- The fixture is intentionally crude; it proves the command and the control
  contract, not the final eyelid mesh quality.
- The three-quarter camera uses the existing `Face Study Camera` when present,
  otherwise it derives a deterministic head-and-shoulders frame from the eye
  objects or the mesh bounds.
- Unity preview bindings for the agreed channels are the next JUH-272 step; this
  pass gives that binding a stable manifest and test fixture to consume.
