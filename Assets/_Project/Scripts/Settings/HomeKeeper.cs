using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AICompanion.AI;
using AICompanion.Core;
using AICompanion.Memory;
using AICompanion.UI;
using UnityEngine;

namespace AICompanion.Settings
{
    /// <summary>
    /// JUH-279 phase 1: where the selected persona lives. Finds the installed home packs at start
    /// (<see cref="HomePacks.LoadAll"/>), loads her home choice on a persona switch (<see cref="HomeStore"/>),
    /// publishes the "where you live" block for chat (<see cref="HomeNow"/>), and moves her in or out on the
    /// user's word, writing her move-in memory through the room-memories path (<see cref="RoomMemories.RecordHome"/>).
    /// Thin: the rules are in Core. Logs carry ids and counts only, never prompt or memory text.
    /// </summary>
    public sealed class HomeKeeper : MonoBehaviour, ICompanionStartOver
    {
        public const string PacksFolderName = "Packs";

        readonly List<HomePack> _packs = new List<HomePack>();
        SettingsPanel _settings;
        HomeState _state = new HomeState();
        string _personaId;
        string _path;
        bool _loaded;
        bool _packsLoaded;

        // JUH-279 phase 3: the house's shared life (weather, needs), for the pack she lives at.
        HomeWorld _world;
        string _worldPath;
        int _lastMinute = -1;
        bool _lastNeedsOn;

        /// <summary>
        /// QA only (<c>-home-check</c>'s <c>clock</c> step, behind <see cref="QaGuard"/>): the local time life in the home
        /// runs on. Null is the real clock.
        /// </summary>
        public static DateTime? ClockOverride;

        static DateTime LocalNow => ClockOverride ?? DateTime.Now;
        static DateTime UtcNow => ClockOverride.HasValue ? ClockOverride.Value.ToUniversalTime() : DateTime.UtcNow;

        /// <summary>The installed packs that passed their checks, owned or not.</summary>
        public IReadOnlyList<HomePack> Packs
        {
            get
            {
                EnsurePacks();
                return _packs;
            }
        }

        public HomeState State => _state;
        public bool IsLoaded => _loaded;

        /// <summary>The home she lives at, when it is installed and owned; null in her own world.</summary>
        public HomePack Current
        {
            get
            {
                if (!_state.LivesAtHome)
                    return null;
                var pack = Find(_state.packId);
                return pack != null && PackOwnershipNow.Owns(pack.Id) ? pack : null;
            }
        }

        public HomePack Find(string packId)
        {
            EnsurePacks();
            foreach (var pack in _packs)
            {
                if (pack.Id == packId)
                    return pack;
            }

            return null;
        }

        public static string PacksRoot()
        {
            return Path.Combine(Application.streamingAssetsPath, PacksFolderName);
        }

        void EnsurePacks()
        {
            if (_packsLoaded)
                return;
            _packsLoaded = true;
            _packs.Clear();
            var loads = HomePacks.LoadAll(PacksRoot(), ResourceExists);
            var refused = 0;
            foreach (var load in loads)
            {
                if (load.Ok)
                {
                    _packs.Add(load.Pack);
                    continue;
                }

                refused++;
                // The problems name fields and ids, never prompt or memory text.
                foreach (var problem in load.Problems)
                    Debug.LogWarning("Home: a pack was refused: " + problem);
            }

            Debug.Log("Home: packs " + _packs.Count + " found, " + refused + " refused.");
        }

        static bool ResourceExists(string path)
        {
            return Resources.Load(path) != null;
        }

        void Update()
        {
            var settings = CurrentSettings();
            if (settings == null)
                return;
            var persona = settings.PersonaId ?? string.Empty;
            if (!_loaded || !string.Equals(persona, _personaId, StringComparison.Ordinal))
                Load(persona);

            // Save a needs toggle promptly, even if the next minute tick is still far away.
            var minute = (int)(Time.unscaledTime / 60f);
            if (minute != _lastMinute || settings.HomeNeeds != _lastNeedsOn)
            {
                _lastMinute = minute;
                _lastNeedsOn = settings.HomeNeeds;
                Tick();
            }
        }

