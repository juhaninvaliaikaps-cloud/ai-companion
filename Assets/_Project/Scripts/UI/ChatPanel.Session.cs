using System;
using System.Collections.Generic;
using System.Threading;
using AICompanion.AI;
using AICompanion.Core;
using AICompanion.Memory;
using UnityEngine;

namespace AICompanion.UI
{
    /// <summary>
    /// JUH-118 sections 2 and 3: the chat side of her world.
    /// <list type="bullet">
    /// <item>The persona prompt gets the lines from <see cref="WorldPromptNow"/>: the first
    /// scene on the first message of an empty conversation, and the away line once.</item>
    /// <item>A session is the messages since the last pause. When it ends (the persona is
    /// switched, ten minutes pass without a message, or the app quits) the model is asked once
    /// for one to three memories of it (<see cref="SessionMemories"/>). Sessions with fewer
    /// than four user messages are skipped. Quitting writes an encrypted handoff first, so a
    /// slow local model is retried on the next start instead of losing the session.</item>
    /// </list>
    /// </summary>
    public sealed partial class ChatPanel
    {
        int _sessionUserMessages;
        readonly SessionPrivacy _sessionPrivacy = new SessionPrivacy();
        int _sessionStartLine;
        float _sessionLastMessageAt;
        bool _quitHooked;
        bool _quitAnswered;
        bool _resumeRunning;
        string _shownWorldScene = string.Empty;
        string _shownAwayText = string.Empty;

        // JUH-134 review: each session has its own handoff file. The rolling checkpoint and
        // the final save share the id; a new session gets a new one.
        string _sessionId = string.Empty;
        readonly HashSet<string> _sessionsCapturing = new HashSet<string>(StringComparer.Ordinal);

        string SessionId
        {
            get
            {
                if (_sessionId.Length == 0)
                    _sessionId = Guid.NewGuid().ToString("N");
                return _sessionId;
            }
        }

        /// <summary>
        /// The persona text for a request: her mood line, then the lines about her own life.
        /// <paramref name="chatMessage"/> is true for a typed or spoken message; the first scene
        /// is only added there, and only when the conversation has no earlier lines.
        /// </summary>
        string PersonaPrompt(bool chatMessage, bool interaction = false)
        {
            return PersonaPromptFor(chatMessage, interaction, false, false);
        }

        /// <summary>
        /// <see cref="PersonaPrompt"/> for the route the request goes on. JUH-279 phase 2: on the local route the home
        /// block is <see cref="HomeNow.LocalBlock"/>, which also carries a local-only move-in reading; every other route
        /// gets the shared block. The block is chosen here, while the prompt is built, so nothing added after it can
        /// lose her reading.
        /// </summary>
        string PersonaPromptFor(bool chatMessage, bool interaction, bool localRoute, bool light)
        {
            return PersonaPromptForCondensed(chatMessage, interaction, localRoute, light, false);
        }

        /// <summary>
        /// JUH-291: the same prompt, with the condensed persona when a Light local chat message asks for it. Every
        /// other prompt (vision, games, cloud) keeps the full persona.
        /// </summary>
        string PersonaPromptWith(bool chatMessage, bool interaction, bool condensedPersona)
        {
            return PersonaPromptForCondensed(chatMessage, interaction, false, false, condensedPersona);
        }

