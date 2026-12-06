using System;
using System.IO;
using AICompanion.Avatar;
using AICompanion.Core;
using AICompanion.Overlay;
using AICompanion.UI;
using AICompanion.Voice;
using UnityEngine;

namespace AICompanion.Settings
{
    public static class SettingsApplicator
    {
        public static void Apply(CompanionSettings settings, Component host)
        {
            if (settings == null || host == null)
                return;

            settings.Normalize();
            var appData = UserDataFolder.ApplicationData ?? string.Empty;
            var adultFolder = PortraitFolders.Adult(appData, UserDataFolder.PersistentDataPath ?? string.Empty);
            IntimateExpressions.Configure(settings.IntimateExpressions, settings.PrivateMode,
                !string.IsNullOrEmpty(adultFolder) && Directory.Exists(adultFolder));
            PisaraSwitches.Configure(settings.PisaraRelationship, settings.PisaraAwayEvents, settings.PisaraWorld);
            // JUH-177: what public mode may know about a private chapter.
            PrivateChapterNow.Configure(settings.PrivateChapterHint);
            AICompanion.Memory.MemoryEmbeddings.Configure(settings.MemoryEmbeddings);
            AICompanion.AI.VisionCapability.Configure(settings.CloudVision);
            var provider = AICompanion.Voice.OutboundPrivacy.ChatProviderId(settings.PrivateMode, settings.ProviderId, settings.PrivateEndpointType);

            AICompanion.Memory.MemoryRuntime.SwitchPersona(settings.PersonaId);

            var chat = host.GetComponent<ChatPanel>();
            if (chat != null)
            {
                ApplyChat(chat.RuntimeChat, settings, provider);
                // The handoff needs the configured local model, not the startup default.
                chat.ResumePendingSession();
            }

            var speaker = host.GetComponent<VoiceSpeaker>();
            if (speaker != null)
            {
                ApplyChat(speaker.RuntimeChat, settings, provider);
                var voice = speaker.RuntimeVoice;
                if (voice != null)
                {
                    // Privacy still forces a local voice for a local or private chat, but an
                    // explicitly chosen local voice (Piper or Kokoro) is respected as is.
                    // The chat base URL is required: omitting it is treated as xAI, so a
                    // DeepSeek, OpenRouter, or Groq setup would be written back to xAI TTS.
                    var route = VoiceRoute.ProviderFor(settings.PrivateMode, settings.ProviderId, settings.BaseUrl);
                    if (VoiceRoute.IsOff(settings.TtsProvider))
                    {
                        route = VoiceRoute.Off;
                    }
                    else if (string.Equals(settings.TtsProvider, PiperTtsProvider.Id, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(settings.TtsProvider, KokoroTtsProvider.Id, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(settings.TtsProvider, ChatterboxTtsProvider.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        route = settings.TtsProvider;
                    }
                    else if (string.Equals(route, VoiceRoute.Local, StringComparison.OrdinalIgnoreCase))
                    {
                        route = PiperTtsProvider.Id;
                    }

                    settings.TtsProvider = route;
                    voice.enabled = settings.TtsEnabled && !VoiceRoute.IsOff(route);
                    voice.voiceId = settings.VoiceId;
                    voice.language = settings.TtsLanguage;
                    voice.provider = route;
                    voice.piperExe = settings.PiperExe;
                    voice.piperVoice = settings.PiperVoice;
                    voice.kokoroPython = settings.KokoroPython;
                    voice.kokoroScript = settings.KokoroScript;
                    voice.kokoroModel = settings.KokoroModel;
                    voice.kokoroVoices = settings.KokoroVoices;
                    voice.kokoroVoice = settings.KokoroVoice;
                    voice.chatterboxPython = settings.ChatterboxPython;
                    voice.chatterboxScript = settings.ChatterboxScript;
                    voice.chatterboxVoices = settings.ChatterboxVoices;
                    voice.chatterboxVoice = settings.ChatterboxVoice;
                    voice.chatterboxDevice = settings.ChatterboxDevice;
                    voice.kokoroGameLimit = settings.KokoroGameLimit;
                    voice.kokoroGameCores = settings.KokoroGameCores;
                    voice.volume = settings.Volume;
                    speaker.RefreshProvider();
                }

                speaker.SetMuted(settings.Muted);
                speaker.ApplyPlaybackVolume();
                // JUH-168: Kokoro gets fewer cores while the overlay sees a game in front.
                if (speaker.GameInFront == null)
                {
                    var overlay = host.GetComponent<OverlayWindow>();
                    if (overlay != null)
                        speaker.GameInFront = () => overlay != null && overlay.GameInFront;
                }
            }

            var listener = host.GetComponent<SpeechListener>();
            if (listener != null)
            {
                var stt = listener.RuntimeStt;
                if (stt != null)
                {
                    stt.enabled = settings.SttEnabled;
                    stt.language = settings.SttLanguage;
                    stt.modelFile = settings.WhisperModel;
                    stt.pushToTalkKey = ParseKey(settings.PushToTalkKey);
                }

                listener.ApplyRecognitionSettings();
                // JUH-165: the Whisper model can also be in her data folder.
                listener.SetDataFolder(SettingsLocations.Folder(appData, UserDataFolder.PersistentDataPath));
                listener.SetChosenModel(settings.WhisperModelPath);
                // JUH-162: the gaming talk buttons; nothing is read while push-to-talk is off.
                var talk = settings.SttEnabled;
                listener.ConfigureGameTalk(
                    talk ? GameTalkButtons.Normalize(settings.TalkMouseButton) : TalkMouseButton.Off,
                    talk && settings.TalkXboxButton,
                    talk && settings.TalkPsButton);
            }

            var window = host.GetComponent<OverlayWindow>();
            if (window != null)
            {
                if (window.IsTopmost != settings.AlwaysOnTop)
                    window.SetTopmost(settings.AlwaysOnTop);
                window.SetStayAboveGames(settings.StayAboveGames);
                window.SetClickThroughMode(OverlayClickThroughPolicy.Parse(settings.ClickThrough));
                window.SetIdleFrameRate(settings.IdleFrameRate);
                window.ShowDebugInfo = settings.ShowDebugInfo;
                if (Mathf.Abs(window.WindowScale - settings.Scale) > 0.001f)
                    window.SetWindowScale(settings.Scale);
            }

            var tray = host.GetComponent<CompanionTray>();
            if (tray != null)
            {
                if (tray.IsPaused != settings.Paused)
                    tray.SetPaused(settings.Paused);
                if (tray.HideTaskbarButton != settings.HideTaskbarButton)
                    tray.SetHideTaskbarButton(settings.HideTaskbarButton);
                if (tray.Menu.StartWithWindows != settings.StartWithWindows)
                {
                    var stuck = tray.TrySetStartWithWindows(settings.StartWithWindows);
                    if (!stuck)
                        settings.StartWithWindows = tray.Menu.StartWithWindows;
                }
            }

            var life = host.GetComponent<ProceduralLife>();
            if (life != null)
                life.CursorLookEnabled = settings.CursorLookAt;

            var mount = host.GetComponent<AvatarMount>();
            if (mount != null)
            {
                var desired = AvatarSourceNames.To(settings.AvatarSource);
                if (mount.LoadedPreference != desired)
                    mount.Select(desired);
            }

            // JUH-104: the new UI follows its setting, or -newui for this launch.
            NewUiSwitch.Set(true);
        }

        static void ApplyChat(AICompanion.AI.ChatSettings chat, CompanionSettings settings, string provider)
        {
            if (chat == null)
                return;

            chat.providerId = provider;
            chat.model = settings.Model;
            chat.localModel = settings.LocalModel;
            chat.baseUrl = settings.BaseUrl;
            chat.localBaseUrl = settings.LocalBaseUrl;
            chat.localContext = LocalPromptProfile.Normalize(settings.LocalContext);
            chat.privateEndpointType = settings.PrivateEndpointType;
            chat.privateBaseUrl = settings.PrivateBaseUrl;
            chat.privateModel = settings.PrivateModel;
            chat.timeoutSeconds = settings.TimeoutSeconds;
            ApplyPersona(chat, settings);
        }

        public static void ApplyPersona(AICompanion.AI.ChatSettings chat, CompanionSettings settings)
        {
            ApplyPersona(chat, settings, null);
        }

        public static void ApplyPersona(AICompanion.AI.ChatSettings chat, CompanionSettings settings, string settingsFolder)
        {
            if (chat == null || settings == null)
                return;

            if (string.IsNullOrWhiteSpace(settings.PersonaId))
            {
                chat.systemPrompt = CompanionPersona.Build(settings.CompanionName, settings.Relationship);
                AdultNotesNow.Reset();
                LoreNow.Reset();
                return;
            }

            var folder = string.IsNullOrEmpty(settingsFolder) ? PersonaRuntime.DefaultSettingsFolder() : settingsFolder;
            var catalog = PersonaCatalog.LoadDefault(folder);
            chat.systemPrompt = PersonaRuntime.SystemPrompt(settings, catalog);
            // JUH-150: her 18+ notes reach chat only through the gate (AdultNotesNow).
            var persona = catalog.Find(settings.PersonaId);
            AdultNotesNow.Set(persona != null ? persona.AdultNotes : null);
            // JUH-156: her lorebook; an 18+ one is used only through the gate (LoreNow).
            LoreNow.Set(persona != null ? LorebookStore.Load(SettingsLocations.PersonasFolder(folder), persona.Id) : null);
        }

        static KeyCode ParseKey(string name)
        {
            KeyCode key;
            if (!Enum.TryParse(name, true, out key) || key == KeyCode.None || SttSettings.Clashes(key))
                return KeyCode.V;
            return key;
        }
    }
}

