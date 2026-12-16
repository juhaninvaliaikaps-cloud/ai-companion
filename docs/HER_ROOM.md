# Her Room

Her Room is a small 2D top-down room that she and the player share. It is reached through a door on the desktop, opened from the Ribbon menu's "Her room" element. The design and its decisions are in Linear JUH-175. The art brief and the art reviews are in JUH-225.

**Status:**
- **Phase 1a, the room logic (JUH-226):** built.
- **Phase 1b, the room window (JUH-228):** built, using Codex's draft art as stand-ins. Launch with `--ribbon-ui` and click the door glyph beside the Ribbon menu.
- **Phase 2a, activities, slots and her hobby, the logic (JUH-231):** built. **Phase 2b, drawing them (JUH-237):** built. The pose points were lined up by eye in JUH-252.

## v2 (JUH-266)

The live room uses the wide, approved 1494 × 1052 shell in `Resources/HerRoom/v2`. The
eteinen and both closed doors are painted into the shell. The seasonal window replaces only the
225 × 106 opening. The layout registers a 16 × 9 movement grid to the new artwork. Both keyboard
steps and click paths treat the entryway walls as solid and use the gap to reach the nook. Wall
overlays draw in front of characters behind the divider.

The window keeps the art's proportions as it resizes and leaves room for docked chat when there is
space. The revised furniture catalogue uses pixel anchors on the wider canvas. Two reading slots
use the bed and the hearth cushion, with the bed preferred in the evening. Right-click the bed or
a hearth cushion to request that reading pose. The fireplace is lit on winter evenings and at
night, with a flickering point light in Lit mode and a glow in Layers mode. Left-click the
fireplace to light or extinguish it for this visit. Left-click a hearth cushion to sit on
that cushion. The red cushion stays available when Happi reads on the oatmeal one.

The lamp and the fire fall off round in the wide room. The lit shader measures their distance in
room heights (`_HerRoomAspect`, `LightAspect` in `HerRoomView`), which Jussi chose by eye on
2026-11-30 over the first playtest, where they reached 1.42 times further sideways. The sun's patch
is unchanged. When the fire lights her feet more than the lamp and the sun, her shadow falls away from
the fire (`RoomLitLights.Main` with the hearth).

## v1 in short

- **The window.** One warm room in a Ribbon-styled window. The window is square and resizable: at least 480 px, at most the height of the work area. The chat box docks beside it.
- **The door.** It opens in about 1.2 s, and the opening covers loading the room. It shows the Windows wallpaper, never a screen capture.
- **Light.** The room follows the computer's clock: a light tint, the sky in the window, and the lamp in the evening. The art is drawn in neutral daylight, and code adds all the lighting.
- **Moving.** She and the player are chibi figures. The player moves by clicking, which is also how you use objects, or with the arrow keys, which work only while the chat input does not have focus.
- **Slots.** There are seven: bed, desk and PC, window, rug and pouf, bookshelf, wardrobe, and a hobby that is personal to each persona. Activities and slots come in phase 2.

## The logic (Core assembly)

**Coordinates.** Points on the room picture are fractions of it: x to the right and y down from the top left. A redrawn or resized shell only changes the numbers in `RoomLayout.V1()`. The v1 numbers are measured from Codex's empty-shell draft: 1254 × 1254 px, a floor of 12 × 9 tiles, the window opening, and the door in columns 5 and 6 of the front row.

| Class | What it does |
| --- | --- |
| `RoomLayout` | The floor grid, the floor and window rectangles, the entry tiles for her and the player, and the tiles furniture blocks (the rug is walkable). Converts a tile to a point (`PointOf`, `FeetOf`) and a point to a tile (`TryTileAt`), and gives the back-to-front draw order (`SortOrder`). |
| `RoomPaths` | The shortest walk over free floor in four directions. A click on furniture or on an unreachable tile walks to the reachable free tile closest to it. Its buffers are reused between calls. |
| `RoomWalker` | One figure: walks a path at about 2.6 tiles per second, and faces down, up, left or right for the animation rows. A new click in the middle of a step finishes that step first. An arrow key steps one free tile, or only turns when the tile is blocked. `Tick` does not allocate. |
| `RoomDoor` | Closed, opening, open, closing. A close while opening turns the door around from where it is. `Tick` reports `Opened` and `Closed` once each, and `Angle` is the eased swing of the door panel. |
| `RoomClock` | From the local time and that day's sunrise/sunset: a tint that blends smoothly between night, dawn, day, dusk and night, plus the sky colour, the lamp (on half an hour before sunset, with a half-hour fade) and the fixed bedtime (22:30–06:30). |
| `RoomSeason` | The four Finnish seasons by date: winter Dec–Feb, spring Mar–May, summer Jun–Aug, autumn Sep–Nov; shifted six months in the southern hemisphere. |
| `RoomDaylight` | Sunrise and sunset from latitude, longitude, the local UTC offset and the day of year, using the standard solar declination/hour-angle formula; polar day and polar night are clamped. |
| `RoomLatitude` | Offline country table for the Windows region, with a manual latitude override. No location service, IP lookup or network. |
| `RoomWindowSize` | Keeps the square window between 480 px and the work-area height, and converts a click in the window to a point on the room picture. |

Tests: `RoomLogicTests`, `RoomWanderTests`, `WallpaperCropTests`, `RoomArtTests`, `RoomActivityTests`, `RoomViewLogicTests`, `RoomChatDockTests` and `RoomNoticeTests`.

## The room window (phase 1b, NewUI assembly)

**Opening and closing**
- `HerRoomView` is added by `NewUiRoot` when the Ribbon is on.
- A click on the Ribbon's door glyph opens it; a second click closes it. The × and Esc also close it.

**The door**
- `DesktopWallpaper` loads Windows' wallpaper file, trying `TranscodedWallpaper` first and then the picked file. It never captures the screen.
- `WallpaperCrop` (Core) picks the part of the wallpaper that sits behind the door. It assumes Windows' "Fill" mode, and uses the work area as the monitor.
- When there is no wallpaper, the door is plain wood.
- The door panel swings on its left hinge, then the room window grows out of the doorway and fades in. Closing runs it backwards.

**The window**
- It is centred in the visible part of Happi's window and square.
- It can be resized from the cyan corner. The size is saved in PlayerPrefs `HerRoom.Side` and limited by `RoomWindowSize`.
- The frame is Ribbon-style: dark panel, clipped corners, gold accent, "Her Room" and ×.

**Inside**
- The sky colour sits behind the shell's open window. The shell is tinted by `RoomClock`.
- Two 256 px figures stand with their feet on the tile's front edge. They're drawn back to front, and bob while walking until walk frames exist.

**Input**
- **Clicking:** a click on the floor walks the player there.
- **Arrow keys:** they step the player while nothing else owns the keyboard (chat input, Settings, the wheel). Because the room implements `IOverlayKeepAwake`, the 2D avatar's own arrow keys are off while it is open (the JUH-200 guard).

**Her (`RoomWander`)**
- She walks in through the door.
- After 6–14 s she strolls to a random free tile.
- She stays and faces the player while he is within two steps.
- At bedtime she goes to the tile at the foot of the bed and stays there.

**The desktop**
- `HerRoomNow.IsOpen` pauses her desktop walking (`DesktopPresence`) while the room is open.
- Her desktop figure is behind the room window. It is not hidden separately.

**Not yet:** chat docking and her speech bubble, slots and activities.

## The v1 art and the lighting (JUH-229)

