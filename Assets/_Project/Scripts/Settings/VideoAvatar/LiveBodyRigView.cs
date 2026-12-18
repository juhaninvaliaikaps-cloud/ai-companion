using System;
using System.Collections.Generic;
using System.IO;
using AICompanion.Avatar;
using AICompanion.Core;
using AICompanion.Overlay;
using AICompanion.P2lGpu;
using AICompanion.RigMotion;
using UnityEngine;
using UnityEngine.UI;

namespace AICompanion.Settings
{
    /// <summary>
    /// JUH-320: the full-body screen. Draws <c>live-rig.p2lrt</c> from the video-avatar folder
    /// in place of the pre-rendered clips, using the same mode, folder, size and position.
    /// The expression portrait is not involved.
    /// </summary>
    /// <remarks>
    /// Thin: reads the cursor, her voice and her mood, hands them to <see cref="LiveBodyRigModel"/>,
    /// and copies its values into <see cref="P2lGpuAvatar"/>. Runs after LipSyncDriver (12000), so
    /// the mouth weights are this frame's. The renderer draws in its own LateUpdate, so the
    /// picture is one frame behind the values.
    /// </remarks>
    [DefaultExecutionOrder(12100)]
    [DisallowMultipleComponent]
    public sealed class LiveBodyRigView : MonoBehaviour, ILiveBodyGrab
    {
        /// <summary>The rig file in the video-avatar folder.</summary>
        public const string RigFileName = LiveBodyRigFile.FileName;

        const float CheckSeconds = 2f;
        const int PixelWidth = 768;
        const string MissingFolderStatus = "The video folder was not found.";
        const string MissingRigStatus = "Put live-rig.p2lrt in the video folder.";
        const string ShowingStatus = "Live 2D rig.";

        SettingsPanel _settings;
        VideoAvatar _video;
        IMouthDriver _mouth;
        Component _mouthObject;
        ISpeechOutput _speech;
        Component _speechObject;
        IAvatarAnimator _animator;
        Component _animatorObject;
        LiveBodyGrab _grab;
        Texture2D _arms;
        WalkRenderer _renderer;
        HandWalk _walk;
        Texture2D _frame;
        RenderTexture _stage;
        bool _leading, _stageVisible;
        float _elapsed, _lastTravel, _fraction, _wait;
        public bool Walking => _stageVisible;
        public int Steps => _renderer == null ? 0 : (int)_renderer.Pose[7];
        static readonly int ArmSheet = Shader.PropertyToID("_ArmSheet");
        static readonly int ArmPose = Shader.PropertyToID("_ArmPose");
        static readonly int ArmState = Shader.PropertyToID("_ArmState");
        OverlayWindow _window;
        DesktopPresence _presence;

        GameObject _canvasObject;
        Canvas _canvas;
        RectTransform _imageRect;
        RawImage _image;
        Material _material;
        GameObject _rigObject;
        P2lGpuAvatar _avatar;
        LiveBodyRigModel _model;
        readonly LiveBodyRigFile _source = new LiveBodyRigFile();
        string _folder;
        string _appData = string.Empty;
        string _persistent = string.Empty;
        bool _paths;
        bool _readBlocked;
        bool _failed;
        float _checkIn;
        Rect _placed;
        int _seed = Environment.TickCount;

        /// <summary>The live rig is on screen this frame.</summary>
        public bool Showing { get; private set; }

        /// <summary>Try the rig file again. The settings reload button calls this.</summary>
        public void Reload()
        {
            _failed = false;
            _readBlocked = false;
            _checkIn = 0f;
            ReleaseRig();
        }

        /// <summary>The picture rectangle in window pixels from the bottom-left. Empty until she is showing.</summary>
        public Rect BodyRect => _placed;

        /// <summary>The motion owner. Null until the rig has loaded.</summary>
        public LiveBodyRigModel Model => _model;

        /// <summary>The GPU renderer. Null until the rig has loaded. Its world quad stays hidden.</summary>
        public P2lGpuAvatar Renderer => _avatar;

