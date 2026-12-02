using System.Collections;
using System.Collections.Generic;
using AICompanion.Avatar;
using AICompanion.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AICompanion.Overlay
{
    /// <summary>
    /// Borderless transparent window, topmost toggle, drag, and click-through.
    /// A point is on the avatar only when the framebuffer pixel under the cursor is
    /// opaque. Scroll over that pixel zooms the camera. Ctrl+scroll scales the avatar.
    /// The window stays at 480×720 until she would be clipped, then the transparent
    /// window grows. Chat and labels stay at their normal pixel size. Win32 runs only
    /// in the Windows player. In the editor this still clears the camera, limits the
    /// frame rate, frames the avatar, and updates the debug label.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OverlayWindow : MonoBehaviour, ICompanionStartup, ITypingFocus, IDesktopWindow, ICompanionVisibility, IScreenCursor
    {
        const string TopmostOnLabel = "Topmost on   F8";
        const string TopmostOffLabel = "Topmost off  F8";
        static readonly Rect PanelRect = new Rect(8f, 8f, 360f, 108f);
        static GUIStyle _rotateStyle;
        static readonly Color AvatarTint = new Color(0.95f, 0.45f, 0.62f, 1f);

        [SerializeField] Renderer placeholderAvatar;
        [SerializeField] int windowWidth = 480;
        [SerializeField] int windowHeight = 720;
        [SerializeField] bool startTopmost = true;
        [SerializeField] KeyCode topmostKey = KeyCode.F8;
        [SerializeField] int activeFrameRate = OverlayFrameRate.Active;
        [SerializeField] int idleFrameRate = OverlayFrameRate.Idle;
        [SerializeField] float idleAfterSeconds = OverlayFrameRate.IdleAfterSeconds;
        [SerializeField] float opaqueAlphaThreshold = ClickThroughDecision.DefaultOpaqueAlpha;

        IWindowChrome _chrome;
        Camera _camera;
        bool _started;
        bool _topmost;

        // JUH-164: "Stay above games", and whether a game is the window in front.
        bool _stayAboveGames = true;
        bool _gameInFront;
        bool _appliedTopmost;
        long _lastForeground;
        float _nextGameCheck;
        bool _resolutionApplied;
        bool _chromeApplied;
        bool _dragging;
        bool _yawDrag;
        bool _handDrag;
        bool _handLeading;
        bool _handPulling;
        bool _handLeadRight;
        Vector2 _handStart;
        Vector2 _handFollow;
        Vector2Int _handWindowStart;
        Vector2Int _handCursorStart;
        Vector2Int _handLastCursor;
        float _handSpeedSample;
        IHandLeadTarget _handLead;
        bool _rotating;
        bool _leftWasHeld;
        bool _rightWasHeld;
        bool _middleWasHeld;
        float _yawPointerX;
        bool _clickThrough;
        OverlayClickThrough _clickThroughMode = OverlayClickThrough.Silhouette;
        float _windowScale = 1f;
        int _anchorRight;
        int _anchorBottom;
        bool _hasAnchor;
        int _repositionFrames;
        int _appliedWidth = -1;
        int _appliedHeight = -1;
        AvatarCameraFrame _frame;
        PortraitTurnDrag _portraitTurn;
        PortraitZoomDrag _portraitZoom;
        int _shownSizePct = -1;
        int _shownZoomPct = -1;
        int _warmup;
        float _nextTopmostAssert;
        float _idleFor;
        int _appliedRate = -1;
        WindowDrag _drag;
        bool _samplePending;
        bool _sampleRoutineRunning;
        bool _onSilhouette;
        bool _hasSample;
        Vector2Int _pendingSample = new Vector2Int(-1, -1);
        Vector2Int _sampledPixel = new Vector2Int(int.MinValue, int.MinValue);
        Texture2D _pixel;
        WaitForEndOfFrame _endOfFrame;
        MaterialPropertyBlock _tintBlock;
        PointerEventData _pointer;
        EventSystem _pointerSystem;
        readonly List<RaycastResult> _uiHits = new List<RaycastResult>(4);
        int _fpsFrames;
        float _fpsTimer;
        string _fpsText = "--";
        MonoBehaviour[] _behaviours;
        IAvatarAnimator _animator;
        IAvatarTurntable _turntable;
        string _emotionText = "";
        Emotion _shownEmotion;
        float _shownIntensity = -1f;
        bool _shownTalking;
        bool _emotionReady;
        string _rotateText = AvatarRotateMode.OffLabel;
        bool _shownRotating;
        bool _rotateReady;
        float _lastSilhouetteClick = -1f;
        bool _companionVisible = true;

        /// <summary>The desktop "Always on top" setting (F8).</summary>
        public bool IsTopmost => _topmost;

        /// <summary>
        /// JUH-164: whether her window is topmost right now: "Always on top", or "Stay above games"
        /// while a game is in front. Every move and resize uses this, so none of them drops her.
        /// </summary>
        public bool EffectiveTopmost => GameAbove.Want(_topmost, _stayAboveGames, _gameInFront);

        public bool StayAboveGames => _stayAboveGames;

        /// <summary>True while a game (full-screen or detected) is the window in front.</summary>
        public bool GameInFront => _gameInFront;

        /// <summary>
        /// The debug text top-left (topmost, fps, emotion, key hints, rotate/size/zoom). Off by
        /// default since JUH-104; Settings > Overlay > "Show debug info" turns it on. While it is
        /// off its area clicks through like any empty pixel. Hotkeys work either way.
        /// </summary>
        public bool ShowDebugInfo { get; set; }

        int _sideRoom;

        /// <summary>
        /// JUH-104 new UI: transparent, click-through room (pixels) added on both sides of her so
        /// the chat box can sit beside her. Her own placement, anchor and walking use the window
        /// without this room, so she stays where she is. 0 (the default, and always with the new
        /// UI off) is the window exactly as on main. The room may hang off the screen edge.
        /// </summary>
        public int SideRoom => _sideRoom;

        public void SetSideRoom(int pixels)
        {
            if (pixels < 0)
                pixels = 0;
            if (pixels == _sideRoom)
                return;
            _sideRoom = pixels;
            if (_started)
                ApplySizedWindow(true);
        }

        int _bottomRoom;

        /// <summary>
        /// JUH-104 new UI (2D video): room (pixels) below her for the chat box, so she stands on top
        /// of it. Her part of the window is lifted by this much and her walking floor rises with it.
        /// 0 (default, and always with the new UI off) is the window as on main.
        /// </summary>
        public int BottomRoom => _bottomRoom;

        public void SetBottomRoom(int pixels)
        {
            if (pixels < 0)
                pixels = 0;
            if (pixels == _bottomRoom)
                return;
            // Resize around where she stands now (she may have walked away from the last drop point),
            // not where she was last dropped; the floor then lifts her onto the box or lets her down.
            if (_started && !_dragging)
                RememberAnchor();
            _bottomRoom = pixels;
            _bottomRoomChangedAt = Time.unscaledTime;
            if (_started)
                ApplySizedWindow(true);
        }

        int _shownBottomRoom;
        float _bottomRoomChangedAt;

        /// <summary>
        /// The bottom room that matches the frame Unity is drawing. Unity reports the new window
        /// height a frame or two after a resize; laying her out with the new room in the old height
        /// squashed her and the chat box, which changed the room again (a feedback loop: she kept
        /// falling through the box). The new room is used once the window really has the new height
        /// (or after half a second, in case Windows kept a different size).
        /// </summary>
        public int ShownBottomRoom
        {
            get
            {
                if (_shownBottomRoom != _bottomRoom
                    && (Screen.height == _appliedHeight || Time.unscaledTime - _bottomRoomChangedAt > 0.5f))
                    _shownBottomRoom = _bottomRoom;
                return _shownBottomRoom;
            }
        }

        /// <summary>Her own window height (pixels): the window size setting, without any room for the chat box.</summary>
        public int BodyHeight => Mathf.Max(1, windowHeight);

        /// <summary>Her part of the window in Unity screen pixels (origin bottom-left): the window without the side and bottom room.</summary>
        public Rect BodyRect
        {
            get
            {
                var below = ShownBottomRoom;
                return new Rect(_sideRoom, below, Mathf.Max(1, Screen.width - 2 * _sideRoom), Mathf.Max(1, Screen.height - below));
            }
        }

        /// <summary>The debug text rectangle (moves with the side room so it stays on her part of the window).</summary>
        Rect HudRect => new Rect(PanelRect.x + _sideRoom, PanelRect.y, PanelRect.width, PanelRect.height);
        public bool IsClickThrough => _clickThrough;
        public float WindowScale => _windowScale;
        public int IdleFrameRate => idleFrameRate;
        public OverlayClickThrough ClickThroughMode => _clickThroughMode;
        public bool IsCompanionVisible => _companionVisible;
        public IWindowChrome Chrome => _chrome;

        /// <summary>True while the user drags the window. Desktop presence pauses then.</summary>
        public bool IsDragging => _dragging;

        public void StartCompanion()
        {
            if (_started)
                return;

            _started = true;
            _chrome = WindowChrome.Create();
            _topmost = startTopmost;
            _endOfFrame = new WaitForEndOfFrame();
            _camera = Camera.main;
            ApplyTransparentCamera(_camera);
            _windowScale = PlayerPrefs.GetFloat(OverlayWindowSize.ScalePrefKey, 1f);
            EnsureCameraFrame();
            TintAvatar();
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            ApplyFrameRate(activeFrameRate);
            ApplyPlayerResolution();
            EnsureChrome();
            PushAvatarScale();
            LockUiPixels();
        }

        void Start()
        {
            StartCompanion();
        }

        void Update()
        {
            if (!_started)
                return;

            EnsureChrome();
            bool inside = TryReadPointer(out var unityScreen, out var screenCursor);
            bool overPanel = ShowDebugInfo && inside && OverlayPointerMath.IsInsideTopLeftRect(HudRect, unityScreen, Screen.height);
            bool overDebug = inside && IsOverDebugPanel(unityScreen);
            bool eventUi = inside && IsOverUi(unityScreen);
            bool overOtherUi = overDebug || eventUi;
            bool overUi = overPanel || overOtherUi;
            var pixel = new Vector2Int(Mathf.RoundToInt(unityScreen.x), Mathf.RoundToInt(unityScreen.y));
            bool outsideSlack = !_hasSample || !SilhouetteHit.WithinSlack(_sampledPixel, pixel, SilhouetteHit.SampleSlackPixels);
            bool onSilhouette = inside && _onSilhouette && (overUi || !IsOverDecoration(unityScreen));
            bool leftHeld = LeftHeld();
            bool leftDown = leftHeld && !_leftWasHeld;
            _leftWasHeld = leftHeld;
            bool rightHeld = RightHeld();
            bool rightDown = rightHeld && !_rightWasHeld;
            _rightWasHeld = rightHeld;
            bool middleHeld = MiddleHeld();
            bool middleDown = middleHeld && !_middleWasHeld;
            _middleWasHeld = middleHeld;

            if (_turntable == null)
                _turntable = GetComponent<IAvatarTurntable>();

            bool preview = AvatarPortraitPreview.Active;
            bool overPortrait = onSilhouette && !outsideSlack && !overUi;
            if (preview)
            {
                UpdatePortraitTurn(rightDown, rightHeld, overPortrait, screenCursor, unityScreen);
                UpdatePortraitZoom(middleDown, middleHeld, overPortrait, screenCursor, unityScreen);
            }
            else
            {
                _portraitTurn = default;
                _portraitZoom = default;
            }

            bool toggle = !preview && AvatarRotateMode.ShouldToggle(rightDown, onSilhouette, overUi);
            // JUH-104/JUH-101: with the new UI on, right-click opens the wheel or a body touch
            // menu. Rotate mode is no longer used with the 2D portrait. Without a handler this
            // is always false.
            if (toggle && !_rotating && AvatarContextMenu.TryOpen(unityScreen))
                toggle = false;
            _rotating = AvatarRotateMode.Next(_rotating, toggle, Input.GetKeyDown(KeyCode.Escape));
            bool resetKey = Input.GetKeyDown(KeyCode.R) && !DebugInputGuard.IsBlocked(KeyCode.R);
            if (!AvatarPortraitPreview.Active && _turntable != null
                && AvatarRotateMode.ShouldReset(_rotating, resetKey, middleDown, onSilhouette, overUi))
                _turntable.ResetYaw();
            if (!AvatarPortraitPreview.Active && middleDown && onSilhouette && !overUi)
                ResetCameraZoom();

            if (leftDown && overOtherUi)
                FocusForTyping();

            if (leftDown && onSilhouette && !overUi && !_portraitTurn.Active && !_portraitZoom.Active)
            {
                if (AvatarDoubleClick.IsSecond(_lastSilhouetteClick, Time.unscaledTime))
                {
                    _lastSilhouetteClick = -1f;
                    NotifyAvatarDoubleClick();
                }
                else
                {
                    _lastSilhouetteClick = Time.unscaledTime;
                }
            }

            if (!_yawDrag && leftDown && AvatarRotateMode.ShouldRotateInsteadOfMovingWindow(_rotating, onSilhouette, overUi))
            {
                _yawDrag = true;
                _yawPointerX = unityScreen.x;
            }

            if (_yawDrag)
            {
                if (leftHeld && _rotating)
                {
                    float delta = unityScreen.x - _yawPointerX;
                    _yawPointerX = unityScreen.x;
                    if (delta != 0f && _turntable != null)
                        _turntable.AddYawPixels(delta);
                }
                else
                {
                    _yawDrag = false;
                    if (_turntable != null)
                        _turntable.CommitYaw();
                }
            }

            if (!_portraitTurn.Active && !_portraitZoom.Active
                && UpdateHandDrag(leftDown, leftHeld, unityScreen, onSilhouette, overUi))
            {
                _clickThrough = false;
                _chrome.SetClickThrough(false);
                return;
            }

            if (!_dragging && !_yawDrag && !_portraitTurn.Active && !_portraitZoom.Active
                && WindowDragGate.ShouldStart(leftDown, onSilhouette, overPanel, overOtherUi)
                && _chrome.TryGetWindowPosition(out var origin) && _chrome.TryGetScreenCursor(out var cursor))
            {
                _dragging = true;
                _drag = new WindowDrag(origin, cursor);
            }

            if (_dragging)
            {
                if (leftHeld && _chrome.TryGetScreenCursor(out screenCursor))
                    _chrome.MoveWindow(_drag.PositionFor(screenCursor), EffectiveTopmost);
                else if (!leftHeld)
                {
                    _dragging = false;
                    RememberAnchor();
                }
            }

            float scroll = Input.mouseScrollDelta.y;
            bool adjustView = Mathf.Abs(scroll) > 0.01f && (preview
                ? overPortrait && !_portraitTurn.Active && !_portraitZoom.Active
                : OverlayWindowSize.CursorCanAdjust(onSilhouette, overUi));
            if (adjustView)
            {
                bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
                if (preview)
                    _frame?.ZoomPortrait(scroll, unityScreen);
                else if (ctrl)
                    AdjustSize(scroll);
                else
                    AdjustZoom(scroll, unityScreen);
            }

            _clickThrough = OverlayClickThroughPolicy.ShouldClickThrough(_clickThroughMode, overUi,
                onSilhouette, _dragging || _yawDrag || _portraitTurn.Active || _portraitZoom.Active);
            _chrome.SetClickThrough(_clickThrough);
            QueueAlphaSample(inside, outsideSlack, pixel);

            if (Input.GetKeyDown(topmostKey) && !DebugInputGuard.IsBlocked(topmostKey))
                SetTopmost(!_topmost);

            bool awake = inside || leftHeld || rightHeld || middleHeld || _dragging || _yawDrag
                || _portraitZoom.Active || adjustView || Input.anyKey || KeepAwake();
            if (awake)
                _idleFor = 0f;
            else
                _idleFor += Time.unscaledDeltaTime;

            ApplyFrameRate(OverlayFrameRate.Choose(_idleFor, idleAfterSeconds, activeFrameRate, idleFrameRate));
            AccumulateFps();

            if (_warmup > 0 && _chrome.IsSupported)
            {
                _chrome.TryApplyTransparentPopup();
                _chrome.SetTopmost(EffectiveTopmost);
                _chrome.SetClickThrough(_clickThrough);
                _warmup--;
                if (_warmup == 0 && !_dragging)
                    ApplySizedWindow(false);
            }

            // JUH-164: a game in front keeps her on top even with "Always on top" off. A
            // borderless/windowed-fullscreen game can also create its own topmost window after
            // Happi starts, so she is put back on top at once when the window in front changes,
            // and every 0.75 s. Reasserting never activates her or restores a minimized window.
            var frontChanged = TrackGameInFront();
            var wantTopmost = EffectiveTopmost;
            if (wantTopmost != _appliedTopmost && _chrome.IsSupported)
            {
                _appliedTopmost = wantTopmost;
                _chrome.SetTopmost(wantTopmost);
                if (!_topmost)
                    Debug.Log(wantTopmost ? "Overlay: a game is in front, staying above it" : "Overlay: the game left the front, back to the desktop setting");
            }

            if (wantTopmost && _companionVisible && _chrome.IsSupported
                && (frontChanged || Time.unscaledTime >= _nextTopmostAssert))
            {
                _nextTopmostAssert = Time.unscaledTime + 0.75f;
                _chrome.ReassertTopmost();
            }

            if (_repositionFrames > 0 && !_dragging && _chrome != null && _chrome.IsSupported)
            {
                ApplySizedWindow(false);
                _repositionFrames--;
            }
        }

        /// <summary>
        /// A taskbar click on a hidden overlay brings the window back. The tray state is the
        /// authority, so route it through the tray when it is present.
        /// </summary>
        void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus || _companionVisible || _chrome == null)
                return;
            var tray = GetComponent<CompanionTray>();
            if (tray != null)
                tray.ShowCompanion();
            else
                SetCompanionVisible(true);
        }

        void OnGUI()
        {
            if (!_started || !ShowDebugInfo)
                return;

            RefreshEmotionLabel();
            RefreshRotateLabel();
            var line = RotateStyle();
            var dx = _sideRoom;
            GUI.Box(HudRect, GUIContent.none);
            GUI.Label(new Rect(12f + dx, 10f, 336f, 18f), _topmost ? TopmostOnLabel : TopmostOffLabel, line);
            GUI.Label(new Rect(12f + dx, 28f, 336f, 18f), _fpsText, line);
            GUI.Label(new Rect(12f + dx, 46f, 336f, 18f), _emotionText, line);
            GUI.Label(new Rect(12f + dx, 64f, 336f, 18f), AvatarAnimatorModel.DebugHint, line);
            GUI.Label(new Rect(12f + dx, 82f, 336f, 18f), _rotateText, line);
        }

        void OnDestroy()
        {
            if (_pixel != null)
                Destroy(_pixel);
        }

        public static void ApplyTransparentCamera(Camera camera)
        {
            if (camera == null)
                return;

            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            camera.allowHDR = false;
            camera.allowMSAA = false;
        }

        public void FocusForTyping()
        {
            if (_chrome != null)
                _chrome.FocusForTyping();
        }

        public void SetTopmost(bool topmost)
        {
            _topmost = topmost;
            if (_chrome != null && _chrome.IsSupported)
            {
                _appliedTopmost = EffectiveTopmost;
                _chrome.SetTopmost(_appliedTopmost);
            }
        }

        /// <summary>JUH-164: "Stay above games" (on by default).</summary>
        public void SetStayAboveGames(bool on)
        {
            _stayAboveGames = on;
        }

        /// <summary>
        /// Looks at the window in front when it changes, and once a second (a game can switch to
        /// borderless fullscreen after it opens). Happi's own window in front keeps the last
        /// answer, so clicking her to chat mid-game doesn't drop her. True when the window in
        /// front changed. Doesn't allocate.
        /// </summary>
        bool TrackGameInFront()
        {
            if (_chrome == null || !_chrome.IsSupported)
                return false;
            var front = _chrome.ForegroundWindow();
            var changed = front != _lastForeground;
            if (!changed && Time.unscaledTime < _nextGameCheck)
                return false;
            _lastForeground = front;
            _nextGameCheck = Time.unscaledTime + 1f;
            bool own, shell, covers;
            if (front == 0 || !_chrome.DescribeWindow(front, out own, out shell, out covers))
            {
                _gameInFront = false;
                return changed;
            }

            if (!own)
                _gameInFront = GameAbove.IsGameWindow(false, shell, covers, front == GameWindowNow.Hwnd);
            return changed;
        }

        public void SetClickThroughMode(OverlayClickThrough mode)
        {
            _clickThroughMode = AvatarPortraitPreview.Active ? OverlayClickThrough.Silhouette : mode;
        }

        public void SetIdleFrameRate(int fps)
        {
            if (fps < 1)
                fps = 1;
            if (fps > OverlayFrameRate.Active)
                fps = OverlayFrameRate.Active;
            idleFrameRate = fps;
        }

        public void SetWindowScale(float scale)
        {
            if (!_started)
                StartCompanion();

            _windowScale = scale;
            ApplySizedWindow(true);
            PlayerPrefs.SetFloat(OverlayWindowSize.ScalePrefKey, _windowScale);
            PushAvatarScale();
            LockUiPixels();
        }

        public void SetCompanionVisible(bool visible)
        {
            _companionVisible = visible;
            if (_chrome == null)
                return;

            _chrome.SetWindowVisible(visible);
            if (visible && _chrome.IsSupported)
                _chrome.SetTopmost(EffectiveTopmost);
        }

        void ApplyPlayerResolution()
        {
            if (_resolutionApplied)
                return;

            _resolutionApplied = true;
            _windowScale = OverlayWindowSize.ClampScale(_windowScale, 10000, 10000);
            OverlayWindowSize.SizeFor(WindowFactor(), out windowWidth, out windowHeight);
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            Screen.fullScreenMode = FullScreenMode.Windowed;
            Screen.SetResolution(windowWidth, windowHeight, FullScreenMode.Windowed);
            _appliedWidth = windowWidth;
            _appliedHeight = windowHeight;
            _warmup = 30;
            _repositionFrames = 30;
#endif
        }

        void EnsureChrome()
        {
            if (_chrome == null || !_chrome.IsSupported || _chromeApplied)
                return;

            if (!_chrome.TryApplyTransparentPopup())
                return;

            _chromeApplied = true;
            _warmup = 30;
            _chrome.SetTopmost(EffectiveTopmost);
            ApplySizedWindow(true);
        }

        public bool TryGetDesktopWindow(out DesktopWindow window)
        {
            window = default;
            if (_chrome == null || !_chrome.IsSupported)
                return false;
            if (!_chrome.TryGetWindowRect(out var left, out var top, out var right, out var bottom))
                return false;

            if (!_chrome.TryGetWorkArea(out var workLeft, out var workTop, out var workRight, out var workBottom))
            {
                workLeft = left;
                workTop = top;
                workRight = right;
                workBottom = bottom;
            }

            window = new DesktopWindow
            {
                Left = left,
                Top = top,
                Right = right,
                Bottom = bottom,
                WorkLeft = workLeft,
                WorkTop = workTop,
                WorkRight = workRight,
                WorkBottom = workBottom,
            };
            return true;
        }

        void EnsureCameraFrame()
        {
            if (_frame == null)
                _frame = GetComponent<AvatarCameraFrame>();
            if (_frame == null)
                _frame = gameObject.AddComponent<AvatarCameraFrame>();

            _frame.Attach(_camera);
            _frame.SetZoom(Mathf.Clamp01(PlayerPrefs.GetFloat(OverlayWindowSize.ZoomPrefKey, 0f)));
            PushAvatarScale();
        }

        void ResetCameraZoom()
        {
            if (_frame == null)
                return;

            _frame.ResetZoom();
            PlayerPrefs.SetFloat(OverlayWindowSize.ZoomPrefKey, 0f);
        }

        void UpdatePortraitTurn(bool pressed, bool held, bool overPortrait, Vector2Int screen, Vector2 unityScreen)
        {
            if (pressed && overPortrait && !_dragging && !_portraitZoom.Active)
                _portraitTurn.Begin(screen);
            if (!_portraitTurn.Active)
                return;

            int delta = _portraitTurn.Move(screen);
            if (delta != 0)
                _turntable?.AddYawPixels(delta);

            if (!held && _portraitTurn.End() && overPortrait)
                AvatarContextMenu.TryOpen(unityScreen);
        }

        void UpdatePortraitZoom(bool pressed, bool held, bool overPortrait, Vector2Int screen, Vector2 unityScreen)
        {
            if (pressed && overPortrait && !_portraitTurn.Active && !_dragging)
                _portraitZoom.Begin(screen);
            if (!_portraitZoom.Active)
                return;

            int delta = _portraitZoom.Move(screen);
            if (delta != 0)
                _frame?.ZoomPortraitByPixels(delta, unityScreen);

            if (!held && _portraitZoom.End())
                _frame?.ZoomPortrait(1f, unityScreen);
        }

        void AdjustZoom(float scrollY, Vector2 unityScreen)
        {
            if (_frame == null)
                return;

            float next = OverlayWindowSize.NextZoom(_frame.TargetZoom, scrollY);
            if (_frame.TryPivotFromCursor(unityScreen, out var pivot))
                _frame.SetZoomToward(next, pivot);
            else
                _frame.SetZoom(next);

            PlayerPrefs.SetFloat(OverlayWindowSize.ZoomPrefKey, next);
        }

        void AdjustSize(float scrollY)
        {
            int workWidth = 10000;
            int workHeight = 10000;
            if (TryReadWorkArea(out var left, out var top, out var right, out var bottom))
            {
                workWidth = right - left;
                workHeight = bottom - top;
            }

            _windowScale = OverlayWindowSize.NextScale(_windowScale, scrollY, workWidth, workHeight);
            PlayerPrefs.SetFloat(OverlayWindowSize.ScalePrefKey, _windowScale);
            ApplySizedWindow(true);
            PushAvatarScale();
            LockUiPixels();
        }

        float WindowFactor()
        {
            return OverlayWindowSize.ClampScale(OverlayWindowSize.WindowFactorFor(_windowScale), 10000, 10000);
        }

        void PushAvatarScale()
        {
            if (_frame == null)
                return;

            float factor = 1f;
            if (_chrome != null && _chrome.IsSupported && windowHeight > 0)
                factor = windowHeight / (float)OverlayWindowSize.BaseHeight;
            _frame.SetModelScale(_windowScale, factor);
        }

        void LockUiPixels()
        {
            var scalers = FindObjectsByType<CanvasScaler>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (var i = 0; i < scalers.Length; i++)
            {
                var scaler = scalers[i];
                if (scaler == null)
                    continue;

                scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                scaler.scaleFactor = 1f;
            }
        }

        void ApplySizedWindow(bool allowResize)
        {
            bool haveWork = TryReadWorkArea(out var workLeft, out var workTop, out var workRight, out var workBottom);
            int workWidth = haveWork ? workRight - workLeft : 10000;
            int workHeight = haveWork ? workBottom - workTop : 10000;
            _windowScale = OverlayWindowSize.ClampScale(_windowScale, workWidth, workHeight);
            float factor = OverlayWindowSize.ClampScale(OverlayWindowSize.WindowFactorFor(_windowScale), workWidth, workHeight);
            OverlayWindowSize.SizeFor(factor, out var width, out var height);
            windowWidth = width;
            windowHeight = height;
            if (!haveWork || _chrome == null || !_chrome.IsSupported)
                return;

            if (!_hasAnchor)
            {
                _anchorRight = workRight - OverlayWindowSize.EdgeMargin;
                _anchorBottom = workBottom - OverlayWindowSize.EdgeMargin;
                _hasAnchor = true;
            }

            OverlayWindowSize.PlaceAnchored(
                _anchorRight,
                _anchorBottom,
                workLeft,
                workTop,
                workRight,
                workBottom - _bottomRoom,
                width,
                height,
                out var x,
                out var y);

            // Room below her (new UI, 2D): the window grows down; her part keeps its size.
            height += _bottomRoom;

            // Side room (new UI only): her part keeps its place; the window grows around it.
            if (_sideRoom > 0)
            {
                x -= _sideRoom;
                width += _sideRoom * 2;
                windowWidth = width;
            }

            bool sizeChanged = width != _appliedWidth || height != _appliedHeight;
            _appliedWidth = width;
            _appliedHeight = height;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (allowResize && sizeChanged)
            {
                Screen.fullScreenMode = FullScreenMode.Windowed;
                Screen.SetResolution(width, height, FullScreenMode.Windowed);
                _repositionFrames = 30;
                if (_warmup < 30)
                    _warmup = 30;
            }
#endif
            _chrome.PlaceWindow(new Vector2Int(x, y), width, height, EffectiveTopmost);
        }

        bool TryReadWorkArea(out int left, out int top, out int right, out int bottom)
        {
            left = 0;
            top = 0;
            right = 0;
            bottom = 0;
            if (_chrome == null || !_chrome.IsSupported)
                return false;

            if (_chrome.TryGetWorkArea(out left, out top, out right, out bottom) && right > left && bottom > top)
                return true;

            if (_chrome.TryGetMonitorSize(out var monitor) && monitor.x > 0 && monitor.y > 0)
            {
                left = 0;
                top = 0;
                right = monitor.x;
                bottom = monitor.y;
                return true;
            }

            return false;
        }

        void RememberAnchor()
        {
            if (_chrome == null || !_chrome.TryGetWindowRect(out _, out _, out var right, out var bottom))
                return;

            _anchorRight = right - _sideRoom;
            _anchorBottom = bottom - _bottomRoom;
            _hasAnchor = true;
        }

        public bool TryGetUnityScreenCursor(out float x, out float y)
        {
            if (_chrome != null && _chrome.IsSupported && _chrome.TryGetClientCursor(out var client, out var clientSize)
                && clientSize.x > 0 && clientSize.y > 0)
            {
                var unity = OverlayPointerMath.ToUnityScreen(client.x, client.y, clientSize.x, clientSize.y, Screen.width, Screen.height);
                x = unity.x;
                y = unity.y;
                return true;
            }

            var mouse = Input.mousePosition;
            x = mouse.x;
            y = mouse.y;
            return true;
        }

        bool TryReadPointer(out Vector2 unityScreen, out Vector2Int screenCursor)
        {
            if (_chrome != null && _chrome.IsSupported && _chrome.TryGetClientCursor(out var client, out var clientSize))
            {
                bool inside = OverlayPointerMath.IsInsideClient(client.x, client.y, clientSize.x, clientSize.y);
                unityScreen = OverlayPointerMath.ToUnityScreen(client.x, client.y, clientSize.x, clientSize.y, Screen.width, Screen.height);
                _chrome.TryGetScreenCursor(out screenCursor);
                return inside;
            }

            var mouse = Input.mousePosition;
            unityScreen = new Vector2(mouse.x, mouse.y);
            screenCursor = new Vector2Int(Mathf.RoundToInt(mouse.x), Mathf.RoundToInt(Screen.height - mouse.y));
            return mouse.x >= 0f && mouse.y >= 0f && mouse.x < Screen.width && mouse.y < Screen.height;
        }

        bool KeepAwake()
        {
            if (_behaviours == null)
                _behaviours = GetComponents<MonoBehaviour>();

            for (var i = 0; i < _behaviours.Length; i++)
            {
                var wake = _behaviours[i] as IOverlayKeepAwake;
                if (wake != null && wake.KeepFrameRateActive)
                    return true;
            }

            return false;
        }

        IHandLeadTarget HandLead()
        {
            if (_handLead != null)
                return _handLead;
            var all = FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (var i = 0; i < all.Length; i++)
            {
                var candidate = all[i] as IHandLeadTarget;
                if (candidate != null)
                {
                    _handLead = candidate;
                    break;
                }
            }

            return _handLead;
        }

        /// <summary>
        /// JUH-194: while her hand is held, a drag is a pull or a sideways lead, not a
        /// window move. The direction picks the clip; the distance keeps a click from
        /// starting either. This runs before the ordinary window drag.
        /// </summary>
        bool UpdateHandDrag(bool leftDown, bool leftHeld, Vector2 unityScreen, bool onSilhouette, bool overUi)
        {
            var hand = HandLead();
            if (hand == null)
                return false;

            if (leftDown && !_handDrag && onSilhouette && !overUi && hand.IsHandHeld)
            {
                _handDrag = true;
                _handLeading = false;
                _handPulling = false;
                _handStart = unityScreen;
                _handFollow = unityScreen;
                if (_chrome != null && _chrome.TryGetWindowPosition(out var start))
                {
                    _handWindowStart = start;
                    _handFollow = start;
                }
                if (_chrome != null)
                    _chrome.TryGetScreenCursor(out _handCursorStart);
                _handLastCursor = _handCursorStart;
                _handSpeedSample = Time.unscaledTime;
            }

            if (!_handDrag)
                return false;

            if (!leftHeld)
            {
                if (_handLeading)
                    hand.EndHandLead();
                if (_handPulling)
                    hand.EndHandPull();
                hand.SetHandLeadSpeed(1f);
                if (_handLeading)
                    RememberAnchor();
                _handDrag = false;
                _handLeading = false;
                _handPulling = false;
                return true;
            }

            var delta = unityScreen - _handStart;
            if (!_handLeading && !_handPulling)
            {
                var sideways = Mathf.Abs(delta.x) >= 90f
                    && Mathf.Abs(delta.x) >= Mathf.Abs(delta.y) * 1.15f;
                var towardUser = delta.y <= -55f
                    && Mathf.Abs(delta.y) >= Mathf.Abs(delta.x) * 1.15f;
                if (sideways)
                {
                    _handLeadRight = delta.x > 0f;
                    hand.BeginHandLead(_handLeadRight);
                    _handLeading = true;
                }
                else if (towardUser)
                {
                    hand.BeginHandPull();
                    _handPulling = true;
                }
            }
            else if (_handLeading)
            {
                var right = delta.x > 0f;
                if (right != _handLeadRight)
                {
                    _handLeadRight = right;
                    hand.ChangeHandLeadDirection(right);
                }
            }

            if (_handLeading && _chrome != null && _chrome.TryGetScreenCursor(out var cursor))
            {
                // Speed the walk with the cursor, not with the distance already covered.
                var now = Time.unscaledTime;
                var dt = Mathf.Max(0.001f, now - _handSpeedSample);
                var velocity = (cursor - _handLastCursor).magnitude / dt;
                _handLastCursor = cursor;
                _handSpeedSample = now;
                hand.SetHandLeadSpeed(Mathf.Clamp(velocity / 650f, 0.75f, 2.2f));

                // Slight lag: the window catches up instead of snapping to the cursor.
                var target = new Vector2(_handWindowStart.x, _handWindowStart.y)
                    + new Vector2(cursor.x - _handCursorStart.x, cursor.y - _handCursorStart.y);
                _handFollow = Vector2.Lerp(_handFollow, target, 1f - Mathf.Exp(-Time.unscaledDeltaTime / 0.04f));
                _chrome.MoveWindow(Vector2Int.RoundToInt(_handFollow), EffectiveTopmost);
            }

            return true;
        }

        void NotifyAvatarDoubleClick()
        {
            if (_behaviours == null)
                _behaviours = GetComponents<MonoBehaviour>();

            for (var i = 0; i < _behaviours.Length; i++)
            {
                var listener = _behaviours[i] as IAvatarDoubleClick;
                if (listener != null)
                    listener.OnAvatarDoubleClick();
            }
        }

        /// <summary>
        /// Drops the cached list of clickable panels. A panel added after the first frame
        /// (the adult clip window) is otherwise invisible to click-through.
        /// </summary>
        public void RefreshClickTargets()
        {
            _behaviours = null;
        }

        /// <summary>True when a clickable panel covers this Unity screen point.</summary>
        public bool DebugPanelContains(Vector2 unityScreen)
        {
            return IsOverDebugPanel(unityScreen);
        }

        bool IsOverDebugPanel(Vector2 unityScreen)
        {
            if (_behaviours == null)
                _behaviours = GetComponents<MonoBehaviour>();

            for (var i = 0; i < _behaviours.Length; i++)
            {
                var panel = _behaviours[i] as IDebugPanel;
                if (panel == null)
                    continue;

                var rect = panel.InteractiveRect;
                if (rect.width <= 0f || rect.height <= 0f)
                    continue;
                if (OverlayPointerMath.IsInsideTopLeftRect(rect, unityScreen, Screen.height))
                    return true;
            }

            return false;
        }

        bool IsOverDecoration(Vector2 unityScreen)
        {
            if (_behaviours == null)
                _behaviours = GetComponents<MonoBehaviour>();

            for (var i = 0; i < _behaviours.Length; i++)
                if (_behaviours[i] is IOverlayDecoration decoration && decoration.ContainsDecoration(unityScreen))
                    return true;
            return false;
        }

        bool IsOverUi(Vector2 unityScreen)
        {
            var system = EventSystem.current;
            if (system == null)
                return false;

            if (_pointer == null || _pointerSystem != system)
            {
                _pointerSystem = system;
                _pointer = new PointerEventData(system);
            }

            _pointer.position = unityScreen;
            _uiHits.Clear();
            system.RaycastAll(_pointer, _uiHits);
            return _uiHits.Count > 0;
        }

        bool LeftHeld()
        {
            if (_chrome != null && _chrome.IsSupported)
                return _chrome.IsLeftButtonHeld();

            return Input.GetMouseButton(0);
        }

        bool RightHeld()
        {
            if (_chrome != null && _chrome.IsSupported)
                return _chrome.IsRightButtonHeld();

            return Input.GetMouseButton(1);
        }

        bool MiddleHeld()
        {
            if (_chrome != null && _chrome.IsSupported)
                return _chrome.IsMiddleButtonHeld();

            return Input.GetMouseButton(2);
        }

        static GUIStyle RotateStyle()
        {
            if (_rotateStyle == null)
            {
                _rotateStyle = new GUIStyle(GUI.skin.label);
                _rotateStyle.wordWrap = false;
                _rotateStyle.clipping = TextClipping.Clip;
            }

            return _rotateStyle;
        }

        void QueueAlphaSample(bool inside, bool outsideSlack, Vector2Int pixel)
        {
            if (!SilhouetteHit.ShouldSample(inside, outsideSlack, _sampleRoutineRunning))
                return;

            _pendingSample = pixel;
            _samplePending = true;
            StartCoroutine(SampleAlphaAtEndOfFrame());
        }

        IEnumerator SampleAlphaAtEndOfFrame()
        {
            _sampleRoutineRunning = true;
            yield return _endOfFrame;
            _sampleRoutineRunning = false;
            if (!_samplePending)
                yield break;

            _samplePending = false;
            var pixel = _pendingSample;
            float alpha = 0f;
            if (pixel.x >= 0 && pixel.y >= 0 && pixel.x < Screen.width && pixel.y < Screen.height)
                alpha = ReadFramebufferAlpha(pixel);

            _sampledPixel = pixel;
            _hasSample = true;
            _onSilhouette = SilhouetteHit.NextOpaque(_onSilhouette, alpha, opaqueAlphaThreshold, SilhouetteHit.ReleaseAlpha);
        }

        float ReadFramebufferAlpha(Vector2Int pixel)
        {
            if (_pixel == null)
                _pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);

            var previous = RenderTexture.active;
            RenderTexture.active = null;
            _pixel.ReadPixels(new Rect(pixel.x, pixel.y, 1f, 1f), 0, 0, false);
            RenderTexture.active = previous;

            var data = _pixel.GetRawTextureData<Color32>();
            return data.Length > 0 ? data[0].a / 255f : 0f;
        }

        void ApplyFrameRate(int rate)
        {
            if (rate == _appliedRate)
                return;

            _appliedRate = rate;
            Application.targetFrameRate = rate;
        }

        void RefreshEmotionLabel()
        {
            if (_animator == null)
                _animator = GetComponent<IAvatarAnimator>();
            if (_animator == null)
            {
                if (_emotionText.Length != 0)
                    _emotionText = string.Empty;
                return;
            }

            var emotion = _animator.Emotion;
            var intensity = _animator.EmotionIntensity;
            var talking = _animator.IsTalking;
            if (_emotionReady && emotion == _shownEmotion && talking == _shownTalking && intensity == _shownIntensity)
                return;

            _emotionReady = true;
            _shownEmotion = emotion;
            _shownIntensity = intensity;
            _shownTalking = talking;
            _emotionText = AvatarAnimatorModel.FormatLabel(emotion, intensity, talking);
        }

        void RefreshRotateLabel()
        {
            int sizePct = Mathf.RoundToInt(_windowScale * 100f);
            int zoomPct = _frame != null && _frame.ShownZoom > 0.01f
                ? Mathf.Max(1, Mathf.RoundToInt(_frame.ShownZoom * 100f))
                : 0;
            if (_rotateReady && _shownRotating == _rotating && _shownSizePct == sizePct && _shownZoomPct == zoomPct)
                return;

            _rotateReady = true;
            _shownRotating = _rotating;
            _shownSizePct = sizePct;
            _shownZoomPct = zoomPct;
            _rotateText = AvatarRotateMode.Format(_rotating) + "   Size " + sizePct + "%";
            if (zoomPct > 1)
                _rotateText += "   Zoom " + zoomPct + "%";
        }

        void AccumulateFps()
        {
            _fpsFrames++;
            _fpsTimer += Time.unscaledDeltaTime;
            if (_fpsTimer < 0.5f)
                return;

            int fps = Mathf.RoundToInt(_fpsFrames / _fpsTimer);
            _fpsText = fps.ToString() + " fps";
            _fpsFrames = 0;
            _fpsTimer = 0f;
        }

        void TintAvatar()
        {
            if (placeholderAvatar == null)
            {
                var found = GameObject.Find("Placeholder Avatar");
                if (found != null)
                    placeholderAvatar = found.GetComponent<Renderer>();
            }

            if (placeholderAvatar == null)
                return;

            if (_tintBlock == null)
                _tintBlock = new MaterialPropertyBlock();

            placeholderAvatar.GetPropertyBlock(_tintBlock);
            _tintBlock.SetColor("_Color", AvatarTint);
            _tintBlock.SetColor("_BaseColor", AvatarTint);
            placeholderAvatar.SetPropertyBlock(_tintBlock);
        }
    }
}