**The art** (`Resources/HerRoom/`, from ChatGPT's pack in JUH-225)
- `room_shell.png` is 1024 px, with a transparent window.
- `lighting/` holds the sky picture and the lamp glow.
- `furniture/` holds 20 pieces, `characters/` 60 frames of 256 px with the feet at y = 240.
- `room_catalog.json` is the pack's catalogue, unchanged. `RoomCatalog` (Core) reads it.
- Every piece with a `defaultAnchorRoomPx` and no `variantOf` is placed. Each is placed by its anchor: the point where it touches the floor at the front.
- If the PNGs are missing, the room logs a warning and stays closed. A missing piece is just skipped.

**Depth**
- Rugs lie under everything, and wall pieces hang behind everything.
- Floor pieces and the two characters are drawn back to front by the y of their floor contact (`RoomDepth.Order`).
- A surface piece (the pot on the wardrobe) is drawn just in front of the piece it stands on.

**The characters**
- Walking: the four walk frames for the direction, at 8 fps.
- Standing and facing you: the idle frames, which blink every 4 s and otherwise hold frame 0.
- Standing and facing away or sideways: walk frame 1, which has the legs together.

**The lighting** (option 1: picture layers, no engine lights; `RoomLighting` in Core). Since JUH-259 this is the fallback, the "Old light"; the lit look below is the default.
- **Ambient:** `RoomClock`'s tint goes on the shell, the furniture and both characters.
- **Sky:** the sky picture is tinted by the clock's sky, relative to the day sky.
- **Sunbeam (`HerRoomBeam`):** a soft patch from under the window that fades toward the front.
  - It is full from 9 to 16 and fades in from 7 and out by 18:30.
  - Its far end leans right in the morning and left in the evening.
- **Night shade:** a navy layer, as deep as the room's darkness (up to 0.35).
  - While the lamp is on, its texture leaves a soft pool of light around the lamp (baked once, `PoolCover`).
- **Lamp glow:** the glow picture on the lamp shade, faded by the clock's lamp level.
- The lighting is worked out twice a second, not every frame.
- **Seasonal window:** if `Resources/HerRoom/window/window_<season>.png` exists, it replaces the sky picture and is tinted by the clock's sky colour; otherwise the existing sky picture stays. The season follows the date and the hemisphere.
- **Latitude:** Settings → Appearance → Window → Her room daylight is Automatic from the Windows region, or a manual latitude. The daylight calculation is local and offline.

### The lit look, an experiment (JUH-259)

Real light on the painted art. **Jussi approved it as the default on 2026-11-29**, after comparing 8:00, 12:30, 18:00 and 21:30 side by side. The layers above stay one switch away, and they're the fallback where the GPU can't run the shaders.

- **The switch.**
  - Use the title bar's **Old light / New light** button, or press **L** while the room has the keys.
  - The choice is saved in PlayerPrefs `HerRoom.Lighting`.
  - `--room-lighting=lit` or `--room-lighting=layers` overrides it for one run.
  - If the GPU can't run the shaders, the room keeps the layers.
- **The shader.** The room's own `RawImage`s (shell, furniture, her, the player) switch to `Resources/HerRoomLit.shader` (`Happi/UI/HerRoomLit`).
  - It is a UI shader on the room's canvas: no 2D renderer and no `Light2D`, so the desktop overlay is untouched.
  - The vertex colour is the ambient light (`RoomLitLights.Ambient`): the clock's tint under the night shade, as the layers draw it. While the lamp is on, the shade goes 1.35 times deeper, since the lamp lights the room back up. Like Unity's default UI shader, it honours the canvas's `vertexColorAlwaysGammaSpace`, so a tint means the same in both looks.
  - **Daytime matches the layers** (Jussi): outside the low sun's patch, the new look is the old one. From about 11:00 to 14:00 the sun adds nothing, and the 12:30 screenshots are pixel-identical.
  - Two lights are shader globals, set twice a second from the clock:
    - **The lamp:** a warm point light at the shade, falling off over 0.62 of the room. It's on with `RoomClock`'s lamp.
    - **The low sun** (`SunStrength` = sun up × `LowSun`, full at about 8:00 and 18:00): a warm, beam-shaped patch from under the window reaching across the floor (`SunPatch`).
      - It's longer the lower the sun, up to 0.74 of the room.
      - It leans right in the morning and left in the evening, as the old beam does.
      - The light is gold in the morning and orange in the evening, and it shines from behind the window.
      - The old sunbeam layer stays as it was.
  - Positions come from a world-to-room matrix (`HerRoomLitShading.SetRoom`), set every frame, since the window moves, grows with the door and resizes.
- **Normal maps are made on the GPU, not stored.**
  - When the lit look starts, each picture (the shell, the furniture with their in-use variants, every character frame) gets one `Graphics.Blit` through `Resources/HerRoomNormals.shader` into a linear ARGB32 render texture of its own size, with mipmaps.
  - The kernel: a height from the luminance where the picture is, plus a bulge from its alpha sampled 3 texels apart, so a silhouette rounds off at its edge. Sobel slopes then become the normal.
  - `RoomNormalMap` in Core is the same kernel on the CPU, for the tests.
  - **Made once.** `RoomNormalCache` makes one map per picture on first use and reuses it, so walking frames and reopening the room make none. The room keeps its maps while it's closed. A different hobby (another persona) rebuilds the room, and then its maps.
    - The `--room-shots` run logs the count: 0 with only the overlay running, 71 after the shots, and still 71 after 300 frames of walking and after a close and reopen.
  - **Her Room only.** Nothing else reaches the generator, and a test scans the scripts to check that.
  - These are quick stand-ins. The issue also proposes AI depth (Marigold) maps; the shader takes any normal map, so those can replace the generated ones later.
- **Her soft shadow.** In the lit look, her current frame is drawn as a blurred, dark silhouette (`Resources/HerRoomShadow.shader`):
  - It's flipped down from her feet onto the floor, and turned away from the stronger light (`RoomLitLights.ShadowAngle`).
  - It's short under the lamp (0.32 of her height) and long under a low sun (up to 0.95), pointing away from the window. There's none at midday.
  - It lies on the floor layer, so furniture covers it.
  - It's fainter the further she is from the light, and hidden while she sleeps.
- **What stays in the lit look:** the sky, the sunbeam patch and the lamp glow picture. **What goes:** the navy night shade and its baked lamp pool, since the lamp now lights the room itself.
- **Not done yet:** the miniature blur on the nearest and farthest layers, and a separate lamp bloom (the glow picture stands in).
- **Seasonal direct light (JUH-264):** both renderers fade the sun at the same local sunrise and sunset. The real-lighting patch moves through its morning, solar-noon and evening poses over that daylight interval, including when it crosses midnight. Polar night leaves the lamp as the direct light. Polar day keeps the existing daily patch motion over a daylight sky.
- **Screenshots:** `--room-shots=<folder>` (with `--ribbon-ui`) opens the room, holds both figures still near the lamp, saves the room window at 8:00, 12:30, 18:00 and 21:30 with the old and new lighting (`her-room-0800-old.png` and so on), and quits. It doesn't change the saved switch.
  - JUH-264 adds `--room-date=YYYY-MM-DD` to pick the shots' date (default today) and `--room-shot-hours=8,9.5,15.25` to pick their hours. For each lit shot it logs sunrise, sunset, whether it's polar night, the direct sun's strength and the lamp.
- **Side by side:** `docs/images/juh-259-{0800,1230,1800,2130}-old-vs-new.png`, taken from the player with `--room-shots`.
- **Tests:** `RoomLitLightingTests` (the switch and its default, which shader each mode uses, the lights, the shadow, and the normal map's size, format and kernel).

**Pathing:** the blocked tiles match the art. The desk is now columns 8–10, the desk chair is (9,1), the pouf (8,3) and the piano bench (9,7). `RoomArtTests` checks that every floor piece stands on a blocked tile.

## Activities, slots and her hobby (phase 2a, JUH-231, Core)

**Her hobby (`RoomHobbies`)**
- One of piano, squat rack, easel, guitar, plants or telescope.
- Pisara's reading gives it as `roomHobby`. An older sheet, or a reading without it, falls back to keywords in her description, and then to the piano.
- It decides which piece stands in the hobby slot, and her pose there. The piano and the squat rack have poses; for the others she stands and faces it.
- Only the piano has a bench, so `RoomLayout.V1(hobby)` frees the bench tile for the others.

**Slots (`RoomSlots.V1`)** Each activity has a tile she walks to, a facing, the furniture it uses, the pose from the art pack, and the point where the pose's feet go. The pose points started as the catalogue anchors and were lined up on the furniture by eye in JUH-252 (see below).

| Activity | Stand tile | Faces | Pose | Uses | Lasts |
|---|---|---|---|---|---|
| Sit | (6,4) on the rug | down | sit | rug | 20–45 s |
| Read | (8,4) | up | read | pouf | 40–90 s |
| Use the PC | (9,2) | up | use_pc | desk chair | 40–90 s |
| Look out of the window | (6,0) | up | look_window | — | 12–25 s |
| Wardrobe | (2,5) | left | wardrobe | wardrobe (opens) | 6–10 s |
| Hobby | (8,7) piano, (9,6) others | right | the hobby's | hobby piece | 30–70 s |
| Sleep | (1,3) | up | sleep | bed | until morning |
| Sit beside you (JUH-250) | (5,4) on the rug | down | sit | rug | until he gets up |

The player can sit on the rug, the pouf and the desk chair (he has a sit pose). A click on a piece of furniture maps to its activity: for example the bookshelf means reading, the desk the PC, the bench the piano.

**Her routine (`RoomRoutine`)** This replaces the random stroll.
- After a 6–14 s pause she picks an activity, or a stroll, by weight:
  - **Time of day:** mornings lean to the window and the wardrobe, days to the PC and her hobby, evenings to reading and sitting.
  - **Mood:** happy means hobby, sad means window, sleepy means sitting and reading, intimate means staying close and lounging, and so on. Intimate is only shown while the 18+ gate is open (JUH-280: 18+ follows the gate).
  - **What she just did:** that gets one fifth of its weight.
  - **The player's spot:** nothing the player is using.
- She walks to the slot, does it for its time, then gets up. If the walk ends short of the slot, she gives up on it.
- With the player beside her she stays.
- **Night:** she goes to bed and sleeps until the night ends.
- **Requests:** the player can ask for an activity. That's refused at night, for sleep, and for a spot he is standing on.

## Activities in the room window (phase 2b, JUH-237)

**Her routine**
- `HerRoomView` now ticks `RoomRoutine`, not `RoomWander`. On arriving at a spot she turns to it.
- While she does an activity, the two-frame pose (`happi_<pose>_0/1`, 2 fps) is drawn at the slot's pose point, in front of the piece it uses (`RoomDepth.Pose`).
- An activity without a pose (the hobbies other than piano and squat rack) shows her standing and facing it.
- **The wardrobe:** `room_wardrobe_open` replaces the wardrobe while she uses it, on the same spot (`RoomCatalog.VariantAt`).
- **The squat rack (JUH-253):** `room_hobby_squat_rack_empty` replaces the rack while her squat pose is drawn: she is at the rack, not walking, and the pose has pictures. The pose frames hold the bar, so the full rack would show two. `RoomCatalog.InUseVariant` names the picture each piece swaps to, and the view's `PieceSwap` does both swaps.

**Her hobby piece**
- `RoomCatalog.RoomFor(hobby)` puts her hobby piece on the piano's spot, and keeps the bench only with the piano.
- The hobby comes from the active persona's Pisara reading through `PisaraReadingKeeper` (`Sheet`, and `Prompt` for the guess).
- When she has another hobby, the next Open builds the room again.

**Clicks** (`RoomCatalog.PieceAt`: the frontmost floor or surface piece under the pointer; the rug and wall pieces count as floor; the window's glass means looking out)

| Click | On furniture | On the floor |
|---|---|---|
| Left | The player walks to its spot (`RoomPlayerUse`). On the rug, the pouf or the desk chair he sits (`player_sit`); elsewhere he faces it. | He walks there. |
| Right | She is asked to use it (`RoomRoutine.Request`). That's refused at night and while he is on its spot. | Nothing. |

Clicking the floor or an arrow key ends his use. The bed is left out for him until phase 3.

**Pose points (JUH-252).** Lined up by eye on the 1024 px shell, where a 256 px pose frame is drawn 1:1 with its feet 16 px above its bottom edge. Room pixels:

| Activity | Piece | Pose point | Was |
| --- | --- | --- | --- |
| Sit | rug | tile (6, 4) | the same |
| Read | pouf | (686, 525) | the same |
| PC | desk chair | (756, 400) | (756, 410): sat low on the chair |
| Look out of the window | | tile (6, 0) | the same |
| Wardrobe | wardrobe | (249, 734), at its doors by the handles | tile (2, 5): reaching into the air beside it |
| Sleep | bed | (202, 323), head on the pillow | (202, 430): lay mid-bed |
| Piano | piano (she sits on the bench) | (804, 805) | (795, 805): her hands stopped short of the keys |
| Squat rack | squat rack | (899, 826), inside the rack | (880, 830): beside it |

`RoomViewLogicTests.Poses_StandOnThePieceTheyUse` checks that each pose's feet are on its piece's picture (the bench for the piano), and `Wardrobe_PoseIsAtItsDoors` that the wardrobe pose is just right of it. The before-and-after sheet is `docs/images/juh-252-her-room-poses.png`.

**Her walk at real size (JUH-252).** At the default room size (720 px; a frame is drawn at 180 px and she's about 90 px tall), her walk toward you or away from you reads as a glide: only 25–30% of her leg pixels change from one step to the next, against 81–84% for her side walk and 54–58% for the player's front and back walk. The frames do alternate; the steps are just small. That's an art change (clearer leg swing in `happi_walk_down_*` and `happi_walk_up_*`), not code.

**Needs a look on Windows:** the poses in the running app. In JUH-252 they were lined up on an offline drawing made with the view's own numbers; the overlay's door glyph didn't open the room from a synthetic click, so no in-app screenshots were taken.

**Synthetic clicks on the door (JUH-253).** A click from computer use, and also a press held for 0.3 s with `SendInput` (which `GetAsyncKeyState` saw as held), did not open the room from the Ribbon's door glyph, though the glyph's tooltip showed on hover. So the input reaches the app and the door's hit test misses. The overlay reported its Unity screen as 2960 by 1076 on a 2560 by 1440 monitor, so the likely cause is the cursor mapping in `RibbonMenu.ReadPointer` or `_roomBounds` under display scaling or a multi-monitor layout. If the door opens for Jussi by hand, the cause is something else. It's worth its own bug issue.

## Talking in the room (JUH-239)

**Docking**
- While the room is open, `HappiChatView` docks the chat box beside the room window (`RoomChatDock.Center`): bottoms level, on the right if there's space, otherwise on the left, otherwise under the room, otherwise over its lower edge.
- The room makes space for it (`HerRoomView.Layout`):
  - When the chat box shows (`HerRoomNow.ChatSize`), the room and the box are centred together, the room on the left.
  - If the overlay is too narrow, the room shrinks down to `RoomWindowSize.Min` (`RoomChatDock.FitBeside`); below that they overlap.
- A drag while the room is open doesn't save a new desktop spot. When the room closes, the box goes back to its saved spot beside her.
- `HerRoomNow.Window` carries the room frame in screen pixels (bottom-left origin) while it is open.

**Her speech bubble**
- The chat view publishes the line she is saying (`HerRoomNow.Say`). That's only spoken lines (no narration or thoughts). With the 18+ gate open they show too: the bubble is on this PC only (JUH-280).
- The room draws it in a Ribbon-style bubble over her head, kept inside the room and following her as she moves.
- Lines over 140 characters are cut at a word (`RoomChatDock.BubbleText`).
- The text and size are set only when the line changes.

## She notices you (JUH-250, milestone 1)

The first playable test of the Her Room vision: open the room, sit on the rug, and see whether she notices you without typing anything. Code drives the room; the model only gets a short snapshot of it.

**The snapshot (`RoomSnapshot`, Core)**
- While the room is open, each chat turn carries one snapshot of about 40 words, never more than 60. It says what she is doing and where, where the user is (sitting on the rug or a hearth cushion, the pouf or her desk chair, walking, standing near her or across the room), whether they sit side by side, and the latest event if it is under a minute old. Example:
  > (Your room right now, game state: You are reading on your pouf. The user is sitting on the rug, close to you. The user just sat down on the rug; you noticed, but chose to stay where you are. Mention the room only when it fits; don't invent furniture.)
- It names places, never tiles or numbers, and speaks to her as "you", like the other turn reminders.
- **Never saved in history.** It rides on the turn reminder (`ChatExchange.TurnReminder`), which is added to the newest user message of the request only, not to the transcript, the next request's history or memory. Each turn gets the state as it is now.
- **Only while the room is open.** The first turn after it closes carries none (`HerRoomNow.Reset` clears the scene).
- **It follows the chat's route.** In private mode the chat goes to the local model (or the private Custom server), and the snapshot goes with it. A private send that would reach the cloud carries none (`PrivateChatRouting.IsCloud`).
- **18+ turns carry it too** (an adult interaction line, or while the 18+ gate is open): the room is part of her world in 18+ chat as well (JUH-280, Jussi: 18+ follows the gate, nothing more). An 18+ turn is always local; as a backstop it never carries the snapshot to the cloud, even with a stale private flag.
- The view publishes the scene every frame as a struct (`HerRoomNow.Scene`, no allocation); `ChatPanel.TrySend` builds the text once per send and logs its length.

**A place beside you**
- A second rug spot, `RoomActivity.SitWithYou`, at tile (5, 4) (`RoomSlots.BesideYou`): one tile left of the player's rug spot (6, 4), level with him, facing the viewer.
- It uses her existing `sit` pose. Both sit poses face the viewer and a seated figure is about 65 px wide, so one tile (73 px) apart they read as side by side. No new art is needed.
- Her routine never picks it (its weight is 0); only `RoomRoutine.Join` starts it, and a right-click request can't. A click on the rug is still the player's spot.

**One decision per moment (`RoomNotice`, Core)**
- When the player sits down on the rug or the red hearth cushion, she decides once whether she comes over. The chance is 0.5 at affection 0, moves by up to ±0.4 across the affection range (−100 to 100, from `RelationshipKeeper`), and is moved by her mood: Affectionate +0.25, Happy +0.15, Sleepy +0.05, Sad −0.05, Flustered and Anxious −0.1, Annoyed −0.3, and Intimate +0.3 (only shown while the 18+ gate is open, JUH-280). It stays between 0.05 and 0.95.
- **If she comes**, she finishes up first (2–5 s if she was doing something, 0.5–1.5 s if not), then walks over and sits beside him until he gets up.
- **If she stays**, that's the decision for this moment. There's no new roll while he stays seated, even if her mood changes.
- **If he gets up** before she sits down, the approach is cancelled: she stops where she is. If he gets up after she sat down, she lingers 4–8 s and then gets up.
- Sitting down again is a new moment, with a new roll. Sitting on the pouf or the desk chair is an event for the snapshot, but not a moment.
- The view logs each event and each decision with its chance, affection and mood (`Her room: he sat on the rug; she decided ...`).

**The fireplace cushions (JUH-267)**
- The red hearth cushion is a second sitting spot. `RoomNotice` uses the same chance, one roll per sit-down, no re-roll, cancel and bedtime rules; she comes to the oatmeal cushion (`RoomActivity.SitWithYouHearth`) instead of the rug.
- If she is already reading on the oatmeal cushion, she is already beside him: no roll, no walk, and the snapshot says the user is sitting right beside her on the hearth cushion.
- `RoomModelActions` offers `sit_near_you` on the red cushion too, and the arrival check uses the hearth seat. The oatmeal cushion is her seat; the player uses the red one.

**The night rule (`RoomBedtime`, Core)**
- From bedtime to morning (`RoomClock`: 22:30 to 06:30), or while she is asleep, she doesn't come over when he sits on the rug. There's no roll; the decision is "bedtime", and the snapshot says she stays in bed.
- If bedtime starts while she is finishing up, walking over or sitting beside him, bedtime wins: she goes to bed (the routine's night branch).
- Right-click requests stay refused at night, as before. Sleeping together and waking her are phase 3 (JUH-175).

**Player check:** `--data-folder=<folder> --ribbon-ui --room-shots=<folder> --room-scene=sit` opens the room at 15:00 and seats the player on the rug the way a click does. It saves a frame every half second (`sit-NNN-<step>.png`) while she decides and walks over. He stays seated to show there's no new roll, gets up, and sits again, until she has come over once and one approach has been cancelled. Then at 23:00 he sits at her bedtime. Each step logs the snapshot the next chat turn would carry.

**In the player (2026-11-29):** `docs/images/juh-250-she-comes-over.gif` (he sits on the rug, she leaves the piano, walks over and sits beside him) and `docs/images/juh-250-moments.png` (top left she came over; top right she stayed: she had just got up from the rug and stands where she is; bottom left he got up while she walked over, so she stopped; bottom right at 23:00 she stays asleep). At affection 79 (chance 0.81) she came over in three of four sit-downs, with one roll each.

**Tests:** `RoomNoticeTests`: the snapshot's text, word limit, event age, privacy and route rules, and that it never reaches history; the second rug spot and the hearth spots; the chance; one roll per sit-down, the cancel, the linger and the new moment; the bedtime rule; and a walk-over from her desk to the rug.

## She comes when you ask (JUH-250, phase 3)

The chat model can choose one room action, `sit_near_you`: the user says "come sit with me" and she walks over. Code drives the room. The model only picks from this menu, and code checks the choice and carries it out (`RoomModelActions`, Core).

**When it's offered.** `RoomModelActions.Offered` offers the action only on a turn that carries the room snapshot, and only when it could work right now: he is sitting on the rug or the red hearth cushion, she isn't already beside him or on her way, and it isn't her bedtime. Because it needs the snapshot, it is never offered while the room is closed, on a private or 18+ send to the cloud, or on an interaction line (an avatar touch). The offer rides on the turn reminder after the snapshot, so it's never saved in history:
> (Room action: if the user asks you to come and sit with them and you want to, put room="sit_near_you" inside your cue tag, like <animation emotion="happy" room="sit_near_you" />, and the game walks you over. If you'd rather stay, leave it out and give a reason that fits what you are doing.)

**How she chooses: one call, the action in the cue tag.** She writes `room="sit_near_you"` in the cue tag at the start of her reply. The chat reads it from the raw tag (`ChatExchange.LastCueTag`, `RoomModelActions.FromTag`); the tag never shows. An unknown attribute doesn't break the cue.

**The open point, decided: her words and her action come from the same call.** A second call (asking for the action first, then the line) was rejected: it doubles the wait before her first word, which is several seconds on the local 12B, and costs a second request. With the action in the tag, her words and her choice are written together.
- The words and the action can still disagree. In the live check with the example tag in the offer, they agreed in all 24 cloud invites and all 16 invites on the local 12B, and neither model ever acted without being asked. Without the example, the cloud model agreed in 20/24: twice she said yes in words and left out the action, and once she wrote it into the visible text instead of the tag.
- **Checked when the reply arrives.** When her reply has finished, `ChatPanel` hands the action to the room (`HerRoomNow.Request`). The room view checks it against the room as it is then (`RoomModelActions.Check`):
  - **Room closed:** dropped. The next turn has no snapshot, so nothing needs explaining.
  - **He got up or moved:** dropped. The next snapshot says "You meant to come and sit with the user, but they had already got up", so her next line can cover it (`RoomEvent.InviteMissedMoved`). No extra model call.
  - **Bedtime started:** dropped. The night rule wins (`RoomEvent.InviteMissedBedtime`).
  - **Already beside him or on her way:** nothing to do.
  - **A persona switch before the reply arrived:** dropped in `ChatPanel`. The reply doesn't move the new persona.
  - **Valid:** `RoomNotice.Invite` replaces this moment's decision without a roll, since her choice was in her reply. She finishes up for 0.5–1.5 s and comes (`RoomEvent.SheAccepted`).
- **Saying no is hers.** If she'd rather stay, she leaves the action out and gives a reason. The snapshot tells her what she's doing ("let me finish this chapter"). Her relationship and mood lines decide; code doesn't roll for her.

**The live check** (`tools/temperament-live/run_room_live.py`, synthetic persona and chats only; results in `tools/temperament-live/results/juh250-*`). It runs the production snapshot and offer (PromptLines `room:<scene>`) on the cloud model and the local 12B. A blind judge reads each reply against the true room state and the real furniture list. The production parser reads her tag (PromptLines `--room-tags`). The numbers are in the PR and in Linear JUH-250.

**Player check:** `--data-folder=<folder> --ribbon-ui --room-shots=<folder> --room-scene=invite`.
- At 15:00 she reads on her pouf, and he sits on the rug until she decides to stay.
- A recorded reply from the live check, which chose `sit_near_you`, then goes through the room's own path (tag, request, check, walk). The model call itself is measured by the live check, not here.
- The same reply then arrives after he got up (dropped, and the snapshot says she missed him), and once more at her bedtime (dropped).

**Tests:** `RoomModelActionTests`. They cover reading the tag (and that the tag never shows), when it's offered, that the offer never reaches history, the check when the reply arrives, the hand-over to the room, `Invite` without a roll, the missed-invite snapshot lines, and a whole walk from her reply to the rug or the hearth cushion.

**Not yet:** other actions (`pause_game` and the bed are later), and an offer while he sits on the pouf or her desk chair (there's no spot beside him there).

## Sleeping together (JUH-250 / JUH-175)

Cuddling and holding hands in her bed, the lights low. Sharing a bed isn't 18+. With the 18+ gate open (private mode, local model), the chat in bed may go further, like any 18+ chat (JUH-280); 18+ bed art is a separate task. The rules are in Core (`RoomBed.cs`, `RoomMorning.cs`); the room's buttons, the pillow-level view and its fades are in `HerRoomBed` (NewUI), which `HerRoomView` ticks with a few small hooks.

**Asking**
- A left click on her bed takes him to its side (tile (3, 2) in the v2 room), where **Sleep together** shows. Walking away hides it.
- Code decides (`SleepTogether.Ask`), so it works on every model:
  - She has to be in love with him: affection 80 or more (the in-love band, JUH-190).
  - She can still say no when she's annoyed or anxious. Intimate is a yes too.
  - A no shows in her bubble for a few seconds ("Not yet... we're not that close." / "Not tonight. I'm not in the mood."), and the next chat turn's snapshot says why, so she can say more.
- It works by day (a nap together) and at night. At night she is usually asleep in bed already; she stirs and makes room.

**Settling.** If she agrees, her routine and the sit-down rules wait. She lies down if she isn't in bed yet, and her bed changes to ChatGPT's v2 `room_bed_together` (both of them under the covers; a variant of `room_bed` with the same size and anchor). Without that picture, both figures are drawn side by side in their sleep poses on top of the covers. After 1.4 s the view fades (0.8 s) into the pillow-level still.

**In bed** (`BedScene`)
- She lies awake at first and drifts off on her own: after 40–80 s at night, or 2–3 minutes by day. While she's awake, each chat line keeps her up at least a minute longer.
- **Ordinary chat leaves her asleep.** While she sleeps, the snapshot asks her to stay asleep and answer only with a sleepy murmur or a sleeping sound.
- **Wake her gently** (shown only while she sleeps) wakes her.
- **A clearly shouted line** wakes her with a start (`WakeCalls`). A shout is mostly capitals (80% of the letters), has two capitalised words of two or more letters, and either calls her (her name, WAKE, UP, HEY, OI) or is long (10 capital letters or more).
  - "HAPPI, WAKE UP!" and "WAKE UP" are shouts.
  - A lone "OK", "LOL", "BRB TTYL", or "I saw NASA today" are not.
  - Spoken yelling waits for a reliable audio cue.
- The two wakes are different events in the snapshot ("woke you gently" / "woke you with a shout; you wake with a start").
- **Hold her hand / Let go** switch the still at once, and each change is told to her once.
- **Get up** fades back to the room. He stands at the bedside, and her routine goes on (at night that's her bed).
- The snapshot in bed says whether she is asleep or awake, and whether they hold hands.

**The stills** (`BedStills`, `Resources/HerRoom/bed`, from Codex's approved set, `Happi-Approved-Bed-Stills.zip`, 2026-11-28)
- The pillow-level bedside stills: night or morning (by the room clock) × asleep or awake × holding hands or not.
- The morning greeting uses the waking-up POV.
- The other approved cuddle stills (side cuddle, his arm around her waist or shoulder) aren't in the build yet: nothing uses them. They could become keepsakes in Memories.
- The night hand-holding loops (`happi-bed-*-hold-night-loop.mp4`) weren't in the approved zip and aren't used.

**The morning after** (`MorningGreeting`)
- When she falls asleep beside him at night, one greeting is saved for that persona: `room-<persona>.json`, encrypted, and in wipe and export (`LocalDataInventory.IsRoomName`). Only times are saved, no chat text.
- It's due at the first 06:30 after she fell asleep, and it lapses at noon that day. Sleeping together again before it's due replaces it.
- The first time the room opens in that window, it's delivered once:
  - the waking-up POV;
  - a chat event line, "*User wakes up beside you in your bed, the morning after you slept together.*", so she greets him in her own words;
  - and the bonus: +2 familiarity (`RelationshipKeeper.AwardFamiliarity`) and a happy mood cue.
- Reopening the same night, or again that morning, gives nothing.

**Player check:** `--data-folder=<folder> --ribbon-ui --room-shots=<folder> --room-scene=bed`. Every `--room-scene` refuses to run without `--data-folder` (see docs/TESTING.md).
- At 22:40 she goes to bed.
- He asks at the bedside. If the profile is below 80 affection, the hook asks again as if it were 85, in memory only.
- They settle; he holds her hand; she drifts off; "goodnight" and "OK" leave her asleep; "HAPPI, WAKE UP!" wakes her; she drifts off again; "Wake her gently" wakes her; he lets go and gets up.
- The room reopens the next morning (the waking-up POV) and again (nothing).
- The hook keeps the greeting in memory and skips the bonus and the chat line. Run QA players with `--data-folder=<folder>` (JUH-273, `docs/TESTING.md`): without it they use the real profile, since `APPDATA` doesn't redirect Mono.

**Tests:** `RoomBedTests` covers:
- who may (the in-love band and the moods);
- shouts against OK, acronyms and stray capitals;
- drifting off by night and by day;
- ordinary chat against gentle and shouted wakes;
- hands and getting up;
- that the stills exist;
- the snapshot in bed and its 60-word limit;
- the morning greeting: due the next morning, once, lapses at noon, replaced by a newer night;
- the encrypted per-persona file, and wipe and export;
- that the chat's line reaches the room only while it is open.

## Gifts and room memory (JUH-250 phase 4)

**The room in data.** The v2 room's layout lives in `Resources/HerRoom/v2/room_catalog.json`, not in code:
- The `room` section: the grid, the floor and window, the doors, the low walls, the room's fixed blocks, and the activity slots, in order.
- Each piece's allowed `spots`, with their blocks. Jussi, 2026-11-29: a few allowed spots per piece, no free placement.
- `RoomLayout.V2` and `RoomSlots.V2` build from it (`FromCatalog`), and `RoomCatalog` gives `SpotOf`, `FindSpot` and `PlaceAt`.
- `RoomCatalogDataTests` keeps the old hard-coded room as its oracle: the same tiles, walls and slots in the same order, for every hobby.
- Still in code: the lighting points (lamp, hearth, sky, glows) and the entry wall overlays. They don't move with furniture yet.

**Gift memory, apart from placement** (`RoomGifts.cs`)
- `GiftBook` (`room-gifts-<persona>.json`) is what she owns: the item, who gave it, when, and how she felt about it.
- `RoomPlacements` (`room-places-<persona>.json`) is which allowed spot each gift stands on, one gift per spot. Moving a gift changes only this file, so the memory is never rewritten.
- Both files are encrypted per persona and included in wipe and export (`LocalDataInventory.IsRoomName`).

**Does she like it?** (`GiftLikes`) The character sheet has no likes list yet, so this reads what it has:
- A touchy phrase naming the gift (or an allergy to it): she dislikes it.
- A "wins her over" phrase naming it: she loves it.
- Her description or backstory naming it with love, like, adore or favourite: she loves it; with hate, dislike or allergic: she dislikes it.
- Otherwise she likes it: it's a kind gesture.
- The deciding phrase is saved as the reason. A real likes and dislikes list on the sheet would be a Pisara change; it's a follow-up.

**The first gift: a small potted plant** (Jussi, 2026-12-05: no new art until next week)
- It's the catalogue's `gift_potted_plant`, using the existing `furniture/room_potted_plant.png`. It's a surface piece with two allowed spots: `bench` (on the book bench) and `desk` (on the computer desk).
- **A gift is data.** Its entry carries the sprite (`file`) and how the room speaks of it: `giftName` ("the plant"), `giftPhrase` ("a small potted plant"), `giftPlural` (for flowers: "they", "them"), and `giftWords` (the words that name it in her sheet). So the bouquet can come later as a catalogue entry alone, with no code change (`RoomGiftTests.ANewGift_IsDataOnly_ItsEntrySpeaksForIt`).
- **Giving:** the catalogue panel (the title bar's **Catalogue** button) → the potted plant card (GIFT) → **Place in room**, then place it by hand in the room (see "Placing by hand" below). The view then:
  - remembers the gift once, with how she feels;
  - draws it on its piece (hung on the bench or desk picture, so it's always just in front of it);
  - notes the moment for the snapshot ("The user just gave you a small potted plant, and you love it.");
  - and sends her one chat event line ("*User gives you a small potted plant and puts it on your desk.*"), so she reacts in her own words.
- **Moving:** the same card offers **Move**, which starts the same placing mode. Moving changes only where it stands, and notes "The user just moved the plant they gave you."
- **She remembers it:** every in-room turn's snapshot carries one gift line, as long as it fits the 60-word limit: "The plant the user gave you 2 days ago stands on your desk; you love it." In the moment of giving, the event line already names the gift, and the standing line may give way to keep within 60 words. It's still there after the room closes and opens again.

**The second gift: flowers** (Jussi's Meshy art, 2026-12-05, premium plan with full commercial rights)
- It's the catalogue's `gift_bouquet`, labelled "Flowers": pink tulips and daisies in a glass jar. It's data only, with no code change, beside `gift_potted_plant`, and has the same `surface` placement and the same two spots (`bench`, `desk`).
- It speaks of itself in the plural: `giftName` "the flowers", `giftPhrase` "a bouquet of tulips and daisies" and `giftPlural`. So the lines are "*User gives you a bouquet of tulips and daisies and puts them on your desk.*" and "The flowers the user gave you today stand on the bench; you love them." `giftWords` (flowers, tulips, daisies, bouquet, florist and the singulars) let her sheet name it.
- **The sprite** is `furniture/room_gift_bouquet.png` (73 × 112 px, LFS, the plant's import settings), cut out of `bouquet-01-pink-tulips-sprite.png`:
  - The white background and two small enclosed white gaps are transparent. The edge was unmixed from white, so there's no white fringe; it was checked on bright green and on the bench's wood.
  - The flowers, leaves and outline are fully opaque. Only the jar's pale glass and water are slightly see-through, at most 32%, like painted glass.
- **Size:** drawn at 47 × 72, with the plant's pixel density (98 px drawn at 63). That makes it 14% taller than the plant (72 against 63). Its anchor (23, 71) is the middle of the jar's bottom.
- **Not in this change:** `bouquet-02-daisy-cluster-sprite.png`, kept for later.
- **Tests:** `RoomGiftTests.Bouquet_*` check the entry and its spots against the plant's, the sprite's density, height, anchor and transparency, and the plural wording.
- **Player check:** `--data-folder=<folder> --ribbon-ui --room-shots=<folder> --room-scene=place --room-gift=gift_bouquet`, with `--room-scene-hour=21.5` for the night. The sheet is `docs/images/juh-250-bouquet-day-night.png`: the bench and the desk at 15:00 and at 21:30, in the lit look.
  - The snapshot she's given reads "The user just gave you a bouquet of tulips and daisies. The flowers the user gave you today stand on the bench.", then "The user just moved the flowers they gave you."
  - **Her own words** (`--room-scene=memory --room-gift=gift_bouquet`, local 12B at 8192, synthetic profile). The scene now also saves her first reaction (`transcript-given.json`) before it clears the transcript.
    - Given the flowers, she answers "They're absolutely lovely, thank you so much for thinking of me!"
    - Asked later, from memory only: "I still think about those tulips and daisies every once in a while."
    - Her room memory reads "…you like them. They stand on the bench."

**The catalogue panel** (`HerRoomGifts`, from Jussi's approved mockup)
- A Ribbon panel with a HER ROOM tag and the title "Furniture catalogue".
- Cards use the room's own furniture sprites. The gifts come first (the potted plant, then the flowers), each with a GIFT badge (GIVEN once it's been given), then nine pieces of her furniture.
- "Place in room" (or "Move") closes the panel and starts placing by hand. Her own furniture shows but can't be moved yet: each piece has only its default spot.

**Placing by hand** (Jussi, 2026-12-05). `RoomPlacing` (Core) holds the logic and `HerRoomPlacer` (NewUI) draws it:
- **Place in room** (or **Move**) closes the catalogue and shows the room. Every allowed spot of that item (its catalogue `spots`) gets a glowing border: two cyan rings, pulsing.
- The **hovered** spot glows brighter (gold) and shows the item snapped in place, half see-through. The preview hangs on the piece the spot stands on, so it has its real anchor and draw order.
- **The cursor becomes the item's sprite** over the room. The system cursor is hidden there, and comes back off the room, after placing or cancelling, on focus loss, and when the room closes.
- **A click on a glowing spot places it**, through the same `HerRoomGifts.Place` path as before (the memory, the placement, the noted moment, her chat line). A click outside every spot does nothing. **Esc or right-click** cancels and goes back to the catalogue.
- A spot's hit area is at least 5% of the room, so a small item is easy to hit; where two overlap, the nearest centre wins.
- The borders, preview and cursor are made once and reused, so nothing is allocated per frame while placing.
- It works for any piece with spots, so moving her furniture can use the same mode later.
- **The log** names only where her feeling came from (wins-her-over phrase, touchy phrase, description or backstory), never the text (JUH-275). A test scans the gift code's log lines.

**Player check:** `--data-folder=<folder> --ribbon-ui --room-shots=<folder> --room-scene=place` (also `gift`). Synthetic clicks can't reach the room (JUH-253), so the hook moves a synthetic pointer through the same placing path:
- It opens the catalogue and presses Place in room.
- The pointer glides to the bench (the glow and the preview) and clicks.
- Move, glide toward the desk, Esc: back to the catalogue.
- Move again, onto the desk, click.
- The chat line isn't sent, since the hook has no model.
- `--room-gift=<catalogue id>` picks the gift these scenes give (default `gift_potted_plant`; for example `gift_bouquet`). `--room-scene-hour=<h>` sets the place scene's clock (default 15:00), for checking it at night.

**Tests:**
- `RoomCatalogDataTests` covers the catalogue-built room against the old code, and allowed spots only.
- `RoomGiftTests` covers:
  - the potted plant's spots, and its sprite and words as catalogue fields;
  - a new gift (the bouquet) being data only;
  - that it stands on, and is drawn in front of, the piece its spot names;
  - that moving never rewrites the memory, and one gift per spot;
  - the encrypted per-persona files in wipe and export;
  - her feeling from the sheet;
  - the snapshot line and its word limit.
- `RoomPlacingTests` covers one target per allowed spot at the item's real rect; hover only reporting changes; a click on a spot placing it, a click outside doing nothing, and cancel; any piece with spots working; where the reason came from; and that no gift log line prints the reason.
## She remembers her room (JUH-250 phase 5)

Jussi, 2026-12-05: "She should remember and be aware of the stuff that happens in general in her room. It's her room, not another dimension." So notable room moments become her memories, and ordinary chat recalls them through the normal memory search, with or without the room open.

**Which moments** (`RoomMoments.KindOf`, Core)

| Moment | From | Memory line (code's own) |
|---|---|---|
| A gift given | `GiftLoved`/`GiftLiked`/`GiftDisliked` | "The user gave you a small potted plant on Dec 5; you love it. It stands on the bench." |
| A gift moved | `GiftMoved` | the same memory, rewritten: "… It stands on your desk." |
| Sitting together by the fireplace | `SheSatBeside` while he sits on the red cushion | "You and the user sat together by the fireplace in your room on Dec 5." |
| Sitting together on the rug | `SheSatBeside` on the rug (she came over, or he asked her) | "You and the user sat side by side on the rug in your room on Dec 5." |
| Sleeping together | `FellAsleep` in the bed scene | "You fell asleep next to the user in your bed on Dec 5." |
| The morning after | `MorningTogether` | "You woke up beside the user on the morning of Dec 6." |

Routine things (walking, reading, her hobby, getting up, hands, waking) stay in the snapshot only.

**The rules** (`RoomMemories`, Memory: the existing memory store, no new store)
- The lines are code's: what happened, when, and for a gift its catalogue phrase, how she felt and where it stands. No model text, no secret phrase, nothing from her character sheet.
- **One memory per thing.** One per gift, and moving it rewrites that memory. One per kind of shared moment, which counts the days (once a day): "You and the user have sat together by the fireplace in your room 10 times, most recently on Dec 14."
- **A cap:** gifts at 12 (the oldest given is forgotten); shared moments are at most eight entries (four kinds, public and private).
- **Privacy follows the session** (`IntimateExpressions.KeepsLocal` of private mode, as the chat decides it):
  - A moment in a private session is a private memory in its own entry. It stays local and never reaches a cloud prompt; public chat gets only the JUH-177 private-chapter sentence.
  - A public memory never learns a private date or count.
  - A gift given privately stays private when it's moved later.
  - Her Room is never 18+, and nothing from 18+ chat enters this path: the moments come from room code, not chat.
- **Logs:** the kind of moment and counts only (`Her room: memory: SatByFireplace Updated (times 3, room memories 5, private)`), never the memory line. A test scans the room's memory log lines.

**Player check:** `--data-folder=<folder> --ribbon-ui --room-shots=<folder> --room-scene=memory`, with synthetic settings only.
- It places the plant on the bench (her chat line goes to the model), closes the room, clears the transcript (a later conversation), and asks "Do you remember the plant I gave you?".
- With `--room-private`, the plant is given in private mode, then the question is asked in public mode, without clearing.
- The transcript and the room memories are saved to the shots folder (synthetic QA data), never Player.log.
- **Results, 2026-12-05:**
  - **Public** (the local 12B): after the transcript was cleared and the room closed, she answered "*I smile warmly and glance over at the bench.* Of course I do! I still cherish the small potted plant you gave me." Only her room memory could have told her.
  - **Private:** the plant was saved as a private memory (`room-gift-…-private`). The first public request (sent to a local stand-in for the cloud endpoint, which recorded it) carried neither the memory nor the private exchange.
  - **Finding (pre-existing, JUH-177 with JUH-188):** that public request didn't carry the private-chapter sentence either. Switching modes ends the session (JUH-188), which moves the history window past the private lines, so `AnyLocalOnlyInWindow` is false and no sentence is added. Nothing private leaks, but the "something private happened" sentence is lost after a mode switch that follows a private exchange. It's left as its own follow-up.

**Tests:** `RoomMemoryTests` covers:
- which moments are notable, and the exact lines;
- one memory per gift, a move rewriting it, the day given staying;
- once a day, with ten evenings as one memory;
- the gift cap, and saving and loading;
- a private moment's own private entry;
- that a private room memory never reaches a cloud request (through `MemoryChatProvider`), while the local model recalls it, and a public one is recalled on the cloud too;
- that the memory log lines never print the line.

## Living together (JUH-279 phase 1)

A persona can move in with the user at a **home**, such as the Lapland cabin, while she stays herself. Phase 1 covers four things: the home choice, the framing, a "where you live" prompt block and the move-in memory. The cabin is today's Her Room, so there's no new art.

- **Homes are packs** (docs/PACKS.md). The engine knows no home. The cabin is pack #1, `Assets/StreamingAssets/Packs/lapland-cabin/pack.json`. It points at the existing v2 room catalogue and art, which haven't moved. `HomePacks` (Core) loads and checks a pack, and refuses a broken one with a plain message such as `pack.json: framing 'visiting' has no text`.
- **Ownership** goes through `IPackOwnership`. Phase 1 owns every pack (`AllPacksOwned`). Steam's DLC check and the demo's "look but locked" state (JUH-285) plug in at `PackOwnershipNow.Set`.
- **The home choice, per persona:** "Her own world" (the default, today's behaviour) or "Living with you at <home>". It's stored encrypted in `home-<persona>.json` (`HomeStore`), and wipe and export cover it (`LocalDataInventory.IsHomeName`).
  - **Shared:** the house: its layout, furniture and season.
  - **Per persona:** her life: memories, gifts, mood and story. Personas never know about each other.
- **Framing, chosen first:** moved in (preselected), always lived here or visiting. The words come from the pack.
- **The prompt block:** while she lives at a home, `HomeNow` (published by `HomeKeeper`) adds a code-built block last in the chat prompt (`ChatPanel.PersonaPrompt`). It says where she lives, and frames her own world as her past with the framing's words. It goes on both routes and carries no private text. "Her own world"'s first-scene and away lines stay out while she lives at a home.
- **The move-in memory, and chapters:**
  - Moving in writes one memory through the room-memories path (`RoomMemories.RecordHome`, id `room-home-<pack>`).
  - Moving back to her own world rewrites it as her past ("…from Dec 5 to Jan 20: the winter you spent together up north"). The chapter is kept (`HomeState.chapters`).
  - Moving in again continues that chapter: the same memory, rewritten, and `stays` counts up.
  - A move in a private session is a private memory, as in phase 5.
- **The UI:** the **Home** card comes first on her Profile's "Her world" tab (`ProfilePanel.Home.cs`). It shows where she lives and each pack's name and description, then "Move her in...", the framing picker, and "Move in" or "Cancel". While she lives there, it shows "Move back to her own world". Earlier homes are listed as her past homes.
- **18+:** living together and sharing a bed aren't adult content and need no gate.
- **Logs:** ids and counts only, for example `Home: MovedIn (pack lapland-cabin, framing moved-in, stays 1); memory Added (room memories 1).`. A test scans `HomeKeeper`'s logs.
- **Not in phase 1:**
  - the move-in reading that rewrites her world (phase 2);
  - events, the sauna and kitchen, and the village;
  - the demo lock and Steam DLC.

### Player check

Run `Happi.exe --data-folder=<qa folder> -home-check <steps.txt>` (`HomeCheckTool`). Each line of the steps file is one step:
- `move-in <pack> <framing>` or `move-out`;
- `persona <id>`;
- `private on|off`;
- `clear`, for a new conversation;
- `say <text>`;
- phase 3: `clock <yyyy-MM-ddTHH:mm>` sets the home's clock (`off` goes back to the real time) and writes the house's state and the block; `away <hours>` runs a return as her arrival does (a thread first, else an away moment at the home); `need <id>` presses the need's action; `needs on|off` flips the Home needs setting.

The tool saves each transcript, the home block and her room memories next to the steps file, never in Player.log.

Without `--data-folder` the tool refuses and quits at once (exit code 4), before it reads the steps file. It switches persona, flips private mode, moves her in and out, and writes plain-text transcripts, so it never runs on the real profile.

### Player check results (2026-12-06, local 12B)

This used the QA build, `--data-folder=E:\qa\juh279\data-home` and two synthetic personas, both original: Liisa, a marine biologist "who lives in an old white lighthouse on the coast of Brittany", and Noora, a barista in Helsinki. Your real profile's file times were the same before and after.

**Token cost.** On `happi-gemma12b-heretic`, the block adds 138, 127 and 133 tokens (moved in, always, visiting). That's about 3% of the 4096 context. These are Ollama's own `prompt_eval_count`s, with and without the block.

**Moved in.** Before the move, she said she lives in the lighthouse in Brittany.
- After the move, in a new conversation:
  - *Where do you live?* "I'm living here now, in this little spot in Lapland. … I used to live in an old lighthouse on the coast of Brittany, but the silence of the woods suits me quite well these days."
  - *What can you see from your window?* Pines and snow, "different from the constant grey horizon of the Atlantic".
  - *Do you miss your old place?* She misses the seals, "but I've grown fond of the quiet here".
  - *Tell me about our home.* "That fireplace keeps the chill from the pines at bay."
  - *Where will you sleep tonight?* Under heavy blankets, near the hearth.
- She didn't flip back to the lighthouse in five turns.

**Moved back.**
- *Do you remember the cabin in Lapland?* "The frost on those windows is still vivid in my mind. It was a long way from these salt-sprayed rocks."
- *Where do you live now?* The lighthouse in Brittany again.

**Second persona.** Noora was asked *Have you ever lived with me at a cabin in Lapland?* She said "No, I haven't!" Her room memories are empty.

**Always lived here** (moving in again continued the chapter: `MovedInAgain`, stays 2, one memory rewritten).
- *Where do you live?* "This little log cabin in Finnish Lapland. It's a far cry from … my old lighthouse back in Brittany."
- *Where did you grow up?* On the coast of Brittany.
- She lives at the cabin, but she talks about the lighthouse as an old home she moved from, not as her past before a life "always" here. The location holds; the "always" framing is weaker on the 12B. Phase 2's reading, which rewrites her world, is the place to fix that.

**Visiting.**
- *Where are you right now?* "Right here in the cabin with you."
- *How long are you staying?* "I haven't set a firm date yet."
- *Where is your home?* "A white lighthouse on the rocky coast of Brittany."
- This is the framing as intended.

**Logs.** Player.log has the pack id, framing, stays and counts only. No prompt, block or memory text appears.

**Found and fixed in the check.** Moving in and back on the same day read "from Dec 6 to Dec 6". `pastMemory` now has a `{when}` placeholder, "on Dec 6" or "from Dec 5 to Jan 20", and the cabin uses it.

**Small things seen.**
- Once she said "the bedroom", although the cabin is one room.
- The prompt says what the room has, but not that there are no other rooms. Phase 4, which adds more places, settles this.

## The move-in reading (JUH-279 phase 2)

When the user moves her in, a reading rewrites the world part of her character sheet for that home. Her persona, temperament and voice stay as they are: the reading only says where her life is now.

- **What it writes** (`HomeReading`, Core):
  - her past, kept as past (up to 4 lines);
  - her life here: her days, routines and place in the home (up to 5);
  - what she brought with her (up to 3);
  - her ties to her old world (up to 3);
  - what's going on here: open threads at the home (up to 2);
  - a short move-in story, saved as her first memory there.
- **How it reads** (`HomeReader`, AI): one request with her name, her description, up to 8 backstory facts from her Pisara sheet, the home's name, where lines and rhythm, and the chosen framing's label and description. All the words about the home come from the pack (`HomeReadingPrompt.Input`); the engine never names a home. The model answers in JSON, and `HomeReading.Parse` reads it, cuts each line to 200 characters and each section to its cap, and refuses an answer with nothing in it.
- **Preview and corrections** (`ProfilePanel.Home.cs`): after the user picks a framing and presses "Move in...", the card shows "Reading her new life here…" with **Cancel**. Then it shows each section, one editable line per entry plus "Add a line…" under the cap, and the story.
  - Emptying a line removes it (`HomeReadingCorrections`).
  - **Save and move in** saves the corrected reading and moves her in. If the move is refused (her description changed, or the home is no longer available), the draft stays on screen with the reason.
  - **Read again** reads a new draft. **Cancel** drops the draft: nothing was saved, so she stays as she was.
  - If the reading fails, the card offers **Try again**, **Move in without the reading** (the phase 1 block only) and **Cancel**.
- **Storage:** the reading is part of the home's chapter (`HomeChapter.reading`) in her encrypted `home-<persona>.json`, so wipe and export already cover it. Moving back to her own world keeps it with the chapter as her past. Moving in again with the same framing reuses it without a new read ("Her move-in reading from before is kept…"); a different framing gets a new reading. A reading saved for another persona's description is refused.
- **In chat:** the reading's sections go into the "where you live" block, after the framing line and before the closing rule (`HomePrompt.Block(pack, framing, reading)`). The cabin's block with a full reading stays under 3600 characters. The story isn't in the block: it's a room memory (`room-home-<pack>-story`), recalled like any memory.
- **Privacy:**
  - The reading follows the chat provider (`PisaraReadingKeeper.HomeReadingProvider`), never the Pisara cloud service. In private mode or with the 18+ gate open it runs on the local model only, and the request carries `BlockCloud`. The JUH-126 cloud exception covers only the Pisara character-sheet reading, not this one.
  - The request is built gate-closed (`IntimateBoundaries.PromptLine(false)`) and with `NoMemory`.
  - A reading read or corrected in private mode, or saved in a private session, is marked `keepsLocal`. Its lines then go only into the local route's block (`HomeNow.Append(prompt, localRoute)`, chosen as `ChatPanel.PersonaPromptFor` builds each request: chat, screen looks and game lines), and its story is a private memory (`room-home-<pack>-story-private`). The cloud route gets the phase 1 block without it.
- **Logs:** counts and flags only, for example `Home: move-in reading ready (framing moved-in, past 3, present 4, brought 2, ties 2, threads 1, story 412 characters, local only)`. Never her text.
- **Tests:** `HomeReadingTests` covers parsing, caps, corrections, the block, routing, storage, the story memory, the request and the privacy routing.

### The blind distinctness test

Moving every persona into the same home mustn't flatten them into one voice. `HomeDistinctnessTool` measures it:

```
Happi.exe --data-folder=<qa folder> -home-distinctness <plan.json>
```

- **The plan** (`DistinctnessPlan`) names the pack and framing, 2 to 6 synthetic personas (ids start with `qa-`, so it never writes over a real persona) and up to 20 prompts.
- **What it does:** each persona answers every prompt in a new conversation, in her own world. Then each gets the move-in reading and moves in with it, as **Save and move in** does. Then they answer the same prompts again.
- **The judge** (`DistinctnessJudge`) runs on the local model only (`BlockCloud`, a cloud provider is refused). For each reply it sees every persona's card (her description and how she talks) and guesses who wrote it. Names are hidden as `___` in the cards and replies, and the card order rotates with each question (`PersonaDistinctness`).
- **It passes** when the accuracy after the move is at most 15 points below the accuracy before. Chance is 1 in the number of personas.
- **Output:** `distinctness.txt` (the result, every blinded reply and the judge's guess) and each `reading-<id>.json` go next to the plan. Player.log gets step kinds, counts and the scores only. The exit code is 0 for a pass, 1 for a fail, and 4 without `--data-folder`.
- Use a fresh data folder for each run: a persona who already lives at the home is moved out first, but her old chapter and memories stay.

## Life in the home (JUH-279 phase 3)

The home acts on its own: seasons, polar night, weather such as a snowstorm, firewood running low, and small things she did at the home while the user was away. Every event, need and line is pack data (docs/PACKS.md, "Life in the home"); the engine only checks a fixed set of facts and names no home. Jussi's answers (2026-12-06): weather is shared by the house, firewood is a Home card button for now, phase 3 is text only with `effect` ids for later art, and there is a "Home needs" setting, on by default.

- **The logic** is plain C# in `Core/HomeLife.cs`: `HomeFacts` (season, daylight, part of the day), `HomeLife.Advance` (ends a finished event, rolls the day's events, drains the needs), `HomeLife.NowLines` (the "Now at home" lines and their Light trim), `HomeLife.PickAway`, and the shared state `HomeWorld` in an encrypted `homeworld-<pack>.json` (`HomeWorldStore`, in wipe and export).
- **The keeper** (`HomeKeeper`) checks once a minute (no work per frame), saves only when an event starts or ends or a need line shows, and rebuilds the block. It uses the pack's `coordinates` for the season and polar night; without them, the room's latitude setting. Player.log gets event and need ids and levels only, never a line.
- **The block:** the "Now at home:" line sits after her reading's lines and before the closing rule (`HomePrompt.Block(pack, framing, reading, nowLine)`). `HomeNow` keeps four blocks: shared and local, each with a Light form. A local context of 4096 tokens or less (the Light profile, JUH-291) gets the Light form, with the need line dropped first, then the daylight line.
- **Events:** at most one at a time, rolled once a day and seeded from the date, so a restart doesn't roll again. The gap runs from the event's real end, even when the app was closed then. Her memory of an event is written the first time she's there for it (docs/MEMORY.md).
- **Needs:** atmosphere only. The low line shows for 2 hours once a day, with a rule that she never asks the user to do anything. Time away counts for at most 3 days. With **Home needs** off (a toggle on the Home card, and in Settings → Her → How her life changes) the needs stand still and say nothing. The home saves the pause and restarts each need's clock when you switch needs back on. Paused time stays excluded across restarts.
- **The Home card:** while she lives at a home, each need with an action shows its button ("Chop firewood"). Pressing it fills the need and sends the action's `*User …*` line to her as an interaction line, so she reacts in chat. Then the Home needs toggle, then "Move back…".
- **Away:** when the user comes back after at least 4 hours, one of her open threads may turn out first, including the reading's "Going on here" threads, which become her world threads when she moves in. Otherwise she may have done one of the pack's away moments. While she lives at a home, her own world's away line comes through this way and its first scene stays out.
- **Privacy:** every line is the pack's text, so the block goes on both routes; a local-only reading still goes only into the local blocks. Event and away memories written in a private session are private. No event, need or away moment is adult.
- **Not yet:** the room's light still follows the user's latitude setting, not the pack's coordinates, so at the cabin the window can show daylight during the polar night when the user lives in the south. The `effect` ids wait for art.

### The cabin's draft

The cabin's words are Claude's draft for Jussi to edit: four season lines, polar night (kaamos) and midnight sun lines, seven events (snowstorm, northern lights, hard frost, first snow, spring thaw, ruska, summer thunderstorm), firewood, and twelve away moments, three per season.

## More places (JUH-279 phase 4, JUH-300)

The cabin room, the yard, the dressing room, the sauna and the kitchen are places in the cabin pack, linked by doors. Places and doors are pack data (docs/PACKS.md, "More places"). The engine names no home.

- **The cabin room** is the existing v2 room. Its `art` is `HerRoom/v2/room_shell`, the same path as `room.layout`, so the room view draws it as before: walking, the desktop door, the clock tint, the lighting and the activities.
- **The pictures** in `Resources/HerRoom/places/` are the approved shells: the winter yard, the dressing room, the sauna and the kitchen. Swapping a picture is a change to the place's `art` path. The sauna shell is portrait, so it keeps its shape in the wide room. The others are landscape and fill the room.
- **Walking outside (JUH-312).** Click the snow or use the arrow keys. The camera follows at the cabin character scale and stops at the map edges. The cabin steps and the red building door still use the same map positions. Clicking either outside entrance walks to it before opening it. The red door opens the dressing room, then its inside door opens the sauna. The yard draws four aligned 1152 × 864 tiles for each time of day. Lighting changes keep the camera and walk in place.
- **Sauna path.** A narrow strip of packed snow leads from the cabin steps to the red sauna's dressing-room door. The snow beneath the sauna remains walkable. The collision around the bend follows the visible bush.
- **Footprints (JUH-298).** Walking stamps alternating heel and toe depressions into one full-map snow texture. Their size and spacing are in world pixels. Prints are clipped to walkable snow and drawn into the same lit yard tiles before the drifting powder. They stay put as the camera moves, cross tile joins, and reset when you enter the yard again.
- **Yard lighting (JUH-314).** The four aligned sets of tiles blend using the cabin's solar clock. Dawn is keyed at sunrise and dusk at sunset. Each fade lasts up to 90 minutes and shortens automatically on very short days and nights. Player and companion sprites take the outdoor light and have soft contact shadows that respond to the sun. The dressing room, sauna and kitchen use the existing indoor tint.
- **Yard motion (JUH-314).** One local wind state drives the blowing snow, spruce branches and outdoor wind loop. The open channel moves beside the dock. Map masks register water, ice, loose powder and vegetation across the yard tiles. The vegetation map sets branch flexibility, phase, foliage type and loose snow for the conifers, birch crowns and bushes. Birch branches flutter independently along the trunks, with the smaller forks responding more strongly to gusts. Shrub crowns flex together in a gust, while individual groups flutter above a fixed base. Only the strongest gusts bend the entire spruce crown. The Lapland cabin's active snowstorm raises the shared wind strength. Foliage uses smoothly varying branch weights and filtered sampling to keep fine twigs and leaf texture legible as the plates move. At night the sharpness pass also takes fine detail from the registered daylight texture while keeping the night light and color.
- **Windblown snow.** Long, nearly continuous ribbons skim the exposed ice and thin out at the fixed waterline. The yard gets shorter wisps with gaps behind the buildings and treeline. The low drifts in clearings shed ribbons from their crests during stronger gusts. Snow lifts from moving spruce, birch and shrub tips, then follows the shared wind and falls. The powder stays close to bushes and lingers longer beside the conifers. Fine blue-white grains remain visible at night. Powder moves across both slopes of the cabin and sauna roofs, with the chimneys held out, and breaks into fine grains past the downwind eaves. Sunlit crystals glint and shadowed snow carries softer contrast. Use `--room-scene=yard-powder` with the isolated screenshot setup to capture the shore, clearing and spruces in a breeze and a gust.
- **Weather preview.** Launch a Windows build with `--ribbon-ui --data-folder=<qa-folder> --yard-weather-preview`, open Her Room and walk through the cabin door. In the yard, drag the time slider through sunrise and sunset, or press **Live time** to return to the real solar clock. Toggle **Gust** near the dock to check that the water moves, the ice stays anchored, and the powder crosses the tile seams. Walk toward the grove to check the spruce tips and the bird positions.
- **Yard capture.** On Windows, use `--ribbon-ui --data-folder=<qa-folder> --room-shots=<output-folder> --room-scene=yard-weather` for a fixed-camera sequence. It enters through the cabin door, walks to the dock approach, saves still images with and without detail recovery, then captures the water, snow, and spruce in a normal breeze and a strong gust.
- **Sauna path capture.** Use `--room-scene=yard-path` with the same QA flags to capture the path from the yard and verify that walking up to the dressing-room door opens it.
- **The sauna and the 18+ gate.** The picture in the pack is the approved sauna. `adultArt` is empty, so that picture stays up with the gate closed and with the gate open. A nude picture can be named in `adultArt` and is then used only while the gate is open (`IntimateExpressions.Active`, the gate `AvatarInteractionDefinition.Adult` requires). That file is local only and is not in this repository.
- **Doors.** A left click on the closed door in the entry (up and to the right, above the floor) steps out into the yard. The porch steps at the bottom of the yard come back to the cabin. The grey door on the red building opens the dressing room. In the dressing room, the blue-grey door on the left wall returns to the yard, and the wooden door in the bottom wall opens the sauna. The sauna's door on the top wall returns to the dressing room. The closed door at the lower left of the shell opens the kitchen, and the door on the kitchen's right wall comes back. The clickable spot is the pack's, so a click on the floor still walks.
- **She and the user.** Opening the room starts both in the cabin room. Stepping through a door moves the user and switches the picture. She stays, so the yard can be empty while she keeps her routine in the room. She is drawn only in the place she is in. Coming back puts him on the free tile nearest the door. Closing the room returns both to the cabin room for the next open. The visit is not saved.
- **Logs:** the place id and the door id only, for example `Her room: place yard (door cabin-door).`
- **Tests:** `HomePlacesTests` covers the pack's places and doors, a refused door, adding a place as data, the two of them in different places, arriving on a free tile by the door, the adult picture (used only with the gate open, and missing on the cabin), and the yard's four pictures against the solar clock.

## Sound

Her Room sets `main-room` ambience while it is open and clears it on close. The room tone fades over 2 s. The fire crackle follows the hearth (winter evenings and nights, or a click), and the cabin's active weather event adds rain, wind, drips or a frost crack. The door glyph plays a door sound when it starts to open or close. Place assets, the 2 s crossfade, random one-shots and the mixer groups are described in [AUDIO.md](AUDIO.md).

With the places of JUH-300, walking out to the yard switches the ambience to `yard`: the room fades out and the yard's winter wind fades in over the same 2 s, and the room fades back in when he steps inside. The kitchen, the sauna and the dressing room are places too, but their assets are still empty, so those rooms are silent. The door that leads between places keeps the door glyph's own sound only; it does not play a yard door sound.

The yard birds have fixed origins in the western and eastern groves. Ice booms come from the lake. The listener is the walking player: their map position changes the pan and distance attenuation of these sounds even while a call is playing. The stereo wind bed swells with the same gusts as the visible powder.