        /// <summary>
        /// JUH-279 phase 3: moves the house's life up to now (<see cref="HomeLife.Advance"/>), remembers an event she is
        /// there for, and publishes the block again. Public for the QA check's <c>clock</c> step.
        /// </summary>
        public void Tick()
        {
            var pack = Current;
            if (pack == null)
                return;
            EnsureWorld(pack);
            var change = HomeLife.Advance(_world, pack, Facts(pack), UtcNow, NeedsOn);
            if (change.Changed)
                SaveWorld();
            if (!string.IsNullOrEmpty(change.Ended))
                Debug.Log("Home: event " + change.Ended + " ended (pack " + pack.Id + ").");
            if (!string.IsNullOrEmpty(change.Started))
                Debug.Log("Home: event " + change.Started + " started (pack " + pack.Id + ").");
            RememberEvent(pack);
            Publish();
        }

        /// <summary>Her memory of the active event, the first time she is there for one (shared weather, her own memory).</summary>
        void RememberEvent(HomePack pack)
        {
            if (_world == null || _world.activeEvent.Length == 0)
                return;
            var e = HomeLife.Find(pack.Manifest.events, _world.activeEvent);
            var line = HomeLife.EventMemory(e, LocalNow);
            if (line.Length == 0)
                return;
            var result = RoomMemories.RecordHomeEvent(MemoryRuntime.Store, pack.Id, e.id, line, PrivateSession(), LocalNow);
            if (result.Change == RoomMemoryChange.Added)
                Debug.Log("Home: event " + e.id + " memory Added (room memories " + result.RoomTotal + (result.Private ? ", private" : string.Empty) + ").");
        }

        /// <summary>The facts for the home: the local time, and the pack's place on Earth or the room's latitude setting.</summary>
        HomeFacts Facts(HomePack pack)
        {
            var now = LocalNow;
            double latitude, longitude;
            var coordinates = pack.Manifest.coordinates;
            if (coordinates != null && coordinates.Length == 2)
            {
                latitude = coordinates[0];
                longitude = coordinates[1];
            }
            else
            {
                var settings = CurrentSettings();
                var geo = RoomLatitude.Resolve(settings != null ? settings.RoomLatitudeMode : RoomLatitude.Automatic,
                    settings != null ? settings.RoomLatitude : (float)RoomLatitude.DefaultLatitude, out _);
                latitude = geo.Latitude;
                longitude = geo.Longitude;
            }

            return HomeFacts.For(now, latitude, longitude, TimeZoneInfo.Local.GetUtcOffset(now));
        }

        /// <summary>The "Home needs" setting (on by default).</summary>
        public bool NeedsOn
        {
            get
            {
                var settings = CurrentSettings();
                return settings == null || settings.HomeNeeds;
            }
        }

        /// <summary>The Home card's need buttons while she lives at a home and "Home needs" is on.</summary>
        public List<HomeNeed> NeedActions()
        {
            return NeedsOn ? HomeLife.Actions(Current) : new List<HomeNeed>();
        }

        /// <summary>
        /// JUH-279 phase 3: the user did a need's action ("Chop firewood"): the need is full again. Returns the event line
        /// to tell her in chat, or null when there's nothing to do.
        /// </summary>
        public string UseNeedAction(string needId)
        {
            var pack = Current;
            if (pack == null || !NeedsOn)
                return null;
            var need = HomeLife.FindNeed(pack.Manifest.needs, needId);
            if (need == null || need.action == null || string.IsNullOrWhiteSpace(need.action.line))
                return null;
            EnsureWorld(pack);
            HomeLife.Advance(_world, pack, Facts(pack), UtcNow, true);
            if (!HomeLife.Refill(_world, pack, needId, UtcNow))
                return null;
            SaveWorld();
            Publish();
            Debug.Log("Home: need " + needId + " refilled (pack " + pack.Id + ").");
            return need.action.line.Trim();
        }

        /// <summary>
        /// JUH-279 phase 3: one of her home threads (the reading's "Going on here") turned out while the user was away
        /// (<see cref="AwayEvent.ThreadId"/>). It leaves the home block and won't be seeded again. Other ids do nothing.
        /// </summary>
        public bool ThreadResolved(string personaId, string threadId)
        {
            var persona = personaId ?? string.Empty;
            if (!_loaded || !string.Equals(persona, _personaId, StringComparison.Ordinal))
                Load(persona);
            if (!_state.LivesAtHome)
                return false;
            var number = RoomMemories.HomeThreadNumber(threadId, _state.packId);
            var chapter = number > 0 ? _state.Chapter(_state.packId) : null;
            if (chapter == null || chapter.reading == null || !chapter.reading.ResolveThread(number))
                return false;
            Save();
            Publish();
            Debug.Log("Home: thread " + number + " turned out (pack " + _state.packId + ").");
            return true;
        }

