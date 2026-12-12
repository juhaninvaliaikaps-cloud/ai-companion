using System.Collections.Generic;
using AICompanion.Core;
using AICompanion.Settings.Presenters;

namespace AICompanion.Settings
{
    /// <summary>
    /// JUH-104 PR B: this panel is the host the presenters change settings through, so the
    /// old tabs, the new settings view and the radial wheel all apply and save the same way
    /// (<see cref="ApplyLive"/>, encrypted settings.json). Its own file, so the open PRs that
    /// edit SettingsPanel*.cs merge around it.
    /// </summary>
    public sealed partial class SettingsPanel : ISettingsHost, IPersonaHost
    {
        SettingsPresenter _settingsPresenter;
        bool? _pisaraKeySaved;
        PersonaPresenter _personaPresenter;
        ScreenLookPresenter _screenPresenter;
        MemoryPresenter _memoryPresenter;

        public SettingsPresenter Presenter
        {
            get
            {
                if (_settingsPresenter == null)
                    _settingsPresenter = new SettingsPresenter(this);
                return _settingsPresenter;
            }
        }

        public PersonaPresenter Personas
        {
            get
            {
                if (_personaPresenter == null)
                    _personaPresenter = new PersonaPresenter(this);
                return _personaPresenter;
            }
        }

        public ScreenLookPresenter ScreenLook
        {
            get
            {
                if (_screenPresenter == null)
                {
                    _screenPresenter = new ScreenLookPresenter(Presenter, () =>
                    {
                        var look = GetComponent<ScreenLookController>();
                        return look != null ? new ScreenLookControllerPort(look) : null;
                    });
                }

                return _screenPresenter;
            }
        }

        public MemoryPresenter Memories
        {
            get
            {
                if (_memoryPresenter == null)
                    _memoryPresenter = new MemoryPresenter(() => new MemoryStorePort());
                return _memoryPresenter;
            }
        }

        /// <summary>The ProjectLeia data folder (settings, history, personas, exports start here).</summary>
        public string DataFolder => Folder();

        /// <summary>True while the old settings panel is open.</summary>
        public bool IsOpen => IsViewOpen?.Invoke() == true;

        public int SettingsRevision { get; private set; }

        CompanionSettings ISettingsHost.Settings
        {
            get
            {
                if (!_started)
                    StartCompanion();
                return _settings;
            }
        }

        void ISettingsHost.ApplyAndSave()
        {
            ApplyLive();
        }

        void ISettingsHost.SetStatus(string message)
        {
            SetStatus(message);
        }

        string ISettingsHost.Status => _statusMessage ?? string.Empty;

        void ISettingsHost.RequestRefresh()
        {
            SettingsRevision++;
        }

        string ISettingsHost.ActiveModelText => ActiveModelText();

        IReadOnlyList<PersonaEntry> IPersonaHost.PersonaEntries => PersonaCatalog.LoadDefault(Folder()).Entries;

        string IPersonaHost.ActivePersonaId => _settings != null ? _settings.PersonaId ?? string.Empty : string.Empty;

        void IPersonaHost.UsePersona(string id)
        {
            UsePersona(id);
        }

        void IPersonaHost.UseSetupName()
        {
            ClearActivePersona();
        }

        /// <summary>Export for the new settings view: same checks and messages as the Privacy tab.</summary>
        public string ExportLocalData(string destination, bool zip)
        {
            var status = LocalDataPresenter.Export(Folder(), destination, zip, LocalDataPortal.ExportFolder, LocalDataPortal.ExportZip);
            SetStatus(status);
            return status;
        }

        /// <summary>Clear chat history for the new settings view (after its own confirm step).</summary>
        public void ClearChatHistoryConfirmed()
        {
            ConfirmClear();
        }

        /// <summary>"Start over with this persona" for the new settings view (after its own confirm step).</summary>
        public void StartOverConfirmed()
        {
            ConfirmStartOver();
        }

        /// <summary>The active persona's name for the Start over button and its question.</summary>
        public string StartOverName
        {
            get { return (EffectiveSettings ?? _settings)?.CompanionName ?? string.Empty; }
        }

        /// <summary>Wipe all local data for the new settings view (after its own confirm step).</summary>
        public void WipeAllConfirmed()
        {
            ConfirmWipe();
        }

        // ---- JUH-104 PR E: the new settings view reaches the same actions as the old tabs ----

        /// <summary>The status line text.</summary>
        public string StatusMessage => _statusMessage ?? string.Empty;

        public void SetStatusMessage(string message)
        {
            SetStatus(message);
        }

