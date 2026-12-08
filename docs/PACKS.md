# Home packs (JUH-279)

A **home pack** is a place she can live with the user, such as the Lapland cabin. A pack is just data in a folder. The engine knows nothing about cabins, pirate ships or villages. It reads whatever packs it finds, and it refuses a broken pack with a message that says what to fix.

This page is for writing packs. Phase 1 (JUH-279) covers the home choice, the framing, the "where you live" prompt block and the move-in memory. Phase 3 adds life in the home. Phase 4 adds places and doors. NPCs and errands come in a later phase, and this format will grow with them.

## Where packs live

```
Assets/StreamingAssets/Packs/
  lapland-cabin/
    pack.json
```

- **The folder:** each pack is a folder under `Packs/`, holding `pack.json`. The folder name must be the pack's `id`.
- **When packs are read:** the app reads all packs once at start (`HomeKeeper`). Player.log says how many it found and refused, and why each refused pack was refused:

  ```
  Home: packs 1 found, 0 refused.
  Home: a pack was refused: pack.json: framing 'visiting' has no text
  ```

- **Later:** a Steam DLC will install its pack folder the same way.

## pack.json

The cabin, pack #1, is the reference: [`Assets/StreamingAssets/Packs/lapland-cabin/pack.json`](../Assets/StreamingAssets/Packs/lapland-cabin/pack.json).

| Field | What it is | Rules |
|---|---|---|
| `format` | The format version. | Must be `1`. |
| `id` | The pack's id. | Lowercase letters, digits and dashes, and the same as the folder name. Never change it once released, because her saved home and memories use it. |
| `name` | The pack's name on her profile card. | Required. |
| `version` | The pack's own version. | Looks like `1.0.0`. |
| `description` | The card text on her profile. | Required, at most 400 characters. |
| `home` | The home as a phrase after "at". | Required. `"the cabin in Lapland"` shows as "Living with you at the cabin in Lapland". |
| `where` | The "where you live" lines, in the second person. The chat prompt carries these. | At least one line. Each line at most 240 characters, and **90 words in all**, so the block fits the local model. |
| `places` | The home's places, each `{ "id", "name", "art", "adultArt", "dayPictures" }`. | At least one. Ids are unique and use the same characters as `id`. `art` is a Resources path without the extension. Empty, or the same as `room.layout`, means this place is the pack's room (one place only). Any other path is that place's picture, and it must be in the build. `adultArt` is optional and empty by default: a second picture, used only while the 18+ gate is open. The room place cannot have one. A path that is set must be in the build. `dayPictures` is optional: `{ "dawn", "day", "dusk", "night" }`, all four or none. The room place cannot have them. |
| `doors` | Doors between places, each `{ "id", "from", "to", "fromSpot", "toSpot" }`. | Optional. Ids are unique. `from` and `to` are two different place ids. Each spot is `x, y, width, height` as fractions of that place's picture (x to the right, y down), inside the picture. See More places. |
| `rhythm` | The home's day, each `{ "from": "07:00", "to": "09:00", "text" }`. | Times are `HH:mm`, and a stretch may run past midnight. Checked now, read from phase 3 (life in the home). |
| `room` | Which room the home uses: `{ "layout", "catalog" }`, as Resources paths without the extension. | Both must exist in the build: the art ships in the base build, not in the pack folder (see Ownership). The cabin uses today's Her Room: `HerRoom/v2/room_shell` and `HerRoom/v2/room_catalog`. |
| `framings` | The three framings' words (see below). | All three, once each. |
| `pastMemory` | Her memory after she moves back to her own world. | Placeholders `{from}`, `{to}`, `{when}` and `{season}`. |
| `returnMemory` | Her memory when she moves in again. | Placeholders `{first}` and `{day}`. |
| `coordinates` | Optional `[latitude, longitude]` of the home (phase 3). | Latitude -90 to 90, longitude -180 to 180. It decides the season's hemisphere and polar night and day. Without it, the room's latitude setting. |
| `seasons` | Optional "Now at home" line per season: `{ "winter", "spring", "summer", "autumn" }`. | Each at most 240 characters. An empty one says nothing. |
| `daylight` | Optional lines for `{ "polarNight", "polarDay" }`. | Each at most 240 characters. Shown only on those days at the home's latitude. |
| `events` | Optional things that happen at the home on their own (see Life in the home). | Unique ids; known names; `chance` more than 0 and at most 1; `minHours` 1 or more and `maxHours` at least `minHours`; `gapDays` 0 or more; a `line`. |
| `needs` | Optional things the home slowly runs out of. | Unique ids; a `name`; `perDay` 0 to 1 per season; `low` between 0 and 1; a `lowLine`; an `action` with both `label` and `line`, or neither. |
| `away` | Optional small things she did at the home while the user was away. | Unique ids; known season names; a `text`. |

