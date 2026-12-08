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
    sealed class HerRoomPlaceLayer
    {
        const float FeetPivot = 16f / 256f;
        const float StepDistance = 0.28f;
        const string YardPlace = "yard";

        GameObject _root;
        RawImage _shell;
        RawImage _tracks;
        RawImage _player;
        RawImage _her;
        TextMeshProUGUI _caption;
        Material _trackMaterial;
        Texture2D _trackTexture;
        Color32[] _trackPixels;
        YardGrid _yardGrid;
        YardSnowTracks _snow;
        RoomWalker _yardWalk;
        Vector2 _lastStep;
        float _stepCarry;
        bool _leftFoot = true;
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
            _shell = Raw(content, "Place", Texture2D.whiteTexture, true);
            HappiUiKit.Stretch(_shell.rectTransform, 0f, 0f, 0f, 0f);
            _shell.gameObject.AddComponent<HerRoomInput>().Pressed = OnPressed;
            _root = _shell.gameObject;

            var shader = Resources.Load<Shader>("HerRoom/YardSnowTracks");
            if (shader != null)
            {
                _trackMaterial = new Material(shader) { hideFlags = HideFlags.DontSave };
                _trackTexture = new Texture2D(YardSnowTracks.MapWidth, YardSnowTracks.MapHeight,
                    TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.DontSave,
                };
                _trackPixels = new Color32[YardSnowTracks.MapWidth * YardSnowTracks.MapHeight];
                _trackMaterial.mainTexture = _trackTexture;
                _tracks = Raw(_shell.transform, "Yard snow tracks", _trackTexture, false);
                _tracks.material = _trackMaterial;
                HappiUiKit.Stretch(_tracks.rectTransform, 0f, 0f, 0f, 0f);
                _tracks.enabled = false;
            }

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
            _root.SetActive(false);
        }

        public void Hide()
        {
            if (_tracks != null)
                _tracks.enabled = false;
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
            _shownArt = artPath ?? string.Empty;
            _shell.texture = Load(_shownArt);
            _shell.color = tint;
            var place = visit.Place(visit.UserPlace);
            _caption.text = place != null ? place.name : string.Empty;
            _caption.fontSize = HappiTheme.Current.FontBody;
            _frame = -1f;
            var yard = BeginYard(visit);
            if (yard)
                PlaceYardPlayer(player, frame);
            else
                PlaceFigure(_player, player, visit.StandUser(), frame);
            var herHere = visit.HerPlace == visit.UserPlace && her != null;
            _her.enabled = herHere;
            if (herHere)
                PlaceFigure(_her, her, visit.StandHer(), frame);
            LayoutDoors(visit);
            _caption.transform.parent.SetAsLastSibling();
        }

        /// <summary>The clock tint, the frame size, and a picture change when the gate opens or closes. No allocations: Update calls this.</summary>
        public void Refresh(Color tint, float frame, string artPath)
        {
            if (!Active)
                return;
            _root.transform.SetAsLastSibling();
            _shell.color = tint;
            if (_tracks != null)
                _tracks.color = tint;
            artPath = artPath ?? string.Empty;
            if (_shownArt != artPath)
            {
                _shownArt = artPath;
                _shell.texture = Load(_shownArt);
            }
            if (_yardWalk != null)
                TickYard();
            if (Mathf.Abs(_frame - frame) < 0.5f)
                return;
            _frame = frame;
            _player.rectTransform.sizeDelta = new Vector2(frame, frame);
            _her.rectTransform.sizeDelta = new Vector2(frame, frame);
        }

        public void Tint(Color tint)
        {
            if (!Active)
                return;
            _shell.color = tint;
            if (_tracks != null)
                _tracks.color = tint;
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
            var door = _visit.DoorAt(_visit.UserPlace, point);
            if (door != null)
            {
                DoorClicked(door.id);
                return;
            }

            if (_yardWalk != null)
            {
                RoomTile tile;
                if (_yardGrid.TryTileAt(point, out tile) && _yardGrid.IsWalkable(tile))
                    _yardWalk.WalkTo(tile);
            }
        }

        bool BeginYard(HomeVisit visit)
        {
            if (!string.Equals(visit.UserPlace, YardPlace, StringComparison.Ordinal))
            {
                _yardWalk = null;
                _snow = null;
                if (_tracks != null)
                    _tracks.enabled = false;
                return false;
            }

            if (_yardGrid == null)
                _yardGrid = new YardGrid();
            _snow = new YardSnowTracks(_yardGrid);
            if (_trackTexture != null)
            {
                _snow.CopyTo(_trackPixels);
                _trackTexture.SetPixels32(_trackPixels);
                _trackTexture.Apply(false, false);
                _tracks.enabled = true;
                _tracks.color = _shell.color;
            }

            var stand = visit.StandUser();
            RoomTile start;
            if (!_yardGrid.TryTileAt(stand, out start) || !_yardGrid.IsWalkable(start))
                start = new RoomTile(8, 8);
            _yardWalk = new RoomWalker(_yardGrid.Layout, start, RoomFacing.Down);
            _lastStep = _yardGrid.FeetOf(start.X, start.Y);
            _stepCarry = 0f;
            _leftFoot = true;
            return true;
        }

        void TickYard()
        {
            if (_yardWalk == null)
                return;
            if (_yardWalk.Walking)
            {
                _yardWalk.Tick(Time.unscaledDeltaTime);
                var feet = _yardGrid.FeetOf(_yardWalk.X, _yardWalk.Y);
                _stepCarry += Vector2.Distance(feet, _lastStep);
                _lastStep = feet;
                while (_stepCarry >= StepDistance)
                {
                    _snow.Mark(feet, _yardWalk.Facing, _leftFoot);
                    _leftFoot = !_leftFoot;
                    _stepCarry -= StepDistance;
                }
                if (_snow.Dirty)
                    UploadTracks();
            }

            PlaceYardPlayer(_player.texture, _player.rectTransform.sizeDelta.x);
        }

        void UploadTracks()
        {
            if (_trackTexture == null || _snow == null)
                return;
            _snow.CopyTo(_trackPixels);
            _trackTexture.SetPixels32(_trackPixels);
            _trackTexture.Apply(false, false);
        }

        void PlaceYardPlayer(Texture texture, float frame)
        {
            if (_yardWalk == null)
                return;
            _player.texture = texture;
            _player.enabled = texture != null;
            var feet = _yardGrid.FeetOf(_yardWalk.X, _yardWalk.Y);
            var rect = _player.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(feet.x, 1f - feet.y);
            rect.pivot = new Vector2(0.5f, FeetPivot);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(frame, frame);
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
            image.enabled = texture != null;
            var rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(feet.x, 1f - feet.y);
            rect.pivot = new Vector2(0.5f, FeetPivot);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(frame, frame);
            image.transform.SetAsLastSibling();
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
        }
    }
}
