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

If the picture is upside down in the Windows player, turn on **Flip Vertically** on the component.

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

## Full-body Happi wardrobe proof (JUH-316)

The standalone `Assets/_Project/Spikes/FullBodyHappi/HappiWardrobe.unity` uses the original front full-body illustration. The base head keeps the face registered to that illustration and fills in the scalp and skin covered by hair. Both outfits share that head and the lower portions of the arms and legs. Each outfit paints its own shoulders and upper arms around the neckline. Each hairstyle has separate front and back layers with one common selection. `Outfit`, `Hairstyle`, and `Breath` are independent rig parameters. The small idle deformation is shared across the outfit cuts, with additional sway in the hair ends.

The preview has buttons for both selections. Press **O** to change the outfit, **H** to cycle between straight, wavy and no hair, and **Esc** to close. It uses a separate `--data-folder=<path>`. The standard avatar player and the earlier portrait previews are outside this build.

Build only this scene with `-executeMethod AICompanion.Editor.BuildHappiWardrobePreview.BuildWindows -wardrobeOutput <absolute-exe-path>`. Add `--wardrobe-proof` in the standalone player to save all six combinations and a motion pose into `WardrobeProof` under the isolated data folder. The rig can be regenerated from the eight registered transparent layers with `python -B tools/p2l/build_full_body.py <layers-directory> <output.bytes>`.
