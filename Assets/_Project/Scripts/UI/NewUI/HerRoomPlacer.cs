using System;
using AICompanion.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AICompanion.NewUI
{
    /// <summary>
    /// JUH-250 phase 4: draws placing mode (the logic is <see cref="RoomPlacing"/>, Core).
    /// <list type="bullet">
    /// <item>Every allowed spot gets a glowing border (two rings, pulsing); the hovered one glows brighter.</item>
    /// <item>The hovered spot shows the item's sprite snapped in place, half see-through, hung on the piece
    /// it stands on, so it has its real anchor and draw order.</item>
    /// <item>The cursor becomes the item's sprite over the room; the system cursor is hidden there and comes
    /// back off the room, on exit, on focus loss and when the room closes (<see cref="End"/>).</item>
    /// </list>
    /// Everything is made once and reused: nothing is allocated per frame while placing.
    /// </summary>
    public sealed class HerRoomPlacer
    {
        const int MaxTargets = 8;
        const float Margin = 0.006f;
        static readonly Color Glow = new Color32(38, 230, 255, 255);
        static readonly Color HoverGlow = new Color32(255, 214, 90, 255);

        RectTransform _content;
        readonly RectTransform[] _targets = new RectTransform[MaxTargets];
        readonly Image[][] _rings = new Image[MaxTargets][];
        RawImage _preview;
        RawImage _cursor;
        RoomPlacing _placing;
        Func<string, RectTransform> _supportOf;
        int _shownHover = -2;
        bool _hidCursor;

        public void Build(RectTransform content)
        {
            _content = content;
            for (var i = 0; i < MaxTargets; i++)
            {
                var target = HappiUiKit.Rect(content, "Placing spot " + i);
                _targets[i] = target;
                // An outer soft ring (5 px) and an inner sharp ring (2 px), four sides each.
                _rings[i] = new Image[8];
                for (var side = 0; side < 8; side++)
                    _rings[i][side] = HappiUiKit.Panel(target, "Ring", Glow, false);
                target.gameObject.SetActive(false);
            }

            _preview = new GameObject("Placing preview", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            _preview.transform.SetParent(content, false);
            _preview.raycastTarget = false;
            _preview.color = new Color(1f, 1f, 1f, 0.5f);
            _preview.gameObject.SetActive(false);

            _cursor = new GameObject("Placing cursor", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            _cursor.transform.SetParent(content, false);
            _cursor.raycastTarget = false;
            _cursor.rectTransform.pivot = new Vector2(0.5f, 0.1f);
            _cursor.gameObject.SetActive(false);
        }

        /// <summary>Starts drawing a placing: the borders at each target, the cursor as the item's sprite.</summary>
        public void Begin(RoomPlacing placing, Texture sprite, Func<string, RectTransform> supportOf)
        {
            _placing = placing;
            _supportOf = supportOf;
            _shownHover = -2;
            for (var i = 0; i < MaxTargets; i++)
            {
                var on = i < placing.Count;
                _targets[i].gameObject.SetActive(on);
                if (!on)
                    continue;
                var draw = placing[i].Draw;
                Anchor(_targets[i], draw.xMin - Margin, draw.yMin - Margin, draw.xMax + Margin, draw.yMax + Margin);
                _targets[i].SetAsLastSibling();
            }

            _preview.texture = sprite;
            _cursor.texture = sprite;
            _cursor.transform.SetAsLastSibling();
        }

        /// <summary>
        /// Called every frame while placing, with the pointer as a room fraction (y down) and whether it is
        /// over the room. Allocates nothing.
        /// </summary>
        public void Tick(Vector2 point, bool overRoom, float time)
        {
            if (_placing == null || !_placing.Active)
                return;
            var pulse = 0.55f + 0.35f * Mathf.Sin(time * 5f);
            var size = _content.rect.size;
            for (var i = 0; i < _placing.Count && i < MaxTargets; i++)
            {
                var hovered = i == _placing.Hovered;
                var color = hovered ? HoverGlow : Glow;
                var outer = hovered ? 7f : 5f;
                var inner = hovered ? 3f : 2f;
                SetRing(_rings[i], 0, outer, new Color(color.r, color.g, color.b, (hovered ? 0.45f : 0.25f) * pulse));
                SetRing(_rings[i], 4, inner, new Color(color.r, color.g, color.b, hovered ? 1f : 0.55f + 0.4f * pulse));
            }

            if (_shownHover != _placing.Hovered)
            {
                _shownHover = _placing.Hovered;
                ShowPreview();
            }

            // The cursor is the item's sprite over the room; off the room the system cursor comes back.
            _cursor.gameObject.SetActive(overRoom);
            SetSystemCursor(!overRoom);
            if (!overRoom || _placing.Count == 0)
                return;
            var draw = _placing[0].Draw;
            var cursor = _cursor.rectTransform;
            cursor.anchorMin = cursor.anchorMax = new Vector2(point.x, 1f - point.y);
            cursor.anchoredPosition = Vector2.zero;
            cursor.sizeDelta = new Vector2(draw.width * size.x, draw.height * size.y);
        }

        /// <summary>Ends drawing: everything hidden, the system cursor back.</summary>
        public void End()
        {
            _placing = null;
            for (var i = 0; i < MaxTargets; i++)
            {
                if (_targets[i] != null)
                    _targets[i].gameObject.SetActive(false);
            }

            if (_preview != null)
            {
                _preview.transform.SetParent(_content, false);
                _preview.gameObject.SetActive(false);
            }

            if (_cursor != null)
                _cursor.gameObject.SetActive(false);
            SetSystemCursor(true);
        }

        /// <summary>The window lost focus: the system cursor comes back (placing goes on).</summary>
        public void FocusLost()
        {
            SetSystemCursor(true);
        }

        void SetSystemCursor(bool visible)
        {
            if (visible)
            {
                if (!_hidCursor)
                    return;
                _hidCursor = false;
                Cursor.visible = true;
            }
            else if (!_hidCursor && Application.isFocused)
            {
                _hidCursor = true;
                Cursor.visible = false;
            }
        }

        void ShowPreview()
        {
            var hovered = _placing.Hovered;
            if (hovered < 0)
            {
                _preview.gameObject.SetActive(false);
                return;
            }

            var spot = _placing[hovered];
            var support = _supportOf != null ? _supportOf(spot.On) : null;
            if (support == null)
            {
                _preview.gameObject.SetActive(false);
                return;
            }

            HangOn(_preview.rectTransform, support, spot.Draw);
            _preview.gameObject.SetActive(true);
        }

        /// <summary>
        /// Hangs a picture on the piece it stands on: <paramref name="room"/> is the picture's rect as a
        /// room fraction (y down), placed in the support's local space so it draws just in front of it.
        /// </summary>
        public static void HangOn(RectTransform picture, RectTransform support, Rect room)
        {
            picture.SetParent(support, false);
            var min = support.anchorMin;
            var size = support.anchorMax - support.anchorMin;
            picture.anchorMin = new Vector2((room.xMin - min.x) / size.x, (1f - room.yMax - min.y) / size.y);
            picture.anchorMax = new Vector2((room.xMax - min.x) / size.x, (1f - room.yMin - min.y) / size.y);
            picture.offsetMin = picture.offsetMax = Vector2.zero;
            picture.SetAsLastSibling();
        }

        static void SetRing(Image[] ring, int first, float thickness, Color color)
        {
            // Top, bottom, left, right, each a thin bar along that edge of the target.
            Edge(ring[first], new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, thickness), color);
            Edge(ring[first + 1], new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, thickness), color);
            Edge(ring[first + 2], new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(thickness, 0f), color);
            Edge(ring[first + 3], new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(thickness, 0f), color);
        }

        static void Edge(Image bar, Vector2 anchorMin, Vector2 anchorMax, Vector2 size, Color color)
        {
            var rect = bar.rectTransform;
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = new Vector2(anchorMin.x == anchorMax.x ? anchorMin.x : 0.5f, anchorMin.y == anchorMax.y ? anchorMin.y : 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = size;
            bar.color = color;
        }

        static void Anchor(RectTransform rect, float left, float top, float right, float bottom)
        {
            rect.anchorMin = new Vector2(left, 1f - bottom);
            rect.anchorMax = new Vector2(right, 1f - top);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
