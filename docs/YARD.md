# Yard snow tracks (JUH-298)

The yard is the same 16×9 logical grid as the cabin room, but no grid lines are drawn. The
painted "main road" stays part of the yard picture; every other track is made by the shader.

## How it works

- `YardGrid` (Core) registers the 16×9 movement grid on the yard picture. Its floor rectangle
  covers only the snow below the buildings. A point on the cabin, trees or lake is not a
  walkable tile, so a print cannot be painted there.
- `YardSnowTracks` (Core) keeps a 256×144 trampled-snow map. `Mark` paints one soft boot print
  at a normalized picture point, alternating feet; `CopyTo` fills a preallocated pixel buffer
  and resets the dirty flag. It is plain C# and EditMode-tested.
- `HerRoomPlaceLayer` (view) adds a track overlay over the yard picture, walks the user on
  floor clicks with the existing `RoomWalker`, and uploads the map only when a new print was
  added. The portrait is drawn above the tracks.
- `YardSnowTracks.shader` draws a cold, shallow depression where the map has ink. The overlay
  uses the same clock tint as the yard picture, so the JUH-264 solar lighting still applies.

## Current limits

- This branch still has the flat placeholder yard picture. The separate clean-snow ground
  layer is not in the repo yet; the system is ready for it because the map and shader only need
  the walkable/ground area, not the final art.
- Tracks are reset when the yard is entered. They are not saved between sessions.
- Only the user's walk makes tracks. Happi does not walk in the yard yet.
- Whether tracks fade, are covered by new snow, and whether Happi leaves prints are still open
  questions for Jussi.
- The floor rectangle and the `yard` place id are the current integration point; a later place
  data field can replace them without changing `YardSnowTracks`.