### The three framings

The user picks one framing before she moves in. **Moved in** is preselected. Every pack words all three in its own way, so a pirate ship can say "Joined your crew" where the cabin says "Moved in".

| `id` | Meaning |
|---|---|
| `moved-in` | She moved in with the user. Her own world is where she lived before. |
| `always` | She has always lived here. Her own world is part of her past. |
| `visiting` | She is staying for a while. Her own world is still her home. |

Each framing has these fields:

| Field | Where it shows | Example (cabin, moved in) |
|---|---|---|
| `label` | The picker's button. | "Moved in" |
| `description` | The line under the picker. | "She packs her things and moves in with you. Her own world becomes where she lived before." |
| `now` | Her present, in the prompt. | "You moved in with the user here, and this is your home now." |
| `past` | Her own world as her past, in the prompt. | "The places in your description are where you lived before you moved here: your past, which you remember and can talk about." |
| `memory` | Her move-in memory. Placeholder `{day}`. | "You moved in with the user at the cabin in Lapland on {day}." |

All five are required. If a framing has none of them, the message is `pack.json: framing 'visiting' has no text`. If one is missing, the message names it: `pack.json: framing 'moved-in' has no past`.

### Placeholders

Code fills these in. The model never writes a memory.

| Placeholder | Used in | Becomes |
|---|---|---|
| `{day}` | `framings[].memory`, `returnMemory` | The day of the move, e.g. "Dec 5". |
| `{first}` | `returnMemory` | The day she first moved in. |
| `{from}`, `{to}` | `pastMemory` | The day she first moved in, and the day she moved back. |
| `{when}` | `pastMemory` | "from Dec 5 to Jan 20", or "on Dec 6" when it was one day. Prefer it to `{from}`/`{to}`. |
| `{season}` | `pastMemory` | The season she moved in: winter, spring, summer or autumn. |

A placeholder a field doesn't know is refused, so a typo can't reach her memory: `pack.json: framing 'moved-in' memory uses {dya}, which isn't known; use {day}`. The `label`, `now` and `past` fields take no placeholders.

## How the app uses a pack

### The prompt block

While she lives at a home, code builds this block and puts it last in the chat prompt, after her description. It wins over her description's location without rewriting the description:

```
Where you live now:
<the where lines>
<framing now> <framing past>
<her move-in reading, when there is one: Your past: … Your life here: … What you brought with you: … Your old world: … Going on here: …>
This is true now, even where your description says you live somewhere else.
```

- **Size:** the cabin's block is about 100 to 115 words, depending on the framing: 127 to 138 tokens on the local 12B, measured in the JUH-279 player check (see docs/HER_ROOM.md).
- **Routes:** it goes on both routes, local and cloud. It carries no private text: a move-in reading made in private mode goes only into the local route's block.
- **The move-in reading (phase 2):** when she moves in, a reading rewrites her world for the home (docs/HER_ROOM.md). Its request uses only the pack's words: `name`, the `where` lines, the rhythm, and the chosen framing's `label` and `description`. A pack needs no extra fields for it, so write those lines as the place she will live in, not as instructions.
- **Her own world's lines:** the "Her own world" first-scene and away lines stay out while she lives at a home.

### Memories

- **One per home:** each persona gets one memory per home, written through the room-memories path (`room-home-<id>`).
  - Moving in writes the `framings[].memory` line.
  - Moving back rewrites it with `pastMemory`.
  - Moving in again rewrites it with `returnMemory`, so the chapter continues instead of starting over.
- **Privacy:** a move made in private mode is a private memory. It stays private and never reaches a cloud request, as with the room memories in JUH-250 phase 5.

### Shared house, separate lives

- **Shared:** the house is shared between personas: its layout, the furniture and the season.
- **Per persona:** her home choice, chapters, memories and gifts are hers alone, in her encrypted `home-<persona>.json` and her own memory file. Personas never know about each other.

### Ownership

`IPackOwnership` decides whether the user owns a pack.