        /// <summary>Same as "Save key" on the AI tab: the key goes to the secret store, never settings.json.</summary>
        public void SaveApiKey(string key)
        {
            var trimmed = (key ?? string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                SetStatus("Enter a key to save. A saved key stays masked.");
                return;
            }

            try
            {
                AICompanion.AI.ApiKeyFile.SavePreferred(trimmed);
                SetStatus(ApiKeyMask.SavedLabel + ". It is in the secret store, not in settings.");
            }
            catch (System.Exception)
            {
                SetStatus("Could not save the API key.");
            }
        }

        /// <summary>Same as "Remove saved key" on the AI tab.</summary>
        public void RemoveApiKey()
        {
            RemoveKey();
        }

        public bool ApiKeySaved => FileHasKey();

        public bool ApiKeyFromEnvironment => EnvOverrides();

        /// <summary>True when a Pisara-specific key is saved in its own encrypted file.</summary>
        public bool PisaraApiKeySaved
        {
            get
            {
                if (!_pisaraKeySaved.HasValue)
                {
                    string key;
                    _pisaraKeySaved = AICompanion.AI.PisaraApiKeyStore.TryLoad(out key) && !string.IsNullOrWhiteSpace(key);
                }

                return _pisaraKeySaved.Value;
            }
        }

        public bool PisaraApiKeyFromEnvironment
        {
            get
            {
                string key;
                return AICompanion.AI.PisaraApiKeyStore.TryEnvironment(out key);
            }
        }

        public void SavePisaraApiKey(string key)
        {
            var trimmed = (key ?? string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                SetStatus("Enter a Pisara API key to save. A saved key stays masked.");
                return;
            }

            try
            {
                AICompanion.AI.PisaraApiKeyStore.Save(trimmed);
                _pisaraKeySaved = true;
                SetStatus("Pisara API key saved in the encrypted local store.");
            }
            catch (System.Exception)
            {
                SetStatus("Could not save the Pisara API key.");
            }
        }

        public void RemovePisaraApiKey()
        {
            try
            {
                AICompanion.AI.PisaraApiKeyStore.Delete();
                _pisaraKeySaved = false;
                SetStatus("Pisara API key removed.");
            }
            catch (System.Exception)
            {
                SetStatus("The Pisara API key could not be removed.");
            }
        }

        public bool ConnectionTestRunning => _probeBusy;

        /// <summary>Same as "Test connection" on the AI tab (the key and header are never logged).</summary>

        /// <summary>Same as "Save chat history" on the Privacy tab.</summary>
        public void SetChatHistory(bool on)
        {
            _settings.ChatHistory = on;
            if (on)
            {
                var path = SettingsLocations.HistoryFile(Folder(), _settings.PersonaId);
                if (!string.IsNullOrEmpty(path) && System.IO.File.Exists(path))
                    LoadHistory();
                else
                    SaveHistory();
            }
            ApplyLive();
        }

        /// <summary>JUH-279 phase 3: "Home needs" on the Home card (firewood running low and the like). Saved at once.</summary>
        public void SetHomeNeeds(bool on)
        {
            _settings.HomeNeeds = on;
            ApplyLive();
        }

        /// <summary>The persona list read from disk now (built-ins and saved files).</summary>
        public PersonaCatalog PersonaCatalogNow()
        {
            return PersonaCatalog.LoadDefault(Folder());
        }

        /// <summary>Same as editing a field on the Persona tab.</summary>
        public void SavePersona(string id, System.Action<PersonaDefinition> change)
        {
            SaveActive(id, change);
        }

        /// <summary>What persona settings show about the reading (JUH-118).</summary>
        public readonly struct PisaraPersonaView
        {
            public readonly string TemperamentLine;
            public readonly string RelationshipLine;
            public readonly string Status;
            public readonly bool Manual;
            public readonly bool Custom;
            public readonly string TemperamentId;
            public readonly TemperamentAxes Axes;
            public readonly bool Reading;
            public readonly float ReadingStartedAt;

            public PisaraPersonaView(string temperamentLine, string relationshipLine, string status, bool manual, bool reading, float readingStartedAt, bool custom, string temperamentId, TemperamentAxes axes)
            {
                TemperamentLine = temperamentLine ?? string.Empty;
                RelationshipLine = relationshipLine ?? string.Empty;
                Status = status ?? string.Empty;
                Manual = manual;
                Reading = reading;
                ReadingStartedAt = readingStartedAt;
                Custom = custom;
                TemperamentId = temperamentId ?? string.Empty;
                Axes = axes ?? TemperamentAxes.Neutral();
            }
        }

