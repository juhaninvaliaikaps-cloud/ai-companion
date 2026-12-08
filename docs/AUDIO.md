# Background audio

JUH-301 adds the background sound system. It is intentionally data-driven: sounds are dropped into place assets, not written into code.

## Places

`PlaceAmbience` is a ScriptableObject. One asset per place lives in `Assets/_Project/Resources/Ambience`:

- `main-room`
- `kitchen`
- `sauna`
- `yard`

Each asset holds looping layers (`clip`, volume, `nature`), conditional loops, and random one-shots (`clip`, min/max seconds, min/max volume, min/max pitch, `nature`, optional `condition`, `music`). Empty slots are skipped without errors. There are no placeholder sounds. The cabin recordings live in `Assets/_Project/Audio/Ambience/CabinMain`.

`CabinMain` (`main-room`) plays `cabin_room_tone_loop` all the time the room is open. Piano phrases and guitar strums are one-shots every 90-240 s at volume 0.5–0.8, with `music` set so the pitch stays 1. The fireplace crackle (one of the two loops, chosen each time the fire lights) and the summer rain (one of the four roof loops, chosen each time the storm starts) are conditional loops. A log settling is a fireplace one-shot. Snowstorm, thaw and hard frost are nature one-shots. The two door recordings play once on open and once on close. The other place assets stay empty.

## Runtime

`AmbiencePlayback` is plain C# and owns the crossfade weights, the condition fades, and the one-shot clocks. It takes an injectable `IAmbienceRandom`, so tests are deterministic. On a place change the old layers fade out and the new ones fade in over **2 s**. A condition (the fire, a weather event) fades its own loop the same way, on top of the place fade. A due one-shot chooses a clip, a volume and a pitch from the ranges and schedules the next interval from that same entry. Music entries always play at pitch 1. Conditional one-shots keep a separate clock, so a log settling cannot delay the piano, and they are silent while their condition is off.

`AmbienceManager` is the thin scene component. It creates two fixed layer channels for the crossfade (always-on loops and conditional loops share those pre-created sources) and a pool of 8 one-shot voices, plus one door source. A one-shot is routed to Ambience or Nature from its own `nature` flag. Place changes may create or reassign sources; `Update` only reads pre-created sources and never allocates.

The fireplace state is the one Her Room already computes (lit on winter evenings and nights, or when the hearth is clicked). The manager is told that bool; it does not decide the fire. The weather id is the pack event `HomeNow` already publishes (`snowstorm`, `thaw`, `hard-frost`, `thunderstorm`); ambience only listens. Both are audible only while `main-room` is the current place, and they fade out when the condition ends or the room closes. The door sound plays when the door glyph actually starts opening or closing, on the Ambience group. This branch has no kitchen/sauna/yard switching. When that lands, the switch should call `AmbienceManager.PlayDoorOn` for the same one-shot.

`AmbienceManager.SetPlaceOn(host, id)` creates the component on first use. `HerRoomView.Open` sets `main-room`, and `Close` clears it. PR #293 (more places) can call the same method when its place switching lands; this branch does not change the place-switching code.

## Mixer

`Assets/_Project/Resources/Audio/MainMixer.mixer` has five groups:

- `Master`
- `Ambience`
- `Nature`
- `HappiVoice`
- `UI`

Exposed volume parameters: `MasterVolume`, `AmbienceVolume`, `NatureVolume`, `HappiVoiceVolume`, `UIVolume`.

`AudioRouting` loads the mixer once from `Resources/Audio/MainMixer` and finds the group by name. Routing is additive and quiet if the mixer is missing:

- `ReactionVoicePlayer` and `VoiceSpeaker` → `HappiVoice`
- `RibbonAudio` → `UI`
- ambience layers → `Ambience` or `Nature`
- one-shots → `Ambience` or `Nature`

## Tests

`AmbiencePlaybackTests` covers the 2 s crossfade, condition fades, music that never pitch-shifts, one-shots that wait for their condition, the one-shot interval/range, missing clips, and the mixer's five groups plus exposed volume parameters.

## Hand check

Open Her Room and listen for the room tone fading in over 2 s, and fading out over 2 s on close. In winter after 17:00 or before 06:00 the fire crackle should be there too; click the fireplace to put it out and the crackle fades. A thunderstorm, snowstorm, thaw or hard frost in the cabin pack plays its sound while that event is active. Piano or guitar may appear after a minute and a half, never sped up or slowed down. The door plays once as the room opens and once as it closes. The current branch has no kitchen/sauna/yard switching yet, so those assets are ready but unused until the places PR lands.