- **Phase 1:** every installed pack is owned (`AllPacksOwned`).
- **Locked packs:** Steam's DLC check and the demo (JUH-285) plug in through `PackOwnershipNow.Set`. A locked pack still shows on her profile, with "Locked: get the full game to move in." It's never hidden.
- **She can't live in a locked pack:** if she already lives at one, she is in her own world until it's owned again. Her saved choice is kept.
- **Art ships in the base build:** `room` points at Resources paths, which are built into the app. A pack folder carries only `pack.json`, never its own art. So every pack's art ships in the base build, and ownership only unlocks it. This is the usual Steam setup: the content is in the base depot, and the DLC unlocks it. A pack whose art isn't in the build is refused ("room catalog '...' wasn't found"). Loading art from a pack folder would be a new feature, and later phases mustn't assume it.

## Life in the home (phase 3)

All of this is optional: a pack without these fields works as in phases 1 and 2. Every line is the pack's text; code only checks a fixed set of facts, so a pack can't run code or ask for anything else.

**The facts code knows** (`HomeFacts`): the season (from the date and the hemisphere), the daylight (`normal`, `polarNight` or `polarDay`, from the same sunrise and sunset the room's light uses), and the part of the day (`night` 22–6, `morning` 6–10, `day` 10–18, `evening` 18–22).

```json
"events": [
  { "id": "northern-lights", "seasons": ["autumn", "winter"], "partOfDay": ["night", "evening"], "daylight": [],
    "chance": 0.25, "minHours": 2, "maxHours": 4, "gapDays": 1,
    "line": "The northern lights are out over the lake.",
    "memory": "You watched the northern lights with the user on {day}.", "effect": "" }
],
"needs": [
  { "id": "firewood", "name": "firewood", "perDay": { "winter": 0.15, "spring": 0.08, "summer": 0, "autumn": 0.1 }, "low": 0.3,
    "lowLine": "The woodpile by the door is getting small.",
    "action": { "label": "Chop firewood", "line": "*User chops a fresh stack of firewood and piles it by the door.*" } }
],
"away": [ { "id": "bird-feeder", "seasons": ["winter"], "text": "You filled the bird feeder and watched the bullfinches." } ]
```

- **Events:** each event rolls once per local day, the first time its conditions hold that day. An empty list means "any". The roll is seeded from the pack id, the event id and the date, so a restart doesn't roll again. At most one event is active at a time. It lasts `minHours` to `maxHours`, then can't start again for `gapDays`. `memory` (placeholder `{day}`, written "Dec 21") is her memory of it, the first time she is there for it. `effect` is an id for later art (a window overlay); phase 3 is text only and ignores it.
- **Needs are atmosphere, never nagging.** A need drains by season, and time away counts for at most 3 days. Below `low`, its `lowLine` goes into the block for 2 hours once a day, with a rule that she mentions it only if it fits and never asks the user to do anything. Nothing else ever happens: no penalty, no mood change. The `action` is a button on the Home card; pressing it fills the need and sends its `line` to her as an interaction line, so write it as `*User …*`. The "Home needs" setting (on by default) turns needs off: they stand still and say nothing.
- **Away moments:** when the user comes back after at least 4 hours and none of her open threads turns out, she may have done one of the `away` moments that fits the season, never the same one twice running.
- **Shared house:** the events, needs and last away moment belong to the house, shared by every persona who lives there, in one encrypted `homeworld-<pack id>.json`. Her memories of them are hers alone.
- **The block:** a "Now at home:" line after her reading's lines and before the closing rule: the season, the polar night or day line, the active event, and the need line while it shows. Under the Light local profile (a 4096-token local context) the need line is dropped first, then the daylight line, so at most two lines stay.

## More places (phase 4)

A home can have more than one place, linked by doors. The cabin is the reference: its main room is today's Her Room, and it also has a yard, a dressing room, a sauna and a kitchen.

```json
"places": [
  { "id": "main-room", "name": "the cabin's main room", "art": "HerRoom/v2/room_shell" },
  { "id": "yard", "name": "the yard", "art": "HerRoom/places/yard_day",
    "dayPictures": { "dawn": "HerRoom/places/yard_dawn", "day": "HerRoom/places/yard_day",
      "dusk": "HerRoom/places/yard_dusk", "night": "HerRoom/places/yard_night" } },
  { "id": "sauna", "name": "the sauna", "art": "HerRoom/places/sauna" },
  { "id": "kitchen", "name": "the kitchen", "art": "HerRoom/places/kitchen" },
  { "id": "dressing-room", "name": "the dressing room", "art": "HerRoom/places/dressing-room" }
],
"doors": [
  { "id": "cabin-door", "from": "main-room", "to": "yard",
    "fromSpot": [0.780, 0.072, 0.074, 0.168], "toSpot": [0.549, 0.826, 0.035, 0.037] },
  { "id": "dressing-door", "from": "yard", "to": "dressing-room",
    "fromSpot": [0.220, 0.597, 0.026, 0.065], "toSpot": [0.052, 0.315, 0.083, 0.285] },
  { "id": "sauna-door", "from": "dressing-room", "to": "sauna",
    "fromSpot": [0.450, 0.831, 0.177, 0.123], "toSpot": [0.458, 0.023, 0.273, 0.134] },
  { "id": "kitchen-door", "from": "main-room", "to": "kitchen",
    "fromSpot": [0.058, 0.789, 0.023, 0.107], "toSpot": [0.868, 0.617, 0.083, 0.283] }
]
```

- **The room place** is the one whose `art` is empty or equal to `room.layout`. The existing room draws it: walking, the desktop door, the clock tint, the lighting and the activities. Only one place can be the room.
- **Any other place** is its picture. The yard, the dressing room, the sauna and the kitchen use their approved shells (`Resources/HerRoom/places/`). Replacing a picture is a change to that place's `art` path (and the door spots, if the doors moved). The picture still has to be in the build: a pack folder carries only `pack.json`. A portrait picture, such as the sauna, keeps its shape inside the wide room. Landscape pictures stay stretched to the room.
- **The sauna's adult picture.** `adultArt` is optional and the cabin leaves it empty. While the 18+ gate is closed, and while the path is empty, the place shows `art`, the approved sauna. While the gate is open (`IntimateExpressions.Active`, the same gate `AvatarInteractionDefinition.Adult` requires) and `adultArt` names a picture, that picture is shown instead. It is local only. The nude picture is not in this repository: add the file on your own PC and set the path there. A path that is set and missing is refused, the same as `art`. The room place cannot have an `adultArt`.
- **A door** works from either side. `fromSpot` is the clickable rectangle in the `from` place, and `toSpot` is the one in the `to` place. In the cabin room one spot sits on the closed door in the entry, up and to the right, and the other on the closed door at the lower left. Both are above or on the door itself, so a click on the floor still walks.
- **Who is where.** Opening the room starts both of them in the room place. A left click on a door moves the user and switches the picture. She stays where she is, so he can be in the yard while she is in the room. She is drawn only in her own place. Closing the room puts both back in the room place; the visit is not saved.
- **The picture** uses the room's clock tint, unless the place names `dayPictures`. Those four pictures already include dawn, day, dusk and night, so the yard is drawn at full colour and the clock does not tint it again. The part of the day is the cabin's solar clock: dawn is the 1.5 hours either side of sunrise, dusk the 1.5 hours either side of sunset, day is the stretch between, and the rest is night. Polar day is the day picture. Polar night is the night picture. The dressing room, the sauna and the kitchen have one picture each, so they still take the clock tint. The lamp, the sun and the activities stay with the room, and they are as they were when he comes back.

A pack with no `doors`, and places that have no `art`, still loads. That is a phase 1 pack.

## Checklist for a new pack

1. Copy `Packs/lapland-cabin/` to a new folder and rename the folder to your pack's id.
2. Set `id` to the same id, and change `name`, `version`, `description` and `home`.
3. Write `where` in the second person, about the user's home. Count the words: 90 at most.
4. Word all three framings, including their memory lines.
5. Point `room` at the room your pack uses.
6. Start the app and read Player.log. "packs N found, 0 refused" means it loaded. A refused pack has a `pack.json: ...` line that says what to fix.
7. Optional (phase 3): add `coordinates`, the `seasons` and `daylight` lines, `events`, `needs` and `away` moments. Write every line in the second person, as the home now, and the need's action line as `*User …*`.
8. Optional (phase 4): add `places` and `doors`. One place uses the room picture. Every other place has an `art` path that is already in the build. Each door names two places and a spot in each.
9. To check a pack without starting the app, run the EditMode test `HomePackTests.Cabin_IsPackOne_AndPassesItsChecks_WithItsRoomFound` with your folder in place of the cabin's.