        /// <summary>The reading of the active persona, as lines for the Persona tab (old and new).</summary>
        public PisaraPersonaView PisaraView()
        {
            var id = _settings != null ? _settings.PersonaId ?? string.Empty : string.Empty;
            var keeper = GetComponent<PisaraReadingKeeper>();
            var sheet = keeper != null ? keeper.SheetFor(id) : null;
            var choice = PersonaRuntime.TemperamentChoiceFor(PersonaCatalog.LoadDefault(Folder()), id, sheet);
            return new PisaraPersonaView(
                choice.Line,
                AICompanion.Core.PisaraReading.RelationshipLine(sheet) + AICompanion.Core.PisaraCorrections.Note(sheet),
                keeper != null ? keeper.StatusLine : AICompanion.Core.PisaraReading.SourceLine(sheet),
                !choice.Auto,
                keeper != null && keeper.IsReading,
                keeper != null ? keeper.ReadingStartedAt : 0f,
                choice.Custom,
                choice.Temperament == null ? string.Empty : choice.Temperament.Id,
                choice.Axes);
        }

        /// <summary>JUH-171: how she talks (the voice reading and the user's own text), or null.</summary>
        public VoiceKeeper Voice
        {
            get { return GetComponent<VoiceKeeper>(); }
        }

        /// <summary>JUH-171: "Read again" for how she talks.</summary>
        public void ReadVoiceAgain()
        {
            var keeper = GetComponent<VoiceKeeper>();
            if (keeper == null)
                return;
            keeper.ReadAgain();
            SetStatus("Reading how she talks again. Her description is read first if it is still being read.");
            SettingsRevision++;
        }

        /// <summary>The "Re-read" button: asks the model again for the active persona's sheet.</summary>
        public void RereadPersona()
        {
            var keeper = GetComponent<PisaraReadingKeeper>();
            if (keeper == null)
                return;
            keeper.Reread();
            SetStatus("Reading her description again. This can take a minute with a local model.");
            SettingsRevision++;
        }

        /// <summary>The active persona's character sheet, or null. Read only; correct it with <see cref="CorrectPersonaRelationship"/>.</summary>
        public AICompanion.Core.CharacterSheet ActiveSheet()
        {
            var keeper = GetComponent<PisaraReadingKeeper>();
            return keeper != null ? keeper.SheetFor(_settings != null ? _settings.PersonaId ?? string.Empty : string.Empty) : null;
        }

        /// <summary>
        /// JUH-117: the user corrects who she is to them. Locked against later readings, and
        /// applied to the current relationship at once.
        /// </summary>
        public void CorrectPersonaRelationship(string role, string label, float affection, float familiarity, bool sharedHistory)
        {
            var keeper = GetComponent<PisaraReadingKeeper>();
            if (keeper == null || !keeper.CorrectRelationship(role, label, affection, familiarity, sharedHistory))
            {
                SetStatus("Nothing to correct yet: her description has not been read.");
                return;
            }

            SetStatus("Relationship corrected. A new reading keeps your correction.");
            SettingsRevision++;
        }

        /// <summary>JUH-116: the active persona's Innocent–Perverted keeper, or null. Adult mode only.</summary>
        public InnocenceKeeper Innocence
        {
            get { return GetComponent<InnocenceKeeper>(); }
        }

        /// <summary>JUH-116: the slider. Ignored while the 18+ gate is closed.</summary>
        public void SetInnocence(float value)
        {
            var keeper = GetComponent<InnocenceKeeper>();
            if (keeper != null && AICompanion.Core.IntimateExpressions.Active)
                keeper.SetByUser(value);
        }

        /// <summary>JUH-116: back to what the reading said.</summary>
        public void UseInnocenceReading()
        {
            var keeper = GetComponent<InnocenceKeeper>();
            if (keeper == null || !AICompanion.Core.IntimateExpressions.Active)
                return;
            keeper.UseReading();
            SetStatus("Innocence is back to the reading of her description.");
            SettingsRevision++;
        }

        /// <summary>JUH-170: the active persona's desire keeper, or null. Adult mode only.</summary>
        public DesireKeeper Desire
        {
            get { return GetComponent<DesireKeeper>(); }
        }

        /// <summary>JUH-170: the libido slider. Ignored while the 18+ gate is closed.</summary>
        public void SetLibido(float value)
        {
            var keeper = GetComponent<DesireKeeper>();
            if (keeper != null && AICompanion.Core.IntimateExpressions.Active)
                keeper.SetLibidoByUser(value);
        }

        /// <summary>JUH-170: libido back to what the reading said.</summary>
        public void UseLibidoReading()
        {
            var keeper = GetComponent<DesireKeeper>();
            if (keeper == null || !AICompanion.Core.IntimateExpressions.Active)
                return;
            keeper.UseLibidoReading();
            SetStatus("Libido is back to the reading of her description.");
            SettingsRevision++;
        }