        /// <summary>
        /// JUH-279 phase 3: a small thing she did at her home while the user was away, for the away path
        /// (<see cref="PisaraReadingKeeper"/>), when none of her threads turned out. Nothing when she lives in her own world.
        /// </summary>
        public AwayEvent AwayMoment(string personaId, MemoryStore store, DateTime nowUtc, bool privateSession)
        {
            var persona = personaId ?? string.Empty;
            if (!_loaded || !string.Equals(persona, _personaId, StringComparison.Ordinal))
                Load(persona);
            var pack = Current;
            if (pack == null || store == null)
                return new AwayEvent();
            EnsureWorld(pack);
            var moment = HomeLife.PickAway(pack, Facts(pack), _world.lastAway, UnityEngine.Random.value);
            if (moment == null)
                return new AwayEvent();
            _world.lastAway = moment.id;
            SaveWorld();
            var away = WorldMemory.HomeMoment(store, moment.text, nowUtc, privateSession);
            // The id only: the text is the pack's, but it is now her memory.
            Debug.Log("Home: away moment " + moment.id + " (pack " + pack.Id + (privateSession ? ", private" : string.Empty) + ").");
            return away;
        }

        /// <summary>The house's state for logs and the QA check: event and need ids and levels only.</summary>
        public string WorldLogLine => HomeLife.LogLine(_world);

        void EnsureWorld(HomePack pack)
        {
            if (_world != null && _world.packId == pack.Id)
                return;
            _worldPath = HomeWorldStore.FileFor(Folder(), pack.Id);
            _world = HomeWorldStore.Load(_worldPath, pack.Id);
        }

        void SaveWorld()
        {
            if (_world != null && !string.IsNullOrEmpty(_worldPath))
                HomeWorldStore.Save(_worldPath, _world);
        }

        void Load(string persona)
        {
            EnsurePacks();
            _personaId = persona;
            _path = HomeStore.FileFor(Folder(), persona);
            _state = HomeStore.Load(_path);
            _loaded = true;
            Publish();
            Debug.Log(_state.LivesAtHome
                ? "Home: she lives at " + _state.packId + " (framing " + _state.framing + ", chapters " + _state.chapters.Count
                    + (Current == null ? ", pack not installed or locked: her own world for now" : string.Empty) + ")."
                : "Home: she lives in her own world (chapters " + _state.chapters.Count + ").");
        }

        void Publish()
        {
            var pack = Current;
            if (pack == null)
            {
                HomeNow.Reset();
                return;
            }

            // JUH-279 phase 2: her move-in reading for this framing goes into the block. A local-only reading goes
            // only into the local route's block; every other route gets the block without it.
            var chapter = _state.Chapter(pack.Id);
            var reading = chapter != null && chapter.reading != null && chapter.reading.UsableFor(_state.framing) ? chapter.reading : null;
            var shared = reading != null && reading.keepsLocal ? null : reading;

            // JUH-279 phase 3: the "Now at home" line after the reading; the Light profile's is trimmed, the need first.
            EnsureWorld(pack);
            var facts = Facts(pack);
            var now = HomeLife.NowBlockLine(HomeLife.NowLines(pack, _world, facts, UtcNow, NeedsOn, false));
            var nowLight = HomeLife.NowBlockLine(HomeLife.NowLines(pack, _world, facts, UtcNow, NeedsOn, true));
            HomeNow.Set(
                HomePrompt.Block(pack, _state.framing, shared, now),
                HomePrompt.Block(pack, _state.framing, reading, now),
                HomePrompt.Block(pack, _state.framing, shared, nowLight),
                HomePrompt.Block(pack, _state.framing, reading, nowLight),
                pack.Id, _state.framing);
            HomeNow.SetActiveEvent(_world != null ? _world.activeEvent : string.Empty);
        }

