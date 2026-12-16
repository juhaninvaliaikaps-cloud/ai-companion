using AICompanion.Core;
using AICompanion.Overlay;
using AICompanion.Settings;
using AICompanion.UI;
using UnityEngine;
using UnityEngine.UI;

namespace AICompanion.NewUI
{
    /// <summary>
    /// JUH-265: a placeholder right hand beside the 2D portrait. Press the offered hand to
    /// hold (Hold Hand), move past a small DPI-scaled threshold to drag the overlay window
    /// with the press-time cursor offset. The portrait and hand share the same overlay.
    /// This is a prototype behind <see cref="CompanionSettings.DesktopHandPrototype"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-100)]
    public sealed class DesktopHandPrototype : MonoBehaviour
    {
        public enum HandPose
        {
            Open = 0,
            Curl = 1,
        }

        const int TextureWidth = 96;
        const int TextureHeight = 160;

        [Header("Hand placement (Codex tuning)")]
        [Tooltip("Wrist point inside the portrait body rectangle, normalized from the bottom-left.")]
        public Vector2 WristAnchor = new Vector2(0.20f, 0.27f);

        [Tooltip("Offset from the wrist in UI pixels.")]
        public Vector2 HandOffset = new Vector2(-6f, 0f);

        [Tooltip("Hand height as a fraction of the portrait body height.")]
        public float HandScale = 0.13f;

        [Tooltip("The hit region around the hand, in 96-DPI pixels; scaled by the display DPI.")]
        public Vector2 HitSize = new Vector2(76f, 104f);

        [Tooltip("The resting hand pose. Pressing curls it.")]
        public HandPose RestingPose = HandPose.Open;

        [Tooltip("Show the offered hand while the prototype flag is on.")]
        public bool Offered = true;

        SettingsPanel _settings;
        OverlayWindow _window;
        VideoAvatar _video;
        AvatarInteractions _interactions;
        Canvas _canvas;
        GameObject _canvasObject;
        RawImage _image;
        RectTransform _rect;
        Texture2D _texture;
        DesktopHandGesture _gesture = new DesktopHandGesture();

        bool _holdAccepted;
        bool _pressedVisual;
        string _persona;
        float _dpi;
        int _screenWidth;
        int _screenHeight;
        bool _built;

        public DesktopHandGesture Gesture => _gesture;
        public bool IsVisible => _image != null && _image.enabled;
        public Vector2 ScreenCenter
        {
            get
            {
                if (_rect == null)
                    return Vector2.zero;
                return new Vector2(_rect.position.x, _rect.position.y);
            }
        }

        void Awake()
        {
            Build();
        }

        void OnEnable()
        {
            Application.focusChanged += OnFocusChanged;
        }

        void OnDisable()
        {
            Application.focusChanged -= OnFocusChanged;
            Cancel(DesktopHandCancel.Disabled);
            SetVisible(false);
        }

        void OnDestroy()
        {
            Application.focusChanged -= OnFocusChanged;
            Cancel(DesktopHandCancel.Disabled);
            if (_canvasObject != null)
                Destroy(_canvasObject);
            if (_texture != null)
                Destroy(_texture);
        }

