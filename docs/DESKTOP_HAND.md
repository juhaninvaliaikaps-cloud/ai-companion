# Desktop hand prototype (JUH-265)

A prototype behind **Settings → Appearance → Window → Desktop hand prototype** (or the
`--hand-prototype` launch flag for a demo build). It draws a placeholder right hand beside
the 2D portrait while the real hand mesh is being prepared.

- **Press** the hand: the placeholder curls, `Hold Hand` runs once, and the normal
  affectionate reaction starts.
- **Drag** past about 6 px at 96 DPI: the overlay window follows the cursor using the offset
  from the original press. The portrait and hand move together because both live in the
  overlay window.
- **Release**: `Let Go` runs once and the ordinary pointer state returns. Escape, focus loss,
  persona switches, and DPI/screen-size changes cancel and release the same way.
- The hit region is centred on the wrist anchor and scales with the display DPI.
- The hand canvas does not take UI raycasts, so chat, menus, and the rest of the desktop keep
  their ordinary clicks. The overlay blocks click-through only while the pointer is over the
  hand or a gesture is active.

`DesktopHandPrototype` exposes **Wrist Anchor**, **Hand Offset**, **Hand Scale**, **Hit Size**,
**Resting Pose** and **Offered** for Codex to tune with the final mesh. The visual hand is a
generated placeholder only; the final mesh, wrist overlap and skin match belong to the art pass.
