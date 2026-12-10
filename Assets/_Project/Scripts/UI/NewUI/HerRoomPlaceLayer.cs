using System;
using System.Collections.Generic;
using AICompanion.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AICompanion.NewUI
{
    /// <summary>
    /// JUH-300: the place the user is in, when it is not the room. A picture from the pack, its doors,
    /// and whoever is standing there. The room keeps running underneath and shows again when he comes back.
    /// Clicks on a door are reported; the visit decides where they lead.
    /// </summary>
    sealed partial class HerRoomPlaceLayer
    {
        const float FeetPivot = 16f / 256f;

        GameObject _root;
        RawImage _shell;
        RawImage _player;
        RawImage _her;
        TextMeshProUGUI _caption;
        readonly List<DoorWidget> _doors = new List<DoorWidget>(4);
        readonly Dictionary<string, Texture> _art = new Dictionary<string, Texture>(StringComparer.Ordinal);
        HomeVisit _visit;
        string _shownArt = string.Empty;
        float _frame = -1f;

        public bool Active => _root != null && _root.activeSelf;

        /// <summary>A left click on a door in the shown place. The argument is the door id.</summary>
        public Action<string> DoorClicked;

        public void Build(RectTransform content)
        {
            // The bars beside a portrait picture swallow clicks, so they do not fall through to the room.
            var bars = Raw(content, "Place", Texture2D.whiteTexture, true);
            HappiUiKit.Stretch(bars.rectTransform, 0f, 0f, 0f, 0f);
            bars.color = new Color(0.10f, 0.07f, 0.05f, 1f);
            _root = bars.gameObject;

            _shell = Raw(bars.transform, "Picture", Texture2D.whiteTexture, true);
            HappiUiKit.Stretch(_shell.rectTransform, 0f, 0f, 0f, 0f);
            _shell.gameObject.AddComponent<HerRoomInput>().Pressed = OnPressed;
            BuildYard();

            var caption = HappiUiKit.Text(_shell.transform, "Place name", string.Empty, 18f,
                new Color(0.98f, 0.95f, 0.9f), TextAlignmentOptions.Center, true);
            var captionBack = HappiUiKit.Panel(_shell.transform, "Place name back", new Color(0.16f, 0.1f, 0.07f, 0.82f), false);
            var backRect = captionBack.rectTransform;
            backRect.anchorMin = new Vector2(0.28f, 1f);
            backRect.anchorMax = new Vector2(0.72f, 1f);
            backRect.pivot = new Vector2(0.5f, 1f);
            backRect.anchoredPosition = new Vector2(0f, -8f);
            backRect.sizeDelta = new Vector2(0f, 28f);
            caption.transform.SetParent(backRect, false);
            HappiUiKit.Stretch(caption.rectTransform, 4f, 2f, 4f, 2f);
            _caption = caption;

            _player = Figure(_shell.transform, "Place player");
            _her = Figure(_shell.transform, "Place her");
            BuildYardWeatherPreview();
            _root.SetActive(false);
        }

        public void Hide()
        {
            if (_root != null && _root.activeSelf)
                _root.SetActive(false);
        }

        /// <summary>Shows <paramref name="visit"/>'s place. <paramref name="artPath"/> is the picture <see cref="HomeVisit.Picture"/> chose. <paramref name="frame"/> is the character frame in pixels.</summary>
        public void Show(HomeVisit visit, Color tint, Texture player, Texture her, float frame, string artPath)
        {
            if (_root == null || visit == null)
                return;
            _visit = visit;
            _root.SetActive(true);
            _root.transform.SetAsLastSibling();
            var place = visit.Place(visit.UserPlace);
            ShowYard(visit, place != null && place.walkableYard);
            ChangePicture(artPath ?? string.Empty, tint);
            _caption.text = place != null ? place.name : string.Empty;
            _caption.fontSize = HappiTheme.Current.FontBody;
            _frame = -1f;
            PlaceFigure(_player, player, visit.StandUser(), frame);
            var herHere = visit.HerPlace == visit.UserPlace && her != null;
            _her.enabled = herHere;
            if (herHere)
                PlaceFigure(_her, her, visit.StandHer(), frame);
            LayoutDoors(visit);
            if (_yardActive)
                UpdateYardCamera();
            _caption.transform.parent.SetAsLastSibling();
            ShowYardWeatherPreview();
        }

        /// <summary>The clock tint, the frame size, and a picture change when the gate opens or closes. No allocations: Update calls this.</summary>
        public void Refresh(Color tint, float frame, string artPath)
        {
            if (!Active)
                return;
            _root.transform.SetAsLastSibling();
            _shell.color = tint;
            artPath = artPath ?? string.Empty;
            if (_shownArt != artPath)
                ChangePicture(artPath, tint);
            if (_yardActive)
                UpdateYardCamera();
            if (Mathf.Abs(_frame - frame) < 0.5f)
                return;
            _frame = frame;
            _player.rectTransform.sizeDelta = new Vector2(frame, frame);
            _her.rectTransform.sizeDelta = new Vector2(frame, frame);
        }

        void ChangePicture(string artPath, Color tint)
        {
            _shownArt = artPath;
            _shell.texture = _yardActive ? Texture2D.whiteTexture : Load(artPath);
            Fit(_shell.texture);
            _shell.color = tint;
            if (_yardActive)
            {
                SetYardPictures(tint);
                SetYardTint(tint);
            }
        }

        public void Tint(Color tint)
        {
            if (!Active)
                return;
            _shell.color = tint;
            if (_yardActive)
                SetYardTint(tint);
        }

        /// <summary>
        /// A portrait picture keeps its shape inside the wide room. Landscape pictures stay stretched,
        /// as the yard and the kitchen already are. Door spots stay fractions of the picture.
        /// </summary>
        void Fit(Texture texture)
        {
            var rect = _shell.rectTransform;
            if (texture == null || texture.width <= 0 || texture.height <= 0 || texture.width >= texture.height)
            {
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                return;
            }

            var frame = (float)RoomLayout.V2Width / RoomLayout.V2Height;
            var picture = (float)texture.width / texture.height;
            var width = picture / frame;
            var pad = (1f - width) * 0.5f;
            rect.anchorMin = new Vector2(pad, 0f);
            rect.anchorMax = new Vector2(1f - pad, 1f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        void OnPressed(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || _visit == null || DoorClicked == null)
                return;
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_shell.rectTransform, eventData.position,
                    eventData.pressEventCamera, out local))
                return;
            var r = _shell.rectTransform.rect;
            if (r.width <= 0f || r.height <= 0f)
                return;
            var point = new Vector2((local.x - r.xMin) / r.width, 1f - (local.y - r.yMin) / r.height);
            if (_yardActive)
                point = YardWalk.ToMap(_yardCamera, point);
            var door = _visit.DoorAt(_visit.UserPlace, point);
            if (_yardActive)
            {
                Rect spot;
                if (door != null && HomeVisit.TrySpot(door, _visit.UserPlace, out spot))
                    _yard.WalkToDoor(door.id, spot);
                else
                    _yard.WalkTo(point);
            }
            else if (door != null)
                DoorClicked(door.id);
        }

        void LayoutDoors(HomeVisit visit)
        {
            var doors = visit.Pack.Manifest.doors;
            var used = 0;
            if (doors != null)
            {
                for (var i = 0; i < doors.Length; i++)
                {
                    var door = doors[i];
                    Rect spot;
                    if (door == null || !HomeVisit.TrySpot(door, visit.UserPlace, out spot))
                        continue;
                    var widget = Widget(used);
                    used++;
                    widget.Root.SetActive(true);
                    widget.Spot = spot;
                    if (_yardActive)
                        SetYardAnchors(widget.Root, spot);
                    else
                        Anchor(widget.Root, spot.xMin, spot.yMin, spot.xMax, spot.yMax);
                    var other = visit.Place(HomeVisit.Other(door, visit.UserPlace));
                    widget.Label.text = other != null ? other.name : string.Empty;
                    widget.Label.fontSize = HappiTheme.Current.FontBody * 0.8f;
                }
            }

            for (var i = used; i < _doors.Count; i++)
                _doors[i].Root.SetActive(false);
        }

        DoorWidget Widget(int index)
        {
            while (_doors.Count <= index)
            {
                var rect = HappiUiKit.Rect(_shell.transform, "Door");
                var back = HappiUiKit.Panel(rect, "Name", new Color(0.16f, 0.1f, 0.07f, 0.82f), false);
                var backRect = back.rectTransform;
                backRect.anchorMin = new Vector2(0.06f, 0.06f);
                backRect.anchorMax = new Vector2(0.94f, 0.46f);
                backRect.offsetMin = Vector2.zero;
                backRect.offsetMax = Vector2.zero;
                var label = HappiUiKit.Text(backRect, "Label", string.Empty, 14f,
                    new Color(0.98f, 0.95f, 0.9f), TextAlignmentOptions.Center, false);
                HappiUiKit.Stretch(label.rectTransform, 3f, 1f, 3f, 1f);
                _doors.Add(new DoorWidget { Root = rect.gameObject, Label = label });
            }

            return _doors[index];
        }

        void PlaceFigure(RawImage image, Texture texture, Vector2 feet, float frame)
        {
            image.texture = texture;
            image.color = Color.white;
            image.enabled = texture != null;
            var rect = image.rectTransform;
            SetFigureAnchor(image, feet);
            rect.pivot = new Vector2(0.5f, FeetPivot);
            rect.sizeDelta = new Vector2(frame, frame);
            image.transform.SetAsLastSibling();
        }

        static void SetFigureAnchor(RawImage image, Vector2 feet)
        {
            var rect = image.rectTransform;
            var anchor = new Vector2(feet.x, 1f - feet.y);
            if (rect.anchorMin == anchor && rect.anchorMax == anchor)
                return;
            rect.anchorMin = rect.anchorMax = anchor;
            rect.anchoredPosition = Vector2.zero;
        }

        Texture Load(string path)
        {
            if (string.IsNullOrEmpty(path))
                return Texture2D.whiteTexture;
            Texture found;
            if (_art.TryGetValue(path, out found))
                return found;
            found = Resources.Load<Texture2D>(path);
            if (found == null)
            {
                Debug.LogWarning("Her room: a place picture wasn't found: " + path);
                found = Texture2D.whiteTexture;
            }

            _art[path] = found;
            return found;
        }

        static RawImage Figure(Transform parent, string name)
        {
            var image = Raw(parent, name, null, false);
            image.rectTransform.pivot = new Vector2(0.5f, FeetPivot);
            image.enabled = false;
            return image;
        }

        static RawImage Raw(Transform parent, string name, Texture texture, bool raycast)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            image.transform.SetParent(parent, false);
            image.texture = texture;
            image.raycastTarget = raycast;
            return image;
        }

        static void Anchor(GameObject go, float left, float top, float right, float bottom)
        {
            var rect = (RectTransform)go.transform;
            rect.anchorMin = new Vector2(left, 1f - bottom);
            rect.anchorMax = new Vector2(right, 1f - top);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        sealed class DoorWidget
        {
            public GameObject Root;
            public TextMeshProUGUI Label;
            public Rect Spot;
        }
    }
}