        void Build()
        {
            if (_built)
                return;
            _built = true;
            _settings = GetComponent<SettingsPanel>();
            if (_settings == null)
                _settings = GetComponentInParent<SettingsPanel>();
            _window = GetComponent<OverlayWindow>();
            if (_window == null)
                _window = GetComponentInParent<OverlayWindow>();
            _video = GetComponent<VideoAvatar>();
            if (_video == null)
                _video = GetComponentInParent<VideoAvatar>();
            _interactions = GetComponent<AvatarInteractions>();
            if (_interactions == null)
                _interactions = GetComponentInParent<AvatarInteractions>();
            if (_interactions == null)
                _interactions = gameObject.AddComponent<AvatarInteractions>();

            _canvasObject = HappiUiKit.CreateCanvas(transform, "DesktopHandCanvas", 30, out _canvas);
            var go = new GameObject("Placeholder hand", typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(_canvasObject.transform, false);
            _image = go.GetComponent<RawImage>();
            _image.raycastTarget = false;
            _image.enabled = false;
            _rect = _image.rectTransform;
            _rect.anchorMin = _rect.anchorMax = Vector2.zero;
            _rect.pivot = new Vector2(0.5f, 0.45f);
            _texture = MakeHand(RestingPose);
            _image.texture = _texture;
            DpiChanged(out _dpi, out _screenWidth, out _screenHeight);
        }

        void Update()
        {
            var settings = _settings != null ? _settings.CurrentSettings : null;
            var enabledForDemo = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "--hand-prototype") >= 0;
            if (settings == null || (!settings.DesktopHandPrototype && !enabledForDemo))
            {
                Cancel(DesktopHandCancel.Disabled);
                SetVisible(false);
                return;
            }

            if (_persona == null)
                _persona = settings.PersonaId;
            else if (!string.Equals(_persona, settings.PersonaId, System.StringComparison.Ordinal))
            {
                _persona = settings.PersonaId;
                Cancel(DesktopHandCancel.PersonaChanged);
            }

            float dpi;
            int width;
            int height;
            if (DpiChanged(out dpi, out width, out height))
            {
                if (_gesture.Active)
                    Cancel(DesktopHandCancel.LayoutChanged);
            }

            if (Input.GetKeyDown(KeyCode.Escape))
                Cancel(DesktopHandCancel.Escape);

            if (!_video.TryGetBodyRect(out var body) || body.height <= 0f)
            {
                Cancel(DesktopHandCancel.CaptureLost);
                SetVisible(false);
                return;
            }

            var wrist = new Vector2(body.x + body.width * WristAnchor.x, body.y + body.height * WristAnchor.y);
            var handHeight = Mathf.Max(24f, body.height * HandScale);
            var handWidth = handHeight * (TextureWidth / (float)TextureHeight);
            _rect.sizeDelta = new Vector2(handWidth, handHeight);
            _rect.position = wrist + HandOffset;

            var visible = Offered && !_pressedVisual;
            if (!visible && !_gesture.Active)
            {
                SetVisible(false);
                SetExternalPointer(false);
                return;
            }

            SetVisible(true);
            var scale = Mathf.Max(0.5f, dpi / 96f);
            var hit = DesktopHandHitRegion.Around(ScreenCenter, HitSize, scale);
            var pointer = new Vector2(Input.mousePosition.x, Input.mousePosition.y);

            if (!_gesture.Active)
            {
                var overHand = hit.Contains(pointer);
                SetExternalPointer(overHand);
                _window?.SetPointerBlocked(overHand);
                if (overHand && Input.GetMouseButtonDown(0))
                    Press(pointer);
                return;
            }

            // While a gesture owns the pointer, click-through stays off even if the cursor
            // leaves the hand, so the release is still delivered to the overlay.
            SetExternalPointer(true);
            _window?.SetPointerBlocked(true);

            if (!Input.GetMouseButton(0))
            {
                Release();
                return;
            }

            var ev = _gesture.Move(pointer, scale);
            if (ev.DragStarted)
            {
                _window?.BeginExternalDrag();
            }
            if (_gesture.IsDragging)
                _window?.MoveExternalDrag();
        }

        void Press(Vector2 pointer)
        {
            _gesture.Press(pointer);
            _pressedVisual = true;
            _holdAccepted = _interactions != null
                && _interactions.Run(AvatarInteractionCatalog.HoldHand);

            SetPoseTextures(HandPose.Curl);
            _image.color = new Color(1f, 1f, 1f, 0.95f);
            _image.rectTransform.localScale = Vector3.one * 1.06f;
        }

        void Release()
        {
            var ev = _gesture.Release();
            if (ev.LetGo && _holdAccepted)
                _interactions?.Run(AvatarInteractionCatalog.LetGo);
            _holdAccepted = false;
            _pressedVisual = false;
            _window?.EndExternalDrag();
            _window?.SetPointerBlocked(false);
            SetExternalPointer(false);
            SetPoseTextures(RestingPose);
            _image.color = Color.white;
            _image.rectTransform.localScale = Vector3.one;
        }

