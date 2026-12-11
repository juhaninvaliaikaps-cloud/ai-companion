# Background audio

JUH-301 adds the background sound system. It is intentionally data-driven: sounds are dropped into place assets, not written into code.

## Places

`PlaceAmbience` is a ScriptableObject. One asset per place lives in `Assets/_Project/Resources/Ambience`:

- `main-room`
- `kitchen`
- `sauna`
- `yard`

Each asset holds looping layers (`clip`, volume, `nature`), conditional loops, and random one-shots (`clip`, min/max seconds, min/max volume, min/max pitch, `nature`, optional `condition`, `music`). Empty slots are skipped without errors. There are no placeholder sounds. The cabin recordings live in `Assets/_Project/Audio/Ambience/CabinMain`.

`CabinMain` (`main-room`) plays `cabin_room_tone_loop` all the time the room is open. Piano phrases and guitar strums are one-shots every 90-240 s at volume 0.5–0.8, with `music` set so the pitch stays 1. The fireplace crackle (one of the two loops, chosen each time the fire lights) and the summer rain (one of the four roof loops, chosen each time the storm starts) are conditional loops. A log settling is a fireplace one-shot. Snowstorm, thaw and hard frost are nature one-shots. The two door recordings play once on open and once on close. The kitchen and sauna assets stay empty.

`Yard` (`yard`, JUH-303) plays Jussi's winter recordings from `Assets/_Project/Audio/Ambience/Yard` the whole time the user is in the yard. The winter wind through the spruces is the always-on loop. A snowstorm adds one of the four storm loops, chosen again each time the storm starts. Winter birds (four tit and bullfinch takes), the waxwing trill (three takes) and the lake ice booms (two) are one-shots: birds every 40-120 s, the trill every 45-150 s, and an ice boom every 90-300 s, at volume 0.4–0.8 and pitch 0.9–1.1, all on the Nature group. The recordings have no day and night versions, so the same sounds play at every hour. The spring and autumn takes are not in the repository: the spring birds' return and the autumn birch wind are left for their own seasons. The four wind takes do not rotate; one place has one always-on wind layer, the same as the cabin room tone.

## Runtime

`AmbiencePlayback` is plain C# and owns the crossfade weights, the condition fades, and the one-shot clocks. It takes an injectable `IAmbienceRandom`, so tests are deterministic. On a place change the old layers fade out and the new ones fade in over **2 s**. A condition (the fire, a weather event) fades its own loop the same way, on top of the place fade. A due one-shot chooses a clip, a volume and a pitch from the ranges and schedules the next interval from that same entry. Music entries always play at pitch 1. Conditional one-shots keep a separate clock, so a log settling cannot delay the piano, and they are silent while their condition is off.

`AmbienceManager` is the thin scene component. It creates two fixed layer channels for the crossfade (always-on loops and conditional loops share those pre-created sources) and a pool of 8 one-shot voices, plus one door source. A one-shot is routed to Ambience or Nature from its own `nature` flag. Place changes may create or reassign sources; `Update` only reads pre-created sources and never allocates.

The fireplace state is the one Her Room already computes (lit on winter evenings and nights, or when the hearth is clicked). The manager is told that bool; it does not decide the fire. The weather id is the pack event `HomeNow` already publishes (`snowstorm`, `thaw`, `hard-frost`, `thunderstorm`); ambience only listens. The conditions only sound in the places whose assets name them, so the fire is heard in the cabin room and a snowstorm is heard in both the cabin room and the yard. The door sound plays when the door glyph actually starts opening or closing, on the Ambience group. A door between places does not play a door sound yet: the yard has no door recording.

`AmbienceManager.SetPlaceOn(host, id)` creates the component on first use. `HerRoomView.Open` sets `main-room`, and `Close` clears it. `HerRoomView.Arrive` (JUH-300 places) sets the ambience to `HomeAmbience.For(visit)`, which is the user's place, or `main-room` when there is no visit. Walking out to the yard therefore fades the cabin out and the yard in over 2 s, and coming back does the reverse. The kitchen, the sauna and the dressing room have empty assets, so they are silent.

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

`AmbiencePlaybackTests` covers the 2 s crossfade, condition fades, music that never pitch-shifts, one-shots that wait for their condition, the one-shot interval/range, missing clips, and the mixer's five groups plus exposed volume parameters. `YardAmbienceTests` covers the yard asset (one wind loop, the four snowstorm loops, the nine winter one-shots and their ranges), that every place asset's id is one the cabin pack names, and that the ambience follows the visit's place and falls back to the cabin room.

## Hand check

Open Her Room and listen for the room tone fading in over 2 s, and fading out over 2 s on close. In winter after 17:00 or before 06:00 the fire crackle should be there too; click the fireplace to put it out and the crackle fades. A thunderstorm, snowstorm, thaw or hard frost in the cabin pack plays its sound while that event is active. Piano or guitar may appear after a minute and a half, never sped up or slowed down. The door plays once as the room opens and once as it closes. Click the door in the entry to step out to the yard: the cabin should fade out and the winter wind fade in over 2 s, with birds, a waxwing or an ice boom now and then, and the snowstorm wind while a snowstorm is active. Step back in and the cabin comes back over 2 s.

## Yard footsteps

The Lapland yard plays individual boot crunches from Jussi’s two snow recordings. One short take plays exactly as the yard character reaches a planted walk frame. Actual distance advanced drives both the frames and the sound, so standing still, facing a blocked spot and arriving at a doorway do not invent extra steps. The clips play quietly on Ambience at a gain of 0.36 and use the listener-centered position of the player. Sparkle and powder have no effect on the cadence.

For the isolated Windows route check, use `--room-scene=yard-route` and `--room-shots=<folder>` with `--ribbon-ui` and a separate `--data-folder`. It walks to the sauna, returns outside and reaches the dock. It saves the local game mix as `yard-route.wav` and cues the authored bird and ice emitters at fixed route points so their direction can be checked without waiting for the normal random schedule.
