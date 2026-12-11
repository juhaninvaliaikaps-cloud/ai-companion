using AICompanion.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AICompanion.NewUI
{
    sealed partial class HerRoomPlaceLayer
    {
        static readonly int NextTexture = Shader.PropertyToID("_NextTex");
        static readonly int MotionMask = Shader.PropertyToID("_MotionMask");
        static readonly int TileOrigin = Shader.PropertyToID("_TileOrigin");
        static readonly int YardState = Shader.PropertyToID("_YardState");
        static readonly int YardTime = Shader.PropertyToID("_YardTime");
        static readonly int PlatePixel = Shader.PropertyToID("_PlatePixel");
        static readonly int Detail = Shader.PropertyToID("_Detail");
        static readonly int AnimateMask = Shader.PropertyToID("_AnimateMask");
        static readonly int SnowBanks = Shader.PropertyToID("_SnowBanks");
        static readonly int DrawSnowBanks = Shader.PropertyToID("_DrawSnowBanks");
        static readonly int SpruceBranches = Shader.PropertyToID("_SpruceBranches");
        static readonly int AnimateBranches = Shader.PropertyToID("_AnimateBranches");
        static readonly int DayFoliage = Shader.PropertyToID("_DayFoliage");
        static readonly int FoliageMask = Shader.PropertyToID("_FoliageMask");
        static readonly int RecoverFoliage = Shader.PropertyToID("_RecoverFoliage");
        static readonly int FootprintDepth = Shader.PropertyToID("_FootprintDepth");
        static readonly int DrawFootprints = Shader.PropertyToID("_DrawFootprints");
        static readonly int SaunaPath = Shader.PropertyToID("_SaunaPath");
        static readonly int DrawSaunaPath = Shader.PropertyToID("_DrawSaunaPath");
        static readonly int RoofFlow = Shader.PropertyToID("_RoofFlow");
        static readonly int RoofPowderDensity = Shader.PropertyToID("_RoofPowderDensity");
        static readonly int DrawRoofPowder = Shader.PropertyToID("_DrawRoofPowder");

        readonly Material[] _yardMaterials = new Material[YardCorners.Length];
        readonly YardWind _yardWind = new YardWind();
        HomePlace _lightPlace;
        RoomDayPart _yardLightFrom;
        RoomDayPart _yardLightTo;
        bool _yardLightGate;
        bool _yardWeatherReady;
        bool _hasYardMotionMask;
        bool _hasYardSnowBanks;
        bool _hasYardBranchMask;
        bool _hasYardFoliageMask;
        bool _hasSaunaPath;
        bool _hasRoofPowder;
        bool _drawYardMotion = true;
        float _yardDetail = 1f;
        RawImage _yardPlayerShadow;
        RawImage _yardHerShadow;
        Texture2D _yardShadowTexture;

        public bool WalkingYardShown => Active && _yardActive;
        public Vector2 YardFeet => _yard.Feet;
        public float YardGust => _yardWind.Gust;

        // Only add the artwork-specific masks to the shipped yard. Other home packs can use the
        // lighting blend without inheriting the lake and tree positions from this picture.
        void BuildYardWeather()
        {
            _yardShadowTexture = CreateYardShadow();
            _yardPlayerShadow = Raw(_shell.transform, "Yard player shadow", _yardShadowTexture, false);
            _yardHerShadow = Raw(_shell.transform, "Yard Happi shadow", _yardShadowTexture, false);
            _yardPlayerShadow.gameObject.SetActive(false);
            _yardHerShadow.gameObject.SetActive(false);

            var shader = Resources.Load<Shader>("HerRoomYardWeather");
            if (shader == null || !shader.isSupported)
                return;

            var mask = Resources.Load<Texture2D>("HerRoom/places/YardTiles/yard_motion");
            _hasYardMotionMask = mask != null;
            var banks = Resources.Load<Texture2D>("HerRoom/places/YardTiles/yard_snowbanks");
            _hasYardSnowBanks = banks != null;
            var branches = Resources.Load<Texture2D>("HerRoom/places/YardTiles/yard_spruce_branches");
            _hasYardBranchMask = branches != null;
            var foliage = Resources.Load<Texture2D>("HerRoom/places/YardTiles/yard_night_foliage");
            _hasYardFoliageMask = foliage != null;
            var saunaPath = Resources.Load<Texture2D>("HerRoom/places/YardTiles/yard_cabin_sauna_path");
            _hasSaunaPath = saunaPath != null;
            var roofFlow = Resources.Load<Texture2D>("HerRoom/places/YardTiles/yard_roof_flow");
            var roofPowder = Resources.Load<Texture2D>("HerRoom/places/YardTiles/yard_roof_powder_density");
            _hasRoofPowder = roofFlow != null && roofPowder != null;
            for (var i = 0; i < _yardTiles.Length; i++)
            {
                var material = new Material(shader);
                material.SetTexture(MotionMask, mask != null ? mask : Texture2D.blackTexture);
                if (_hasYardSnowBanks)
                    material.SetTexture(SnowBanks, banks);
                if (_hasYardBranchMask)
                    material.SetTexture(SpruceBranches, branches);
                if (_hasYardFoliageMask)
                    material.SetTexture(FoliageMask, foliage);
                if (_yardTrackTexture != null)
                    material.SetTexture(FootprintDepth, _yardTrackTexture);
                if (_hasSaunaPath)
                    material.SetTexture(SaunaPath, saunaPath);
                if (_hasRoofPowder)
                {
                    material.SetTexture(RoofFlow, roofFlow);
                    material.SetTexture(RoofPowderDensity, roofPowder);
                }
                material.SetVector(TileOrigin, new Vector4(i % 2 * 0.5f, i / 2 * 0.5f, 0f, 0f));
                _yardMaterials[i] = material;
                _yardTiles[i].material = material;
            }

            _yardWeatherReady = true;
        }

        public void AnimateYard(float hour, RoomSun sun, float time, float delta, bool storm, float previewGust)
        {
            if (!WalkingYardShown)
                return;

            _yardWind.Advance(time, delta, storm, previewGust);
            var light = YardLighting.Sample(hour, sun);
            var figureLight = Color.Lerp(FigureLight(light.From), FigureLight(light.To), light.Blend);
            _player.color = figureLight;
            _her.color = figureLight;
            var sunlight = RoomLitLights.Sun(sun, hour, out var artHour);
            UpdateYardShadow(_yardPlayerShadow, _player, light.Daylight, sunlight, artHour);
            UpdateYardShadow(_yardHerShadow, _her, light.Daylight, sunlight, artHour);

            if (!_yardWeatherReady)
                return;

            var place = _visit.Place(_visit.UserPlace);
            var gate = IntimateExpressions.Active;
            if (_lightPlace != place || _yardLightFrom != light.From || _yardLightTo != light.To || _yardLightGate != gate)
                SetYardWeatherPictures(place, gate, light.From, light.To);

            var state = new Vector4(light.Blend, light.Daylight, _yardWind.Gust, _yardWind.Travel);
            foreach (var material in _yardMaterials)
            {
                material.SetVector(YardState, state);
                material.SetFloat(YardTime, time);
            }
        }

        void SetYardWeatherPictures(HomePlace place, bool gate, RoomDayPart from, RoomDayPart to)
        {
            _lightPlace = place;
            _yardLightFrom = from;
            _yardLightTo = to;
            _yardLightGate = gate;

            var fromPath = HomeVisit.Picture(place, gate, from);
            var toPath = HomeVisit.Picture(place, gate, to);
            var stockArt = fromPath == "HerRoom/places/yard_day" || fromPath == "HerRoom/places/yard_dawn"
                || fromPath == "HerRoom/places/yard_dusk" || fromPath == "HerRoom/places/yard_night";
            var restoreFoliage = stockArt && _hasYardFoliageMask;
            var dayPath = restoreFoliage ? HomeVisit.Picture(place, gate, RoomDayPart.Day) : null;
            for (var i = 0; i < _yardTiles.Length; i++)
            {
                var image = _yardTiles[i];
                var before = Load(YardWalk.TilePath(fromPath, YardCorners[i]));
                var after = Load(YardWalk.TilePath(toPath, YardCorners[i]));
                image.texture = before != null ? before : after;
                var material = _yardMaterials[i];
                material.SetTexture(NextTexture, after != null ? after : image.texture);
                if (image.texture != null)
                    material.SetVector(PlatePixel, new Vector4(1f / image.texture.width, 1f / image.texture.height, 0f, 0f));
                material.SetFloat(Detail, stockArt ? _yardDetail : 0f);
                material.SetFloat(AnimateMask, _hasYardMotionMask && stockArt && _drawYardMotion ? 1f : 0f);
                material.SetFloat(DrawSnowBanks, _hasYardSnowBanks && stockArt ? 1f : 0f);
                material.SetFloat(AnimateBranches, _hasYardBranchMask && stockArt && _drawYardMotion ? 1f : 0f);
                var day = restoreFoliage ? Load(YardWalk.TilePath(dayPath, YardCorners[i])) : null;
                if (day != null)
                    material.SetTexture(DayFoliage, day);
                material.SetFloat(RecoverFoliage, day != null ? 1f : 0f);
                material.SetFloat(DrawFootprints, stockArt && _yardTrackTexture != null ? 1f : 0f);
                material.SetFloat(DrawSaunaPath, stockArt && _hasSaunaPath ? 1f : 0f);
                material.SetFloat(DrawRoofPowder, stockArt && _hasRoofPowder ? 1f : 0f);
            }
        }

        public void SetYardCapture(bool motion, bool detail, float gustBoost = 0.75f)
        {
            _drawYardMotion = motion;
            _yardDetail = detail ? 1f : 0f;
            PreviewYardGust = motion ? gustBoost : 0f;
            _lightPlace = null;
        }

        static Color FigureLight(RoomDayPart part)
        {
            switch (part)
            {
                case RoomDayPart.Dawn: return new Color(0.90f, 0.81f, 0.84f);
                case RoomDayPart.Dusk: return new Color(0.83f, 0.70f, 0.73f);
                case RoomDayPart.Night: return new Color(0.45f, 0.54f, 0.76f);
                default: return Color.white;
            }
        }

        static Texture2D CreateYardShadow()
        {
            const int size = 32;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, true)
            {
                name = "Yard contact shadow",
                wrapMode = TextureWrapMode.Clamp,
            };
            var pixels = new Color32[size * size];
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var offset = new Vector2((x + 0.5f) * 2f / size - 1f, (y + 0.5f) * 2f / size - 1f);
                    var coverage = Mathf.Clamp01(1f - offset.sqrMagnitude);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255f * coverage * coverage));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        static void UpdateYardShadow(RawImage shadow, RawImage figure, float daylight, RoomPointLight sun, float artHour)
        {
            shadow.enabled = figure.enabled;
            if (!shadow.enabled)
                return;

            var body = figure.rectTransform;
            var floor = shadow.rectTransform;
            var size = body.sizeDelta.x;
            var stretch = sun.Shadow * sun.Intensity;
            var angle = Mathf.Lerp(-34f, 34f, Mathf.InverseLerp(7f, 18f, artHour)) * sun.Intensity;
            floor.anchorMin = floor.anchorMax = body.anchorMin;
            floor.anchoredPosition = new Vector2(-0.15f * angle * stretch, -0.035f * size * stretch);
            floor.sizeDelta = new Vector2(size * (0.32f + 0.21f * stretch), size * 0.11f);
            floor.localRotation = Quaternion.Euler(0f, 0f, angle);
            shadow.color = new Color(0.10f, 0.15f, 0.25f, Mathf.Lerp(0.15f, 0.43f, daylight));
        }

        public void ReleaseYardWeather()
        {
            if (_yardTrackTexture != null)
            {
                Object.Destroy(_yardTrackTexture);
                _yardTrackTexture = null;
            }
            if (_yardShadowTexture != null)
                Object.Destroy(_yardShadowTexture);
            foreach (var material in _yardMaterials)
                if (material != null)
                    Object.Destroy(material);
        }
    }
}