        string PersonaPromptForCondensed(bool chatMessage, bool interaction, bool localRoute, bool light, bool condensedPersona)
        {
            var basePrompt = settings != null ? settings.systemPrompt : string.Empty;
            string condensed;
            if (condensedPersona && PersonaCondensedCache.TryRead(
                    PersonaCondensedCache.PersonasFolder(UserDataFolder.ApplicationData), MemoryRuntime.PersonaId,
                    basePrompt, out condensed))
                basePrompt = condensed;
            var prompt = CompanionMoodPrompt.AppendCurrent(basePrompt);
            // JUH-171: how she carries herself, from her temperament sliders, so a mood or the
            // relationship line colours her manner instead of replacing it. Only until the voice
            // reading exists: its block (at the end) says it in full.
            if (VoiceNow.PromptBlock.Length == 0)
                prompt = PersonaMannerNow.Append(prompt);
            // JUH-118 section 4: who she is to the user now, right after the mood line.
            prompt = RelationshipNow.Append(prompt);
            // JUH-173: two of her own lines for this moment, rotating; mid-prompt so they colour
            // her voice without being the last thing the model reads.
            prompt = WithVoiceLines(prompt, chatMessage);
            // JUH-116: where she sits between Innocent and Perverted; empty while the 18+ gate is closed.
            prompt = InnocenceNow.Append(prompt);
            // JUH-170: her desire and the heat instruction; empty while the 18+ gate is closed.
            prompt = DesireNow.Append(prompt);
            // JUH-125: her 18+ secrets; empty while the gate is closed (the chat is local while it is open).
            prompt = IntimateSecretsNow.Append(prompt);
            // JUH-150: the persona's 18+ notes; empty while the gate is closed.
            prompt = AdultNotesNow.Append(prompt);
            // JUH-279: her own world's first scene belongs to the world in her description, so it stays out while she
            // lives at a home (the home block below says where she is). Phase 3: the away line still comes at home
            // (one of her threads turned out, or a moment at the home).
            prompt = WorldPromptNow.Append(prompt, !HomeNow.LivesAtHome && chatMessage && ConversationIsEmpty());
            // The voice block explains how she talks. Current conversation guidance follows it
            // so slider edits take effect on ordinary chat even with a cached voice reading.
            prompt = VoiceNow.Append(prompt);
            prompt = chatMessage && !interaction ? PersonaMannerNow.AppendConversation(prompt) : prompt;
            // JUH-279: where she lives, last, so it wins over her description's location without rewriting it.
            // The shared block has no private text; a local-only reading goes only into the local route's block.
            return HomeNow.Append(prompt, localRoute, light);
        }