        void LateUpdate()
        {
            Resolve();
            var settings = _settings != null ? _settings.CurrentSettings : null;
            if (!Wanted(settings))
            {
                Hide();
                return;
            }

            if (_avatar == null && !StartRig())
            {
                Hide();
                Note(settings, "The live rig file could not be read.");
                return;
            }

            if (!_avatar.IsReady)
            {
                Fail();
                Note(settings, "The live rig did not start.");
                return;
            }

            if (_model == null)
                _model = NewModel();

            Drive(settings);
            Present();
        }

        void Resolve()
        {
            if (_settings == null)
                _settings = GetComponent<SettingsPanel>();
            if (_video == null)
                _video = GetComponent<VideoAvatar>();
            if (_window == null)
                _window = GetComponent<OverlayWindow>();
            if (_presence == null)
                _presence = GetComponent<DesktopPresence>();
            if (_mouthObject == null)
            {
                _mouth = GetComponent<IMouthDriver>();
                _mouthObject = _mouth as Component;
            }

            if (_speechObject == null)
            {
                _speech = GetComponent<ISpeechOutput>();
                _speechObject = _speech as Component;
            }

            if (_animatorObject == null)
            {
                _animator = GetComponent<IAvatarAnimator>();
                _animatorObject = _animator as Component;
            }

        }

        bool Wanted(CompanionSettings settings)
        {
            if (settings == null || !AvatarModeNames.IsVideo(settings.AvatarMode))
            {
                _checkIn = 0f;
                return false;
            }

            _checkIn -= Time.unscaledDeltaTime;
            if (_checkIn <= 0f)
            {
                _checkIn = CheckSeconds;
                EnsurePaths();
                var folder = VideoAvatarFolders.Select(settings.VideoAvatarFolder, _appData, _persistent, Directory.Exists);
                var legacyFolder = string.IsNullOrWhiteSpace(settings.VideoAvatarFolder)
                    ? PortraitFolders.Primary(_appData, _persistent)
                    : null;
                var path = LiveBodyRigFile.SelectPath(folder, legacyFolder, File.Exists);
                var folderChanged = !string.Equals(folder, _folder, StringComparison.Ordinal);
                var fileChanged = _source.Refresh(path);
                if (folderChanged || fileChanged)
                {
                    _folder = folder;
                    ReleaseRig();
                    _failed = false;
                    _readBlocked = false;
                }
            }
            else if (_readBlocked)
                return false;

            if (!_source.Exists || _failed)
            {
                Note(settings, string.IsNullOrEmpty(_folder) ? MissingFolderStatus : MissingRigStatus);
                return false;
            }

            return true;
        }

        bool StartRig()
        {
            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(_source.FilePath);
                _readBlocked = false;
            }
            catch (Exception error)
            {
                if (!_readBlocked)
                    Debug.LogWarning("Live body rig: could not read " + _source.FilePath + ": " + error.Message, this);
                _readBlocked = true;
                return false;
            }

            _rigObject = new GameObject("Live body rig");
            _rigObject.hideFlags = HideFlags.DontSave;
            _rigObject.SetActive(false);
            _rigObject.transform.SetParent(transform, false);
            _avatar = _rigObject.AddComponent<P2lGpuAvatar>();
            _avatar.rigBytes = bytes;
            _avatar.runtimeBehaviors = false;
            _avatar.displayQuad = false;
            _avatar.pixelWidth = PixelWidth;
            _rigObject.SetActive(true);
            if (!_avatar.IsReady)
            {
                Fail();
                return false;
            }

            if (_image == null && !EnsureUi())
                return false;
            return true;
        }

