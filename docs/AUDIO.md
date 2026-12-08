# Background audio

JUH-301 adds the background sound system. It is intentionally data-driven: sounds are dropped into place assets, not written into code.

## Places

`PlaceAmbience` is a ScriptableObject. One asset per place lives in `Assets/_Project/Resources/Ambience`:

- `cabin_main`
- `kitchen`
- `sauna`
- `yard`

Each asset holds looping layers (`clip`, volume, `nature`) and random one-shots (`clip`, min/max seconds, min/max volume, min/max pitch, `nature`). Empty slots are skipped without errors. There are no placeholder sounds in the repository.

## Runtime

`AmbiencePlayback` is plain C# and owns the crossfade weights and the one-shot clock. It takes an injectable `IAmbienceRandom`, so tests are deterministic. On a place change the old layers fade out and the new ones fade in over **2 s**. A due one-shot chooses a clip, a volume and a pitch from the ranges and schedules the next interval.

`AmbienceManager` is the thin scene component. It creates two fixed layer channels for the crossfade and one source each for Ambience and Nature one-shots. Place changes may create or reassign sources; `Update` only reads pre-created sources and never allocates.

`AmbienceManager.SetPlaceOn(host, id)` creates the component on first use. `HerRoomView.Open` sets `cabin_main`, and `Close` clears it. PR #293 (more places) can call the same method when its place switching lands; this branch does not change the place-switching code.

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

`AmbiencePlaybackTests` covers the 2 s crossfade, the one-shot interval/range, missing clips, and the mixer's five groups plus exposed volume parameters.

## Hand check

Open Her Room and listen for the cabin ambience; change place assets by dropping clips in and play again. The current main branch has no kitchen/sauna/yard switching yet, so those assets are ready but unused until the places PR lands.
