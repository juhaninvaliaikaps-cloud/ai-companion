# Rig motion: the shared motion system for the live 2D rig

`AICompanion.RigMotion` (`Assets/_Project/Scripts/RigMotion`) turns Happi's state into live 2D rig parameters, once per frame. It's plain C#, with no MonoBehaviour and no scene objects, so any rig in any host (the chat portrait, the desktop overlay, Her Room) can use the same motion. Issue: [JUH-318](https://linear.app/juhani-mustola/issue/JUH-318), part of JUH-304.

**First host:** the ribbon chat portrait ([JUH-320](https://linear.app/juhani-mustola/issue/JUH-320), see "Host: the ribbon chat portrait" below). Expression presets come in a second PR, after Jussi has seen the motion live.

## How a host uses it

```csharp
// Once, when the rig loads. The list comes from the rig file (.p2lrt), so ranges are the rig's own.
var map = RigParameterMap.Build(rigParameters);          // List<RigParameterInfo>(id, min, default, max)
var motion = new RigMotionSystem(seed);
var values = new float[rigParameters.Count];

// Every frame.
var input = new RigMotionInput
{
    HasCursor = cursorOnScreen,
    CursorDeltaX = cursor.x - face.x,                    // screen pixels, y up (as CursorLookMath takes)
    CursorDeltaY = cursor.y - face.y,
    Talking = voiceIsPlaying,
    Excitement = excitement01,
};
input.SetLipSync(lipSyncFrame, lipSyncTuning);           // LipSyncMath.Advance output
// or, with only IMouthDriver.Weights: input.SetMouth(weights, maxJawOpen) (viseme read back by MouthMotion.VisemeFrom)
input.SetDrag(dragGesture);                              // see "Drag to turn" below
map.Apply(motion.Update(input, Time.deltaTime), values); // rename + clamp into the rig's ranges
// then write values[i] to the rig and evaluate it.
```

`Update` allocates nothing. The same seed and the same inputs always give the same output.

## Inputs

| Input | Source |
| --- | --- |
| Cursor | Cursor minus face, in pixels. `CursorLookMath.FromPixels` and `Desired` turn it into a head target, with the same far threshold and the same head and eye clamps (head ±20° yaw, ±12° pitch; eyes ±28° / ±16°). A cursor that hasn't moved for `CursorLookMath.IdleSeconds` (2.5 s) sends her back to neutral, as `CursorLookModel` does. |
| Drag turn | `TurnDragActive` plus the pointer travel since the drag started. It overrides the cursor and uses the same head clamps. |
| Speech | `LipSyncFrame.Weights` (`MouthWeights` A/I/U/E/O), the viseme, and the tuning's `MaxJawOpen`. `SetLipSync` copies them. |
| Talking | True while her voice plays. When it's false the mouth is shut, whatever the weights say. |
| Excitement | 0 to 1. Speeds up breathing. |
| Frame time | Seconds. NaN or negative counts as 0; more than 0.25 s is capped, so a hitch can't throw the springs. |

## Outputs

`RigMotionPose` holds standard values in standard units. `RigParameterMap` maps them to the rig.

| Parameter | Unit | Owner |
| --- | --- | --- |
| `ParamAngleX` | degrees, + toward screen-right | `GazeHeadMotion` |
| `ParamAngleY` | degrees, + up | `GazeHeadMotion` |
| `ParamAngleZ` | degrees, + counterclockwise on screen (as the JUH-316 head-turn rig) | `GazeHeadMotion` |
| `ParamBodyAngleX` | degrees, + toward screen-right | `GazeHeadMotion` |
| `ParamEyeLOpen`, `ParamEyeROpen` | 0 shut to 1 open | `RigBlinkScheduler` |
| `ParamEyeBallX`, `ParamEyeBallY` | -1 to 1, + screen-right / up | `GazeHeadMotion` |
| `ParamMouthOpenY` | 0 to 1 | `MouthMotion` |
| `ParamMouthForm` | -1 round to 1 wide | `MouthMotion` |
| `ParamBreath` | 0 out to 1 in | `RigBreath` |

Each parameter has exactly one owner. Nothing else may write it.

### The rig map

`RigParameterMap.Build(rigParameters, bindings)` runs once per rig:

- **Ranges come from the rig.** Each value is clamped to the min and max the rig declares, never to a number in code. A reversed range (min > max) is read the right way round.
- **Renaming.** By default a standard name binds to the rig parameter with the same id. A `RigParameterBinding(param, "RigId")` points it elsewhere. An empty id leaves the parameter out, and `invert: true` flips the sign for a rig whose axis runs the other way.
- **Missing parameters** are skipped. Rig parameters the system doesn't own (hair, hairstyle) are left alone, so the rig runtime's own physics keeps them.
- **NaN** falls back to the rig's default.

## The owners

### Blink: `RigBlinkScheduler`

- This is the only blink clock for a 2D rig. **Turn off the rig runtime's own auto-blink.** Don't drive `BlinkScheduler` or `PortraitBlinkScheduler` on the same rig.
- **Timing:** it waits 2–6 s between blinks, as the mean of two uniform draws, so gaps near 4 s are most common and the rhythm never ticks like a clock.
- **Double blinks:** 15% of blinks are followed by a second one, 60–140 ms after the first fully opens.
- **Gaze blinks:** an eye target more than 14° in yaw (or 9° in pitch) from where the eyes are triggers a blink, unless the last blink ended less than 0.6 s ago.
- **Curve:** it closes in 75 ms (smoothstep), holds 40 ms and opens in 170 ms with an ease-out.
- **No overlap:** a new blink starts only when the last one is fully open.
- **Both eyes** share the blink.

### Gaze and head: `GazeHeadMotion`

- **Springs:** critically damped and solved exactly, so they're stable at any frame rate. From rest they reach the target without overshooting it. Eyes take 0.05 s, the head 0.16 s and the body 0.32 s.
- **Order:** the eyes aim 1.4× further than the head (`CursorLookMath.Eyes`) and get there first. The head follows, and the body follows 30% of the head. Eyeballs are relative to the face, so they swing ahead on a fast move, then settle slightly ahead of the head.
- **Head tilt:** the head tilts a little to the side it turns to (0.12° of tilt per degree of yaw), as the neck does: a turn toward screen-right rolls it clockwise on screen (negative `ParamAngleZ`), a turn toward screen-left counterclockwise. Checked against the JUH-316 head-turn rig, whose +Z is counterclockwise, so its map needs no sign flip.
- **Idle motion:** smooth value noise at about 0.2 Hz, with no sine waves, adds ±1.6° yaw, ±0.9° pitch, ±1.1° tilt and ±0.6° body. Because the eyes don't share the head's drift, they hold the target while the head moves.
- **Saccades:** tiny eye hops (±1.3° / ±0.8°) every 0.45–2.2 s, in about 12 ms, and sometimes back to centre.
- **Clamps:** every output is clamped to the CursorLookMath limits (roll ±8°, body ±10°), noise included.

### Mouth: `MouthMotion`

- **Opening:** the jaw weight `A / MaxJawOpen` sets how open the mouth is, scaled per viseme (A and I 1.0, E and O 0.9, U 0.75). The jaw opens on every vowel, as on the 3D face.
- **Form:** the viseme sets the shape (I +0.8, E +0.5, A +0.1, O −0.35, U −0.5).
- **Smoothing:** it opens in about 30 ms and closes in about 70 ms. Form eases over 80 ms.
- **Silence:** once the target is 0 and the mouth is below 0.01 open, it snaps to exactly 0, so it's fully shut, not nearly.

The current lip-sync estimator picks U for most of Jussi's recorded voice, because the low band dominates, so the mouth form sits mostly on the round side. **To check live:** whether the 2D mouth needs a per-rig gain on top of `MaxJawOpen`.

### Breath: `RigBreath`

- **Cycle:** 40% breathing in and 60% breathing out, both smoothstep, ending in a 0–1 value.
- **Rate:** 13 breaths a minute when calm, rising to 27 at excitement 1. The rate eases over about 1.2 s, so the cycle never jumps.
- **Start:** the starting phase comes from the seed.

## Drag to turn

`DragTurnGesture.Update(leftDown, modifierHeld, x, y)` decides once, at button-down:

- **Modifier held:** `TurnHead`. The drag turns her head at 0.1° per pixel of yaw and 0.08° per pixel of pitch, within the head clamps. The window doesn't move.
- **No modifier:** `MoveWindow`. The host moves the overlay window exactly as before. Pressing the modifier mid-drag changes nothing.
- **Release:** `None`. The cursor takes over again, and the head springs back to it without bouncing.

The host chooses the key. `LiveBodyRigModel.BeginTurn` is the hook. The full-body screen does not start that drag itself: a plain drag still moves the overlay window. The host's own drag code must skip its move while `Mode == TurnHead`.

## Host: the full-body screen

JUH-320 shows the rig on the 2D full-body screen (Settings → Avatar → **Avatar: 2D video**), in place of the pre-rendered clips. The expression portrait is unchanged. See `docs/VIDEO_AVATAR.md`.

- **`LiveBodyRigModel`** (`Scripts/Settings/VideoAvatar`, plain C#) owns the `RigMotionSystem` and the map built from the loaded rig's own ranges (`p2l_parameter_range`). Its tests are in `LiveBodyRigTests`.
- **`LiveBodyRigView`** (MonoBehaviour, execution order 12100, after `LipSyncDriver`) is added next to `VideoAvatar`. Each frame it:
  - reads the desktop cursor, `IMouthDriver.Weights`, the speech state and `IAvatarAnimator.Emotion`/`EmotionIntensity`;
  - ticks the model;
  - copies the driven values into `P2lGpuAvatar`, which draws offscreen. A `RawImage` in the video screen's layout shows the picture with `Resources/LivePortraitPremultiplied.shader`.
- **`LiveBodyRigFile`** notices when `live-rig.p2lrt` in the video folder is replaced, removed or put back.
- **One owner per parameter.** The runtime's own blink, breath, look and lip sync are switched off. Physics and anything the motion system doesn't drive, such as hair swing, stay with the rig.
- **Voice:** the mouth follows Kokoro, the app's local TTS, through the same lip-sync weights as the 3D face. This screen does not call Piper.
- **Inputs:**
  - **Cursor:** measured from her face, 15% down the full-body picture.
  - **Talking:** the lip-sync playback level (`MouthOverride > 0.01`).
  - **Mouth:** `SetMouth(weights, LipSyncTuning.DefaultMaxJawOpen)`.
  - **Excitement:** from her emotion and its intensity, plus 0.15 while talking (`LiveBodyRigModel.Excitement`).
- **Layout:** `VideoAvatarLayout` and the existing size and offset settings. The whole rig canvas is shown.
- **Hooks for a later touch host:** `LiveBodyRigView.BodyRect`, `LiveBodyRigView.Model` and `LiveBodyRigView.Renderer`. Touch is not handled in this screen.
- **Lag:** the renderer draws in its own `LateUpdate`, so the picture is one frame behind the values.

## Tests

`Assets/_Project/Tests/EditMode/RigMotionTests.cs` covers:

- **Blink:** the interval spread, 20 minutes of blinks with double blinks and no overlap, the close/hold/open timing, and a blink on a big gaze shift.
- **Gaze:** settling on target with no overshoot, the clamps (also with idle motion and saccades), eyes leading, and the still cursor returning to neutral.
- **Drag:** a modifier-drag turns her and releasing returns to the cursor; a plain drag only moves the window.
- **Mouth:** shut in silence, open with speech and fully shut after, and the form per viseme.
- **Breath:** faster with excitement, with no jumps.
- **Rig map:** renaming, clamping, invert, unbinding, and every mapped output inside the rig's range.
- **Whole system:** determinism by seed, bad frame times, and **no GC allocation over 6000 frames**, measured with `GC.GetAllocatedBytesForCurrentThread` and also with Unity's `Is.Not.AllocatingGCMemory`.

## CPU preview, without Unity

`tools/rig-motion-preview` compiles the same source files from `Assets` into a .NET console app. It feeds a recorded voice WAV and a scripted 20-second cursor path through the system:

| Time | What happens |
| --- | --- |
| 0–6.8 s | The cursor wanders, with a fast sweep at 1.7 s. |
| 1 s and 10.5 s | The voice plays. |
| 4–6 s | Excitement rises. |
| 6.8–8.6 s | A modifier-drag turn. |
| 13–14.2 s | A plain window drag. |
| End | A calm stretch. |

```powershell
dotnet run -c Release --project tools/rig-motion-preview -- --wav "E:/qa/juh316/cubism/Happi Local Voice.wav" --out tools/rig-motion-preview/out
```

```powershell
python tools/rig-motion-preview/plot_rig_motion.py tools/rig-motion-preview/out/curves.csv tools/rig-motion-preview/out/rig-motion-chart.png
```

`curves.csv` has every input and output per frame. The chart shows head and body, eyeballs, eyelids (each blink marked timer, double or gaze shift), mouth and breath, with the drag windows shaded.

**Video with `p2l_render`.** `rig_motion_video.py` loads a `.p2lrt` with `p2l_runtime.dll` and writes the rig's parameter list. It runs the preview with `--rig-params`, so the values go through `RigParameterMap` as in the app, then renders each frame on the CPU and muxes the voice with ffmpeg:

```powershell
python tools/rig-motion-preview/rig_motion_video.py --dll <p2l_runtime.dll> --rig <Happi.p2lrt> --wav <voice.wav> --crop 88,20,240,300 --width 480
```

Use `--fps 24` for a 24 fps video. The simulation always runs at 60 Hz. Each output frame takes the nearest sample, and short voice clips are padded with silence so the full 20 seconds of motion play.

Add `--invert ParamAngleX` (repeatable) when a rig axis runs the other way. It needs numpy and ffmpeg. `p2l_render` writes straight (not premultiplied) alpha. The output folder is git-ignored. Rigs, voices and renders stay on Jussi's PC.
