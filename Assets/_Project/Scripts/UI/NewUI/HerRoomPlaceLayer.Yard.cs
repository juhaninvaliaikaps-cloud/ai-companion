using AICompanion.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AICompanion.NewUI
{
    sealed partial class HerRoomPlaceLayer
    {
        static readonly string[] YardCorners = { "nw", "ne", "sw", "se" };
        readonly RawImage[] _yardTiles = new RawImage[YardCorners.Length];
        RectTransform _yardMap;
        YardWalk _yard;
        Rect _yardCamera;
        Vector2 _yardHerFeet;
        bool _yardActive;
        RawImage _yardTracks;
        Material _yardTrackMaterial;
        Texture2D _yardTrackTexture;
        Color32[] _yardTrackPixels;
        YardSnowTracks _yardSnow;
        YardFootprintStepper _yardFootprints;

        public bool YardWalking => _yardActive && _yard.Walking;
        public RoomFacing YardFacing => _yardActive ? _yard.Facing : RoomFacing.Down;

        void BuildYard()
        {
            _shell.gameObject.AddComponent<RectMask2D>();
            _yardMap = HappiUiKit.Rect(_shell.transform, "Yard map");
            for (var i = 0; i < _yardTiles.Length; i++)
            {
                var image = Raw(_yardMap, YardCorners[i], null, false);
                var left = (i % 2) * 0.5f;
                var top = (i / 2) * 0.5f;
                Anchor(image.gameObject, left, top, left + 0.5f, top + 0.5f);
                _yardTiles[i] = image;
            }

            BuildYardTracks();
            BuildYardWeather();
            _yardMap.gameObject.SetActive(false);
        }

        void ShowYard(HomeVisit visit, bool enabled)
        {
            _yardActive = enabled;
            _yardMap.gameObject.SetActive(enabled);
            _yardPlayerShadow.gameObject.SetActive(enabled);
            _yardHerShadow.gameObject.SetActive(enabled);
            if (!enabled)
            {
                if (_yardTracks != null)
                    _yardTracks.enabled = false;
                _yardSnow = null;
                _yardFootprints = null;
                return;
            }
            if (_yard == null)
                _yard = new YardWalk();
            _yard.Enter(visit.UserDoor);
            _yardHerFeet = _yard.Feet + new Vector2(0.035f, 0f);
            _yardSnow = new YardSnowTracks(_yard.IsSnow);
            _yardFootprints = new YardFootprintStepper(_yardSnow);
            _yardFootprints.Reset(_yard.Feet);
            ClearYardTracks();
            UpdateYardCamera();
        }

        void SetYardPictures(Color tint)
        {
            if (_yardTracks != null)
                _yardTracks.color = tint;
            if (_yardWeatherReady)
                return;
            for (var i = 0; i < _yardTiles.Length; i++)
            {
                _yardTiles[i].texture = Load(YardWalk.TilePath(_shownArt, YardCorners[i]));
                _yardTiles[i].color = tint;
            }
        }

        void SetYardTint(Color tint)
        {
            if (_yardTracks != null)
                _yardTracks.color = tint;
        }

        public void StepYard(RoomFacing facing)
        {
            if (Active && _yardActive)
                _yard.Step(facing);
        }

        public void WalkYardForCapture(Vector2 point) => _yard.WalkTo(point);
        public Rect YardCaptureCamera => _yardCamera;

        public void TickYard(float delta)
        {
            if (!Active || !_yardActive)
                return;
            var door = _yard.Tick(delta);
            if (door != null)
                DoorClicked?.Invoke(door);

            // YardWalk.Feet is the only position source. The track map is in full-yard
            // coordinates, so camera motion and the four tile seams cannot move a print.
            if (_yardFootprints != null && _yardFootprints.Observe(_yard.Feet, _yard.Facing))
                UploadYardTracks();
        }

        public void SetYardPlayerFrame(Texture frame)
        {
            if (Active && _yardActive)
                _player.texture = frame;
        }

        void BuildYardTracks()
        {
            var shader = Resources.Load<Shader>("HerRoom/YardSnowTracks");
            if (shader == null)
                return;
            _yardTrackMaterial = new Material(shader) { hideFlags = HideFlags.DontSave };
            _yardTrackTexture = new Texture2D(YardSnowTracks.MapWidth, YardSnowTracks.MapHeight,
                TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            _yardTrackPixels = new Color32[YardSnowTracks.MapWidth * YardSnowTracks.MapHeight];
            _yardTrackMaterial.mainTexture = _yardTrackTexture;
            _yardTracks = Raw(_yardMap, "Yard snow tracks", _yardTrackTexture, false);
            _yardTracks.material = _yardTrackMaterial;
            _yardTracks.raycastTarget = false;
            Anchor(_yardTracks.gameObject, 0f, 0f, 1f, 1f);
            _yardTracks.enabled = false;
        }

        void ClearYardTracks()
        {
            if (_yardSnow == null || _yardTracks == null)
                return;
            _yardSnow.Clear();
            UploadYardTracks();
            _yardTracks.enabled = true;
        }

        void UploadYardTracks()
        {
            if (_yardSnow == null || _yardTrackTexture == null)
                return;
            _yardSnow.CopyTo(_yardTrackPixels);
            _yardTrackTexture.SetPixels32(_yardTrackPixels);
            _yardTrackTexture.Apply(false, false);
        }

        void UpdateYardCamera()
        {
            var viewport = _shell.rectTransform.rect;
            if (viewport.height <= 0f || viewport.width <= 0f)
                return;
            var camera = YardWalk.Camera(_yard.Feet, viewport.width / viewport.height);
            if (_yardCamera != camera)
            {
                _yardCamera = camera;
                SetYardAnchors(_yardMap.gameObject, new Rect(0f, 0f, 1f, 1f));
                foreach (var door in _doors)
                    if (door.Root.activeSelf)
                        SetYardAnchors(door.Root, door.Spot);
            }

            SetFigureAnchor(_player, YardWalk.ToView(camera, _yard.Feet));
            if (_her.enabled)
                SetFigureAnchor(_her, YardWalk.ToView(camera, _yardHerFeet));
        }

        void SetYardAnchors(GameObject target, Rect mapRect)
        {
            var start = YardWalk.ToView(_yardCamera, mapRect.min);
            var end = YardWalk.ToView(_yardCamera, mapRect.max);
            Anchor(target, start.x, start.y, end.x, end.y);
        }
    }
}
