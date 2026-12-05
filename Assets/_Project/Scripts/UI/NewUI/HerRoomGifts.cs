using System;
using System.Collections.Generic;
using AICompanion.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AICompanion.NewUI
{
    /// <summary>
    /// JUH-250 phase 4, gifts and room memory in the room view. The catalogue panel (Jussi's approved
    /// mockup: a Ribbon panel of cards using the room's own furniture sprites, a GIFT badge, and
    /// "Place in room"), giving and moving a gift between its allowed spots, and the gift line for the
    /// chat snapshot. The rules and the saved state are in Core (<see cref="GiftBook"/>,
    /// <see cref="RoomPlacements"/>, <see cref="GiftLikes"/>, <see cref="GiftKinds"/>).
    /// </summary>
    public sealed class HerRoomGifts
    {
        const int Columns = 4;
        static readonly Color Gold = new Color32(255, 202, 34, 255);
        static readonly Color Card = new Color32(30, 36, 46, 255);
        static readonly Color CardLabel = new Color32(24, 28, 36, 255);
        static readonly string[] Shown =
        {
            "room_bed", "room_desk_pc", "room_lamp", "room_wardrobe", "room_rug", "room_pouf",
            "room_fireplace_unlit", "room_book_plant_bench", "room_hobby_piano",
        };

        RoomCatalog _catalog;
        GiftBook _book = new GiftBook();
        RoomPlacements _placements = new RoomPlacements();
        string _bookPath;
        string _placementPath;
        string _selected;

        RectTransform _panel;
        readonly Dictionary<string, Image> _cardFrames = new Dictionary<string, Image>(StringComparer.Ordinal);
        readonly Dictionary<string, TextMeshProUGUI> _cardTags = new Dictionary<string, TextMeshProUGUI>(StringComparer.Ordinal);
        HappiButton _place;
        readonly List<HappiButton> _spotButtons = new List<HappiButton>();

        /// <summary>Draw this gift at this spot (null spot: hide it).</summary>
        public Action<string, string> Show;

        /// <summary>An event for the snapshot.</summary>
        public Action<RoomEvent> Noted;

        /// <summary>A new gift was given (item, spot): the view sends her the chat event line.</summary>
        public Action<string, string> Given;

        /// <summary>The gift the latest gift event is about, for the snapshot's words.</summary>
        public RoomPiece LastGift { get; private set; }

        public RoomCatalog Catalog => _catalog;

        /// <summary>Her character sheet and description, to judge whether she likes a gift.</summary>
        public Func<CharacterSheet> Sheet;
        public Func<string> Description;

        /// <summary>The gift line for the snapshot (written when the gifts change or the room opens).</summary>
        public string Line { get; private set; }

        public bool PanelOpen => _panel != null && _panel.gameObject.activeSelf;

        public void Build(RectTransform frame, RoomCatalog catalog)
        {
            _catalog = catalog;
            var open = HappiUiKit.Button(frame, "Furniture catalogue", "Catalogue", HappiTheme.Current.FontBody * 0.85f, () => SetPanel(!PanelOpen));
            open.Rect.anchorMin = open.Rect.anchorMax = new Vector2(1f, 1f);
            open.Rect.pivot = new Vector2(1f, 1f);
            open.Rect.anchoredPosition = new Vector2(-128f, -5f);
            open.Rect.sizeDelta = new Vector2(86f, 24f);

            var panelImage = HappiUiKit.Panel(frame, "Catalogue panel", RibbonMenu.Ink, true);
            RibbonShape.Apply(panelImage, false);
            _panel = panelImage.rectTransform;
            _panel.anchorMin = new Vector2(0.12f, 0.1f);
            _panel.anchorMax = new Vector2(0.88f, 0.9f);
            _panel.offsetMin = _panel.offsetMax = Vector2.zero;

            var tag = HappiUiKit.Panel(_panel, "Her room tag", new Color32(12, 14, 18, 255), false).rectTransform;
            tag.anchorMin = tag.anchorMax = new Vector2(0f, 1f);
            tag.pivot = new Vector2(0f, 1f);
            tag.anchoredPosition = new Vector2(18f, -16f);
            tag.sizeDelta = new Vector2(92f, 24f);
            var tagText = HappiUiKit.Text(tag, "Tag", "HER ROOM", HappiTheme.Current.FontBody * 0.75f, HappiTheme.Current.Text, TextAlignmentOptions.Center, true);
            HappiUiKit.Stretch(tagText.rectTransform, 0f, 0f, 0f, 0f);
            var accent = HappiUiKit.Panel(tag, "Accent", Gold, false).rectTransform;
            accent.anchorMin = new Vector2(0f, 0f);
            accent.anchorMax = new Vector2(0f, 1f);
            accent.sizeDelta = new Vector2(4f, 0f);
            accent.anchoredPosition = new Vector2(2f, 0f);

            var title = HappiUiKit.Text(_panel, "Title", "Furniture catalogue", HappiTheme.Current.FontTitle * 1.3f, HappiTheme.Current.Text, TextAlignmentOptions.MidlineLeft, true);
            title.fontStyle = FontStyles.Bold | FontStyles.Italic;
            var titleRect = title.rectTransform;
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.pivot = new Vector2(0f, 1f);
            titleRect.anchoredPosition = new Vector2(122f, -8f);
            titleRect.sizeDelta = new Vector2(-170f, 40f);

            var close = HappiUiKit.Button(_panel, "Close the catalogue", "×", HappiTheme.Current.FontTitle, () => SetPanel(false));
            close.Rect.anchorMin = close.Rect.anchorMax = new Vector2(1f, 1f);
            close.Rect.pivot = new Vector2(1f, 1f);
            close.Rect.anchoredPosition = new Vector2(-14f, -14f);
            close.Rect.sizeDelta = new Vector2(28f, 26f);

            var grid = HappiUiKit.Rect(_panel, "Cards");
            HappiUiKit.Stretch(grid, 18f, 58f, 18f, 58f);
            var layout = grid.gameObject.AddComponent<GridLayoutGroup>();
            layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            layout.constraintCount = Columns;
            layout.spacing = new Vector2(10f, 10f);
            layout.cellSize = new Vector2(120f, 96f);

            var ids = new List<string>();
            foreach (var piece in catalog.Pieces)
            {
                if (piece != null && piece.gift)
                    ids.Add(piece.id);
            }

            ids.AddRange(Shown);
            foreach (var id in ids)
                AddCard(grid, catalog.Find(id));

            _place = HappiUiKit.Button(_panel, "Place in room", "+  Place in room", HappiTheme.Current.FontBody, OnPlace);
            _place.Rect.anchorMin = _place.Rect.anchorMax = new Vector2(1f, 0f);
            _place.Rect.pivot = new Vector2(1f, 0f);
            _place.Rect.anchoredPosition = new Vector2(-18f, 14f);
            _place.Rect.sizeDelta = new Vector2(170f, 32f);
            _place.Image.color = RibbonMenu.Cyan;
            _place.Label.color = RibbonMenu.Ink;
            _panel.gameObject.SetActive(false);
        }

        void AddCard(RectTransform grid, RoomPiece piece)
        {
            if (piece == null)
                return;
            var frame = HappiUiKit.Panel(grid, piece.id, Card, true);
            var button = frame.gameObject.AddComponent<Button>();
            var id = piece.id;
            button.onClick.AddListener(() => Select(id));
            var picture = new GameObject("Picture", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            picture.transform.SetParent(frame.transform, false);
            picture.raycastTarget = false;
            picture.texture = Resources.Load<Texture2D>(piece.ResourcePath);
            HappiUiKit.Stretch(picture.rectTransform, 8f, 6f, 8f, 26f);
            var fit = picture.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            if (picture.texture != null)
                fit.aspectRatio = picture.texture.width / (float)picture.texture.height;
            var label = HappiUiKit.Panel(frame.transform, "Label", CardLabel, false).rectTransform;
            label.anchorMin = new Vector2(0f, 0f);
            label.anchorMax = new Vector2(1f, 0f);
            label.pivot = new Vector2(0.5f, 0f);
            label.sizeDelta = new Vector2(0f, 22f);
            var name = HappiUiKit.Text(label, "Name", string.IsNullOrEmpty(piece.label) ? piece.id : piece.label,
                HappiTheme.Current.FontBody * 0.85f, HappiTheme.Current.Text, TextAlignmentOptions.MidlineLeft, true);
            HappiUiKit.Stretch(name.rectTransform, 8f, 0f, 4f, 0f);
            var badge = HappiUiKit.Text(frame.transform, "Badge", piece.gift ? "GIFT" : string.Empty, HappiTheme.Current.FontBody * 0.7f,
                RibbonMenu.Ink, TextAlignmentOptions.Center, true);
            var badgeRect = badge.rectTransform;
            badgeRect.anchorMin = badgeRect.anchorMax = new Vector2(1f, 1f);
            badgeRect.pivot = new Vector2(1f, 1f);
            badgeRect.anchoredPosition = new Vector2(-4f, -4f);
            badgeRect.sizeDelta = new Vector2(64f, 16f);
            if (piece.gift)
            {
                var back = HappiUiKit.Panel(frame.transform, "Badge back", Gold, false).rectTransform;
                back.anchorMin = back.anchorMax = new Vector2(1f, 1f);
                back.pivot = new Vector2(1f, 1f);
                back.anchoredPosition = new Vector2(-4f, -4f);
                back.sizeDelta = new Vector2(64f, 16f);
                badge.transform.SetAsLastSibling();
            }

            _cardFrames[id] = frame;
            _cardTags[id] = badge;
        }

        public void SetPanel(bool open)
        {
            if (_panel == null)
                return;
            _panel.gameObject.SetActive(open);
            ShowSpots(false);
            if (open && _selected == null)
                Select(FirstGift());
            Refresh();
        }

        /// <summary>The test hook and the cards: choose a card.</summary>
        public void Select(string id)
        {
            _selected = id;
            ShowSpots(false);
            Refresh();
        }

        /// <summary>The first gift in the catalogue (the potted plant for now).</summary>
        public string FirstGift()
        {
            foreach (var piece in _catalog.Pieces)
            {
                if (piece != null && piece.gift)
                    return piece.id;
            }

            return null;
        }

        void Refresh()
        {
            foreach (var pair in _cardFrames)
                pair.Value.color = pair.Key == _selected ? new Color32(52, 46, 30, 255) : Card;
            foreach (var pair in _cardTags)
            {
                var piece = _catalog.Find(pair.Key);
                if (piece == null || !piece.gift)
                    continue;
                var owned = _book.FirstOf(pair.Key);
                pair.Value.text = owned != null ? "GIVEN" : "GIFT";
            }

            var selected = _selected != null ? _catalog.Find(_selected) : null;
            var canPlace = selected != null && selected.gift && selected.spots != null && selected.spots.Length > 0;
            _place.SetVisible(canPlace);
            if (canPlace)
                _place.Text = _book.FirstOf(_selected) != null ? "Move" : "+  Place in room";
        }

        void OnPlace()
        {
            ShowSpots(true);
        }

        /// <summary>The spots the selected gift may stand on, as buttons beside "Place in room".</summary>
        void ShowSpots(bool show)
        {
            foreach (var button in _spotButtons)
                UnityEngine.Object.Destroy(button.Rect.gameObject);
            _spotButtons.Clear();
            if (!show || _selected == null)
                return;
            var piece = _catalog.Find(_selected);
            if (piece == null || piece.spots == null)
                return;
            var x = -200f;
            foreach (var spot in piece.spots)
            {
                var id = spot.id;
                var label = string.IsNullOrEmpty(spot.label) ? id : char.ToUpperInvariant(spot.label[0]) + spot.label.Substring(1);
                var button = HappiUiKit.Button(_panel, label, label, HappiTheme.Current.FontBody * 0.9f, () => Place(_selected, id));
                button.Rect.anchorMin = button.Rect.anchorMax = new Vector2(1f, 0f);
                button.Rect.pivot = new Vector2(1f, 0f);
                button.Rect.anchoredPosition = new Vector2(x, 14f);
                button.Rect.sizeDelta = new Vector2(124f, 32f);
                _spotButtons.Add(button);
                x -= 132f;
            }
        }

        /// <summary>
        /// The room opened: load this persona's gifts and where they stand, and draw them. A missing or
        /// unreadable file starts empty.
        /// </summary>
        public void Load(string folder, string personaId, DateTime nowUtc)
        {
            _bookPath = RoomGiftStore.FileFor(folder, personaId);
            _placementPath = RoomPlacementStore.FileFor(folder, personaId);
            _book = RoomGiftStore.Load(_bookPath);
            _placements = RoomPlacementStore.Load(_placementPath);
            foreach (var piece in _catalog.Pieces)
            {
                if (piece == null || !piece.gift)
                    continue;
                var gift = _book.FirstOf(piece.id);
                Show?.Invoke(piece.id, gift != null ? _placements.SpotOf(gift.id) : null);
            }

            WriteLine(nowUtc);
            Refresh();
        }

        /// <summary>
        /// Gives the gift (the first time) or moves it (later) to one of its allowed spots. Giving
        /// remembers it once with how she feels; moving changes only where it stands.
        /// </summary>
        public void Place(string item, string spot)
        {
            if (_catalog.FindSpot(item, spot) == null)
                return;
            var now = DateTime.UtcNow;
            var gift = _book.FirstOf(item);
            LastGift = _catalog.Find(item);
            if (gift == null)
            {
                string reason;
                GiftReasonSource source;
                var feeling = GiftLikes.Judge(Sheet?.Invoke(), Description?.Invoke(), GiftKinds.WordsFor(LastGift), out reason, out source);
                gift = _book.Give(item, now, feeling, reason);
                RoomGiftStore.Save(_bookPath, _book);
                _placements.Place(gift.id, spot);
                RoomPlacementStore.Save(_placementPath, _placements);
                // JUH-275: never the reason itself (it can be one of her secret phrases or her description), only where it came from.
                Debug.Log("Her room: gift given: " + item + " " + spot + ", she " + feeling
                    + (source != GiftReasonSource.None ? " (from her " + source + ")" : " (the default)") + ".");
                Noted?.Invoke(feeling == GiftFeeling.Loves ? RoomEvent.GiftLoved : feeling == GiftFeeling.Dislikes ? RoomEvent.GiftDisliked : RoomEvent.GiftLiked);
                Given?.Invoke(item, spot);
            }
            else
            {
                _placements.Place(gift.id, spot);
                RoomPlacementStore.Save(_placementPath, _placements);
                Debug.Log("Her room: gift moved: " + item + " to " + spot + " (the memory is unchanged).");
                Noted?.Invoke(RoomEvent.GiftMoved);
            }

            Show?.Invoke(item, spot);
            WriteLine(now);
            ShowSpots(false);
            Refresh();
        }

        /// <summary>The spot's words ("on your desk"), for the chat line.</summary>
        public string SpotLabel(string item, string spot)
        {
            var found = _catalog.FindSpot(item, spot);
            return found != null && !string.IsNullOrEmpty(found.label) ? found.label : string.Empty;
        }

        void WriteLine(DateTime nowUtc)
        {
            Line = null;
            foreach (var gift in _book.gifts)
            {
                var spot = gift != null ? _placements.SpotOf(gift.id) : null;
                if (spot == null)
                    continue;
                Line = GiftKinds.Line(gift, _catalog.Find(gift.item), SpotLabel(gift.item, spot), nowUtc);
                return;
            }
        }
    }
}