        LiveBodyRigModel NewModel()
        {
            var count = _avatar.ParameterCount;
            var parameters = new List<RigParameterInfo>(count);
            for (var i = 0; i < count; i++)
            {
                if (!_avatar.TryGetParameter(i, out var id, out var min, out var max, out var value))
                {
                    id = id ?? string.Empty;
                    min = max = value = 0f;
                }

                parameters.Add(new RigParameterInfo(id, min, value, max));
            }

            _grab = new LiveBodyGrab();
            if (_avatar.CanvasWidth == LiveBodyGrab.Width && _avatar.CanvasHeight == LiveBodyGrab.Height)
            {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
                try
                {
                    _renderer = WalkRenderer.Open(Path.Combine(Application.dataPath, "..", "HandWalk"));
                    if (_renderer != null)
                    {
                        _walk = new HandWalk();
                        _frame = new Texture2D(HandWalk.Width, HandWalk.Height, TextureFormat.RGBA32, false);
                        _stage = new RenderTexture(HandWalk.Width, HandWalk.Height, 0, RenderTextureFormat.ARGB32);
                        _stage.Create();
                        Debug.Log("Hand walk: local JUH-316 renderer started.", this);
                    }
                }
                catch (Exception e)
                {
                    CloseWalk();
                    Debug.LogWarning("Hand walk unavailable: " + e.Message, this);
                }
#endif
                var path = Path.ChangeExtension(_source.FilePath, ".arms.png");
                if (File.Exists(path))
                {
                    _arms = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    try
                    {
                        if (!_arms.LoadImage(File.ReadAllBytes(path), true) || _arms.width != 1024 || _arms.height != 1536)
                            throw new InvalidDataException("Expected the 1024 x 1536 Happi arm sheet.");
                        _material.SetTexture(ArmSheet, _arms);
                    }
                    catch (Exception error)
                    {
                        Debug.LogWarning("Live body arms: " + error.Message, this);
                        Destroy(_arms);
                        _arms = null;
                    }
                }
            }

            var model = new LiveBodyRigModel(_seed++, parameters);
            Debug.Log("Live body rig: " + _source.FilePath + " drives " + model.BoundCount + " of " + count + " parameters.", this);
            return model;
        }

        bool EnsureUi()
        {
            var shader = Resources.Load<Shader>("LivePortraitPremultiplied");
            if (shader == null || !shader.isSupported)
            {
                Debug.LogWarning("Live body rig: the premultiplied UI shader did not load.", this);
                Fail();
                return false;
            }

            _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            _canvasObject = new GameObject("LiveBodyRigCanvas");
            _canvasObject.transform.SetParent(transform, false);
            _canvasObject.hideFlags = HideFlags.DontSave;
            _canvas = _canvasObject.AddComponent<Canvas>();
            _canvas.sortingOrder = 5;
            var scaler = _canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.scaleFactor = 1f;

            var picture = new GameObject("Rig");
            picture.transform.SetParent(_canvasObject.transform, false);
            _imageRect = picture.AddComponent<RectTransform>();
            _imageRect.anchorMin = new Vector2(0f, 0f);
            _imageRect.anchorMax = new Vector2(0f, 0f);
            _imageRect.pivot = new Vector2(0f, 0f);
            _image = picture.AddComponent<RawImage>();
            _image.material = _material;
            _image.raycastTarget = false;
            _image.uvRect = LiveBodyRigModel.FullUv();
            _image.enabled = false;
            EnsureCamera();
            return true;
        }

        void EnsureCamera()
        {
            if (_canvas == null)
                return;
            if (_canvas.renderMode == RenderMode.ScreenSpaceCamera && _canvas.worldCamera != null)
                return;

            var camera = Camera.main;
            if (camera == null)
            {
                _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                return;
            }

            _canvas.renderMode = RenderMode.ScreenSpaceCamera;
            _canvas.worldCamera = camera;
            _canvas.planeDistance = 0.6f;
        }

