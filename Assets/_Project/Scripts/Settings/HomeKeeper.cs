using System;
using System.Collections.Generic;
using System.IO;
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

            HomeNow.Set(HomePrompt.Block(pack, _state.framing), pack.Id, _state.framing);
        }

        /// <summary>
        /// The user moves her in at <paramref name="packId"/> with <paramref name="framing"/>. Refused for a pack
        /// that isn't installed or isn't owned. Living at another home moves her out of it first.
        /// </summary>
        public HomeMove MoveIn(string packId, string framing)
        {
            if (!_loaded)
                return default(HomeMove);
            var pack = Find(packId);
            if (pack == null || !PackOwnershipNow.Owns(pack.Id))
            {
                Debug.LogWarning("Home: moving in refused (pack " + packId + (pack == null ? " isn't installed" : " is locked") + ").");
                return default(HomeMove);
            }

            if (_state.LivesAtHome && _state.packId != pack.Id)
                MoveOut();
            var move = _state.MoveIn(pack.Id, framing, DateTime.UtcNow);
            if (move.Kind == HomeMoveKind.None)
                return move;
            Remember(move, pack);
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