        /// <summary>JUH-125: the active persona's 18+ secrets keeper, or null.</summary>
        public IntimateSecretsKeeper IntimateSecrets
        {
            get { return GetComponent<IntimateSecretsKeeper>(); }
        }

        /// <summary>JUH-125: read her 18+ secrets again with the local model. Found ones whose text stays keep found.</summary>
        public void ReadIntimateSecretsAgain()
        {
            var keeper = GetComponent<IntimateSecretsKeeper>();
            if (keeper == null || !AICompanion.Core.IntimateExpressions.Active)
                return;
            keeper.ReadAgain();
            SetStatus("Reading her 18+ secrets with the local model.");
            SettingsRevision++;
        }

        /// <summary>JUH-116: read her innocence again with the local model.</summary>
        public void ReadInnocenceAgain()
        {
            var keeper = GetComponent<InnocenceKeeper>();
            if (keeper == null || !AICompanion.Core.IntimateExpressions.Active)
                return;
            keeper.ReadAgain();
            SetStatus("Reading her innocence with the local model.");
            SettingsRevision++;
        }

        /// <summary>Drops the user's relationship correction and reads her description again.</summary>
        public void UseReadingForRelationship()
        {
            var keeper = GetComponent<PisaraReadingKeeper>();
            if (keeper == null)
                return;
            keeper.UseReadingAgain();
            SetStatus("Your correction is dropped. Reading her description again.");
            SettingsRevision++;
        }

        /// <summary>Persona temperament: let the reading decide.</summary>
        public void SetPersonaTemperamentAuto(string id)
        {
            SaveActive(id, item => item.TemperamentMode = AICompanion.Core.TemperamentModes.Auto);
        }

        /// <summary>Persona temperament: a manual pick, which overrides the reading.</summary>
        public void SetPersonaTemperament(string id, string preset)
        {
            SaveActive(id, item =>
            {
                item.Temperament = preset;
                item.TemperamentMode = AICompanion.Core.TemperamentModes.Manual;
                item.Axes = null;
            });
        }

        /// <summary>
        /// Persona temperament: the nine sliders. This is a manual profile and it overrides the
        /// reading. A point that lands on a preset is saved as that preset. The window is not
        /// rebuilt, so a drag can finish.
        /// </summary>
        public void SetPersonaTemperamentAxes(string id, TemperamentAxes axes)
        {
            SaveActive(id, item =>
            {
                item.SetAxes(axes);
                item.TemperamentMode = AICompanion.Core.TemperamentModes.Manual;
            }, false, false);
        }

        /// <summary>Goes up when a reading starts or comes back.</summary>
        public int PisaraRevision
        {
            get
            {
                var keeper = GetComponent<PisaraReadingKeeper>();
                var innocence = GetComponent<InnocenceKeeper>();
                var intimate = GetComponent<IntimateSecretsKeeper>();
                return (keeper != null ? keeper.Revision : 0) + (innocence != null ? innocence.Revision : 0) + (intimate != null ? intimate.Revision : 0);
            }
        }

        /// <summary>Same as "New persona".</summary>
        public void NewPersona()
        {
            CreatePersona();
        }

        /// <summary>Same as "Delete saved copy" / "Delete persona".</summary>
        public void DeletePersona()
        {
            DeleteActivePersona();
        }

        /// <summary>
        /// Saves a look-only setting (chat box position, spoken-text glow) without re-applying
        /// everything: a full apply rebuilds the voice provider, which must not happen on every drag.
        /// </summary>
        public void SaveLayoutSetting(System.Action<CompanionSettings> change)
        {
            if (change == null || _settings == null)
                return;
            change(_settings);
            _settings.Normalize();
            SaveSettings();
        }

        /// <summary>Same as "Reset rotation" on the Avatar tab.</summary>
        public void ResetAvatarRotation()
        {
            var mount = GetComponent<AICompanion.Avatar.AvatarMount>();
            if (mount != null)
                mount.ResetRotation();
            SetStatus("Rotation reset.");
        }

        /// <summary>
        /// The Settings view handles open requests from F12, the tray and the wheel.
        /// </summary>
        public System.Func<bool> OpenOverride;
        public System.Func<bool> IsViewOpen;
        public System.Action CloseView;

        public ScreenLookController ScreenController => GetComponent<ScreenLookController>();

        /// <summary>JUH-47: the game companion, for the Games section.</summary>
        public GameCompanionController Games => GetComponent<GameCompanionController>();

        /// <summary>"Run setup again" for the new settings view.</summary>
        public void RequestSetupReplay()
        {
            if (SetupReplayRequested != null)
                SetupReplayRequested();
        }
    }
}