        void Drive(CompanionSettings settings)
        {
            var frame = new LiveBodyFrame();
            if (_model.Turning)
            {
                frame.PointerX = _grab.Pointer.x;
                frame.PointerY = _grab.Pointer.y;
                frame.LeftHeld = _grab.Head && _grab.Held;
            }

            var playing = _mouthObject != null && _mouth.MouthOverride > 0.01f;
            frame.Talking = playing || (_mouthObject == null && _speechObject != null && _speech.IsSpeaking);
            frame.Mouth = _mouthObject != null ? _mouth.Weights : default;
            frame.MaxJawOpen = LipSyncTuning.DefaultMaxJawOpen;
            frame.Excitement = _animatorObject != null
                ? LiveBodyRigModel.Excitement(_animator.Emotion, _animator.EmotionIntensity, frame.Talking)
                : LiveBodyRigModel.Excitement(Emotion.Neutral, 0f, frame.Talking);

            var body = BodyArea();
            var rect = VideoAvatarLayout.Compute(
                body.width,
                body.height,
                _avatar.CanvasWidth,
                _avatar.CanvasHeight,
                settings.VideoAvatarSize,
                settings.VideoAvatarOffsetX,
                settings.VideoAvatarOffsetY);
            rect.position += body.position;
            _grab.Tick(Time.unscaledDeltaTime);
            _model.Tick(frame, Time.deltaTime);
            var values = _model.Values;
            for (var n = 0; n < _model.BoundCount; n++)
            {
                var index = _model.BoundIndex(n);
                _avatar.SetParameter(index, values[index]);
            }

            _placed = rect;
        }

        void Present()
        {
            UpdateWalk();
            int order = _stageVisible ? 68 : 5;
            if (_canvas.sortingOrder != order) _canvas.sortingOrder = order;
            var surface = _stageVisible ? _stage : _avatar.Output as RenderTexture;
            if (_image.texture != surface)
                _image.texture = surface;
            var picture = _stageVisible ? HandWalk.Stage(_placed) : _placed;
            bool extended = !_stageVisible && _grab.Side != 0;
            if (extended)
            {
                picture.x -= picture.width;
                picture.width *= 3f;
                _material.SetVector(ArmPose, new Vector4(_grab.Elbow.x, _grab.Elbow.y, _grab.Palm.x, _grab.Palm.y));
            }
            _material.SetVector(ArmState, new Vector4(extended ? _grab.Side : 0, _grab.Grip, _arms != null ? 1f : 0f, 0f));
            var uv = extended ? new Rect(-1f, 0f, 3f, 1f) : LiveBodyRigModel.FullUv();
            if (_image.uvRect != uv)
                _image.uvRect = uv;
            if (_imageRect.anchoredPosition != picture.position || _imageRect.sizeDelta != picture.size)
            {
                _imageRect.anchoredPosition = picture.position;
                _imageRect.sizeDelta = picture.size;
            }

            if (!_image.enabled)
                _image.enabled = true;
            if (_window != null)
                _window.SetLiveAvatarSurface(surface, _stageVisible ? picture : _placed, this);
            EnsureCamera();
            Showing = true;
            if (_presence != null)
                _presence.SetFootOffset(0f);
            var head = PortraitAnchor.VideoHead(_placed, Screen.height, PortraitAnchor.DefaultHeadX, PortraitAnchor.DefaultHeadY);
            if (_video != null)
                _video.NoteLiveBody(_placed, head, ShowingStatus);
        }

        public bool BeginGrab(Vector2 screen)
        {
            if (_stageVisible)
                return _walk.Regrab(_placed, screen, _renderer.Pose);
            if (!Showing || _model == null || !_grab.Begin(_placed, screen,
                _model.Map.IsBound(RigParam.AngleX) || _model.Map.IsBound(RigParam.AngleY),
                _avatar.CanvasWidth == LiveBodyGrab.Width && _avatar.CanvasHeight == LiveBodyGrab.Height))
                return false;
            if (_renderer != null)
            {
                _walk.Start(_placed, screen, _grab.Head ? 2 : _grab.Side,
                    _grab.Head ? Vector2.zero : new Vector2(97 * _grab.Side, 473));
                _leading = true;
            }
            if (_grab.Head)
                _model.BeginTurn(screen.x, screen.y);
            return true;
        }

        public void MoveGrab(Vector2 screen, bool held)
        {
            if (_leading) _walk.Move(_placed, screen, held);
            _grab.Move(screen, held);
        }

