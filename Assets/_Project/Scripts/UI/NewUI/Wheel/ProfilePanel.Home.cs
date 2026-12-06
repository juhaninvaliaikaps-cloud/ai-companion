using System;
using System.Collections.Generic;
using AICompanion.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace AICompanion.NewUI.Wheel
{
    /// <summary>JUH-279: one framing in the picker, with the pack's words.</summary>
    public sealed class ProfileHomeFraming
    {
        public string Id = string.Empty;
        public string Label = string.Empty;
        public string Description = string.Empty;
    }

    /// <summary>JUH-279: one installed home pack, as its card shows it.</summary>
    public sealed class ProfileHomePack
    {
        public string Id = string.Empty;
        public string Name = string.Empty;
        public string Description = string.Empty;
        public string LivingLabel = string.Empty;
        public bool Locked;
        public readonly List<ProfileHomeFraming> Framings = new List<ProfileHomeFraming>();
    }

    /// <summary>JUH-279: the Home section of her profile (Her world tab).</summary>
    public sealed class ProfileHome
    {
        public const string OwnWorld = "Her own world";

        public string Current = OwnWorld;
        public string CurrentPackId = string.Empty;
        public string CurrentFraming = string.Empty;
        public readonly List<ProfileHomePack> Packs = new List<ProfileHomePack>();

        /// <summary>Earlier homes, as her past: "The Lapland cabin: Dec 5 to Jan 20".</summary>
        public readonly List<string> Past = new List<string>();

        public bool LivesAtHome => CurrentPackId.Length > 0;

        /// <summary>Builds the section from the installed packs and her home state (pure, for tests).</summary>
        public static ProfileHome Build(IReadOnlyList<HomePack> packs, HomeState state, IPackOwnership ownership)
        {
            var home = new ProfileHome();
            ownership = ownership ?? new AllPacksOwned();
            if (packs != null)
            {
                foreach (var pack in packs)
                {
                    var card = new ProfileHomePack
                    {
                        Id = pack.Id,
                        Name = pack.Name,
                        Description = pack.Description,
                        LivingLabel = pack.LivingLabel,
                        Locked = ownership.AccessTo(pack.Id) != PackAccess.Owned,
                    };
                    foreach (var id in HomeFramings.All)
                    {
                        var framing = pack.Framing(id);
                        if (framing != null && framing.id == id)
                            card.Framings.Add(new ProfileHomeFraming { Id = id, Label = framing.label, Description = framing.description });
                    }

                    home.Packs.Add(card);
                    if (state != null && state.LivesAtHome && state.packId == pack.Id && !card.Locked)
                    {
                        home.Current = pack.LivingLabel;
                        home.CurrentPackId = pack.Id;
                        var framing = pack.Framing(state.framing);
                        home.CurrentFraming = framing != null ? framing.label : string.Empty;
                    }
                }
            }

            if (state != null && state.chapters != null)
            {
                foreach (var chapter in state.chapters)
                {
                    if (chapter == null || chapter.packId == home.CurrentPackId || string.IsNullOrEmpty(chapter.leftUtc))
                        continue;
                    var name = chapter.packId;
                    foreach (var card in home.Packs)
                    {
                        if (card.Id == chapter.packId)
                            name = card.Name;
                    }

                    home.Past.Add(name + ": " + HomeText.Span(chapter.First, chapter.Left));
                }
            }

            return home;
        }
    }

    public sealed partial class ProfilePanel
    {
        /// <summary>JUH-279: the user moves her in (pack id, framing id).</summary>
        public Action<string, string> MoveIn;

        /// <summary>JUH-279: the user moves her back to her own world.</summary>
        public Action MoveOut;

        /// <summary>JUH-279 phase 2: true when moving in again can reuse a saved reading (pack id, framing id).</summary>
        public Func<string, string, bool> HasSavedReading;

        /// <summary>JUH-279 phase 2: starts the move-in reading (pack id, framing id); the callback gets the draft or why there is none.</summary>
        public Action<string, string, Action<HomeReading, string>> ReadHome;

        /// <summary>JUH-279 phase 2: drops a reading that is still running.</summary>
        public Action CancelHomeRead;

        /// <summary>
        /// JUH-279 phase 2: moves her in with the reading the user accepted (pack id, framing id, reading). False when the
        /// move was refused (her description changed, or the home isn't available): the preview then keeps the draft.
        /// </summary>
        public Func<string, string, HomeReading, bool> MoveInWithReading;

        /// <summary>JUH-279 phase 2: true while a correction must keep the reading local (private mode or the 18+ gate).</summary>
        public Func<bool> HomeKeepsLocalNow;

        /// <summary>JUH-279 phase 3: the needs with a button ("Chop firewood") while she lives at a home and Home needs is on.</summary>
        public Func<List<HomeNeed>> HomeNeedActions;

        /// <summary>JUH-279 phase 3: the user pressed a need's button (need id).</summary>
        public Action<string> UseHomeNeed;

        /// <summary>JUH-279 phase 3: the "Home needs" setting, and changing it.</summary>
        public Func<bool> HomeNeedsOn;

        public Action<bool> SetHomeNeeds;

        enum HomeStage
        {
            Pick,
            Reading,
            Preview,
            Failed,
        }

        string _homePick = string.Empty;
        string _homeFraming = HomeFramings.Default;
        HomeStage _homeStage = HomeStage.Pick;
        HomeReading _homeDraft;
        string _homeFailure = string.Empty;
        string _homeNote = string.Empty;
        int _homeReadId;

        static readonly Color HomeTint = new Color32(255, 186, 120, 255);

        /// <summary>The Home card, first on the Her world tab: where she lives, and the move in or out.</summary>
        void BuildHome(ProfileHome home)
        {
            if (home == null || (home.Packs.Count == 0 && !home.LivesAtHome))
                return;
            var box = _ribbon ? BeginWorldCard("Home", RibbonGlyph.Mark.Door, HomeTint) : Begin();
            if (!_ribbon)
                Heading("Home");
            HomeLine(home.Current, true);
            if (home.LivesAtHome && home.CurrentFraming.Length > 0)
                HomeLine(home.CurrentFraming, false);

            if (home.LivesAtHome)
            {
                // JUH-279 phase 3: the user's part of the house's needs. Atmosphere only: nothing bad happens without it.
                var actions = HomeNeedActions != null ? HomeNeedActions() : null;
                if (actions != null)
                {
                    foreach (var need in actions)
                    {
                        var id = need.id;
                        HomeButton(need.action.label.Trim(), () =>
                        {
                            UseHomeNeed?.Invoke(id);
                            RefreshHome();
                        });
                    }
                }

                if (HomeNeedsOn != null)
                {
                    var on = HomeNeedsOn();
                    HomeButton(on ? "Home needs: on" : "Home needs: off", () =>
                    {
                        SetHomeNeeds?.Invoke(!on);
                        RefreshHome();
                    });
                }

                HomeButton("Move back to her own world", () =>
                {
                    MoveOut?.Invoke();
                    RefreshHome();
                });
            }
            else
            {
                foreach (var pack in home.Packs)
                    HomePackCard(pack);
            }

            if (home.Past.Count > 0)
            {
                HomeLine("Her past homes", true);
                foreach (var line in home.Past)
                    HomeLine(line, false);
            }

            if (_ribbon)
                EndWorldCard(box);
            else
                End(box);
        }

        void HomePackCard(ProfileHomePack pack)
        {
            HomeLine(pack.Name, true);
            HomeLine(pack.Description, false);
            if (pack.Locked)
            {
                HomeLine("Locked: get the full game to move in.", false);
                return;
            }

            if (_homePick != pack.Id)
            {
                HomeButton("Move her in...", () =>
                {
                    _homePick = pack.Id;
                    _homeFraming = HomeFramings.Default;
                    Rebuild(_ribbon ? _content.anchoredPosition.y : 0f);
                });
                return;
            }

            if (_homeStage == HomeStage.Reading)
            {
                HomeLine("Reading her new life here…", true);
                HomeLine("Her past, her days here, what she brings and how she stays in touch. Nothing changes until you save it.", false);
                HomeButton("Cancel", CancelHome);
                return;
            }

            if (_homeStage == HomeStage.Preview && _homeDraft != null)
            {
                HomePreview(pack);
                return;
            }

            if (_homeStage == HomeStage.Failed)
            {
                HomeLine("The reading didn't work", true);
                HomeLine(_homeFailure, false);
                HomeButton("Try again", () => StartHomeReading(pack.Id, _homeFraming));
                var failedPack = pack.Id;
                HomeButton("Move in without the reading", () =>
                {
                    var framingId = _homeFraming;
                    ResetHomeFlow();
                    MoveIn?.Invoke(failedPack, framingId);
                    RefreshHome();
                });
                HomeButton("Cancel", CancelHome);
                return;
            }

            // The framing is chosen before anything is written: moved in is preselected.
            HomeLine("How does she come to live here?", true);
            ProfileHomeFraming chosen = null;
            foreach (var framing in pack.Framings)
            {
                var selected = framing.Id == _homeFraming;
                if (selected)
                    chosen = framing;
                var id = framing.Id;
                HomeButton((selected ? "● " : "○ ") + framing.Label, () =>
                {
                    _homeFraming = id;
                    Rebuild(_ribbon ? _content.anchoredPosition.y : 0f);
                });
            }

            if (chosen != null)
                HomeLine(chosen.Description, false);
            var packId = pack.Id;
            var reuse = HasSavedReading != null && HasSavedReading(packId, _homeFraming);
            if (reuse)
                HomeLine("Her move-in reading from before is kept, so she moves straight back in.", false);
            HomeButton(reuse || ReadHome == null ? "Move in" : "Move in...", () =>
            {
                var framingId = _homeFraming;
                if (reuse || ReadHome == null)
                {
                    ResetHomeFlow();
                    MoveIn?.Invoke(packId, framingId);
                    RefreshHome();
                    return;
                }

                // JUH-279 phase 2: read her new life first; nothing is written until the user saves the preview.
                StartHomeReading(packId, framingId);
            });
            HomeButton("Cancel", CancelHome);
        }

        void StartHomeReading(string packId, string framingId)
        {
            _homeStage = HomeStage.Reading;
            _homeDraft = null;
            _homeFailure = string.Empty;
            _homeNote = string.Empty;
            var id = ++_homeReadId;
            Rebuild(_ribbon ? _content.anchoredPosition.y : 0f);
            ReadHome?.Invoke(packId, framingId, (reading, failure) =>
            {
                // A reading the user cancelled or started again reports nothing.
                if (id != _homeReadId || _homeStage != HomeStage.Reading || _homePick != packId)
                    return;
                _homeDraft = reading;
                _homeFailure = string.IsNullOrEmpty(failure) ? "No model answered." : failure;
                _homeStage = reading != null ? HomeStage.Preview : HomeStage.Failed;
                if (Visible)
                    Rebuild(_ribbon ? _content.anchoredPosition.y : 0f);
            });
        }

        /// <summary>Cancel at any point: the reading is dropped and she stays as she was.</summary>
        void CancelHome()
        {
            if (_homeStage == HomeStage.Reading)
                CancelHomeRead?.Invoke();
            ResetHomeFlow();
            Rebuild(_ribbon ? _content.anchoredPosition.y : 0f);
        }

        void ResetHomeFlow()
        {
            _homeReadId++;
            _homePick = string.Empty;
            _homeStage = HomeStage.Pick;
            _homeDraft = null;
            _homeFailure = string.Empty;
            _homeNote = string.Empty;
        }

        /// <summary>
        /// JUH-279 phase 2: the reading as the user sees it before saving. Every line is an editable field: clearing
        /// one removes it, and the empty field under a section adds one. Save moves her in with it; Read again asks the
        /// model again; Cancel drops it and she stays as she was.
        /// </summary>
        void HomePreview(ProfileHomePack pack)
        {
            HomeLine("Her new life here", true);
            HomeLine("Read it, and correct anything that isn't her. Her personality and voice don't change.", false);
            HomeSection("Her past", HomeReadingSection.Past);
            HomeSection("Her life here", HomeReadingSection.Present);
            HomeSection("What she brought", HomeReadingSection.Brought);
            HomeSection("Her old world", HomeReadingSection.Ties);
            HomeSection("Going on here", HomeReadingSection.Threads);
            HomeLine("How it began (her first memory here)", true);
            HomeField(_homeDraft.story, true, text => HomeReadingCorrections.SetStory(_homeDraft, text, KeepsLocalNow()));
            if (_homeDraft.keepsLocal)
                HomeLine("This stays on this PC: it was read or corrected in private mode or with 18+ open.", false);

            if (_homeNote.Length > 0)
                HomeLine(_homeNote, false);

            var packId = pack.Id;
            HomeButton("Save and move in", () =>
            {
                var moved = MoveInWithReading != null && MoveInWithReading(packId, _homeFraming, _homeDraft);
                if (!moved)
                {
                    // Refused: keep her corrected draft on screen, and say why.
                    _homeNote = "She couldn't move in with this reading: her description changed, or this home isn't available now. "
                        + "Read again, or cancel.";
                    Rebuild(_ribbon ? _content.anchoredPosition.y : 0f);
                    return;
                }

                ResetHomeFlow();
                RefreshHome();
            });
            HomeButton("Read again", () => StartHomeReading(packId, _homeFraming));
            HomeButton("Cancel", CancelHome);
        }

        void HomeSection(string title, HomeReadingSection section)
        {
            HomeLine(title, true);
            var count = section == HomeReadingSection.Threads
                ? (_homeDraft.threads != null ? _homeDraft.threads.Count : 0)
                : _homeDraft.Lines(section).Count;
            for (var i = 0; i < count; i++)
            {
                var index = i;
                var text = section == HomeReadingSection.Threads ? _homeDraft.threads[i].text : _homeDraft.Lines(section)[i];
                HomeField(text, false, value =>
                {
                    var removed = string.IsNullOrWhiteSpace(value);
                    if (HomeReadingCorrections.SetLine(_homeDraft, section, index, value, KeepsLocalNow()) && removed)
                        RebuildLater();
                });
            }

            if (count < HomeReading.Max(section))
            {
                HomeField(string.Empty, false, value =>
                {
                    if (HomeReadingCorrections.AddLine(_homeDraft, section, value, KeepsLocalNow()))
                        RebuildLater();
                }, "Add a line…");
            }
        }

        bool KeepsLocalNow()
        {
            return HomeKeepsLocalNow == null || HomeKeepsLocalNow();
        }

        bool _homeRebuildPending;

        /// <summary>A line was added or removed: rebuild on the next frame, after the field has finished its own event.</summary>
        void RebuildLater()
        {
            _homeRebuildPending = true;
        }

        /// <summary>Called every frame by the host while the panel shows.</summary>
        public void Tick()
        {
            UpdateHome();
        }

        /// <summary>True while a text field on this panel has the keyboard.</summary>
        public bool Typing
        {
            get
            {
                var events = EventSystem.current;
                var selected = events != null ? events.currentSelectedGameObject : null;
                if (selected == null || !selected.transform.IsChildOf(_root))
                    return false;
                var field = selected.GetComponent<TMP_InputField>();
                return field != null && field.isFocused;
            }
        }

        /// <summary>Applies a pending rebuild from a Home field.</summary>
        void UpdateHome()
        {
            if (!_homeRebuildPending)
                return;
            _homeRebuildPending = false;
            if (Visible)
                Rebuild(_ribbon ? _content.anchoredPosition.y : 0f);
        }

        void HomeField(string text, bool story, Action<string> onEdit, string placeholder = "")
        {
            var x = _ribbon ? WorldTextX : Pad;
            var width = _ribbon ? WorldTextWidth : TextWidth;
            var height = (story ? 118f : 52f) * _scale;
            var field = HappiUiKit.Input(_content, story ? "Home story" : "Home line", placeholder, 13f * _scale, false);
            field.lineType = TMP_InputField.LineType.MultiLineSubmit;
            field.characterLimit = story ? HomeReading.MaxStoryLength : HomeReading.MaxLineLength;
            if (field.textComponent != null)
                field.textComponent.textWrappingMode = TextWrappingModes.Normal;
            field.SetTextWithoutNotify(text ?? string.Empty);
            field.onEndEdit.AddListener(value => onEdit(value));
            HappiUiKit.Place((RectTransform)field.transform, x, _y, width, height);
            _y += height + Gap * 0.5f;
        }

        /// <summary>After a move: gather the data again (her home and memories changed), then rebuild.</summary>
        void RefreshHome()
        {
            if (_source != null)
                _data = _source() ?? _data;
            Rebuild(_ribbon ? _content.anchoredPosition.y : 0f);
        }

        void HomeLine(string text, bool bold)
        {
            if (string.IsNullOrEmpty(text))
                return;
            if (_ribbon)
                WorldLine(bold ? "Home heading" : "Home text", text, WorldTextX, WorldTextWidth, bold ? 15f : 14f, bold);
            else if (bold)
                SubHeading(text);
            else
                Paragraph(text, true);
        }

        void HomeButton(string label, Action onClick)
        {
            if (!_ribbon)
            {
                Button(label, onClick);
                return;
            }

            var height = 28f * _scale;
            var button = HappiUiKit.Button(_content, "Home button", HappiUiKit.Literal(label), 13f * _scale, onClick);
            StyleRibbonButton(button);
            HappiUiKit.Place(button.Rect, WorldTextX, _y + 2f * _scale, Mathf.Min(WorldTextWidth, 240f * _scale), height);
            _y += height + Gap;
        }
    }
}
