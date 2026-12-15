# Tests

## What CI runs

- **EditMode tests** on every push to `main` and every pull request (`EditMode and PlayMode tests` check).
- The job authenticates Unity Personal and returns the seat when it ends. It is serialized through the `unity-personal-license` concurrency group because Personal has one seat.
- **Windows x64 player** (`.github/workflows/windows-player.yml`) runs on a push to `main` and from Actions → **Windows player** → **Run workflow**. It shares that licence queue, writes a StandaloneWindows64 player, and uploads the artifact `Happi-Windows-x64`. The script-compile job in `tests.yml` still does not write a player.
- The Unity editor image is pinned: `unityci/editor:ubuntu-6000.7.0f1-base-4.0.0`.

### Why EditMode only

PlayMode runs inside the same container and produced **no results file**:

```
cat: /github/workspace/artifacts/playmode-results.xml: No such file or directory
##[error]Test run failed with exit code 1
```

That made the check red while all 457 EditMode tests passed. PlayMode needs a display for the overlay and avatar scene, so it belongs on a machine with a desktop.

To try all modes in CI anyway, run the workflow manually:

1. Actions → **Tests** → **Run workflow**
2. `testMode`: `playmode` or `all`
3. If PlayMode still produces no `playmode-results.xml`, the container has no display; use the local command below instead.

## Running tests locally

Window capture is covered in [SCREEN_LOOK.md](SCREEN_LOOK.md). Encrypted local files are covered by `LocalStorageTests` and the Windows checklist in [LOCAL_STORAGE.md](LOCAL_STORAGE.md). EditMode tests do not grab a window. Before a batch test or a player build, copy `Assets/_Project/Settings/AvatarSelection.asset` and its `.meta` aside and copy them back afterward so a local avatar path is not rewritten.

EditMode:

```powershell
& "E:\Unity Editor\6000.7.0f1\Editor\Unity.exe" -batchmode -nographics `
  -projectPath "C:\path\to\ai-companion" `
  -runTests -testPlatform EditMode `
  -testResults "$env:TEMP\editmode.xml" `
  -logFile "$env:TEMP\editmode.log"
```

PlayMode:

```powershell
& "E:\Unity Editor\6000.7.0f1\Editor\Unity.exe" -batchmode -nographics `
  -projectPath "C:\path\to\ai-companion" `
  -runTests -testPlatform PlayMode `
  -testResults "$env:TEMP\playmode.xml" `
  -logFile "$env:TEMP\playmode.log"
```

The editor exits with code **2** when tests ran (that is not a failure). Read the XML:

```powershell
[xml]$x = Get-Content "$env:TEMP\editmode.xml"
$x.'test-run' | Select-Object total, passed, failed
```

### Known failure

`AICompanion.Tests.EditMode.SpeechToTextTests.NativeLoad_ListsEditorAndPlayerPluginFolders` fails on machines where the Whisper plugin folder layout differs from the test's Windows assumption. It is unrelated to feature work; ignore that one result.

## QA players: keep test data apart (`--data-folder`)

A QA or test-hook run (for example `--room-shots`, `--room-scene=...`, `-pisara-read`) must never read or write the real profile. Start the player with:

```powershell
& "E:\qa\x\build\Happi.exe" --data-folder=E:\qa\x\data -allowmulti --ribbon-ui --room-shots=E:\qa\x\shots
```

`--data-folder=<path>` (or `--data-folder <path>`) moves every per-user path into that folder (JUH-273):

- Roaming data, normally `%APPDATA%\ProjectLeia` (settings, chat history, mood, relationship, desire, innocence, memory, personas, secrets, portraits, video clips, Whisper models), goes to `<path>\ProjectLeia`.
- Unity's `persistentDataPath`, normally `%USERPROFILE%\AppData\LocalLow\AI Companion\Happi`, goes to `<path>\persistent`.
- PlayerPrefs (window size and zoom, chat open, mute, tray pause, room size and lighting, avatar yaw, clash history) go to `<path>\prefs.txt` instead of the registry.
- The startup migrations stand down: the save-folder copy, the registry prefs copy, and the Windows "start with Windows" Run entry are not touched.

The folder starts empty, so the app runs first-time setup unless you copy what the test needs (a `settings.json`, a persona, the Whisper model) into `<path>\ProjectLeia` first. Use synthetic data, never a copy of Jussi's chat history or memories. The log says `Data folder: --data-folder is set` near the top when the flag took effect. A flag with no path still isolates, into `%TEMP%\Happi-data-folder-missing`.

**QA tools refuse to run without it.** A QA tool is a command-line flag that drives the app and then quits: `-pisara-chat`, `-pisara-read`, and the Her Room scenes (`--room-scene=sit`, `invite`, `bed`, `gift`, `place`, `memory`). Each one calls `QaGuard.Require` first. Without `--data-folder` it logs `<tool>: refused, because it needs --data-folder=<folder> and never runs on the real profile.` and quits with exit code 4, before it reads its file or touches anything. The plain `--room-shots` lighting shots, without a scene, only save screenshots and still run. `QaGuardTests.SourceScan_EveryQaToolThatQuitsTheAppUsesTheGuard` fails on a new tool (a `…Flag = "-…"` constant plus `Application.Quit`) that skips the guard.

**`APPDATA=` does not isolate.** Mono's `Environment.GetFolderPath(SpecialFolder.ApplicationData)` asks the Windows shell and ignores the environment variable. QA runs started with `APPDATA=E:\qa\...` before JUH-273 read and wrote the real `C:\Users\<you>\AppData\Roaming\ProjectLeia` (JUH-250 found the keepers rewriting `settings.json`, `mood-<persona>.json`, `relationship-<persona>.json` and `chat-history-<persona>.json`).

Two things still use the product name: `Player.log` (pass `-logFile <path>` to move it) and Unity's own engine keys in `HKCU\Software\AI Companion\Happi`. The engine writes those itself on quit: `Screenmanager Window Position X/Y`, `Screenmanager Resolution (Window) Width/Height`, and the `unity.player_session*` and `unity_connect.*session_id` counters. Scripts cannot redirect them. A QA player built with the real `productName` changes them, which moves where the real app's window first opens. Either build the QA player with a different `productName`, or save the key first (`reg export "HKCU\Software\AI Companion\Happi" before.reg`) and import it again after the run.

Code rule: use `UserDataFolder.ApplicationData`, `UserDataFolder.PersistentDataPath` and `UserPrefs` (all in Core). `UserDataFolderTests.SourceScan_NoDirectProfileLookupsOutsideTheResolver` fails on a direct `Environment.GetFolderPath(SpecialFolder.ApplicationData)`, `Application.persistentDataPath` or `PlayerPrefs.` call anywhere else under `Assets/_Project/Scripts`.

Encoding rule (JUH-292): scripts are UTF-8 without a BOM. An editor that re-saves a file as Windows-1252 turns `…`, `×` or `⚙` into mojibake, and the UI shows the broken text. `SourceEncodingTests.EveryProjectScript_HoldsNoMojibake` fails on that pattern in any `.cs` file under `Assets/_Project` (Scripts, Tests and Editor), and names the file and line.

## Unity batch tips

- Never switch branches while a batch run is active; it corrupts `Temp` and can fail mid-build.
- A build that spends many minutes on `prepared` values is compiling shader variants. If the project has unresolved merge conflicts in `UniversalRenderPipelineAsset` or `GraphicsSettings`, variants explode (millions per pass). Resolve `git status` conflicts first.
- Delete `Library/ScriptAssemblies` when a build seems to run stale code, then rebuild.