        /// <summary>
        /// JUH-279 phase 2: the saved move-in reading for this home and framing, when moving in again can reuse it;
        /// null when a new reading is needed.
        /// </summary>
        public HomeReading SavedReading(string packId, string framing)
        {
            var chapter = _loaded ? _state.Chapter(packId) : null;
            return chapter != null && chapter.reading != null && chapter.reading.UsableFor(framing) ? chapter.reading : null;
        }

        /// <summary>True when a correction made now must keep the reading local (private mode or the 18+ gate open).</summary>
        public bool KeepsLocalNow => PrivateSession();

        /// <summary>
        /// JUH-279 phase 2: reads her new life at a home, for the user to preview and correct. Nothing is saved or
        /// moved: <see cref="MoveIn(string, string, HomeReading)"/> does that once the user accepts it, and dropping
        /// the draft leaves her as she was. The reading follows the chat provider, local only in private mode or
        /// with the 18+ gate open (<see cref="PisaraReadingKeeper.HomeReadingProvider"/>).
        /// </summary>
        public async Task<HomeReadResult> ReadDraftAsync(string packId, string framing, CancellationToken cancellation)
        {
            var pack = Find(packId);
            if (!_loaded || pack == null || !PackOwnershipNow.Owns(pack.Id))
                return new HomeReadResult { Failure = "This home isn't available." };
            var pisara = GetComponent<PisaraReadingKeeper>();
            if (pisara == null)
                return new HomeReadResult { Failure = HomeReader.NoModel };

            bool keepsLocal;
            string readBy;
            var provider = pisara.HomeReadingProvider(out keepsLocal, out readBy);
            var framingId = HomeFramings.IsKnown(framing) ? framing : HomeFramings.Default;
            Debug.Log("Home: move-in reading started (pack " + pack.Id + ", framing " + framingId + (keepsLocal ? ", local only" : string.Empty) + ").");
            var result = await HomeReader.ReadAsync(provider, pisara.NameFor(_personaId), pisara.Prompt, pisara.Sheet, pack,
                framingId, keepsLocal, cancellation);
            if (result.Ok)
                result.Reading.readBy = readBy;
            // Counts and flags only: the reading is her text, and the failure is the app's own line.
            Debug.Log(result.Ok
                ? "Home: move-in reading ready (" + HomeReading.LogLine(result.Reading) + ")."
                : "Home: move-in reading failed (" + result.Failure + ").");
            return result;
        }

        /// <summary>
        /// The user moves her in at <paramref name="packId"/> with <paramref name="framing"/>. Refused for a pack
        /// that isn't installed or isn't owned. Living at another home moves her out of it first.
        /// </summary>
        public HomeMove MoveIn(string packId, string framing)
        {
            return MoveIn(packId, framing, null);
        }

        /// <summary>
        /// JUH-279 phase 2: moves her in with the move-in reading the user accepted. The reading is saved in the home's
        /// chapter and its story becomes her first memory there. Without a reading, a saved one for the same framing
        /// is reused; otherwise she moves in with the phase 1 block only.
        /// </summary>
        public HomeMove MoveIn(string packId, string framing, HomeReading reading)
        {
            if (!_loaded)
                return default(HomeMove);
            var pack = Find(packId);
            if (pack == null || !PackOwnershipNow.Owns(pack.Id))
            {
                Debug.LogWarning("Home: moving in refused (pack " + packId + (pack == null ? " isn't installed" : " is locked") + ").");
                return default(HomeMove);
            }

            if (reading != null && !ReadingIsHers(reading))
            {
                // The persona changed while the preview was open: that draft is someone else's life.
                Debug.LogWarning("Home: moving in refused (the reading is for another persona's description).");
                return default(HomeMove);
            }

            if (_state.LivesAtHome && _state.packId != pack.Id)
                MoveOut();
            var move = _state.MoveIn(pack.Id, framing, DateTime.UtcNow);
            if (move.Kind == HomeMoveKind.None)
                return move;
            Remember(move, pack);
            if (reading != null && move.Chapter != null)
                KeepReading(move.Chapter, pack, reading);
            Save();
            Publish();
            return move;
        }