        bool ConversationIsEmpty()
        {
            if (_conversation == null)
                return true;
            var lines = _conversation.Lines;
            for (var i = 0; i < lines.Count; i++)
            {
                if (lines[i].Kind != ChatLineKind.System)
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Puts the readable first scene and any away event in the transcript, so the user can
        /// read what happened even though the model prompt is where the instruction lives.
        /// </summary>
        void SyncWorldLines()
        {
            if (_conversation == null)
                return;

            var scene = WorldPromptNow.FirstSceneText;
            if (string.IsNullOrEmpty(scene))
                _shownWorldScene = string.Empty;
            else if (!string.Equals(scene, _shownWorldScene, StringComparison.Ordinal))
            {
                _shownWorldScene = scene;
                if (ConversationIsEmpty())
                {
                    _conversation.AddScene("Scene: " + scene);
                    RefreshTranscript(true);
                }
            }

            var away = WorldPromptNow.AwayText;
            if (string.IsNullOrEmpty(away))
                _shownAwayText = string.Empty;
            else if (!string.Equals(away, _shownAwayText, StringComparison.Ordinal))
            {
                _shownAwayText = away;
                _conversation.AddScene("While you were away: " + away);
                RefreshTranscript(true);
            }
        }

        /// <summary>Called just before a user message is sent, with that send's private flag.</summary>
        void SessionBeforeSend(bool keepsLocal)
        {
            if (_conversation != null)
            {
                // On startup the loaded transcript is still the current conversation, so the
                // first send may include its recent lines. A real session end sets the start
                // to the next line, keeping earlier sessions out of the raw prompt.
                _conversation.HistoryStart = _sessionStartLine;
            }
            NoteSessionPrivacy(keepsLocal);
            _sessionPrivacy.NoteMoment(IntimateExpressions.Active);
        }

        /// <summary>
        /// Every send notes whether it had to stay local (screen looks too), so a session that was
        /// private at any point stays private at its end.
        /// </summary>
        void NoteSessionPrivacy(bool keepsLocal)
        {
            _sessionPrivacy.Note(keepsLocal);
        }

        int _landingCueSerial = -1;

        /// <summary>
        /// Called when a reply to a user message has finished. The relationship hears it once per
        /// reply (guarded by <see cref="ChatExchange.CueSerial"/>), also when the tag's emotion was
        /// unreadable: the cue is then neutral, and only the exchange itself counts.
        /// </summary>
        void SessionReplyFinished(IChatProvider provider, string userText, string replyText, bool keepsLocal)
        {
            WorldPromptNow.ReplyFinished();
            _sessionUserMessages++;
            _sessionLastMessageAt = Time.unscaledTime;
            if (_exchange != null && _exchange.CueSerial != _landingCueSerial)
            {
                _landingCueSerial = _exchange.CueSerial;
                var cue = _exchange.LastCue;
                SecretClaim claim;
                if (SecretClaimNow.NeedsCheck(cue, out claim))
                    CheckSecretThenReport(provider, userText, replyText, keepsLocal, cue, claim);
                else
                    RelationshipNow.ReportReply(cue);
            }
        }

        /// <summary>
        /// JUH-180: a reply that claims a first find of one of her secrets lands only after one
        /// short yes/no request to the same chat model. A no, an unclear answer or a failed
        /// request lands the message without the secret. Private mode and 18+ secrets only ask
        /// a local model. The log names the id and the answer, never any text.
        /// </summary>
        async void CheckSecretThenReport(IChatProvider provider, string userText, string replyText, bool keepsLocal, AnimationCue cue, SecretClaim claim)
        {
            var local = keepsLocal || claim.Intimate;
            var verdict = SecretVerdict.Unclear;
            var why = "gave no clear answer";
            if (!PisaraReader.MayUse(provider, local))
            {
                why = "could not run on a local model";
            }
            else
            {
                try
                {
                    var request = new ChatRequest
                    {
                        SystemPrompt = SecretCheck.SystemPrompt,
                        Messages = new List<ChatMessage> { new ChatMessage(ChatRole.User, SecretCheck.Question(claim, userText, replyText)) },
                        Temperature = SecretCheck.Temperature,
                        MaxTokens = SecretCheck.MaxTokens,
                        TimeoutSeconds = SecretCheck.TimeoutSeconds,
                        BlockCloud = local,
                        NoMemory = true,
                    };
                    var result = await provider.StreamChat(request, _ => { }, CancellationToken.None);
                    if (result.Ok)
                        verdict = SecretCheck.Parse(result.Text);
                    else
                        why = "failed";
                }
                catch (Exception e)
                {
                    why = "failed (" + e.GetType().Name + ")";
                }
            }

            if (!_alive)
                return;
            if (verdict == SecretVerdict.Yes)
            {
                Debug.Log("Secrets: checked " + claim.Id + ": yes");
                RelationshipNow.ReportReply(cue);
                return;
            }

            Debug.Log("Secrets: the reply named " + claim.Id + ", but the check " + (verdict == SecretVerdict.No ? "said no" : why)
                + "; it lands as an ordinary message");
            RelationshipNow.ReportReply(SecretCheck.WithoutSecret(cue));
        }

        /// <summary>
        /// Finishes a session that the previous process had to hand over. The raw transcript
        /// is already encrypted on disk; a local model can take its time now, and a timeout
        /// leaves the handoff for the next start.
        /// </summary>
        public void ResumePendingSession()
        {
            if (_resumeRunning)
                return;
            _resumeRunning = true;
            ResumePendingSessionNow();
        }

        async void ResumePendingSessionNow()
        {
            try
            {
                await ResumePendingSessionCore();
            }
            catch (Exception e)
            {
                Debug.LogWarning("Session handoff: finish failed (" + e.GetType().Name + "); keeping it pending.");
            }
            finally
            {
                _resumeRunning = false;
            }
        }

        /// <summary>JUH-141: the day the pending conversation happened, so its dates are written for that day.</summary>
        static DateTime? PendingLocalDate(PendingSession pending)
        {
            DateTime at;
            if (pending != null && DateTime.TryParse(pending.createdAtUtc, System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AdjustToUniversal, out at))
                return at.ToLocalTime();
            return null;
        }

        async System.Threading.Tasks.Task ResumePendingSessionCore()
        {
            List<PendingSession> all;
            try
            {
                all = SessionHandoff.LoadAll();
            }
            catch (Exception e)
            {
                Debug.LogWarning("Session handoff: load failed (" + e.GetType().Name + ")");
                return;
            }

            // Oldest first. The running session's checkpoint and a session whose summary is
            // already being written are not finished twice.
            for (var i = 0; i < all.Count; i++)
            {
                var pending = all[i];
                if (pending.session.Length > 0
                    && (string.Equals(pending.session, _sessionId, StringComparison.Ordinal)
                        || _sessionsCapturing.Contains(pending.session)))
                    continue;
                await ResumeOne(pending);
            }
        }

        async System.Threading.Tasks.Task ResumeOne(PendingSession pending)
        {
            if (_registry == null || !_registry.TryGet(pending.providerId, out var provider))
            {
                Debug.Log("Session handoff: waiting for provider " + pending.providerId);
                return;
            }

            if (!PisaraReader.MayUse(provider, pending.keepsLocal))
            {
                Debug.Log("Session handoff: provider is not allowed for this private session; keeping it pending.");
                return;
            }

            Debug.Log("Session handoff: provider=" + provider.ProviderId + " localModel="
                + (settings != null ? settings.localModel : string.Empty));

            // The live store when it is the same persona, so two instances never overwrite each other.
            var live = MemoryRuntime.Store;
            var store = live != null && string.Equals(live.Path, pending.memoryPath, StringComparison.OrdinalIgnoreCase)
                ? live
                : MemoryStore.Load(pending.memoryPath);
            var stored = await SessionMemories.CaptureAsync(
                provider, pending.transcript, pending.herName, pending.userMessages,
                pending.keepsLocal, pending.intimateActive, store,
                SessionMemories.DefaultTimeoutSeconds, CancellationToken.None, false, PendingLocalDate(pending),
                pending.momentKind, PrivateChapterPrompt.Normalize(pending.publicHint));

            Debug.Log("Session handoff: finished " + pending.why + " with " + stored.Memories.Count + " memories (answered=" + stored.Answered + ")");

            // JUH-141: new lines, corrections and closed promises; the handoff's own date is "today".
            var timeline = RelationshipTimeline.ForStore(store);
            var applied = timeline.ApplySession(stored, pending.keepsLocal, DateTime.UtcNow, store);
            if (applied.Added + applied.Updated + applied.Resolved > 0)
                Debug.Log("Relationship timeline: from the handoff " + applied.Added + " added, " + applied.Updated + " updated, " + applied.Resolved + " resolved");

            if (stored.Answered)
                SessionHandoff.Clear(pending);
        }

        /// <summary>
        /// Keeps a crash-safe copy of the session after every finished reply. A long
        /// conversation no longer has to reach the quiet ten-minute end before anything is
        /// recoverable. It is encrypted and overwritten by the normal final handoff.
        /// </summary>
        void SaveRollingCheckpoint()
        {
            if (!SessionMemories.Qualifies(_sessionUserMessages) || _conversation == null
                || settings == null || _registry == null)
                return;

            var privacy = GetComponent<IPrivacyMode>();
            var lines = _conversation.Lines;
            var keepsLocalNow = IntimateExpressions.KeepsLocal(privacy != null && privacy.PrivateMode);
            var momentKind = (_sessionPrivacy.Intimate || IntimateExpressions.Active) ? "intimate" : string.Empty;

            var publicMessages = new List<ChatMessage>();
            SessionLineFilter.AppendPublic(publicMessages, lines, _sessionStartLine);
            var privateMessages = new List<ChatMessage>();
            SessionLineFilter.AppendPrivate(privateMessages, lines, _sessionStartLine);
            var publicTranscript = SessionMemories.BuildTranscript(publicMessages, WorldPromptNow.HerName);
            var privateTranscript = SessionMemories.BuildTranscript(privateMessages, WorldPromptNow.HerName);
            if (publicTranscript.Length == 0 && privateTranscript.Length == 0)
                return;

            SessionHandoff.ClearSession(SessionId);
            if (publicTranscript.Length > 0 && !keepsLocalNow)
            {
                var id = PrivateChatRouting.ProviderId(false, settings.providerId, settings.privateEndpointType);
                if (_registry.TryGet(id, out var provider))
                    SessionHandoff.SaveAt(SessionHandoff.PathFor(MemoryPaths.Folder(), SessionId + "pub"),
                        publicTranscript, WorldPromptNow.HerName, provider.ProviderId, MemoryRuntime.Store,
                        "a rolling checkpoint", _sessionUserMessages, false, false, SessionId, momentKind,
                        (int)PrivateChapterNow.Hint);
            }

            if (privateTranscript.Length > 0)
            {
                var id = PrivateChatRouting.ProviderId(true, settings.providerId, settings.privateEndpointType);
                if (_registry.TryGet(id, out var provider))
                    SessionHandoff.SaveAt(SessionHandoff.PathFor(MemoryPaths.Folder(), SessionId + "prv"),
                        privateTranscript, WorldPromptNow.HerName, provider.ProviderId, MemoryRuntime.Store,
                        "a rolling checkpoint", _sessionUserMessages, true,
                        string.Equals(momentKind, "intimate", StringComparison.OrdinalIgnoreCase), SessionId, momentKind);
            }
        }

        /// <summary>Once per frame: a long pause ends the session. No allocation.</summary>
        void TickSession()
        {
            if (!_quitHooked)
            {
                _quitHooked = true;
                Application.wantsToQuit += OnWantsToQuit;
            }

            if (_sessionUserMessages == 0)
                return;
            if (Time.unscaledTime - _sessionLastMessageAt < SessionMemories.IdleSeconds)
                return;
            if (_conversation != null && _conversation.IsBusy)
                return;
            EndSession("a long pause", SessionMemories.DefaultTimeoutSeconds, null);
        }

        void UnhookSession()
        {
            if (_quitHooked)
                Application.wantsToQuit -= OnWantsToQuit;
            _quitHooked = false;
        }

        /// <summary>
        /// Ends the session now, before the persona changes: the request leaves with the old
        /// persona's model and privacy, and the memories go into the old persona's store.
        /// Called by the settings panel just before a persona switch.
        /// </summary>
        public void EndSessionForSwitch()
        {
            EndSession("a persona switch", SessionMemories.DefaultTimeoutSeconds, null);
        }

        /// <summary>Forgets the running session without asking for memories (the transcript was cleared).</summary>
        void DropSession()
        {
            _sessionId = string.Empty;
            _sceneDigest.Reset();
            _sessionUserMessages = 0;
            _sessionStartLine = _conversation != null ? _conversation.Lines.Count : 0;
            if (_conversation != null)
                _conversation.HistoryStart = 0;
            _sessionPrivacy.Reset();
        }

        bool OnWantsToQuit()
        {
            if (_quitAnswered || !_alive || !SessionMemories.Qualifies(_sessionUserMessages))
                return true;

            // Ask once, wait a few seconds at most, then quit whatever happened.
            _quitAnswered = true;
            var started = EndSession("quitting", SessionMemories.QuitTimeoutSeconds, Application.Quit);
            return !started;
        }

        /// <summary>
        /// Starts the one request for this session's memories. Returns false when there was
        /// nothing to ask (too short, no provider). <paramref name="done"/> runs when the request
        /// is over, also when it failed or timed out.
        /// </summary>
        bool EndSession(string why, float timeoutSeconds, Action done, bool modeSwitch = false)
        {
            var userMessages = _sessionUserMessages;
            var startLine = _sessionStartLine;
            var keptLocal = _sessionPrivacy.KeptLocal;
            var sessionIntimate = _sessionPrivacy.Intimate;
            var sessionId = SessionId;
            DropSession();
            if (!SessionMemories.Qualifies(userMessages) || _conversation == null || settings == null || _registry == null)
                return false;

            var privacy = GetComponent<IPrivacyMode>();
            var keepsLocalNow = IntimateExpressions.KeepsLocal(privacy != null && privacy.PrivateMode);
            var close = SessionClosePlan.For(
                keptLocal, sessionIntimate, keepsLocalNow, IntimateExpressions.Active, modeSwitch);
            var lines = _conversation.Lines;

            var publicMessages = new List<ChatMessage>();
            SessionLineFilter.AppendPublic(publicMessages, lines, startLine);
            var privateMessages = new List<ChatMessage>();
            SessionLineFilter.AppendPrivate(privateMessages, lines, startLine);
            var publicTranscript = SessionMemories.BuildTranscript(publicMessages, WorldPromptNow.HerName);
            var privateTranscript = SessionMemories.BuildTranscript(privateMessages, WorldPromptNow.HerName);
            if (publicTranscript.Length == 0 && privateTranscript.Length == 0)
                return false;

            IChatProvider publicProvider = null;
            IChatProvider privateProvider = null;
            if (publicTranscript.Length > 0 && close.UsePublicProvider)
            {
                var publicId = PrivateChatRouting.ProviderId(false, settings.providerId, settings.privateEndpointType);
                if (_registry.TryGet(publicId, out var provider) && PisaraReader.MayUse(provider, false))
                    publicProvider = provider;
            }

            if (privateTranscript.Length > 0 || keptLocal)
            {
                var privateId = PrivateChatRouting.ProviderId(true, settings.providerId, settings.privateEndpointType);
                if (_registry.TryGet(privateId, out var provider) && PisaraReader.MayUse(provider, true))
                    privateProvider = provider;
            }

            if (publicProvider == null && privateProvider == null)
                return false;

            var store = MemoryRuntime.Store;
            if (store == null)
                return false;

            SessionHandoff.ClearSession(sessionId);
            PendingSession publicPending = null;
            PendingSession privatePending = null;
            var momentKind = close.MomentKind;
            if (publicProvider != null)
            {
                publicPending = SessionHandoff.SaveAt(
                    SessionHandoff.PathFor(MemoryPaths.Folder(), sessionId + "pub"),
                    publicTranscript, WorldPromptNow.HerName, publicProvider.ProviderId, store,
                    why, userMessages, false, false, sessionId, momentKind, (int)PrivateChapterNow.Hint);
            }

            if (privateProvider != null)
            {
                privatePending = SessionHandoff.SaveAt(
                    SessionHandoff.PathFor(MemoryPaths.Folder(), sessionId + "prv"),
                    privateTranscript, WorldPromptNow.HerName, privateProvider.ProviderId, store,
                    why, userMessages, true, close.Intimate, sessionId, momentKind);
            }

            _sessionsCapturing.Add(sessionId);
            // JUH-233: the store and the setting of this session, read now. A persona switch ends
            // the session just before the switch, and the private part runs after an await, when
            // MemoryRuntime.Store is already the next persona's.
            CaptureSplit(publicProvider, publicTranscript, privateProvider, privateTranscript,
                WorldPromptNow.HerName, userMessages, timeoutSeconds, why, momentKind, PrivateChapterNow.Hint,
                store, publicPending, privatePending, sessionId, done);
            return true;
        }

        async void CaptureSplit(IChatProvider publicProvider, string publicTranscript,
            IChatProvider privateProvider, string privateTranscript, string herName,
            int userMessages, float timeoutSeconds, string why, string momentKind, PrivateChapterHint publicHint,
            MemoryStore store, PendingSession publicPending, PendingSession privatePending, string sessionId, Action done)
        {
            try
            {
                if (publicProvider != null && publicTranscript.Length > 0)
                    await CapturePart(publicProvider, publicTranscript, herName, userMessages, false, false,
                        momentKind, publicHint, store, timeoutSeconds, why, publicPending);
                if (privateProvider != null && privateTranscript.Length > 0)
                    await CapturePart(privateProvider, privateTranscript, herName, userMessages, true,
                        string.Equals(momentKind, "intimate", StringComparison.OrdinalIgnoreCase),
                        momentKind, publicHint, store, timeoutSeconds, why, privatePending);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Session memories: split capture failed (" + e.GetType().Name + ")");
            }
            finally
            {
                _sessionsCapturing.Remove(sessionId);
                if (done != null)
                    done();
            }
        }

        async System.Threading.Tasks.Task CapturePart(IChatProvider provider, string transcript, string herName,
            int userMessages, bool keepsLocal, bool intimateActive, string momentKind, PrivateChapterHint publicHint,
            MemoryStore store, float timeoutSeconds, string why, PendingSession pending)
        {
            var askThread = keepsLocal && herName.Length > 0 && PisaraSwitches.World && PisaraSwitches.AwayEvents;
            var stored = await SessionMemories.CaptureAsync(
                provider, transcript, herName, userMessages, keepsLocal, intimateActive, store,
                timeoutSeconds, CancellationToken.None, askThread, null, momentKind, publicHint);
            Debug.Log("Session memories (" + (keepsLocal ? "private" : "public") + "): "
                + stored.Memories.Count + " stored after " + why + " (" + userMessages + " messages)"
                + (askThread ? ", new thread: " + (stored.Thread != null ? "yes" : "no") : string.Empty));

            var timeline = RelationshipTimeline.ForStore(store);
            var applied = timeline.ApplySession(stored, keepsLocal, DateTime.UtcNow, store);
            if (applied.Added + applied.Updated + applied.Resolved > 0)
                Debug.Log("Relationship timeline (" + (keepsLocal ? "private" : "public") + "): after " + why
                    + " " + applied.Added + " added, " + applied.Updated + " updated, " + applied.Resolved + " resolved");

            if (stored.Answered)
                SessionHandoff.Clear(pending);
        }

        async void CaptureSession(IChatProvider provider, string transcript, string herName, int userMessages, bool keepsLocal,
            MemoryStore store, float timeoutSeconds, string why, PendingSession pending, string sessionId, Action done)
        {
            try
            {
                // A new thread in her own life only for a persona, while both world switches are on.
                var askThread = herName.Length > 0 && PisaraSwitches.World && PisaraSwitches.AwayEvents;
                var stored = await SessionMemories.CaptureAsync(
                    provider, transcript, herName, userMessages, keepsLocal, IntimateExpressions.Active, store, timeoutSeconds, CancellationToken.None, askThread);
                Debug.Log("Session memories: " + stored.Memories.Count + " stored after " + why + " (" + userMessages + " messages)"
                    + (askThread ? ", new thread: " + (stored.Thread != null ? "yes" : "no") : string.Empty));

                // JUH-134: the session summary is not enough on its own; keep a dated
                // relationship entry that Pisara reseeding and the short-term fade cannot remove.
                // JUH-141: corrections ("update m1") and closed promises ("resolved m2") too.
                var timeline = RelationshipTimeline.ForStore(store);
                var applied = timeline.ApplySession(stored, keepsLocal, DateTime.UtcNow, store);
                if (applied.Added + applied.Updated + applied.Resolved > 0)
                    Debug.Log("Relationship timeline: after " + why + " " + applied.Added + " added, " + applied.Updated + " updated, " + applied.Resolved + " resolved");

                // Only a real answer clears the handoff. A timeout stays pending for startup.
                if (stored.Answered)
                    SessionHandoff.Clear(pending);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Session memories: failed (" + e.GetType().Name + ")");
            }

            _sessionsCapturing.Remove(sessionId);
            if (done != null)
                done();
        }
    }

    /// <summary>
    /// Which transcript lines a session-end request may carry. Local-only lines (adult
    /// interaction turns) stay in a local request and are left out of a cloud one.
    /// </summary>
    public static class SessionLineFilter
    {
        public static bool AnyLocalOnly(IReadOnlyList<ChatLine> lines, int start)
        {
            if (lines == null)
                return false;
            var first = start < 0 ? 0 : start;
            for (var i = first; i < lines.Count; i++)
            {
                var line = lines[i];
                if (line != null && line.LocalOnly && line.KeepInHistory && !string.IsNullOrEmpty(line.Text))
                    return true;
            }

            return false;
        }

        /// <summary>A session that contains a local-only turn stays local at its end.</summary>
        public static bool MustStayLocal(bool keptLocal, bool transcriptHasLocalOnly, bool keepsLocalNow)
        {
            return keptLocal || transcriptHasLocalOnly || keepsLocalNow;
        }

        public static void Append(List<ChatMessage> messages, IReadOnlyList<ChatLine> lines, int start, bool includeLocalOnly)
        {
            if (messages == null || lines == null)
                return;
            var first = start < 0 ? 0 : start;
            if (first > lines.Count)
                first = lines.Count;
            for (var i = first; i < lines.Count; i++)
            {
                var line = lines[i];
                if (line == null || line.Kind == ChatLineKind.System || line.Streaming || !line.KeepInHistory)
                    continue;
                if (!includeLocalOnly && line.LocalOnly)
                    continue;
                if (string.IsNullOrEmpty(line.Text))
                    continue;
                var role = line.Kind == ChatLineKind.User ? ChatRole.User : ChatRole.Assistant;
                messages.Add(new ChatMessage(role, line.Text));
            }
        }

        /// <summary>Only the lines that already went to the cloud.</summary>
        public static void AppendPublic(List<ChatMessage> messages, IReadOnlyList<ChatLine> lines, int start)
        {
            AppendWhere(messages, lines, start, false);
        }

        /// <summary>Only the lines that stayed local.</summary>
        public static void AppendPrivate(List<ChatMessage> messages, IReadOnlyList<ChatLine> lines, int start)
        {
            AppendWhere(messages, lines, start, true);
        }

        static void AppendWhere(List<ChatMessage> messages, IReadOnlyList<ChatLine> lines, int start, bool localOnly)
        {
            if (messages == null || lines == null)
                return;
            var first = start < 0 ? 0 : start;
            if (first > lines.Count)
                first = lines.Count;
            for (var i = first; i < lines.Count; i++)
            {
                var line = lines[i];
                if (line == null || line.Kind == ChatLineKind.System || line.Streaming || !line.KeepInHistory)
                    continue;
                if (line.LocalOnly != localOnly || string.IsNullOrEmpty(line.Text))
                    continue;
                var role = line.Kind == ChatLineKind.User ? ChatRole.User : ChatRole.Assistant;
                messages.Add(new ChatMessage(role, line.Text));
            }
        }
    }
}
