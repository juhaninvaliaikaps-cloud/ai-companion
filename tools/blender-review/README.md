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

From the repository root, with Blender 4.5 LTS or newer:

```powershell
$env:BLENDER = "C:\path\to\blender.exe"
& $env:BLENDER --background --python-exit-code 3 --python tools/blender-review/review_face.py -- `
    --input "C:\local\face.blend" `
    --output "C:\local\face-review"
```

No-render validation:

```powershell
& $env:BLENDER --background --python tools/blender-review/review_face.py -- `
    --input "C:\local\face.blend" --output "C:\local\face-review" --no-render
```

Add `--scene-render` to use the model's render engine, materials and
lighting for a visual check. The default Workbench render is a fast geometry
check.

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
| `gaze_left` / `gaze_right` | `EyeLeft` and `EyeRight` bone yaw when skinned eyes are present. Otherwise, the matching `eyeLookIn*` and `eyeLookOut*` shape keys. |
| `gaze_up` / `gaze_down` | Eye bone pitch for skinned eyes, or the `eyeLookUp*` and `eyeLookDown*` shape keys. |
| `flustered` | `flusteredFbxTransfer` + `Happi Face Rig["Flustered"]` |
| `jaw_open` | `jawOpenLips` + `Facial Shape Controls["Jaw Open"]` |
| `smile_left/right` | `lipCornerSmileLeft/Right` |
| `laugh` | `cheekLiftLeft/Right` |
| `speech` | `lipSpread` |

The shape-key targets are shared by the body and lip meshes where the same key
exists. The mapping is deliberately data, not code, so the final contract names
can change without rewriting the review command.

An explicit gaze channel mapping can set the bone names, local axis (0, 1 or
2), and signed `max_degrees`. The current Happi armature uses local Y for
horizontal gaze. The validator reads driven shape keys after their controls
have been applied and Blender has evaluated the pose.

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
rendered front and three-quarter files, and the missing-control path. Bone
fixtures verify both successful eye movement and failure when controls turn
but the eye meshes stay still.

## Manifest

The `ok` flag is true only when:

- the face and armature objects resolve;
- left and right blink, left/right gaze and flustered controls resolve;
- left-only and right-only blinks read back independently;
- front, left and right gaze read back distinctly, and both eye meshes move
  for left and right gaze on rigs using separate eye bones;
- flustered and a half blink can be applied together;
- no required state is unavailable.

Optional states (`smile`, `laugh`, `speech`, and `speech_while_smiling`) are
marked `unavailable` when their channels are not supplied and do not fail the
current stage.

## Limits / next pass

- Gaze validation checks the authoring values and samples evaluated vertices
  for separate skinned eyes. Use the render to judge the visible iris angle.
- The fixture is intentionally crude; it proves the command and the control
  contract, not the final eyelid mesh quality.
- The three-quarter camera uses the existing `Face Study Camera` when present,
  otherwise it derives a deterministic head-and-shoulders frame from the eye
  objects or the mesh bounds.
- Unity preview bindings for the agreed channels are the next JUH-272 step; this
  pass gives that binding a stable manifest and test fixture to consume.
