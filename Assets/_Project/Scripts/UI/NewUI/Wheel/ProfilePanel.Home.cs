using System;
using System.Collections.Generic;
using AICompanion.Core;
using UnityEngine;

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

                    home.Past.Add(name + ": " + HomeText.Day(chapter.First) + " to " + HomeText.Day(chapter.Left));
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

        string _homePick = string.Empty;
        string _homeFraming = HomeFramings.Default;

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
            HomeButton("Move in", () =>
            {
                var framingId = _homeFraming;
                _homePick = string.Empty;
                MoveIn?.Invoke(packId, framingId);
                RefreshHome();
            });
            HomeButton("Cancel", () =>
            {
                _homePick = string.Empty;
                Rebuild(_ribbon ? _content.anchoredPosition.y : 0f);
            });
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
