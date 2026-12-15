# PSD2Live rigs in Happi

Happi can load a `.p2lrt` rig through PSD2Live's MIT runtime and draw it on the GPU. The GPL PSD2Live application is not in this repository. Notices are in [THIRD_PARTY_NOTICES.md](../THIRD_PARTY_NOTICES.md).

This does not switch avatar modes, drive FacePose or lip sync, load pose sets, orbit the camera, or use the Cubism SDK.

## What is in the project

| Piece | Where |
| --- | --- |
| Windows x64 `p2l_runtime.dll` and Linux `libp2l_runtime.so` | `Assets/_Project/Plugins/x86_64/` |
| Unmodified P/Invoke bindings and `P2LCharacter` (the runtime's CPU texture sample) | `Assets/_Project/Scripts/P2lRuntime/` |
| GPU renderer `P2lGpuAvatar` | `Assets/_Project/Scripts/P2lGpu/` |
| Example rig | `Assets/_Project/Resources/P2l/example.bytes` |

The published PSD2Live example downloads are PSD and Cubism files, not `.p2lrt`. `example.bytes` is a small rig in the runtime's version-2 chunk layout (parameter, rotation deformer, isolated group, mask, multiply and screen colour, normal / Cubism-add / screen blends) so loading and drawing can be checked without the GPL exporter. `tools/p2l/generate_example_rig.py` writes it. `tools/p2l/build-runtime.sh` rebuilds the native libraries from the pinned runtime commit.

## How to look at it

Add `P2lGpuAvatar` to an object in front of the overlay camera and press Play. With no rig assigned it loads `Resources/P2l/example`. The offscreen picture is 1024 pixels wide by default. The quad is drawn with premultiplied alpha (`Blend One OneMinusSrcAlpha`) so it sits in the camera that clears to transparent black.

`P2LCharacter` is the upstream sample: it calls `p2l_render` on the CPU and uploads a texture. It is there to show that the unmodified bindings load a rig and accept parameters. `P2lGpuAvatar.SetParameter(index, value)` is the call that can run every frame.

`LastSubmitMilliseconds` on `P2lGpuAvatar` is the CPU time to step the rig, copy the meshes, and record the draw commands. It is not the GPU time. The Unity Profiler marker is `P2lGpu.Draw`.

If the picture is upside down in the Windows player, turn on **Flip Vertically** on the component. That flips the world quad and `Output` together.

## Load and step rules

Meshes can reuse the previous mask until a masked group finishes. Compositing that group replaces the shared mask texture, so the next masked mesh redraws its mask.

- **Pages are premultiplied at load** (`P2lPages.Premultiply`), and each gets a full mip chain with trilinear filtering. Filtering premultiplied texels keeps a transparent neighbour's colour out of soft edges, so hair has no dark fringe, and a page drawn smaller than its size doesn't shimmer. The shader's `P2lShade` takes the premultiplied texel. The CPU `P2lRaster` still reads the straight page bytes. Pages and the offscreen targets stay linear textures, so Unity does not decode those gamma bytes while the blends run.
- **The screen is linear.** `P2lPremul` (`P2lDisplay`) un-premultiplies, decodes sRGB, and premultiplies again before the overlay camera encodes sRGB. That is what makes the quad match `p2l_render`. Decoding the premultiplied channel directly would darken soft edges. The same conversion is a second pass (`P2lToLinear`) used only when `P2lGpuAvatar` draws it into `Output`. The camera does not draw that pass.
- **Group nesting has a limit.** Isolated groups nest at most `P2lGpuSchedule.MaxGroupDepth` (7) deep, one offscreen layer each. A rig that nests deeper is refused at load with an error naming its depth. If an evaluation ever goes deeper anyway, the extra group draws into its parent, and its end no longer closes the parent early. `P2lRaster` follows the same rule.
- **Each avatar carries its own render size** on the draw (`_P2lTargetSize`). Mask, backdrop and layer UVs use that, so a second avatar with a different `pixelWidth` does not move the first one's samples.
- **Draw budget:** when a frame needs more material blocks than the rig was sized for, the extra draws are dropped and a warning is logged once.
- **Physics steps:** `_frame.Update` runs in steps of at most 1/30 s (`P2lUpdateSteps`). At the overlay's 15 fps that's two steps a frame. A frame longer than 4 steps (133 ms) is clamped, so a hitch doesn't throw hair and cloth.
- **Culling** is applied when the index buffer is filled (`P2lWinding`), with the same front-face test as `p2l_render`. The mesh shader stays `Cull Off`: a GPU backface cull flips again under Direct3D's render-texture projection.
- **Shader blends** copy the current layer into the backdrop only after that layer is unbound, then sample the copy. On D3D11 a copy of a texture that is still bound comes back empty.

## Host accessors (JUH-320)

A host that shows the picture somewhere else (the ribbon chat portrait) sets these **before** enabling the component:

- `rigBytes`: rig bytes read from disk, used instead of `rigAsset`.
- `runtimeBehaviors = false`: switches off the runtime's own blink, breath, look and lip sync (`p2l_behaviors(rig, 0)`), so the host owns those parameters.
- `displayQuad = false`: keeps the world quad hidden.

Once the rig has started, it reads:

- `Output`: the picture as linear premultiplied colour, for a uGUI RawImage in this linear project. The composite underneath it stays gamma-premultiplied.
- `IsReady`, `CanvasWidth` and `CanvasHeight`.
- `ParameterCount` and `TryGetParameter(index, out id, out min, out max, out default)`: the rig's own ranges.

## Pixel check

`tools/p2l-pixelcheck` loads the example rig, draws the same poses with `p2l_render` and with `P2lRaster` (the same blend, mask, and group rules as the shader), and compares bytes. On this build VM the maximum channel difference was 0 at 64, 160, and 256 pixels for parameter values -30, 0, 15, and 30.

Software render times on that VM (median of 5), which has no GPU:

| Work | Time |
| --- | --- |
| `p2l_render` at 1024 | 95.76 ms |
| `p2l_render` at 1400 | 176.67 ms |
| `P2lRaster` at 1024 | 97.63 ms |
| `P2lRaster` at 1400 | 201.84 ms |
| 1000 × evaluate + mesh copy | 0.93 ms (about 0.001 ms each on this six-mesh rig) |

Those CPU times are not the overlay's GPU cost. Jussi measures `P2lGpu.Draw` on the Windows machine.

## What to check by hand

Unity play mode and the transparent window were not run here. There is no GPU on this VM, and Jussi's Windows editor was not used.

1. Play mode: the example rig appears on the quad, and `ParamAngle` from -30 to 30 turns the small yellow square.
2. The desktop shows through around the quad. The quad itself is not a solid rectangle of alpha 1.
3. Masked green, the screen-blended group, and the additive yellow square read the same way as a `p2l_render` screenshot.
4. Profiler: `P2lGpu.Draw` at 1024 and, if useful, with `pixelWidth` set to 1400, while the local model is running.
