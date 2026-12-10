# PSD2Live rigs in Happi

Happi can load a `.p2lrt` rig through PSD2Live's MIT runtime and draw it on the GPU. The GPL PSD2Live application is not in this repository. Notices are in [THIRD_PARTY_NOTICES.md](../THIRD_PARTY_NOTICES.md).

The regular avatar modes do not use this renderer yet. The standalone JUH-313 portrait preview below drives the rig from a local speech sample.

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

## First Happi portrait (JUH-313)

`Assets/_Project/Spikes/LivePortrait/HappiPortrait.unity` is a standalone preview scene. It loads a three-page P2LRT rig made from the existing Happi chat portrait. The base image and the registered blink and rest-mouth patches share the same small mesh deformation, so the eyelids and lips stay aligned as the head moves. The shoulders and canvas edges are anchored. This is a front-portrait parallax turn with a restricted range.

The preview uses a local speech sample, with RMS sampled from the playing Unity AudioSource and the existing Happi lip-sync envelope. This rig has two mouth drawings and a weighted transition between them. It does not derive phoneme shapes from the audio. The scene uses one blink clock and ordinary P2LRT parameters for playback. Press **Space** to play the sample, **B** to blink, or **Left/Right** to turn the head. Esc closes the standalone preview.

The standard Happi player still uses its existing avatars and chat flow. This scene is outside its scene list, and its own rig and sound assets are bound directly to the preview scene. The preview requires an isolated `--data-folder=<path>` and does not start chat, a provider, or a microphone.

To build it locally, run Unity batchmode for Windows x64 with `-executeMethod AICompanion.Editor.BuildLivePortraitPreview.BuildWindows -livePortraitOutput <absolute-exe-path>`. For a scripted Windows visual check, add `--portrait-proof` to the preview player's arguments. It captures the five authored test poses and the real sample-driven speaking pose in `PortraitProof` under the isolated data folder, then quits.

To regenerate the rig, run `python -B tools/p2l/generate_happi_portrait.py`. The two alpha patches in `tools/p2l/happi-portrait/` are ImageGen edits registered to the 320 × 360 chat portrait. The short English audio sample was generated locally with [Kokoro-82M](https://huggingface.co/hexgrad/Kokoro-82M) using `af_bella`. It is demo audio. The TTS model and voice weights are not embedded.
