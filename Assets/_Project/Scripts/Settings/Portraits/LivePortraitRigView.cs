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
    /// JUH-320: shows Happi's live 2D rig in the ribbon chat portrait, in place of the photos.
    /// Thin: reads the cursor, her voice and her mood, hands them to <see cref="LivePortraitRigModel"/>,
    /// and copies its values into #301's <see cref="P2lGpuAvatar"/>. The rig's picture is shown
    /// with a RawImage inside the portrait's rounded mask.
    /// </summary>
    /// <remarks>
    /// Runs after LipSyncDriver (12000), so the mouth weights are this frame's. The renderer draws
    /// in its own LateUpdate (default order), so the picture is one frame behind the values.
    /// </remarks>
    [DefaultExecutionOrder(12100)]
    [DisallowMultipleComponent]
    public sealed class LivePortraitRigView : MonoBehaviour
    {
        /// <summary>The rig file the portrait looks for in the active portrait folder.</summary>
        public const string RigFileName = "live-rig.p2lrt";

        const float CheckSeconds = 2f;
        const float ReleaseAfterHiddenSeconds = 3f;
        const int PixelWidth = 768;

        ExpressionPortraitPanel _panel;
        SettingsPanel _settings;
        IMouthDriver _mouth;
        Component _mouthObject;
        ISpeechOutput _speech;
        Component _speechObject;
        IAvatarAnimator _animator;
        Component _animatorObject;
        IScreenCursor _cursor;
        Component _cursorObject;
        OverlayWindow _window;

        GameObject _rigObject;
        P2lGpuAvatar _avatar;
        LivePortraitRigModel _model;
        RawImage _image;
        Material _material;
        readonly LivePortraitRigFile _source = new LivePortraitRigFile();
        string _folder;
        bool _readBlocked;
        bool _failed;
        float _checkIn;
        float _hiddenFor;
        Rect _uv;
        int _seed = Environment.TickCount;

        /// <summary>The live rig is drawn in the portrait this frame.</summary>
        public bool Showing { get; private set; }

        /// <summary>HappiChatView: the button went down on the portrait with Ctrl held.</summary>
        public void BeginTurn(Vector2 pointer)
        {
            if (_model != null)
                _model.BeginTurn(pointer.x, pointer.y);
        }

        void LateUpdate()
        {
            Resolve();
            var showing = Wanted();
            if (!showing)
            {
                Hide(Time.unscaledDeltaTime);
                return;
            }

            _hiddenFor = 0f;
            if (_avatar == null && !StartRig())
            {
                Hide(0f);
                return;
            }

            if (!_avatar.IsReady)
            {
                // P2lGpuAvatar logged why and released its rig. Wait for a different file.
                Fail();
                Hide(0f);
                return;
            }

            if (_model == null)
                _model = NewModel();

            Drive();
            Present();
        }

        void Resolve()
        {
            if (_panel == null)
                _panel = GetComponent<ExpressionPortraitPanel>();
            if (_settings == null)
                _settings = GetComponent<SettingsPanel>();
            if (_window == null)
                _window = GetComponent<OverlayWindow>();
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

            if (_cursorObject == null)
            {
                _cursor = GetComponent<IScreenCursor>();
                _cursorObject = _cursor as Component;
            }
        }

        bool Wanted()
        {
            var settings = _settings != null ? _settings.CurrentSettings : null;
            if (settings == null || !settings.LivePortraitRig || _panel == null || !_panel.RibbonCutouts
                || _panel.IntimateMode || _panel.PhotoMask == null || ExpressionPortraitPanel.ShownRect.width <= 0f)
            {
                _checkIn = 0f;
                return false;
            }

            _checkIn -= Time.unscaledDeltaTime;
            var folderChanged = !ReferenceEquals(_folder, _panel.CurrentFolder);
            if (folderChanged || _checkIn <= 0f)
            {
                _checkIn = CheckSeconds;
                var path = _source.FilePath;
                if (folderChanged)
                {
                    _folder = _panel.CurrentFolder;
                    path = string.IsNullOrEmpty(_folder) ? null : Path.Combine(_folder, RigFileName);
                }
                if (_source.Refresh(path))
                {
                    Release();
                    _failed = false;
                    _readBlocked = false;
                }
            }
            else if (_readBlocked)
                return false;

            return _source.Exists && !_failed;
        }

        bool StartRig()
        {
            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(_source.FilePath);
                _readBlocked = false;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                // Retry a transient sharing violation at the next poll, not on every frame.
                if (!_readBlocked)
                    Debug.LogWarning("Live portrait rig: could not read " + _source.FilePath + ": " + error.Message, this);
                _readBlocked = true;
                return false;
            }

            // Inactive while the fields are set: OnEnable starts the rig.
            _rigObject = new GameObject("Live portrait rig");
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

            if (_image == null)
                _image = NewImage();
            return _image != null;
        }

        LivePortraitRigModel NewModel()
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

            var model = new LivePortraitRigModel(_seed++, parameters);
            Debug.Log("Live portrait rig: " + RigFileName + " drives " + model.BoundCount + " of " + count + " parameters.", this);
            return model;
        }

        RawImage NewImage()
        {
            var shader = Resources.Load<Shader>("LivePortraitPremultiplied");
            if (shader == null || !shader.isSupported)
            {
                Debug.LogWarning("Live portrait rig: the premultiplied UI shader did not load.", this);
                Fail();
                return null;
            }

            _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            var go = new GameObject("Live rig", typeof(RectTransform));
            go.hideFlags = HideFlags.DontSave;
            var rect = (RectTransform)go.transform;
            rect.SetParent(_panel.PhotoMask, false);
            rect.SetAsLastSibling();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            var image = go.AddComponent<RawImage>();
            image.material = _material;
            image.raycastTarget = false;
            image.enabled = false;
            return image;
        }

        void Drive()
        {
            var frame = new LivePortraitFrame();
            frame.HasPointer = _settings.CurrentSettings.CursorLookAt;
            if (frame.HasPointer || _model.Turning)
                Pointer(out frame.PointerX, out frame.PointerY);
            frame.LeftHeld = LeftHeld();
            var face = LivePortraitRigModel.FacePoint(ExpressionPortraitPanel.ShownRect, Screen.height);
            frame.FaceX = face.x;
            frame.FaceY = face.y;

            var playing = _mouthObject != null && _mouth.MouthOverride > 0.01f;
            frame.Talking = playing || (_mouthObject == null && _speechObject != null && _speech.IsSpeaking);
            frame.Mouth = _mouthObject != null ? _mouth.Weights : default;
            frame.MaxJawOpen = LipSyncTuning.DefaultMaxJawOpen;
            frame.Excitement = _animatorObject != null
                ? LivePortraitRigModel.Excitement(_animator.Emotion, _animator.EmotionIntensity, frame.Talking)
                : LivePortraitRigModel.Excitement(Emotion.Neutral, 0f, frame.Talking);

            _model.Tick(frame, Time.deltaTime);
            var values = _model.Values;
            for (var n = 0; n < _model.BoundCount; n++)
            {
                var index = _model.BoundIndex(n);
                _avatar.SetParameter(index, values[index]);
            }
        }

        void Present()
        {
            var shown = ExpressionPortraitPanel.ShownRect;
            var uv = LivePortraitRigModel.CropUv(_avatar.CanvasWidth, _avatar.CanvasHeight, shown.height > 0f ? shown.width / shown.height : 1f);
            if (_image.texture != _avatar.Output)
                _image.texture = _avatar.Output;
            if (uv != _uv)
            {
                _uv = uv;
                _image.uvRect = uv;
            }

            if (!_image.enabled)
                _image.enabled = true;
            Showing = true;
            _panel.LiveRigShowing = true;
        }

        void Pointer(out float x, out float y)
        {
            if (_cursorObject != null && _cursor.TryGetUnityScreenCursor(out x, out y))
                return;

            var mouse = Input.mousePosition;
            x = mouse.x;
            y = mouse.y;
        }

        bool LeftHeld()
        {
            var chrome = _window != null ? _window.Chrome : null;
            if (chrome != null && chrome.IsSupported)
                return chrome.IsLeftButtonHeld();
            return Input.GetMouseButton(0);
        }

        void Hide(float deltaTime)
        {
            if (Showing)
            {
                Showing = false;
                if (_image != null)
                    _image.enabled = false;
                if (_panel != null)
                    _panel.LiveRigShowing = false;
            }

            // A short hide (ribbon chat taking the whole area) keeps the rig loaded.
            if (_avatar == null)
                return;
            _hiddenFor += deltaTime;
            if (_hiddenFor >= ReleaseAfterHiddenSeconds)
                Release();
        }

        void Fail()
        {
            _failed = true;
            Release();
        }

        void Release()
        {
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
            if (_panel != null)
                _panel.LiveRigShowing = false;
        }

        void OnDestroy()
        {
            Release();
            if (_image != null)
                Destroy(_image.gameObject);
            if (_material != null)
                Destroy(_material);
        }
    }
}