        /// <summary>The user moves her back to her own world. The home stays a chapter of her past.</summary>
        public HomeMove MoveOut()
        {
            if (!_loaded || !_state.LivesAtHome)
                return default(HomeMove);
            var pack = Find(_state.packId);
            var move = _state.MoveOut(DateTime.UtcNow);
            if (pack != null)
            {
                Remember(move, pack);
                // JUH-279 phase 3: the home's open threads close quietly.
                var closed = RoomMemories.ClearHomeThreads(MemoryRuntime.Store, pack.Id);
                if (closed > 0)
                    Debug.Log("Home: " + closed + " open home threads closed (pack " + pack.Id + ").");
            }
            Save();
            Publish();
            return move;
        }

        void Remember(HomeMove move, HomePack pack)
        {
            var line = HomeMemoryLine.For(move, pack);
            var privateSession = PrivateSession();
            var result = RoomMemories.RecordHome(MemoryRuntime.Store, pack.Id, line, privateSession, DateTime.Now);
            Debug.Log("Home: " + move.Kind + " (pack " + pack.Id + ", framing " + (move.Chapter != null ? move.Chapter.framing : string.Empty)
                + ", stays " + (move.Chapter != null ? move.Chapter.stays : 0) + "); memory " + result.Change
                + " (room memories " + result.RoomTotal + (result.Private ? ", private" : string.Empty) + ").");
        }

        /// <summary>True when the reading was read from the current persona's description (or carries no hash).</summary>
        bool ReadingIsHers(HomeReading reading)
        {
            if (string.IsNullOrEmpty(reading.personaHash))
                return true;
            var pisara = GetComponent<PisaraReadingKeeper>();
            return pisara == null || reading.personaHash == CharacterSheet.HashPrompt(pisara.Prompt);
        }

        void KeepReading(HomeChapter chapter, HomePack pack, HomeReading reading)
        {
            var kept = reading.Copy();
            kept.framing = chapter.framing;
            // A reading saved in a private session stays local, whatever it was read in.
            if (PrivateSession())
                kept.keepsLocal = true;
            chapter.reading = kept;
            var story = RoomMemories.RecordHomeStory(MemoryRuntime.Store, pack.Id, kept.story, kept.keepsLocal, DateTime.Now);
            // JUH-279 phase 3: "Going on here" becomes her open threads, which turn out while the user is away.
            // Threads that already turned out (a reading kept from before) aren't seeded again.
            var threads = RoomMemories.RecordHomeThreads(MemoryRuntime.Store, pack.Id, kept.OpenThreads(), kept.keepsLocal, DateTime.Now);
            Debug.Log("Home: move-in reading saved (" + HomeReading.LogLine(kept) + "); story memory " + story.Change
                + (story.Private ? ", private" : string.Empty) + "; threads " + threads + ".");
        }

        /// <summary>A move in a private session is a private memory, like every room moment (JUH-250 phase 5).</summary>
        bool PrivateSession()
        {
            var privacy = GetComponent<IPrivacyMode>();
            return IntimateExpressions.KeepsLocal(privacy != null && privacy.PrivateMode);
        }

        void Save()
        {
            if (!string.IsNullOrEmpty(_path))
                HomeStore.Save(_path, _state);
        }

        /// <summary>"Start over" (JUH-117): back to her own world with no chapters, saved now.</summary>
        public void StartOver()
        {
            if (!_loaded)
                return;
            _state = new HomeState();
            Save();
            Publish();
            Debug.Log("Home: start over, she lives in her own world.");
        }

        /// <summary>
        /// After a full wipe (the home files are already deleted): drop the loaded choice without saving it,
        /// so the next <see cref="Update"/> loads the persona fresh and an old home can't be written back.
        /// </summary>
        public void Forget()
        {
            _state = new HomeState();
            _personaId = null;
            _path = null;
            _loaded = false;
            _world = null;
            _worldPath = null;
            HomeNow.Reset();
        }

        void OnDisable()
        {
            HomeNow.Reset();
        }

        CompanionSettings CurrentSettings()
        {
            if (_settings == null)
                _settings = GetComponent<SettingsPanel>();
            return _settings != null ? _settings.CurrentSettings : null;
        }

        static string Folder()
        {
            return SettingsLocations.Folder(UserDataFolder.ApplicationData, UserDataFolder.PersistentDataPath);
        }
    }
}
