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
            var localBlock = HomePrompt.Block(pack, _state.framing, reading);
            var block = reading != null && reading.keepsLocal ? HomePrompt.Block(pack, _state.framing) : localBlock;
            HomeNow.Set(block, localBlock, pack.Id, _state.framing);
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
            if (reading != null && reading.HasText && move.Chapter != null)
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
                Remember(move, pack);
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
            Debug.Log("Home: move-in reading saved (" + HomeReading.LogLine(kept) + "); story memory " + story.Change
                + (story.Private ? ", private" : string.Empty) + ".");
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