        void Cancel(DesktopHandCancel reason)
        {
            var wasActive = _gesture.Active;
            var ev = _gesture.Cancel(reason);
            if (wasActive && ev.LetGo && _holdAccepted)
                _interactions?.Run(AvatarInteractionCatalog.LetGo);
            _holdAccepted = false;
            _pressedVisual = false;
            _window?.EndExternalDrag();
            _window?.SetPointerBlocked(false);
            SetExternalPointer(false);
            if (wasActive && _image != null)
            {
                _image.color = Color.white;
                _image.rectTransform.localScale = Vector3.one;
                SetPoseTextures(RestingPose);
            }
        }

        void OnFocusChanged(bool focused)
        {
            if (!focused)
                Cancel(DesktopHandCancel.CaptureLost);
        }

        void SetExternalPointer(bool active)
        {
            _window?.SetExternalPointerActive(active);
            if (!active)
                _window?.SetPointerBlocked(false);
        }

        void SetVisible(bool visible)
        {
            if (_image != null)
                _image.enabled = visible;
        }

        public void SetPose(HandPose pose)
        {
            RestingPose = pose;
            if (!_pressedVisual)
                SetPoseTextures(pose);
        }

        void SetPoseTextures(HandPose pose)
        {
            if (_texture != null)
                Destroy(_texture);
            _texture = MakeHand(pose);
            if (_image != null)
                _image.texture = _texture;
        }

        bool DpiChanged(out float dpi, out int width, out int height)
        {
            dpi = Screen.dpi <= 0f ? 96f : Screen.dpi;
            width = Screen.width;
            height = Screen.height;
            var changed = !Mathf.Approximately(dpi, _dpi) || width != _screenWidth || height != _screenHeight;
            _dpi = dpi;
            _screenWidth = width;
            _screenHeight = height;
            return changed;
        }

        static Texture2D MakeHand(HandPose pose)
        {
            var texture = new Texture2D(TextureWidth, TextureHeight, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.hideFlags = HideFlags.HideAndDontSave;
            var pixels = new Color32[TextureWidth * TextureHeight];
            var skin = new Color32(224, 176, 145, 255);
            var shade = new Color32(197, 145, 120, 255);
            var curl = pose == HandPose.Curl;

            Rounded(pixels, 22, 44, 74, 132, 14, skin);
            Rounded(pixels, 14, 60, 34, 108, 9, skin);
            Rounded(pixels, 62, 58, 84, 112, 9, skin);
            var fingerTop = curl ? 112 : 142;
            var fingerBottom = curl ? 76 : 92;
            for (var i = 0; i < 4; i++)
            {
                var x = 26 + i * 12;
                Rounded(pixels, x, fingerTop - (i % 2) * 3, x + 8, fingerBottom, 4, i == 3 ? shade : skin);
            }

            Rounded(pixels, 10, 34, 28, 72, 8, skin);
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        static void Rounded(Color32[] pixels, int x0, int y0, int x1, int y1, int radius, Color32 color)
        {
            if (x1 < x0)
            {
                var swap = x0;
                x0 = x1;
                x1 = swap;
            }

            if (y1 < y0)
            {
                var swap = y0;
                y0 = y1;
                y1 = swap;
            }

            radius = Mathf.Max(1, Mathf.Min(radius, Mathf.Min(x1 - x0, y1 - y0) / 2));
            for (var y = Mathf.Max(0, y0); y < Mathf.Min(TextureHeight, y1); y++)
            {
                for (var x = Mathf.Max(0, x0); x < Mathf.Min(TextureWidth, x1); x++)
                {
                    var cx = Mathf.Clamp(x, x0 + radius, x1 - radius);
                    var cy = Mathf.Clamp(y, y0 + radius, y1 - radius);
                    var dx = x - cx;
                    var dy = y - cy;
                    if (dx * dx + dy * dy > radius * radius)
                        continue;
                    pixels[y * TextureWidth + x] = color;
                }
            }
        }
    }
}