        void UpdateWalk()
        {
            if (!_leading) return;
            _elapsed += Time.unscaledDeltaTime;
            _wait += Time.unscaledDeltaTime;
            if (_renderer.Failed || _wait > 5f)
            {
                Debug.LogWarning("Hand walk unavailable. Returning to the live rig.", this);
                CloseWalk();
                return;
            }

            var chrome = _window.Chrome;
            Vector2Int origin = default;
            int left = 0, right = 0;
            bool located = chrome != null && chrome.TryGetWindowPosition(out origin)
                && chrome.TryGetWorkArea(out left, out _, out right, out _);
            if (_renderer.Receive(_frame))
            {
                _wait = 0;
                var pose = _renderer.Pose;
                float travel = pose[0] - _lastTravel;
                _lastTravel = pose[0];
                if (travel != 0 && located)
                {
                    float change = travel + _fraction;
                    int dx = HandWalk.Travel(change, _walk.Scale, _placed, origin.x, left, right);
                    _fraction = Mathf.Clamp(change - dx / _walk.Scale, -1f, 1f);
                    if (dx != 0)
                    {
                        origin.x += dx;
                        chrome.MoveWindow(origin, _window.EffectiveTopmost);
                        if (_walk.Part != 0) _walk.Move(_placed, _grab.Pointer - new Vector2(dx, 0), true);
                    }
                }
                if (pose[1] > 0 && _walk.Part == 0)
                {
                    _stageVisible = _leading = false;
                    _elapsed = 0;
                    return;
                }
                Graphics.Blit(_frame, _stage, new Vector2(1,-1), new Vector2(0,1));
                _stageVisible = true;
            }
            float x = located ? _walk.LimitedX(_placed, origin.x, left, right) : _walk.Goal.x;
            if (_renderer.Request(_walk, x, _elapsed))
                _elapsed = 0;
        }

        void CloseWalk()
        {
            _renderer?.Dispose();
            _renderer = null;
            _leading = _stageVisible = false;
            _elapsed = _lastTravel = _fraction = _wait = 0;
            if (_frame != null) Destroy(_frame);
            if (_stage != null)
            {
                _stage.Release();
                Destroy(_stage);
            }
            _frame = null;
            _stage = null;
        }

        Rect BodyArea()
        {
            if (_window == null)
                _window = GetComponent<OverlayWindow>();
            return _window != null ? _window.BodyRect : new Rect(0f, 0f, Screen.width, Screen.height);
        }

        void Note(CompanionSettings settings, string status)
        {
            if (_video != null && settings != null && AvatarModeNames.IsVideo(settings.AvatarMode))
                _video.NoteLiveStatus(status);
        }

        void Hide()
        {
            if (_image != null)
                _image.enabled = false;
            Showing = false;
            _placed = new Rect(0f, 0f, 0f, 0f);
            ReleaseRig();
            if (_video != null)
                _video.ClearLiveBody();
        }

        void Fail()
        {
            _failed = true;
            ReleaseRig();
        }

        void ReleaseRig()
        {
            if (_window != null)
                _window.SetLiveAvatarSurface(null, default);
            CloseWalk();
            if (_arms != null)
                Destroy(_arms);
            _arms = null;
            _grab = null;
            _model = null;
            _avatar = null;
            if (_rigObject != null)
                Destroy(_rigObject);
            _rigObject = null;
            if (_image != null)
            {
                _image.texture = null;
                _image.enabled = false;
            }

            Showing = false;
        }

        void EnsurePaths()
        {
            if (_paths)
                return;
            _paths = true;
            _appData = UserDataFolder.ApplicationData ?? string.Empty;
            _persistent = UserDataFolder.PersistentDataPath ?? string.Empty;
        }

        void OnDestroy()
        {
            ReleaseRig();
            if (_material != null)
                Destroy(_material);
            if (_canvasObject != null)
                Destroy(_canvasObject);
            if (_video != null)
                _video.ClearLiveBody();
        }
    }
}
