# Home packs (JUH-279)

A **home pack** is a place she can live with the user, such as the Lapland cabin. A pack is just data in a folder. The engine knows nothing about cabins, pirate ships or villages. It reads whatever packs it finds, and it refuses a broken pack with a message that says what to fix.

This page is for writing packs. Phase 1 (JUH-279) covers the home choice, the framing, the "where you live" prompt block and the move-in memory. Events, extra places, NPCs and errands come in later phases, and this format will grow with them.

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
| `places` | The home's places, each `{ "id", "name" }`. | At least one. Ids are unique and use the same characters as `id`. Phase 1 has one place: the room. |
| `rhythm` | The home's day, each `{ "from": "07:00", "to": "09:00", "text" }`. | Times are `HH:mm`, and a stretch may run past midnight. Checked now, read from phase 3 (life in the home). |
| `room` | Which room the home uses: `{ "layout", "catalog" }`, as Resources paths without the extension. | Both must exist in the build: the art ships in the base build, not in the pack folder (see Ownership). The cabin uses today's Her Room: `HerRoom/v2/room_shell` and `HerRoom/v2/room_catalog`. |
| `framings` | The three framings' words (see below). | All three, once each. |
| `pastMemory` | Her memory after she moves back to her own world. | Placeholders `{from}`, `{to}`, `{when}` and `{season}`. |
| `returnMemory` | Her memory when she moves in again. | Placeholders `{first}` and `{day}`. |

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

## Checklist for a new pack

1. Copy `Packs/lapland-cabin/` to a new folder and rename the folder to your pack's id.
2. Set `id` to the same id, and change `name`, `version`, `description` and `home`.
3. Write `where` in the second person, about the user's home. Count the words: 90 at most.
4. Word all three framings, including their memory lines.
5. Point `room` at the room your pack uses.
6. Start the app and read Player.log. "packs N found, 0 refused" means it loaded. A refused pack has a `pack.json: ...` line that says what to fix.
7. To check a pack without starting the app, run the EditMode test `HomePackTests.Cabin_IsPackOne_AndPassesItsChecks_WithItsRoomFound` with your folder in place of the cabin's.
