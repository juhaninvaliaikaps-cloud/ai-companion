using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using AICompanion.Audio;
using AICompanion.Core;
using AICompanion.Memory;
using AICompanion.NewUI.Wheel;
using AICompanion.Overlay;
using AICompanion.Settings;
using AICompanion.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AICompanion.NewUI
{
    /// <summary>
    /// JUH-228, Her Room phase 1b: the room window. The Ribbon's door glyph opens it: a door made
    /// of the wallpaper swings open (about 1.2 s, which also covers loading), and the room grows
    /// out of the doorway. Inside, the player walks by clicking the floor or with the arrow keys,
    /// she strolls on her own and goes to bed at night, and the light follows the computer's
    /// clock. The logic is in Core (RoomLayout, RoomWalker, RoomDoor, RoomClock, RoomWander);
    /// this view only draws it.
    /// JUH-229: the v1 art pack (Resources/HerRoom, placed from room_catalog.json), animated
    /// characters, furniture drawn back to front with them, and picture-layer lighting: the clock
    /// tint, the tinted sky, a sunbeam on the floor, the night shade with the lamp's pool of light,
    /// and the lamp glow (RoomLighting).
    /// JUH-237, phase 2b: her routine (RoomRoutine) instead of the random stroll, her poses on
    /// the furniture, the open wardrobe, her hobby piece in the hobby slot, and clicks on
    /// furniture: left-click and the player uses it (he sits on the rug, the pouf or the desk
    /// chair), right-click and she is asked to.
    /// JUH-259: an experimental lit look behind a switch (the title bar's light button, the L key,
    /// or --room-lighting=lit): a lit UI shader on the room's pictures with normal maps made on
    /// the GPU from the art, the lamp and the sun as real point lights, and her soft shadow
    /// (HerRoomLitShading, RoomLitLights). Jussi approved it as the default; the layers stay
    /// one switch away, and are the fallback where the GPU can't run the shaders.
    /// </summary>
    public sealed class HerRoomView : MonoBehaviour, IOverlayKeepAwake
    {
        const string SidePref = "HerRoom.Side";
        const float TitleHeight = 34f;
        const float Padding = 8f;

        /// <summary>A 256 px character frame drawn at this fraction of the room's side (256 of the shell's 1024 px).</summary>
        const float FigureFrame = 256f / RoomLayout.V2Height;
        const float ArtAspect = (float)RoomLayout.V2Width / RoomLayout.V2Height;

        /// <summary>
        /// JUH-266: the aspect the lit shader measures light distances with. <see cref="ArtAspect"/>
        /// makes the lamp and the fire fall off round in the wide room (Jussi chose it by eye on
        /// 2026-11-30 over the first playtest's look, where 1 made them 1.42 times wider than tall).
        /// </summary>
        const float LightAspect = ArtAspect;
        const string RoomArt = "HerRoom/v2/";

        /// <summary>How often the lighting is worked out again from the clock (it changes slowly).</summary>
        const float LightEvery = 0.5f;

        /// <summary>The lamp glow picture is 384 px on the 1024 px shell.</summary>
        static readonly Vector2 GlowSize = RoomLayout.V2Point(384f, 384f);

        static readonly Color NightShade = RoomLitLights.NightShade;

        /// <summary>JUH-239: the gap between the room window and the docked chat box, and the bubble's limits.</summary>
        const int BubbleChars = 140;
        const float BubbleWidth = 0.46f;
        const float BubblePad = 7f;
        /// <summary>Her head is about this far above her feet, as a fraction of the 256 px frame (the figures are about 128 px tall).</summary>
        const float HeadAbove = 0.56f;

        /// <summary>The feet line of a character frame, from the bottom (frames have feet at y = 240 of 256).</summary>
        const float FeetPivot = 16f / 256f;

        static readonly Color Doorway = new Color32(46, 30, 20, 255);
        static readonly Color PlainDoor = new Color32(150, 98, 60, 255);
        static readonly Color Gold = new Color32(255, 202, 34, 255);

        Canvas _canvas;
        CanvasGroup _group;
        RectTransform _frame;
        RectTransform _content;
        RawImage _shell;
        RawImage _sky;
        RawImage _her;
        RawImage _player;
        RectTransform _things;
        HerRoomBeam _beam;
        RawImage _shadePool;
        Image _shadePlain;
        RawImage _glow;
        RawImage _fireGlow;
        PieceSwap _fireplace;
        bool _fireOn;
        bool? _hearthOverride;
        const string FireplacePiece = "room_fireplace_unlit";
        const string HearthCushion = "room_hearth_cushion_oatmeal";
        const string SecondHearthCushion = "room_hearth_cushion_terracotta";
        RectTransform _bubble;
        TextMeshProUGUI _bubbleText;
        int _bubbleRevision = -1;
        Vector2 _bubbleSize;
        readonly List<Graphic> _tinted = new List<Graphic>();
        RectTransform[] _drawn;
        float[] _depths;
        int[] _order;
        float _nextLight;
        RoomDayPart _dayPart = RoomDayPart.Day;
        RoomSun _yardSun;
        RectTransform _doorway;
        Image _doorwayImage;
        RectTransform _doorPanel;
        RawImage _doorImage;

        // JUH-259: the lighting switch, the lit look, her shadow, and the screenshot hook's clock.
        const string ShotsFlag = "--room-shots";
        RoomLightingMode _lighting = RoomLightingChoice.Default;
        HerRoomLitShading _lit;
        RawImage _herShadow;
        RawImage _herContactShadow;
        Texture2D _contactShadowTexture;
        Material _shadowMaterial;
        HappiButton _lightSwitch;
        float _hourOverride = -1f;
        bool _holdFigures;
        RoomPointLight _mainLight;
        bool _hasMainLight;
        // JUH-266: the lamp, the sun and the fire as last worked out, for choosing the light her shadow falls from.
        RoomPointLight _lampLight;
        RoomPointLight _sunLight;
        RoomPointLight _hearthLight;

        Texture2D _shellTexture;
        Texture2D _poolMask;
        Texture2D _wallpaper;
        CharacterArt _herArt;
        CharacterArt _playerArt;

        RoomLayout _layout;
        RoomWalker _herWalk;
        RoomWalker _playerWalk;
        RoomSlots _slots;
        RoomRoutine _routine;
        readonly RoomPlayerUse _playerUse = new RoomPlayerUse();
        // JUH-250: she notices him sit on the rug (one decision per sit-down), and the chat snapshot's events.
        RoomNotice _notice;
        RelationshipKeeper _relationship;
        RoomEvent _loggedEvent;
        bool _night;
        float _loggedEventAt = -1f;
        // JUH-250: sleeping together (the scene's UI and flow are in HerRoomBed).
        HerRoomBed _bed;
        /// <summary>JUH-288: the view's current bed state, for the animation situation.</summary>
        public bool InBed => _bed != null && _bed.InBed;

        /// <summary>JUH-288: true while she is asleep beside the player.</summary>
        public bool Asleep => _bed != null && _bed.Scene != null && _bed.Scene.Asleep;
        bool _bedOfferPending;
        float _sayUntil;
        string _said;
        static readonly RoomTile BedSide = new RoomTile(3, 2);
        // The bed test hook: the QA player reads the real profile (APPDATA doesn't redirect it), so the hook keeps
        // its greeting in memory and uses its own affection; it never writes the profile.
        MorningGreeting _hookGreeting;
        float _hookAffection = -1f;
        static readonly Vector2 BedHer = RoomLayout.V2Point(184f, 344f);
        static readonly Vector2 BedPlayer = RoomLayout.V2Point(250f, 344f);
        RoomHobby _hobby;
        RoomActivity _herPosed;
        List<RoomPiece> _room;
        readonly Dictionary<string, float> _pieceDepth = new Dictionary<string, float>(StringComparer.Ordinal);
        // The open wardrobe and (JUH-252) the empty squat rack, swapped in while she uses them.
        PieceSwap _wardrobe;
        PieceSwap _rack;
        // JUH-250: the bed with both of them in it (ChatGPT's v2 room_bed_together), while they lie together.
        PieceSwap _bedTogether;
        // JUH-250 phase 4: gifts (the catalogue panel and the saved gifts are in HerRoomGifts).
        HerRoomGifts _gifts;
        // JUH-250 phase 5: the last event turned into a memory (so each one is recorded once).
        RoomEvent _momentEvent;
        float _momentAt = -1f;
        // JUH-250 phase 4: placing by hand (RoomPlacing is the logic, HerRoomPlacer draws it).
        readonly RoomPlacing _placing = new RoomPlacing();
        HerRoomPlacer _placer;
        bool _hookPointing;
        Vector2 _hookPointer;
        RoomCatalog _catalog;
        bool _quietGifts;
        readonly Dictionary<string, RawImage> _pieceImages = new Dictionary<string, RawImage>(StringComparer.Ordinal);
        readonly Dictionary<string, RawImage> _giftImages = new Dictionary<string, RawImage>(StringComparer.Ordinal);
        readonly RoomDoor _door = new RoomDoor();

        // JUH-300: places and doors from the pack that owns this room. The layer covers the room
        // while the user is somewhere else; the room keeps running underneath.
        HomeVisit _visit;
        HerRoomPlaceLayer _places;
        OverlayWindow _overlay;
        HappiSettingsView _settingsView;
        HappiWheelHost _wheel;
        SettingsPanel _settingsPanel;
        Texture2D _skyBase;
        RoomSeason _season;
        bool _seasonLoaded;

        float _wantedSide;
        float _scale = 1f;
        Rect _frameRect;
        Rect _doorRect;
        bool _built;

        public bool IsOpen => !_door.IsClosed;
        public bool KeepFrameRateActive => !_door.IsClosed;

        public void Attach()
        {
            _overlay = GetComponent<OverlayWindow>();
            _settingsView = GetComponent<HappiSettingsView>();
            _settingsPanel = GetComponent<SettingsPanel>();
            _wheel = GetComponent<HappiWheelHost>();
            _relationship = GetComponent<RelationshipKeeper>();
            _wantedSide = UserPrefs.GetFloat(SidePref, RoomWindowSize.Default);
            var args = Environment.GetCommandLineArgs();
            _lighting = RoomLightingChoice.Choose(args, UserPrefs.GetString(RoomLightingChoice.PrefKey, string.Empty));
            var shots = ShotsDirectory(args);
            if (!string.IsNullOrEmpty(shots))
            {
                var scene = SceneName(args);
                // The scenes move her, sit the player down and write memories and gifts: QA data folders only.
                if (scene.Length > 0 && !QaGuard.Require("Her room scene " + scene))
                {
                    Application.Quit(QaGuard.RefusedExitCode);
                    return;
                }

                StartCoroutine(scene switch
                {
                    "sit" => TakeSitShots(shots),
                    "invite" => TakeInviteShots(shots),
                    "bed" => TakeBedShots(shots),
                    "gift" or "place" => TakePlaceShots(shots),
                    "memory" => TakeMemoryShots(shots),
                    "yard-weather" => TakeYardWeatherShots(shots),
                    "yard-path" => TakeYardPathShots(shots),
                    "yard-roofs" => TakeYardRoofShots(shots),
                    "yard-powder" => TakeYardPowderShots(shots),
                    "yard-route" => TakeYardRouteShots(shots),
                    _ => TakeShots(shots),
                });
            }
        }

        /// <summary>JUH-259: the light button and the L key: old layers or the new lit look, saved.</summary>
        public void ToggleLighting()
        {
            SetLighting(RoomLightingChoice.Toggle(_lighting), true);
        }

        void SetLighting(RoomLightingMode mode, bool save)
        {
            _lighting = mode;
            if (save)
                UserPrefs.SetString(RoomLightingChoice.PrefKey, RoomLightingChoice.Save(mode));
            ApplyLighting();
        }

        /// <summary>Puts the room's pictures on the chosen look. The lit look's normal maps are made here, once, on the GPU.</summary>
        void ApplyLighting()
        {
            if (!_built)
                return;
            var lit = _lighting == RoomLightingMode.Lit && _lit != null && _lit.Supported;
            if (lit)
            {
                var textures = new List<Texture>();
                textures.Add(_shellTexture);
                for (var i = 0; i < _tinted.Count; i++)
                {
                    var raw = _tinted[i] as RawImage;
                    if (raw != null && raw.texture != null && !textures.Contains(raw.texture))
                        textures.Add(raw.texture);
                }

                _wardrobe?.Collect(textures);
                _rack?.Collect(textures);
                _fireplace?.Collect(textures);
                _bedTogether?.Collect(textures);
                _herArt.Collect(textures);
                _playerArt.Collect(textures);
                _lit.Prepare(textures);
                Debug.Log("Her room: lit look on, " + _lit.NormalCount + " normal maps made on the GPU.");
            }
            else if (_lighting == RoomLightingMode.Lit)
                Debug.LogWarning("Her room: the lit look isn't supported here; keeping the layers.");

            _lit?.Set(lit);
            if (_herShadow != null)
                _herShadow.gameObject.SetActive(lit && _shadowMaterial != null);
            if (_lightSwitch != null)
                _lightSwitch.Text = RoomLightingChoice.Label(lit ? RoomLightingMode.Lit : RoomLightingMode.Layers);
            _nextLight = 0f;
        }

        bool LitOn => _lit != null && _lit.On;

        /// <summary>The door glyph: opens the room, or closes it when it is open.</summary>
        public void Toggle()
        {
            if (_door.State == RoomDoorState.Open || _door.State == RoomDoorState.Opening)
                Close();
            else
                Open();
        }

        public void Open()
        {
            // Her hobby comes from her Pisara reading; another persona may have another one.
            if (_built && _door.IsClosed && CurrentHobby() != _hobby)
                Teardown();
            if (!Build())
                return;
            if (_door.IsClosed)
            {
                // She and the player come in through the door.
                _herWalk.Place(_layout.HerEntry, RoomFacing.Up);
                _playerWalk.Place(_layout.PlayerEntry, RoomFacing.Up);
                _herWalk.WalkTo(new RoomTile(_layout.HerEntry.X, _layout.HerEntry.Y - 2));
                _routine = new RoomRoutine(_layout, _slots, Environment.TickCount, Time.unscaledTime);
                _notice = new RoomNotice(Environment.TickCount ^ 0x250);
                _notice.Reset(Time.unscaledTime);
                HerRoomNow.TakePending();
                _playerUse.Cancel();
                _bed?.Reset();
                _bedOfferPending = false;
                _gifts?.SetPanel(false);
                _gifts?.Load(DataFolder(), MemoryRuntime.PersonaId, DateTime.UtcNow);
                _hearthOverride = null;
                _herPosed = RoomActivity.None;
                if (_wardrobe != null)
                    _wardrobe.Set(false);
                if (_rack != null)
                    _rack.Set(false);
                LoadWallpaper();
            }

            var doorMoved = _door.Open();
            _nextLight = 0f;
            HerRoomNow.IsOpen = true;
            if (!_holdFigures)
                TryMorning(true);
            // Her desktop walk stops; the desktop presence also pauses while the room is open.
            var walk = GetComponent<IWalkRequest>();
            walk?.RequestStop();
            _canvas.gameObject.SetActive(true);
            AmbienceManager.SetPlaceOn(gameObject, "main-room");
            if (doorMoved)
                AmbienceManager.PlayDoorOn(gameObject);
        }

        public void Close()
        {
            EndPlacing();
            var doorMoved = _door.Close();
            AmbienceManager.SetPlaceOn(gameObject, string.Empty);
            if (doorMoved)
                AmbienceManager.PlayDoorOn(gameObject);
        }

        bool Build()
        {
            if (_built)
                return true;
            _shellTexture = Resources.Load<Texture2D>(RoomArt + "room_shell");
            _herArt = CharacterArt.Load("happi");
            _playerArt = CharacterArt.Load("player");
            if (_shellTexture == null || _herArt == null || _playerArt == null)
            {
                Debug.LogWarning("Her room: the room art is missing from Resources/HerRoom.");
                return false;
            }

            _hobby = CurrentHobby();
            _layout = RoomLayout.V2(_hobby);
            _slots = RoomSlots.V2(_layout, _hobby);
            _herWalk = new RoomWalker(_layout, _layout.HerEntry, RoomFacing.Up);
            _playerWalk = new RoomWalker(_layout, _layout.PlayerEntry, RoomFacing.Up);

            var root = HappiUiKit.CreateCanvas(transform, "HerRoom", 60, out _canvas).transform;

            // The doorway and the door behind the room, so the room grows over them.
            _doorwayImage = HappiUiKit.Panel(root, "Doorway", Doorway, false);
            _doorway = _doorwayImage.rectTransform;
            _doorImage = new GameObject("Door", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            _doorImage.transform.SetParent(root, false);
            _doorImage.raycastTarget = false;
            _doorPanel = _doorImage.rectTransform;

            _frame = HappiUiKit.Panel(root, "Her room window", RibbonMenu.Ink, true).rectTransform;
            RibbonShape.Apply(_frame.GetComponent<Image>(), false);
            _group = _frame.gameObject.AddComponent<CanvasGroup>();

            var accent = HappiUiKit.Panel(_frame, "Title accent", Gold, false).rectTransform;
            accent.anchorMin = accent.anchorMax = new Vector2(0f, 1f);
            accent.pivot = new Vector2(0f, 1f);
            accent.anchoredPosition = new Vector2(12f, -9f);
            accent.sizeDelta = new Vector2(5f, 16f);
            accent.localRotation = Quaternion.Euler(0f, 0f, -14f);

            var title = HappiUiKit.Text(_frame, "Title", "Her Room", HappiTheme.Current.FontTitle,
                HappiTheme.Current.Text, TextAlignmentOptions.MidlineLeft, true);
            var titleRect = title.rectTransform;
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.pivot = new Vector2(0f, 1f);
            titleRect.anchoredPosition = new Vector2(26f, 0f);
            titleRect.sizeDelta = new Vector2(-70f, TitleHeight);

            var close = HappiUiKit.Button(_frame, "Close her room", "×", HappiTheme.Current.FontTitle, Close);
            close.Rect.anchorMin = close.Rect.anchorMax = new Vector2(1f, 1f);
            close.Rect.pivot = new Vector2(1f, 1f);
            close.Rect.anchoredPosition = new Vector2(-6f, -5f);
            close.Rect.sizeDelta = new Vector2(26f, 24f);

            // JUH-259: the lighting switch, beside the close button.
            _lightSwitch = HappiUiKit.Button(_frame, "Room lighting", RoomLightingChoice.Label(_lighting),
                HappiTheme.Current.FontBody * 0.85f, ToggleLighting);
            _lightSwitch.Rect.anchorMin = _lightSwitch.Rect.anchorMax = new Vector2(1f, 1f);
            _lightSwitch.Rect.pivot = new Vector2(1f, 1f);
            _lightSwitch.Rect.anchoredPosition = new Vector2(-38f, -5f);
            _lightSwitch.Rect.sizeDelta = new Vector2(84f, 24f);

            // The room, back to front: the sky behind the shell's open window, the shell, the rug and
            // wall pieces, the sunbeam, the furniture and the characters (sorted every frame), the
            // night shade, and the lamp glow.
            _content = HappiUiKit.Rect(_frame, "Room");
            _sky = Raw(_content, "Sky", Resources.Load<Texture2D>("HerRoom/lighting/room_window_sky"), false);
            if (_sky.texture == null)
                _sky.texture = Texture2D.whiteTexture;
            var skyBounds = RoomLayout.V2Rect(371, 77, 283, 157);
            Anchor(_sky.rectTransform, skyBounds.xMin, skyBounds.yMin, skyBounds.xMax, skyBounds.yMax);
            _shell = Raw(_content, "Shell", _shellTexture, true);
            HappiUiKit.Stretch(_shell.rectTransform, 0f, 0f, 0f, 0f);
            _shell.gameObject.AddComponent<HerRoomInput>().Pressed = OnFloorPressed;
            _tinted.Add(_shell);

            var back = HappiUiKit.Rect(_content, "Rug and walls");
            HappiUiKit.Stretch(back, 0f, 0f, 0f, 0f);
            _beam = new GameObject("Sunbeam", typeof(RectTransform), typeof(HerRoomBeam)).GetComponent<HerRoomBeam>();
            _beam.transform.SetParent(_content, false);
            _beam.raycastTarget = false;
            HappiUiKit.Stretch(_beam.rectTransform, 0f, 0f, 0f, 0f);
            // JUH-259: her soft shadow lies on the floor, so it's under all the furniture (lit look only).
            _herShadow = Raw(_content, "Her shadow", null, false);
            _herShadow.rectTransform.pivot = new Vector2(0.5f, FeetPivot);
            var shadowShader = Resources.Load<Shader>(RoomLightingChoice.ShadowShaderResource);
            if (shadowShader != null && shadowShader.isSupported)
            {
                _shadowMaterial = new Material(shadowShader) { name = "HerRoomShadow", hideFlags = HideFlags.DontSave };
                _herShadow.material = _shadowMaterial;
            }

            _herShadow.gameObject.SetActive(false);
            _contactShadowTexture = MakeContactShadow();
            _herContactShadow = Raw(_content, "Happi foot contact", _contactShadowTexture, false);
            _herContactShadow.color = new Color(0.13f, 0.07f, 0.05f, 0.38f);
            _things = HappiUiKit.Rect(_content, "Furniture and people");
            HappiUiKit.Stretch(_things, 0f, 0f, 0f, 0f);
            BuildFurniture(back);

            _shadePlain = HappiUiKit.Panel(_content, "Night shade", NightShade, false);
            HappiUiKit.Stretch(_shadePlain.rectTransform, 0f, 0f, 0f, 0f);
            _poolMask = PoolMask();
            _shadePool = Raw(_content, "Night shade with lamp light", _poolMask, false);
            HappiUiKit.Stretch(_shadePool.rectTransform, 0f, 0f, 0f, 0f);
            _glow = Raw(_content, "Lamp glow", Resources.Load<Texture2D>("HerRoom/lighting/room_lamp_glow"), false);
            var shade = RoomLayout.V2Lamp;
            Anchor(_glow.rectTransform, shade.x - GlowSize.x * 0.5f, shade.y - GlowSize.y * 0.5f,
                shade.x + GlowSize.x * 0.5f, shade.y + GlowSize.y * 0.5f);
            _glow.gameObject.SetActive(_glow.texture != null);
            _fireGlow = Raw(_content, "Fireplace glow", Resources.Load<Texture2D>(RoomArt + "fireplace_glow"), false);
            var fireGlow = RoomLayout.V2Rect(1200, 413, 256, 192);
            Anchor(_fireGlow.rectTransform, fireGlow.xMin, fireGlow.yMin, fireGlow.xMax, fireGlow.yMax);
            _fireGlow.enabled = false;

            _bed = new HerRoomBed();
            _bed.Build(_frame, _content);
            _bed.Noted = e => { _notice?.Note(Time.unscaledTime, e); Debug.Log("Her room: bed: " + e + "."); };
            _bed.SleepTogetherClicked = OnSleepTogether;
            _bed.GotUp = OnGotUpFromBed;
            _bed.SleptTheNight = EarnMorning;
            HerRoomNow.Heard += OnHeard;

            // JUH-239: her speech bubble, over everything in the room (not shaded at night).
            var bubble = HappiUiKit.Panel(_content, "Her speech bubble", RibbonMenu.Ink, false);
            RibbonShape.Apply(bubble, false);
            _bubble = bubble.rectTransform;
            _bubble.pivot = new Vector2(0.5f, 0f);
            _bubbleText = HappiUiKit.Text(_bubble, "Line", string.Empty, HappiTheme.Current.FontBody,
                HappiTheme.Current.Text, TextAlignmentOptions.Center, false);
            HappiUiKit.Stretch(_bubbleText.rectTransform, BubblePad, BubblePad, BubblePad, BubblePad);
            _bubbleText.textWrappingMode = TextWrappingModes.Normal;
            _bubbleRevision = -1;
            _bubble.gameObject.SetActive(false);
            _bed.BelowBubble(_bubble);

            var corner = HappiUiKit.Panel(_frame, "Resize", RibbonMenu.Cyan, true).rectTransform;
            corner.anchorMin = corner.anchorMax = new Vector2(1f, 0f);
            corner.pivot = new Vector2(1f, 0f);
            corner.anchoredPosition = new Vector2(-2f, 2f);
            corner.sizeDelta = new Vector2(12f, 12f);
            var resize = corner.gameObject.AddComponent<HerRoomResize>();
            resize.Dragged = OnResize;
            resize.Released = () => UserPrefs.SetFloat(SidePref, _wantedSide);

            _gifts = new HerRoomGifts();
            _gifts.Build(_frame, _catalog);
            _gifts.Show = ShowGift;
            _gifts.Noted = e => { _notice?.Note(Time.unscaledTime, e); PublishScene(); };
            _gifts.Given = OnGiftGiven;
            _gifts.Sheet = () => GetComponent<PisaraReadingKeeper>()?.Sheet;
            _gifts.Description = () => GetComponent<PisaraReadingKeeper>()?.Prompt;
            _gifts.PlaceRequested = BeginPlacing;
            _placer = new HerRoomPlacer();
            _placer.Build(_content);

            _places = new HerRoomPlaceLayer();
            _places.Build(_content);
            _places.DoorClicked = OnPlaceDoor;

            _canvas.gameObject.SetActive(false);
            _built = true;

            _lit = new HerRoomLitShading();
            for (var i = 0; i < _tinted.Count; i++)
                _lit.Add(_tinted[i] as RawImage);
            ApplyLighting();
            return true;
        }

        /// <summary>The furniture from the catalogue, then the two characters, all under one parent so they can be sorted together.</summary>
        void BuildFurniture(RectTransform back)
        {
            var asset = Resources.Load<TextAsset>(RoomArt + "room_catalog");
            var catalog = RoomCatalog.Parse(asset != null ? asset.text : null);
            _catalog = catalog;
            _pieceImages.Clear();
            _giftImages.Clear();
            var room = catalog.RoomFor(_hobby);
            _room = room;
            _pieceDepth.Clear();
            var drawn = new List<RectTransform>();
            var depths = new List<float>();
            foreach (var piece in room)
            {
                var texture = Resources.Load<Texture2D>(piece.ResourcePath);
                if (texture == null)
                {
                    Debug.LogWarning("Her room: missing furniture picture " + piece.id + ".");
                    continue;
                }

                var depth = RoomCatalog.DepthOf(piece, room);
                _pieceDepth[piece.id] = depth;
                var parent = depth < 0f ? back : _things;
                var image = Raw(parent, piece.id, texture, false);
                var rect = RoomCatalog.RectOf(piece);
                _pieceImages[piece.id] = image;
                Anchor(image.rectTransform, rect.xMin, rect.yMin, rect.xMax, rect.yMax);
                _tinted.Add(image);
                if (piece.id == RoomCatalog.WardrobeId)
                    _wardrobe = PieceSwap.Keep(catalog, piece, image, rect);
                else if (piece.id == RoomCatalog.SquatRackId)
                    _rack = PieceSwap.Keep(catalog, piece, image, rect);
                else if (piece.id == FireplacePiece)
                    _fireplace = PieceSwap.Keep(catalog, piece, image, rect, "room_fireplace_lit");
                else if (piece.id == "room_bed")
                    _bedTogether = PieceSwap.Keep(catalog, piece, image, rect, "room_bed_together");
                if (depth < 0f)
                {
                    // Rugs lie under the wall pieces.
                    if (depth <= RoomCatalog.RugDepth)
                        image.transform.SetAsFirstSibling();
                    continue;
                }

                AddAtDepth(image, depth);
            }

            // JUH-250 phase 4: one picture per gift, hidden until it's given; it hangs on the piece it stands on (ShowGift).
            foreach (var piece in catalog.Pieces)
            {
                if (piece == null || !piece.gift)
                    continue;
                var texture = Resources.Load<Texture2D>(piece.ResourcePath);
                if (texture == null)
                    continue;
                var image = Raw(_things, piece.id, texture, false);
                image.enabled = false;
                _tinted.Add(image);
                _giftImages[piece.id] = image;
            }

            // These are overlays for the walls painted in the shell, never furniture. Their
            // lower edges hide figures inside the entryway and leave figures in front unobscured.
            AddEntryWall("room_entry_wall_left_L", RoomLayout.V2Rect(934, 232, 219, 158));
            AddEntryWall("room_entry_wall_right_return", RoomLayout.V2Rect(1238, 332, 180, 60));

            void AddEntryWall(string id, Rect rect)
            {
                var texture = Resources.Load<Texture2D>(RoomArt + "walls/" + id);
                if (texture == null)
                    return;
                var image = Raw(_things, id, texture, false);
                Anchor(image.rectTransform, rect.xMin, rect.yMin, rect.xMax, rect.yMax);
                _tinted.Add(image);
                AddAtDepth(image, RoomLayout.V2Point(0, 380).y);
            }

            void AddAtDepth(RawImage image, float depth)
            {
                var at = depths.Count;
                while (at > 0 && depths[at - 1] > depth)
                    at--;
                depths.Insert(at, depth);
                drawn.Insert(at, image.rectTransform);
            }

            _herArt.LoadPoses("happi", _slots);
            _playerArt.LoadPoses("player", null);
            _playerArt.LoadSleep("player");
            _herArt.LoadSleep("happi");
            _player = Raw(_things, "Player", _playerArt.Idle[0], false);
            _her = Raw(_things, "Her", _herArt.Idle[0], false);
            Figure(_player.rectTransform);
            Figure(_her.rectTransform);
            _tinted.Add(_player);
            _tinted.Add(_her);

            drawn.Add(_her.rectTransform);
            drawn.Add(_player.rectTransform);
            _drawn = drawn.ToArray();
            _depths = depths.ToArray();
            _order = new int[_drawn.Length];
        }

        /// <summary>
        /// A piece and the picture it swaps to while she uses it (<see cref="RoomCatalog.InUseVariant"/>):
        /// the open wardrobe, and the empty squat rack. Null when the piece has no such picture.
        /// </summary>
        sealed class PieceSwap
        {
            RawImage _image;
            Texture _normal;
            Texture _inUse;
            Rect _normalRect;
            Rect _inUseRect;
            bool _on;

            public static PieceSwap Keep(RoomCatalog catalog, RoomPiece piece, RawImage image, Rect rect, string variantId = null)
            {
                var variant = catalog.VariantAt(variantId ?? RoomCatalog.InUseVariant(piece.id), piece);
                var texture = variant != null ? Resources.Load<Texture2D>(variant.ResourcePath) : null;
                if (texture == null)
                    return null;
                return new PieceSwap
                {
                    _image = image, _normal = image.texture, _inUse = texture, _normalRect = rect, _inUseRect = RoomCatalog.RectOf(variant),
                };
            }

            /// <summary>JUH-259: both pictures, for the normal maps.</summary>
            public void Collect(List<Texture> into)
            {
                if (_normal != null && !into.Contains(_normal))
                    into.Add(_normal);
                if (_inUse != null && !into.Contains(_inUse))
                    into.Add(_inUse);
            }

            public void Set(bool inUse)
            {
                if (inUse == _on || _image == null)
                    return;
                _on = inUse;
                var rect = inUse ? _inUseRect : _normalRect;
                _image.texture = inUse ? _inUse : _normal;
                Anchor(_image.rectTransform, rect.xMin, rect.yMin, rect.xMax, rect.yMax);
            }
        }

        /// <summary>Her hobby, from the active persona's Pisara reading or a guess from her description.</summary>
        RoomHobby CurrentHobby()
        {
            var keeper = GetComponent<PisaraReadingKeeper>();
            return keeper != null ? RoomHobbies.For(keeper.Sheet, keeper.Prompt) : RoomHobby.Piano;
        }

        /// <summary>Drops the built room so the next Open builds it again (another hobby).</summary>
        void Teardown()
        {
            if (_canvas != null)
                Destroy(_canvas.gameObject);
            if (_poolMask != null)
                Destroy(_poolMask);
            DisposeLit();
            _places?.ReleaseYardWeather();
            _canvas = null;
            _poolMask = null;
            DestroyContactShadow();
            _tinted.Clear();
            _wardrobe = null;
            _rack = null;
            _fireplace = null;
            _bedTogether = null;
            _built = false;
        }

        void DisposeLit()
        {
            _lit?.Dispose();
            _lit = null;
            if (_shadowMaterial != null)
                Destroy(_shadowMaterial);
            _shadowMaterial = null;
            _herShadow = null;
        }

        static Texture2D MakeContactShadow()
        {
            const int size = 24;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                { wrapMode = TextureWrapMode.Clamp, name = "HerRoomFootContact" };
            var pixels = new Color32[size * size];
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var radius = new Vector2((2f * x + 1f) / size - 1f, (2f * y + 1f) / size - 1f);
                var alpha = Mathf.Clamp01(1f - radius.sqrMagnitude);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * alpha * alpha));
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        /// <summary>The night shade's cover, baked once: clear around the lamp, full elsewhere.</summary>
        static Texture2D PoolMask()
        {
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "HerRoomPool" };
            var pixels = new Color32[size * size];
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    // Texture rows go up; room fractions go down.
                    var point = new Vector2((x + 0.5f) / size, 1f - (y + 0.5f) / size);
                    var cover = (byte)Mathf.RoundToInt(RoomLighting.PoolCover(point, RoomLayout.V2Point(356, 323)) * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, cover);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        static RawImage Raw(Transform parent, string name, Texture texture, bool raycast)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            image.transform.SetParent(parent, false);
            image.texture = texture;
            image.raycastTarget = raycast;
            return image;
        }

        /// <summary>Anchors a child to a rectangle of the room picture (fractions, y down).</summary>
        static void Anchor(RectTransform rect, float left, float top, float right, float bottom)
        {
            rect.anchorMin = new Vector2(left, 1f - bottom);
            rect.anchorMax = new Vector2(right, 1f - top);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        static void Figure(RectTransform rect)
        {
            rect.pivot = new Vector2(0.5f, FeetPivot);
        }

        void LoadWallpaper()
        {
            ReleaseWallpaper();
            _wallpaper = DesktopWallpaper.Load();
            _doorImage.texture = _wallpaper;
            _doorImage.color = _wallpaper != null ? Color.white : PlainDoor;
        }

        void ReleaseWallpaper()
        {
            if (_wallpaper != null)
                Destroy(_wallpaper);
            _wallpaper = null;
            if (_doorImage != null)
                _doorImage.texture = null;
        }

        void Update()
        {
            if (!_built || (_door.IsClosed && !_canvas.gameObject.activeSelf))
                return;

            HappiUiKit.FollowCamera(_canvas, 0.41f);
            var delta = Time.unscaledDeltaTime;
            var doorEvent = _door.Tick(delta);
            Layout();
            Animate();

            if (doorEvent == RoomDoorEvent.Closed)
            {
                _visit?.Reset();
                _places?.Hide();
                _canvas.gameObject.SetActive(false);
                ReleaseWallpaper();
                HerRoomNow.Reset();
                return;
            }

            var now = Now();
            if (Time.unscaledTime >= _nextLight)
            {
                _nextLight = Time.unscaledTime + LightEvery;
                Light(now);
            }

            if (!_door.IsOpen || _holdFigures)
            {
                PublishScene();
                PlaceFigures();
                SyncPlace(now, delta);
                return;
            }

            // JUH-250 phase 4: while placing, Esc and right-click cancel (back to the catalogue) instead of closing the room.
            if (_placing.Active)
                TickPlacing();
            else if (Input.GetKeyDown(KeyCode.Escape) && CanTakeKeys())
            {
                Close();
                return;
            }

            if (Input.GetKeyDown(KeyCode.L) && CanTakeKeys())
                ToggleLighting();

            if (!_bed.Busy)
                ReadArrows();
            _places?.TickYard(delta);
            _playerWalk.Tick(delta);
            _herWalk.Tick(delta);

            var night = RoomClock.At(now).Night;
            var hour = (float)now.TimeOfDay.TotalHours;
            ClearSaid();
            // JUH-250: while they go to bed or lie together, her routine and the sit-down rules wait.
            if (_bed.Busy)
            {
                _night = night;
                RoomSlot bedSlot;
                var herInBed = !_herWalk.Walking && _slots.TryGet(RoomActivity.Sleep, out bedSlot) && _herWalk.Tile == bedSlot.Stand;
                _bed.Tick(Time.unscaledTime, night, herInBed);
                ObserveMoments();
                PublishScene();
                PlaceFigures();
                SyncPlace(now, delta);
                return;
            }

            if (!_bedOfferPending && _playerWalk.Walking)
                _bed.SetOffer(false);
            if (_bedOfferPending && !_playerWalk.Walking)
            {
                _bedOfferPending = false;
                _bed.SetOffer(_playerWalk.Tile == BedSide);
                if (_playerWalk.Tile == BedSide)
                    _playerWalk.Face(new RoomTile(BedSide.X - 1, BedSide.Y));
            }

            RoomTile target;
            if (_routine.TryNext(Time.unscaledTime, _herWalk.Tile, _herWalk.Walking, _playerWalk.Tile, _playerUse.Doing,
                    hour, night, CompanionMoodNow.Effective, out target))
                _herWalk.WalkTo(target);

            // She arrived at a spot: turn to it once.
            var doing = _routine.Doing;
            RoomSlot slot;
            if (doing != _herPosed)
            {
                _herPosed = doing;
                if (doing != RoomActivity.None && _routine.TryGetSlot(doing, out slot))
                    _herWalk.Place(slot.Stand, slot.Facing);
            }
            if (doing == RoomActivity.None && !_herWalk.Walking && RoomWander.Close(_herWalk.Tile, _playerWalk.Tile))
                _herWalk.Face(_playerWalk.Tile);
            if (_wardrobe != null)
                _wardrobe.Set(doing == RoomActivity.Wardrobe);
            // JUH-252: the squat frames hold the bar, so the rack is empty exactly while Place draws her pose.
            if (_rack != null)
                _rack.Set(doing == RoomActivity.Hobby && !_herWalk.Walking && _slots.TryGet(doing, out slot) && _herArt.HasPose(slot.Pose));

            if (_playerUse.Planned == RoomActivity.HearthSit && HappiHasHearth())
                _playerUse.Cancel();
            if (_playerUse.Arrive(_slots, _playerWalk.Tile, _playerWalk.Walking, out slot))
                _playerWalk.Place(slot.Stand, slot.Facing);

            Notice(night);
            ObserveMoments();
            PublishScene();
            PlaceFigures();
            SyncPlace(now, delta);
        }

        /// <summary>
        /// JUH-250: she notices him sit down on the rug. <see cref="RoomNotice"/> decides once per
        /// sit-down from her affection and mood; this carries the step out and logs each event once.
        /// </summary>
        void Notice(bool night)
        {
            if (_relationship == null)
                _relationship = GetComponent<RelationshipKeeper>();
            var affection = _relationship != null ? _relationship.AffectionNow : 0f;
            _night = night;
            var mood = CompanionMoodNow.Effective;
            var now = Time.unscaledTime;
            RoomTile target;
            // JUH-250 phase 3: her reply chose to come and sit with him. Check it against the room as it is now.
            if (HerRoomNow.TakePending() == RoomModelAction.SitNearYou)
            {
                PublishScene();
                var check = RoomModelActions.Check(true, HerRoomNow.Scene);
                Debug.Log("Her room: her reply chose sit_near_you: " + check + ".");
                if (check == RoomActionCheck.Done)
                    _notice.Invite(now);
                else if (check == RoomActionCheck.UserNotSeated)
                    _notice.Missed(now, RoomEvent.InviteMissedMoved);
                else if (check == RoomActionCheck.Bedtime)
                    _notice.Missed(now, RoomEvent.InviteMissedBedtime);
            }

            switch (_notice.Tick(now, _playerUse.Doing, _routine.Doing, _routine.Heading, night, affection, mood, _herWalk.Tile))
            {
                case RoomNoticeStep.Come:
                    var joined = _playerUse.Doing == RoomActivity.HearthSitRed
                        ? _routine.JoinHearth(night, out target)
                        : _routine.Join(night, out target);
                    if (joined)
                        _herWalk.WalkTo(target);
                    break;
                case RoomNoticeStep.Cancel:
                    // He got up before she sat down: she stops where she is (after the step she is on).
                    _routine.Stop(now);
                    _herWalk.WalkTo(_herWalk.Tile);
                    break;
                case RoomNoticeStep.GetUp:
                    _routine.Stop(now);
                    break;
            }

            if (_notice.Event == _loggedEvent && _notice.EventAt == _loggedEventAt)
                return;
            _loggedEvent = _notice.Event;
            _loggedEventAt = _notice.EventAt;
            var whereHeSat = _notice.EventSeat == RoomActivity.HearthSitRed ? "the red hearth cushion" : "the rug";
            if (_notice.Event == RoomEvent.SheIsComing || _notice.Event == RoomEvent.SheStayed)
                Debug.Log("Her room: he sat on " + whereHeSat + "; she decided " + _notice.Choice + " (roll " + _notice.Rolls
                    + ", chance " + _notice.LastChance.ToString("0.00") + ", affection " + affection.ToString("0") + ", mood " + mood + ").");
            else
                Debug.Log("Her room: " + _notice.Event + (_notice.Event == RoomEvent.UserSat ? " (" + _notice.EventSeat + ")" : string.Empty)
                    + ", she is " + _routine.Doing + (_routine.Heading != RoomActivity.None ? " heading to " + _routine.Heading : string.Empty) + ".");
        }

        /// <summary>JUH-250: what the chat snapshot reads (a struct, so this allocates nothing).</summary>
        void PublishScene()
        {
            if (_routine == null || _notice == null)
                return;
            var herActivity = _routine.Doing != RoomActivity.None ? _routine.Doing : _routine.Heading;
            RoomSlot herSlot;
            var herPiece = herActivity != RoomActivity.None && _routine.TryGetSlot(herActivity, out herSlot) ? herSlot.Piece : null;
            HerRoomNow.Scene = new RoomScene
            {
                Her = _herWalk.Tile,
                HerDoing = _routine.Doing,
                HerHeading = _routine.Heading,
                HerWalking = _herWalk.Walking,
                Player = _playerWalk.Tile,
                PlayerDoing = _playerUse.Doing,
                PlayerWalking = _playerWalk.Walking,
                Hobby = _hobby,
                HerPiece = herPiece,
                Night = _night,
                InBed = _bed != null && _bed.InBed,
                BedAsleep = _bed != null && _bed.InBed && _bed.Scene.Asleep,
                HoldingHands = _bed != null && _bed.InBed && _bed.Scene.HoldingHands,
                GiftLine = _gifts != null ? _gifts.Line : null,
                EventGift = _gifts != null ? _gifts.LastGift : null,
                Event = _notice.Event,
                EventAt = _notice.EventAt,
                EventSeat = _notice.EventSeat,
            };
        }

        /// <summary>The picture-layer lighting for this moment (option 1 in JUH-229: no engine lights).</summary>
        void Light(DateTime now)
        {
            var settings = _settingsPanel != null ? _settingsPanel.CurrentSettings : null;
            var mode = settings != null ? settings.RoomLatitudeMode : RoomLatitude.Automatic;
            var manual = settings != null ? settings.RoomLatitude : (float)RoomLatitude.DefaultLatitude;
            var geo = RoomLatitude.Resolve(mode, manual, out _);
            var sun = RoomDaylight.ForDate(now, geo.Latitude, geo.Longitude);
            _yardSun = sun;
            var season = RoomSeasons.ForDate(now, geo.Latitude);
            if (!_seasonLoaded || season != _season)
            {
                _season = season;
                _seasonLoaded = true;
                var seasonal = Resources.Load<Texture2D>("HerRoom/window/window_" + RoomSeasons.Key(season));
                _skyBase = seasonal != null
                    ? seasonal
                    : Resources.Load<Texture2D>("HerRoom/lighting/room_window_sky");
                if (_skyBase != null)
                    _sky.texture = _skyBase;
            }

            var light = RoomClock.At(now, sun);
            _dayPart = RoomClock.Part(now, sun);
            var hour = (float)now.TimeOfDay.TotalHours;
            var lit = LitOn;
            // JUH-259: in the lit look the tint is the ambient light under the lamp and the sun.
            var tint = lit ? RoomLitLights.Ambient(light, hour) : light.Tint;
            for (var i = 0; i < _tinted.Count; i++)
                _tinted[i].color = tint;
            _places?.Tint(PlaceTint());
            _sky.color = RoomLighting.SkyTint(light.Sky);
            _beam.Set(sun, hour, _layout);
            _fireOn = _hearthOverride ?? (season == RoomSeason.Winter && (hour >= 17f || hour < 6f));
            _fireplace?.Set(_fireOn);
            AmbienceManager.SetConditionOn(gameObject, AmbienceManager.FireplaceCondition, _fireOn);
            UpdateHearth();

            if (lit)
            {
                var lampLight = RoomLitLights.Lamp(light, RoomLayout.V2Lamp);
                var sunLight = RoomLitLights.Sun(sun, hour, out var sunArtHour);
                var displacement = new Vector2((_layout.WindowLeft + _layout.WindowRight) * 0.5f
                    - (RoomLighting.WindowLeft + RoomLighting.WindowRight) * 0.5f, _layout.FloorTop - RoomLighting.FloorTop);
                sunLight.Position += new Vector3(displacement.x, displacement.y, 0f);
                HerRoomLitShading.SetLights(lampLight, sunLight, sunArtHour, displacement,
                    (_layout.WindowRight - _layout.WindowLeft) / (RoomLighting.WindowRight - RoomLighting.WindowLeft));
                _shotSun = sun;
                _shotSunIntensity = sunLight.Intensity;
                _shotLamp = lampLight.Intensity;
                _lampLight = lampLight;
                _sunLight = sunLight;
                _hasMainLight = RoomLitLights.Main(lampLight, sunLight, out _mainLight);
                _shadePool.enabled = false;
                _shadePlain.enabled = false;
                _glow.color = new Color(1f, 1f, 1f, RoomLighting.Glow(light.Lamp));
                _glow.enabled = light.Lamp > 0.001f;
                return;
            }

            var shade = RoomLighting.Shade(light.Tint);
            var lamp = Mathf.Clamp01(light.Lamp);
            _shadePool.color = new Color(NightShade.r, NightShade.g, NightShade.b, shade * lamp);
            _shadePlain.color = new Color(NightShade.r, NightShade.g, NightShade.b, shade * (1f - lamp));
            _shadePool.enabled = shade * lamp > 0.001f;
            _shadePlain.enabled = shade * (1f - lamp) > 0.001f;
            _glow.color = new Color(1f, 1f, 1f, RoomLighting.Glow(lamp));
            _glow.enabled = lamp > 0.001f;
        }

        void UpdateHearth()
        {
            var t = Time.unscaledTime;
            var intensity = _fireOn ? 0.92f + 0.10f * Mathf.Sin(t * 7f) + 0.05f * Mathf.Sin(t * 13f) : 0f;
            _fireGlow.enabled = _fireGlow.texture != null && _fireOn && !LitOn;
            if (_fireGlow.enabled)
                _fireGlow.color = new Color(1f, 1f, 1f, 0.5f * intensity);
            // JUH-266: kept as a light, so her shadow can fall away from the fire when it's the main light.
            _hearthLight = RoomLitLights.Hearth(RoomLayout.V2Hearth, intensity);
            if (LitOn)
                HerRoomLitShading.SetHearth(_hearthLight);
        }

        /// <summary>Where the window and the door go: centred in the visible part of Happi's window.</summary>
        void Layout()
        {
            var visible = OverlayVisibleArea.Get(_overlay);
            var area = new Rect(visible.xMin, Screen.height - visible.yMax, visible.width, visible.height);
            _scale = HappiTheme.Current.UiScale(Screen.dpi);
            var pad = Padding * _scale;
            var title = TitleHeight * _scale;
            var maxWidth = Mathf.Max(1f, Mathf.Min(area.width - 2f * pad, (area.height - title - 2f * pad) * ArtAspect));
            // JUH-266: the saved size, its default and the minimum are the room's height (as in v1);
            // the width follows from the art's aspect.
            var artWidth = RoomWindowSize.Width(_wantedSide * _scale, maxWidth, ArtAspect);

            // JUH-239: leave space beside the room for the chat box when it shows (shrinking the
            // room down to its minimum if needed); otherwise the chat box sits over its lower edge.
            var chat = HerRoomNow.ChatSeenFrame >= Time.frameCount - 2 ? HerRoomNow.ChatSize : Vector2.zero;
            var gap = HappiTheme.Current.ChatSideGap * _scale;
            var beside = RoomChatDock.FitBeside(area.width, artWidth, pad, chat.x, gap,
                RoomWindowSize.Min * _scale * ArtAspect, out var besideWidth, pad + 1f);
            if (beside)
                artWidth = besideWidth;
            var artHeight = artWidth / ArtAspect;
            var width = artWidth + 2f * pad;
            var height = artHeight + title + 2f * pad;
            _frameRect = new Rect(RoomChatDock.FrameLeft(area, width, chat.x, gap, beside), area.center.y - height * 0.5f, width, height);

            // The door stands at the room's front wall, where the shell's doorway is.
            var doorWidth = artWidth * (130f / RoomLayout.V2Width);
            var doorHeight = artHeight * 0.32f;
            var doorCenter = _frameRect.x + pad + artWidth * (512f / RoomLayout.V2Width);
            _doorRect = new Rect(doorCenter - doorWidth * 0.5f, _frameRect.yMax - pad - doorHeight, doorWidth, doorHeight);
            HerRoomNow.Window = _door.IsClosed ? default(Rect)
                : new Rect(_frameRect.x, Screen.height - _frameRect.yMax, _frameRect.width, _frameRect.height);
        }

        /// <summary>The door swings open on its hinge, then the room grows out of the doorway.</summary>
        void Animate()
        {
            var p = _door.Progress;
            var swing = Mathf.Clamp01(p / 0.5f);
            var grow = Mathf.Clamp01((p - 0.4f) / 0.6f);
            grow = grow * grow * (3f - 2f * grow);

            HappiUiKit.Place(_doorway, _doorRect.x, _doorRect.y, _doorRect.width, _doorRect.height);
            _doorwayImage.color = new Color(Doorway.r, Doorway.g, Doorway.b, 1f - grow);

            // The door panel turns on its left hinge: a narrowing picture, darker as it turns away.
            HappiUiKit.Place(_doorPanel, _doorRect.x, _doorRect.y, _doorRect.width, _doorRect.height);
            var turn = Mathf.Cos(swing * 82f * Mathf.Deg2Rad);
            _doorPanel.localScale = new Vector3(Mathf.Max(0.04f, turn), 1f, 1f);
            var shade = Mathf.Lerp(1f, 0.55f, swing);
            var baseColor = _wallpaper != null ? Color.white : PlainDoor;
            _doorImage.color = new Color(baseColor.r * shade, baseColor.g * shade, baseColor.b * shade, 1f - grow);
            if (_wallpaper != null)
                _doorImage.uvRect = DoorUv();

            // The room window grows from the doorway to its full size, and fades in.
            var rect = Lerp(_doorRect, _frameRect, grow);
            HappiUiKit.Place(_frame, rect.x, rect.y, rect.width, rect.height);
            _group.alpha = grow;
            _group.interactable = grow >= 0.99f;
            _group.blocksRaycasts = grow > 0.05f;

            var t = rect.width / _frameRect.width;
            var pad = Padding * _scale * t;
            var title = TitleHeight * _scale * t;
            HappiUiKit.Place(_content, pad, title + pad, Mathf.Max(1f, rect.width - 2f * pad), Mathf.Max(1f, rect.height - title - 2f * pad));
        }

        /// <summary>The part of the wallpaper behind the door (desktop pixels: the overlay window's own position).</summary>
        Rect DoorUv()
        {
            var chrome = _overlay != null ? _overlay.Chrome : null;
            int left;
            int top;
            int right;
            int bottom;
            if (chrome == null || !chrome.IsSupported || !chrome.TryGetWindowRect(out left, out top, out right, out bottom))
                return new Rect(0f, 0f, 1f, 1f);
            var x = left + Mathf.RoundToInt(_doorRect.x);
            var y = top + Mathf.RoundToInt(_doorRect.y);
            RectInt work;
            if (!MonitorWorkArea.TryGet(x, y, out work))
                return new Rect(0f, 0f, 1f, 1f);
            return WallpaperCrop.Uv(_wallpaper.width, _wallpaper.height,
                new Rect(work.x, work.y, work.width, work.height),
                new Rect(x, y, _doorRect.width, _doorRect.height));
        }

        static Rect Lerp(Rect a, Rect b, float t)
        {
            return new Rect(Mathf.Lerp(a.x, b.x, t), Mathf.Lerp(a.y, b.y, t),
                Mathf.Lerp(a.width, b.width, t), Mathf.Lerp(a.height, b.height, t));
        }

        void PlaceFigures()
        {
            var side = _content.rect.width;
            // JUH-250: lying together in her bed, side by side.
            var inBed = _bed != null && _bed.FiguresInBed;
            var herDepth = inBed ? PlaceInBed(_her, _herArt, BedHer, 0f)
                : Place(_her, _herWalk, _herArt, _routine != null ? _routine.Doing : RoomActivity.None, false, 0f);
            var playerDepth = inBed ? PlaceInBed(_player, _playerArt, BedPlayer, 1.7f)
                : Place(_player, _playerWalk, _playerArt, _playerUse.Doing, true, 1.7f);
            // With the bed-together art the bed shows them both, so the two figures aren't drawn on top.
            var shownByBed = inBed && _bedTogether != null;
            _bedTogether?.Set(inBed);
            if (_her.enabled == shownByBed)
                _her.enabled = !shownByBed;
            if (_player.enabled == shownByBed)
                _player.enabled = !shownByBed;

            // Back to front with the furniture, by where their feet are on the floor (or on the piece they use).
            RoomDepth.Order(_depths, herDepth, playerDepth, _order);
            for (var k = 0; k < _order.Length; k++)
            {
                var item = _drawn[_order[k]];
                if (item.GetSiblingIndex() != k)
                    item.SetSiblingIndex(k);
            }

            PlaceShadow();
            // JUH-300: she is drawn here only while the room is her place. He is drawn here only while it is shown.
            // After PlaceShadow, which turns her shadow back on.
            if (_visit != null && _visit.HerPlace != HomeVisit.RoomPlace(_visit.Pack))
            {
                _her.enabled = false;
                if (_herShadow != null)
                    _herShadow.enabled = false;
                if (_herContactShadow != null)
                    _herContactShadow.enabled = false;
            }

            if (_visit != null && !_visit.ShownIsRoom)
                _player.enabled = false;
            PlaceBubble(side);
            if (_fireOn)
                UpdateHearth();
        }

        /// <summary>
        /// JUH-259: the lit look follows the window (its room matrix) and her current frame's
        /// normals, and lays her soft shadow flat from her feet, away from the main light.
        /// </summary>
        void PlaceShadow()
        {
            var her = _her.rectTransform;
            var hasFurniturePose = !_herWalk.Walking && _routine != null
                && _routine.Doing != RoomActivity.None && _routine.TryGetSlot(_routine.Doing, out var slot)
                && _herArt.HasPose(slot.Pose);
            var lyingInBed = _bed != null && _bed.FiguresInBed;
            _herContactShadow.enabled = !hasFurniturePose && !lyingInBed;
            if (_herContactShadow.enabled)
            {
                var contact = _herContactShadow.rectTransform;
                contact.anchorMin = contact.anchorMax = her.anchorMin;
                contact.anchoredPosition = new Vector2(0f, her.sizeDelta.y * 0.003f);
                contact.sizeDelta = new Vector2(her.sizeDelta.x * 0.19f, her.sizeDelta.y * 0.055f);
            }

            if (!LitOn)
                return;
            HerRoomLitShading.SetRoom(_content, LightAspect);
            _lit.Sync();
            if (_herShadow == null)
                return;

            var feet = new Vector2(her.anchorMin.x, 1f - her.anchorMin.y);
            // JUH-266: by the hearth on a winter evening the fire, not the lamp, throws her shadow.
            _hasMainLight = RoomLitLights.Main(_lampLight, _sunLight, _hearthLight, feet, LightAspect, out _mainLight);
            var asleep = lyingInBed || (_routine != null && _routine.Doing == RoomActivity.Sleep && !_herWalk.Walking);
            var alpha = _hasMainLight && !asleep ? RoomLitLights.ShadowAlpha(_mainLight, feet) : 0f;
            if (alpha <= 0.001f)
            {
                if (_herShadow.enabled)
                    _herShadow.enabled = false;
                return;
            }

            if (!_herShadow.enabled)
                _herShadow.enabled = true;
            var rect = _herShadow.rectTransform;
            rect.anchorMin = rect.anchorMax = her.anchorMin;
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = her.sizeDelta;
            // Flipped down from her feet and laid on the floor, turned away from the light: short
            // under the lamp, long under a low sun.
            rect.localScale = new Vector3(0.9f, -_mainLight.Shadow, 1f);
            var lightPoint = new Vector2(_mainLight.Position.x, _mainLight.Position.y);
            rect.localRotation = Quaternion.Euler(0f, 0f, RoomLitLights.ShadowAngle(feet, lightPoint));
            _herShadow.texture = _her.texture;
            _herShadow.color = new Color(0.02f, 0.02f, 0.06f, alpha);
        }

        /// <summary>The room's clock: the computer's, unless the screenshot hook set an hour.</summary>
        DateTime Now()
        {
            return _hourOverride >= 0f ? ShotDate().AddHours(_hourOverride) : DateTime.Now;
        }

        /// <summary>JUH-239: her current line over her head while the room is open; the text is set only when it changes.</summary>
        void PlaceBubble(float side)
        {
            if (_bubble == null)
                return;
            var show = _door.IsOpen && HerRoomNow.Line.Length > 0;
            if (_bubble.gameObject.activeSelf != show)
                _bubble.gameObject.SetActive(show);
            if (!show)
                return;

            var pad = BubblePad * _scale;
            if (_bubbleRevision != HerRoomNow.LineRevision)
            {
                _bubbleRevision = HerRoomNow.LineRevision;
                _bubbleText.fontSize = HappiTheme.Current.FontBody * _scale;
                _bubbleText.text = RoomChatDock.BubbleText(HerRoomNow.Line, BubbleChars);
                var maxWidth = side * BubbleWidth;
                var preferred = _bubbleText.GetPreferredValues(_bubbleText.text, maxWidth - 2f * pad, 0f);
                _bubbleSize = new Vector2(Mathf.Min(maxWidth, preferred.x + 2f * pad), preferred.y + 2f * pad);
            }

            // JUH-250: over the pillow view it sits at the top, out of her face.
            if (_bed != null && _bed.Covering)
            {
                _bubble.anchorMin = _bubble.anchorMax = Vector2.zero;
                _bubble.anchoredPosition = new Vector2(side * 0.5f, _content.rect.height - _bubbleSize.y - pad);
                _bubble.sizeDelta = _bubbleSize;
                return;
            }

            // Over her head, kept inside the room.
            var her = _her.rectTransform;
            var x = Mathf.Clamp(her.anchorMin.x * side, _bubbleSize.x * 0.5f, side - _bubbleSize.x * 0.5f);
            var height = _content.rect.height;
            var y = Mathf.Min(her.anchorMin.y * height + height * FigureFrame * HeadAbove, height - _bubbleSize.y);
            _bubble.anchorMin = _bubble.anchorMax = Vector2.zero;
            _bubble.anchoredPosition = new Vector2(x, y);
            _bubble.sizeDelta = _bubbleSize;
        }

        /// <summary>
        /// JUH-250 phase 5: a new notable room event becomes her memory (<see cref="RoomMoments"/>,
        /// <see cref="RoomMemories"/>), private when the session is. Routine events stay in the snapshot.
        /// The log names the kind and counts only, never the memory line.
        /// </summary>
        void ObserveMoments()
        {
            if (_notice == null || (_notice.Event == _momentEvent && _notice.EventAt == _momentAt))
                return;
            _momentEvent = _notice.Event;
            _momentAt = _notice.EventAt;
            var kind = RoomMoments.KindOf(_momentEvent, _playerUse.Doing == RoomActivity.HearthSitRed);
            if (kind == RoomMomentKind.None)
                return;

            var moment = new RoomMoment { Kind = kind, When = Now() };
            if (RoomMoments.IsGift(kind))
            {
                string giftId;
                GiftFeeling feeling;
                string spot;
                if (_gifts == null || !_gifts.DescribeLast(out giftId, out feeling, out spot))
                    return;
                var piece = _gifts.LastGift;
                moment.GiftId = giftId;
                moment.GiftPhrase = GiftKinds.Phrase(piece);
                moment.GiftPlural = piece != null && piece.giftPlural;
                moment.Feeling = feeling;
                moment.SpotLabel = spot;
            }

            var store = MemoryRuntime.Store;
            if (store == null)
            {
                Debug.Log("Her room: memory: " + kind + " not saved (no memory store).");
                return;
            }

            var result = RoomMemories.Record(store, moment, PrivateSession(), Now());
            Debug.Log("Her room: memory: " + kind + " " + result.Change + " (times " + result.Times + ", room memories " + result.RoomTotal
                + (result.Private ? ", private" : string.Empty) + ").");
        }

        /// <summary>The session is private (private mode, or the 18+ gate keeping things local), as the chat decides it.</summary>
        bool PrivateSession()
        {
            var privacy = GetComponent<IPrivacyMode>();
            if (privacy == null)
            {
                var chat = GetComponent<ChatPanel>();
                if (chat == null)
                    chat = FindFirstObjectByType<ChatPanel>();
                privacy = chat != null ? chat.GetComponent<IPrivacyMode>() : null;
            }

            return IntimateExpressions.KeepsLocal(privacy != null && privacy.PrivateMode);
        }

        /// <summary>
        /// JUH-250 phase 4: Place in room (or Move) in the catalogue: the catalogue closes, every allowed
        /// spot glows, and the cursor becomes the item's sprite (<see cref="RoomPlacing"/>, <see cref="HerRoomPlacer"/>).
        /// </summary>
        void BeginPlacing(string item)
        {
            _gifts.SetPanel(false);
            if (!_placing.Begin(_catalog, item))
            {
                Debug.LogWarning("Her room: " + item + " has no spot to place it on.");
                _gifts.SetPanel(true);
                return;
            }

            RawImage picture;
            var sprite = _giftImages.TryGetValue(item, out picture) ? picture.texture : null;
            if (sprite == null)
            {
                var piece = _catalog.Find(item);
                sprite = piece != null ? Resources.Load<Texture2D>(piece.ResourcePath) : null;
            }

            _placer.Begin(_placing, sprite, SupportOf);
            Debug.Log("Her room: placing " + item + " (" + _placing.Count + " spots).");
        }

        RectTransform SupportOf(string pieceId)
        {
            RawImage image;
            return pieceId != null && _pieceImages.TryGetValue(pieceId, out image) ? image.rectTransform : null;
        }

        /// <summary>Every frame while placing: the pointer, hover, click to place, Esc or right-click to cancel.</summary>
        void TickPlacing()
        {
            Vector2 point;
            bool over;
            if (_hookPointing)
            {
                point = _hookPointer;
                over = true;
            }
            else
            {
                over = PointerToRoom(Input.mousePosition, out point);
            }

            _placing.Hover(over ? point : new Vector2(-1f, -1f));
            _placer.Tick(point, over, Time.unscaledTime);
            if (_hookPointing)
                return;
            if ((Input.GetKeyDown(KeyCode.Escape) && CanTakeKeys()) || Input.GetMouseButtonDown(1))
                CancelPlacing();
            else if (over && Input.GetMouseButtonDown(0) && _placing.Click(point) == PlacingResult.Placed)
                FinishPlacing();
        }

        /// <summary>Esc or right-click: placing ends and the catalogue comes back.</summary>
        void CancelPlacing()
        {
            if (_placing.Cancel() != PlacingResult.Cancelled)
                return;
            _placer.End();
            _gifts.SetPanel(true);
            Debug.Log("Her room: placing cancelled; back to the catalogue.");
        }

        /// <summary>A click on a glowing spot: the same path as before (memory, placement, the moment, her chat line).</summary>
        void FinishPlacing()
        {
            var item = _placing.PieceId;
            var spot = _placing.Chosen;
            _placer.End();
            Debug.Log("Her room: placed " + item + " at " + spot + ".");
            _gifts.Place(item, spot);
        }

        /// <summary>Placing ends without a choice (the room closes or goes away); the system cursor comes back.</summary>
        void EndPlacing()
        {
            _placing.End();
            _placer?.End();
        }

        /// <summary>The pointer as a room fraction (y down); false when it isn't over the room.</summary>
        bool PointerToRoom(Vector2 screen, out Vector2 room)
        {
            room = new Vector2(-1f, -1f);
            if (_content == null || _canvas == null)
                return false;
            var camera = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_content, screen, camera, out local))
                return false;
            var r = _content.rect;
            room = new Vector2((local.x - r.xMin) / r.width, 1f - (local.y - r.yMin) / r.height);
            return room.x >= 0f && room.x <= 1f && room.y >= 0f && room.y <= 1f;
        }

        /// <summary>
        /// JUH-250 phase 4: draws a gift at one of its allowed spots, or hides it (null spot). The picture
        /// hangs on the piece the spot stands on (the bench, the desk), so it's always drawn just in front
        /// of it and sorts with it against the figures.
        /// </summary>
        void ShowGift(string pieceId, string spotId)
        {
            RawImage image;
            if (!_giftImages.TryGetValue(pieceId, out image))
                return;
            var placed = spotId != null ? _catalog.PlaceAt(pieceId, spotId) : null;
            var spot = placed != null ? RoomCatalog.SpotOf(placed) : null;
            RawImage support;
            if (placed == null || spot == null || string.IsNullOrEmpty(spot.on) || !_pieceImages.TryGetValue(spot.on, out support))
            {
                image.enabled = false;
                return;
            }

            HerRoomPlacer.HangOn(image.rectTransform, support.rectTransform, RoomCatalog.RectOf(placed));
            image.enabled = true;
        }

        /// <summary>JUH-250 phase 4: he gave her a gift: one chat event line so she reacts in her own words.</summary>
        void OnGiftGiven(string item, string spot)
        {
            if (_quietGifts)
            {
                Debug.Log("Her room: test hook: the chat line for the gift isn't sent.");
                return;
            }

            var chat = GetComponent<ChatPanel>();
            if (chat == null)
                chat = FindFirstObjectByType<ChatPanel>();
            if (chat != null)
                chat.SubmitInteractionLine(GiftKinds.ChatLine(_catalog.Find(item), _gifts.SpotLabel(item, spot)), false);
        }

        /// <summary>JUH-250: a figure lying in her bed (both of them, side by side), in the sleep pose.</summary>
        float PlaceInBed(RawImage image, CharacterArt art, Vector2 feet, float offset)
        {
            var rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(feet.x, 1f - feet.y);
            rect.anchoredPosition = Vector2.zero;
            var frame = _content.rect.height * FigureFrame;
            rect.sizeDelta = new Vector2(frame, frame);
            var texture = art.PoseFrame("sleep", Time.unscaledTime + offset);
            if (texture != null)
                image.texture = texture;
            float pieceDepth;
            return RoomDepth.Pose(feet.y, _pieceDepth.TryGetValue("room_bed", out pieceDepth) ? pieceDepth : feet.y);
        }

        /// <summary>
        /// JUH-250 / JUH-175: he asked to sleep together. Code decides (<see cref="SleepTogether.Ask"/>):
        /// in love and not annoyed or anxious. A no is said in her bubble and noted for the chat.
        /// </summary>
        void OnSleepTogether()
        {
            if (_relationship == null)
                _relationship = GetComponent<RelationshipKeeper>();
            var affection = _hookAffection >= 0f ? _hookAffection : _relationship != null ? _relationship.AffectionNow : 0f;
            var mood = CompanionMoodNow.Effective;
            var now = Time.unscaledTime;
            var answer = SleepTogether.Ask(affection, mood);
            Debug.Log("Her room: sleep together asked: " + answer + " (affection " + affection.ToString("0") + ", mood " + mood + ").");
            if (answer != SleepTogetherAnswer.Yes)
            {
                _bed.SetOffer(false);
                _notice.Note(now, answer == SleepTogetherAnswer.NotClose ? RoomEvent.SleepRefusedNotClose : RoomEvent.SleepRefusedMood);
                Say(answer == SleepTogetherAnswer.NotClose ? "Sleep together? Not yet... we're not that close." : "Not tonight. I'm not in the mood.");
                return;
            }

            // She lies down (if she isn't in bed already) and he stays at the bedside until they settle.
            _bed.Begin(now);
            _routine.Stop(now);
            _playerUse.Cancel();
            RoomSlot bed;
            if (_slots.TryGet(RoomActivity.Sleep, out bed) && _herWalk.Tile != bed.Stand)
                _herWalk.WalkTo(bed.Stand);
        }

        /// <summary>He got up: back at the bedside; her routine picks up from here (at night that's her bed again).</summary>
        void OnGotUpFromBed()
        {
            _playerWalk.Place(BedSide, RoomFacing.Down);
            RoomSlot bed;
            if (_slots.TryGet(RoomActivity.Sleep, out bed))
                _herWalk.Place(bed.Stand, RoomFacing.Up);
            _routine.Stop(Time.unscaledTime);
        }

        /// <summary>JUH-250: she fell asleep beside him at night: one greeting for this persona, the next morning.</summary>
        void EarnMorning()
        {
            if (_hookGreeting != null)
            {
                _hookGreeting.Earn(Now());
                Debug.Log("Her room: the morning greeting is earned (test hook, in memory: " + _hookGreeting + ").");
                return;
            }

            var path = RoomMorningStore.FileFor(DataFolder(), MemoryRuntime.PersonaId);
            var greeting = RoomMorningStore.Load(path);
            greeting.Earn(Now());
            Debug.Log("Her room: the morning greeting is saved (" + greeting + "): " + RoomMorningStore.Save(path, greeting) + ".");
        }

        /// <summary>
        /// JUH-250: the room opened. The morning after a night together it shows the waking-up POV once,
        /// gives her good-morning line a cue in chat, and the small bonus. <paramref name="sendLine"/>
        /// is off in the screenshot hook, which has no model to answer.
        /// </summary>
        void TryMorning(bool sendLine)
        {
            if (_bed == null || _bed.Busy)
                return;
            var hook = _hookGreeting != null;
            var path = hook ? null : RoomMorningStore.FileFor(DataFolder(), MemoryRuntime.PersonaId);
            var greeting = hook ? _hookGreeting : RoomMorningStore.Load(path);
            var was = greeting.pending;
            if (!greeting.TryTake(Now()))
            {
                if (was && !greeting.pending && !hook)
                {
                    RoomMorningStore.Save(path, greeting);
                    Debug.Log("Her room: the morning greeting lapsed (the room wasn't opened that morning).");
                }

                return;
            }

            if (!hook)
                RoomMorningStore.Save(path, greeting);
            _routine.Stop(Time.unscaledTime);
            _bed.ShowMorning(false);
            _notice.Note(Time.unscaledTime, RoomEvent.MorningTogether);
            Debug.Log("Her room: the morning after: the waking-up view, her greeting and the bonus, once.");
            if (hook)
            {
                Debug.Log("Her room: test hook: the bonus (+" + MorningGreeting.FamiliarityBonus + " familiarity, a happy mood) and the chat line are skipped, so the real profile is untouched.");
                return;
            }

            if (_relationship == null)
                _relationship = GetComponent<RelationshipKeeper>();
            _relationship?.AwardFamiliarity(MorningGreeting.FamiliarityBonus);
            CompanionMoodInputs.ReportCue(new AnimationCue(Emotion.Happy, 0.7f, string.Empty));
            if (!sendLine)
                return;
            var chat = GetComponent<ChatPanel>();
            if (chat == null)
                chat = FindFirstObjectByType<ChatPanel>();
            if (chat != null)
                chat.SubmitInteractionLine("*User wakes up beside you in your bed, the morning after you slept together.*", false);
        }

        /// <summary>JUH-250: his chat line, before the turn's snapshot is built (a shout wakes her in bed).</summary>
        void OnHeard(string text)
        {
            if (_bed == null || !_bed.Busy)
                return;
            _bed.Hear(Time.unscaledTime, text);
            PublishScene();
        }

        /// <summary>A short line of hers in the bubble (her answer to Sleep together), cleared after a few seconds.</summary>
        void Say(string line)
        {
            _said = line;
            _sayUntil = Time.unscaledTime + 5f;
            HerRoomNow.Say(line);
        }

        void ClearSaid()
        {
            if (_said == null || Time.unscaledTime < _sayUntil)
                return;
            if (HerRoomNow.Line == _said)
                HerRoomNow.Say(null);
            _said = null;
        }

        static string DataFolder()
        {
            return SettingsLocations.Folder(UserDataFolder.ApplicationData, UserDataFolder.PersistentDataPath);
        }

        /// <summary>Places a character and returns its drawing depth.</summary>
        float Place(RawImage image, RoomWalker walker, CharacterArt art, RoomActivity doing, bool player, float offset)
        {
            var rect = image.rectTransform;
            var feet = _layout.FeetOf(walker.X, walker.Y);
            var depth = feet.y;
            var time = Time.unscaledTime + offset;
            Texture2D texture = null;

            // In a pose she (or he, sitting) is drawn on the piece, not on the stand tile.
            RoomSlot slot;
            if (doing != RoomActivity.None && !walker.Walking
                && (player ? _slots.TryGet(doing, out slot) : _routine.TryGetSlot(doing, out slot)))
            {
                var pose = player ? (slot.PlayerSits ? "sit" : string.Empty) : slot.Pose;
                texture = art.PoseFrame(pose, time);
                if (texture != null)
                {
                    feet = slot.PosePoint;
                    float pieceDepth;
                    depth = RoomDepth.Pose(feet.y, _pieceDepth.TryGetValue(slot.Piece, out pieceDepth) ? pieceDepth : feet.y);
                }
            }

            rect.anchorMin = rect.anchorMax = new Vector2(feet.x, 1f - feet.y);
            rect.anchoredPosition = Vector2.zero;
            var frame = _content.rect.height * FigureFrame;
            rect.sizeDelta = new Vector2(frame, frame);
            image.texture = texture != null ? texture : art.Frame(walker.Walking, walker.Facing, time);
            return depth;
        }

        /// <summary>A character's frames from the art pack: four idle (facing you) and four walking per direction.</summary>
        sealed class CharacterArt
        {
            public readonly Texture2D[] Idle = new Texture2D[4];
            public readonly Texture2D[] Walk = new Texture2D[16];
            readonly Dictionary<string, Texture2D[]> _poses = new Dictionary<string, Texture2D[]>(StringComparer.Ordinal);

            /// <summary>The two-frame activity poses (JUH-237): hers from the slots, his "sit". Missing ones are skipped.</summary>
            public void LoadPoses(string who, RoomSlots slots)
            {
                if (slots == null)
                {
                    AddPose(who, "sit");
                    return;
                }

                for (var i = 0; i < slots.Count; i++)
                    AddPose(who, slots[i].Pose);
            }

            /// <summary>JUH-250: the lying-down frames, for sleeping together.</summary>
            public void LoadSleep(string who)
            {
                AddPose(who, "sleep");
            }

            void AddPose(string who, string pose)
            {
                if (string.IsNullOrEmpty(pose) || _poses.ContainsKey(pose))
                    return;
                var a = Resources.Load<Texture2D>("HerRoom/characters/" + who + "_" + pose + "_0");
                if (a == null)
                    return;
                var b = Resources.Load<Texture2D>("HerRoom/characters/" + who + "_" + pose + "_1");
                _poses[pose] = new[] { a, b != null ? b : a };
            }

            /// <summary>True when this pose has pictures, so it is drawn instead of her standing.</summary>
            public bool HasPose(string pose)
            {
                return !string.IsNullOrEmpty(pose) && _poses.ContainsKey(pose);
            }

            /// <summary>The pose frame now, or null when this pose has no pictures (then she stands and faces it).</summary>
            public Texture2D PoseFrame(string pose, float time)
            {
                Texture2D[] frames;
                if (string.IsNullOrEmpty(pose) || !_poses.TryGetValue(pose, out frames))
                    return null;
                return frames[RoomFrames.Pose(time)];
            }

            /// <summary>JUH-259: every frame, for the normal maps.</summary>
            public void Collect(List<Texture> into)
            {
                for (var i = 0; i < Idle.Length; i++)
                    AddOnce(into, Idle[i]);
                for (var i = 0; i < Walk.Length; i++)
                    AddOnce(into, Walk[i]);
                foreach (var frames in _poses.Values)
                {
                    for (var i = 0; i < frames.Length; i++)
                        AddOnce(into, frames[i]);
                }
            }

            static void AddOnce(List<Texture> into, Texture texture)
            {
                if (texture != null && !into.Contains(texture))
                    into.Add(texture);
            }

            static readonly string[] Directions = { "down", "up", "left", "right" };

            /// <summary>Null when the first idle frame is missing; any other missing frame falls back to it.</summary>
            public static CharacterArt Load(string who)
            {
                var art = new CharacterArt();
                var first = Resources.Load<Texture2D>("HerRoom/characters/" + who + "_idle_0");
                if (first == null)
                    return null;
                for (var i = 0; i < 4; i++)
                    art.Idle[i] = Or(Resources.Load<Texture2D>("HerRoom/characters/" + who + "_idle_" + i), first);
                for (var d = 0; d < 4; d++)
                {
                    for (var i = 0; i < 4; i++)
                        art.Walk[d * 4 + i] = Or(Resources.Load<Texture2D>("HerRoom/characters/" + who + "_walk_" + Directions[d] + "_" + i), first);
                }

                return art;
            }

            static Texture2D Or(Texture2D frame, Texture2D fallback)
            {
                return frame != null ? frame : fallback;
            }

            public Texture2D Frame(bool walking, RoomFacing facing, float time, int? gaitFrame = null)
            {
                var direction = (int)facing;
                if (walking)
                    return Walk[direction * 4 + (gaitFrame ?? RoomFrames.Walk(time))];
                if (facing == RoomFacing.Down)
                    return Idle[RoomFrames.Idle(time)];
                return Walk[direction * 4 + RoomFrames.StandFrame];
            }
        }

        /// <summary>
        /// Left-click: on furniture the player goes to use it (he sits where he can, otherwise he
        /// goes to it and faces it); on the floor he walks there. Right-click on furniture asks
        /// her to use it.
        /// </summary>
        void OnFloorPressed(PointerEventData eventData)
        {
            var left = eventData.button == PointerEventData.InputButton.Left;
            var right = eventData.button == PointerEventData.InputButton.Right;
            if (!_door.IsOpen || (!left && !right))
                return;
            Vector2 point;
            if (!PicturePoint(_content, eventData, out point))
                return;
            // JUH-300: a left click on a door leaves this room. Placing and the bed keep the click.
            if (left && !_placing.Active && (_bed == null || !_bed.Busy) && TryLeave(point))
                return;

            UseFloorPoint(point, right);
        }

        static bool PicturePoint(RectTransform rect, PointerEventData eventData, out Vector2 point)
        {
            point = default;
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, eventData.position, eventData.pressEventCamera, out local))
                return false;
            var r = rect.rect;
            if (r.width <= 0f || r.height <= 0f)
                return false;
            point = new Vector2((local.x - r.xMin) / r.width, 1f - (local.y - r.yMin) / r.height);
            return true;
        }

        void EnsureVisit()
        {
            if (_visit != null)
                return;
            var keeper = GetComponent<HomeKeeper>();
            if (keeper == null)
                return;
            _visit = HomeVisit.Begin(HomeVisit.PackForRoom(keeper.Packs, RoomArt + "room_shell"));
        }

        /// <summary>Moves the user through the door under this point. False when the point is not a door.</summary>
        bool TryLeave(Vector2 point)
        {
            EnsureVisit();
            if (_visit == null || !_visit.ShownIsRoom)
                return false;
            var door = _visit.DoorAt(_visit.UserPlace, point);
            if (door == null || !_visit.MoveUser(door.id))
                return false;
            Arrive(door.id);
            return true;
        }

        void OnPlaceDoor(string doorId)
        {
            if (_visit == null || !_visit.MoveUser(doorId))
                return;
            Arrive(doorId);
        }

        /// <summary>The shown place just changed. The room place puts him by the door he came through; any other place covers the room.</summary>
        void Arrive(string doorId)
        {
            Debug.Log("Her room: place " + _visit.UserPlace + " (door " + doorId + ").");
            // JUH-303: the yard has its own sounds. The old place fades out and the new one fades in.
            AmbienceManager.SetPlaceOn(gameObject, HomeAmbience.For(_visit));
            if (_visit.ShownIsRoom)
            {
                _places?.Hide();
                var point = _layout.PointOf(_layout.PlayerEntry);
                Rect spot;
                var door = _visit.Find(doorId);
                if (door != null && HomeVisit.TrySpot(door, _visit.UserPlace, out spot))
                    point = spot.center;
                var tile = _layout.NearestFree(point);
                _playerUse.Cancel();
                _bedOfferPending = false;
                if (_bed != null)
                    _bed.SetOffer(false);
                var center = _layout.PointOf(_layout.Columns * 0.5f, _layout.Rows * 0.5f);
                _playerWalk.Place(tile, FacingToward(_layout.FeetOf(tile.X, tile.Y), center));
                return;
            }

            // He has left the room, so the walk he was on stops where it was. She keeps her routine.
            _playerUse.Cancel();
            _bedOfferPending = false;
            if (_bed != null)
                _bed.SetOffer(false);
            _playerWalk.Place(_playerWalk.Tile, _playerWalk.Facing);
            _places?.Show(_visit, PlaceTint(), _playerArt.Idle[0], _herArt.Idle[0], _content.rect.height * FigureFrame,
                ShownPicture());
        }

        void SyncPlace(DateTime now, float delta)
        {
            if (_places == null || !_places.Active)
                return;
            _places.Refresh(PlaceTint(), _content.rect.height * FigureFrame, ShownPicture());
            if (!_places.WalkingYardShown)
                return;

            var time = Time.unscaledTime;
            var hour = (float)now.TimeOfDay.TotalHours;
            var storm = HomeNow.ActiveEvent == "snowstorm";
            _places.AnimateYard(_places.PreviewYardHour(hour), _yardSun, time, delta, storm, _places.PreviewYardGust);
            AmbienceManager.SetYardPerspectiveOn(gameObject, _places.YardFeet, _places.YardGust);
            _places.SetYardPlayerFrame(_playerArt.Frame(_places.YardWalking, _places.YardFacing, time, _places.YardGaitFrame));
        }

        /// <summary>The shown place's picture. The adult one only while the 18+ gate is open and the pack names it. A place with day pictures uses the solar part from the last <see cref="Light"/>.</summary>
        string ShownPicture()
        {
            if (_visit == null)
                return string.Empty;
            return HomeVisit.Picture(_visit.Place(_visit.UserPlace), IntimateExpressions.Active, _dayPart);
        }

        /// <summary>
        /// The cabin tint, except for a place whose pictures already include the time of day.
        /// Those stay white so the clock does not darken them a second time.
        /// </summary>
        Color PlaceTint()
        {
            if (_visit == null || _visit.ShownIsRoom)
                return _shell.color;
            var place = _visit.Place(_visit.UserPlace);
            return HomeVisit.KeepsOwnLight(place, IntimateExpressions.Active) ? Color.white : _shell.color;
        }

        static RoomFacing FacingToward(Vector2 from, Vector2 to)
        {
            var dx = to.x - from.x;
            var dy = to.y - from.y;
            if (Mathf.Abs(dx) > Mathf.Abs(dy))
                return dx >= 0f ? RoomFacing.Right : RoomFacing.Left;
            return dy >= 0f ? RoomFacing.Down : RoomFacing.Up;
        }

        bool HappiHasHearth()
        {
            return (_routine.Heading == RoomActivity.Read || _routine.Doing == RoomActivity.Read)
                && _routine.TryGetSlot(RoomActivity.Read, out var slot) && slot.Piece == HearthCushion;
        }

        void UseFloorPoint(Vector2 point, bool right)
        {
            if (_layout.OnWall(point))
                return;

            var piece = RoomCatalog.PieceAt(_room, point);
            if (!right && piece == FireplacePiece && _fireplace != null)
            {
                _hearthOverride = !_fireOn;
                Light(Now());
                return;
            }

            // JUH-250 phase 4: while placing, a click is the placing's (TickPlacing), never a walk.
            if (_placing.Active)
                return;
            // JUH-250: in bed together the room waits; a left click on her bed takes him to its side,
            // where "Sleep together" shows.
            if (_bed != null && _bed.Busy)
                return;
            if (!right && piece == "room_bed" && _bed != null)
            {
                _playerUse.Cancel();
                _playerWalk.WalkTo(BedSide);
                _bedOfferPending = true;
                return;
            }

            _bed?.SetOffer(false);
            _bedOfferPending = false;

            var hearthSeat = !right && (piece == HearthCushion || piece == SecondHearthCushion);
            if (hearthSeat && piece == HearthCushion && HappiHasHearth())
                return;

            var activity = hearthSeat ? (piece == SecondHearthCushion ? RoomActivity.HearthSitRed : RoomActivity.HearthSit)
                : right && piece == "room_bed" ? RoomActivity.Read : _slots.ForPiece(piece);
            if (activity == RoomActivity.None && point.x >= _layout.WindowLeft && point.x <= _layout.WindowRight
                && point.y >= _layout.WindowTop && point.y <= _layout.WindowBottom)
                activity = RoomActivity.LookWindow;

            RoomSlot slot;
            RoomTile target;
            if (right)
            {
                if ((piece == HearthCushion || piece == SecondHearthCushion)
                    && (_playerUse.Planned == RoomActivity.HearthSit || _playerUse.Doing == RoomActivity.HearthSit))
                    return;
                if (activity != RoomActivity.None
                    && _routine.Request(activity, _playerWalk.Tile, RoomClock.At(Now()).Night, out target,
                        (float)Now().TimeOfDay.TotalHours, piece))
                    _herWalk.WalkTo(target);
                return;
            }

            // Sleeping together is phase 3; she has the spot while she uses it.
            var herSpot = _routine.Doing == activity || _routine.Heading == activity;
            if (activity != RoomActivity.None && activity != RoomActivity.Sleep && !herSpot && _slots.TryGet(activity, out slot)
                && (activity != RoomActivity.Read || slot.PlayerSits))
            {
                _playerUse.Plan(activity);
                _playerWalk.WalkTo(slot.Stand);
                return;
            }

            _playerUse.Cancel();
            RoomTile tile;
            if (_layout.TryTileAt(point, out tile))
                _playerWalk.WalkTo(tile);
        }

        void OnResize(Vector2 delta)
        {
            // Dragging the corner right or down makes the room bigger (screen y grows upward).
            var grow = (delta.x - delta.y) * 0.5f / Mathf.Max(0.01f, _scale);
            _wantedSide = Mathf.Max(RoomWindowSize.Min, _wantedSide + grow);
        }

        void ReadArrows()
        {
            if (!CanTakeKeys())
                return;
            if (_places != null && _places.Active)
            {
                if (Input.GetKey(KeyCode.LeftArrow))
                    _places.StepYard(RoomFacing.Left);
                else if (Input.GetKey(KeyCode.RightArrow))
                    _places.StepYard(RoomFacing.Right);
                else if (Input.GetKey(KeyCode.UpArrow))
                    _places.StepYard(RoomFacing.Up);
                else if (Input.GetKey(KeyCode.DownArrow))
                    _places.StepYard(RoomFacing.Down);
                return;
            }
            if (_playerWalk.Walking)
                return;
            if (_playerUse.Doing != RoomActivity.None && (Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.RightArrow)
                    || Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.DownArrow)))
                _playerUse.Cancel();
            if (Input.GetKey(KeyCode.LeftArrow))
                _playerWalk.Step(RoomFacing.Left);
            else if (Input.GetKey(KeyCode.RightArrow))
                _playerWalk.Step(RoomFacing.Right);
            else if (Input.GetKey(KeyCode.UpArrow))
                _playerWalk.Step(RoomFacing.Up);
            else if (Input.GetKey(KeyCode.DownArrow))
                _playerWalk.Step(RoomFacing.Down);
        }

        /// <summary>The arrows are the room's only while nothing else wants them (chat input, Settings, the wheel).</summary>
        bool CanTakeKeys()
        {
            if (!Application.isFocused || (_settingsView != null && _settingsView.IsOpen) || (_wheel != null && _wheel.IsOpen))
                return false;
            var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            return selected == null || !selected.TryGetComponent<TMP_InputField>(out var input) || !input.isFocused;
        }

        void OnDisable()
        {
            EndPlacing();
            HerRoomNow.Reset();
        }

        /// <summary>JUH-250 phase 4: the system cursor comes back when the window loses focus while placing.</summary>
        void OnApplicationFocus(bool focused)
        {
            if (!focused)
                _placer?.FocusLost();
        }

        void DestroyContactShadow()
        {
            if (_contactShadowTexture != null)
                Destroy(_contactShadowTexture);
            _contactShadowTexture = null;
        }

        void OnDestroy()
        {
            HerRoomNow.Heard -= OnHeard;
            _placer?.End();
            DestroyContactShadow();
            HerRoomNow.Reset();
            ReleaseWallpaper();
            if (_poolMask != null)
                Destroy(_poolMask);
            DisposeLit();
            _places?.ReleaseYardWeather();
            if (_canvas != null)
                Destroy(_canvas.gameObject);
        }

        /// <summary>JUH-259: <c>--room-shots=&lt;folder&gt;</c> takes the day and night, old and new screenshots and quits.</summary>
        // JUH-264: what the screenshot hook logs per shot (the last lighting it worked out).
        RoomSun _shotSun;
        float _shotSunIntensity;
        float _shotLamp;

        /// <summary>JUH-264, the screenshot hook: <c>--room-date=YYYY-MM-DD</c> sets the shots' date (default today).</summary>
        static DateTime ShotDate()
        {
            const string flag = "--room-date=";
            foreach (var arg in Environment.GetCommandLineArgs())
            {
                DateTime date;
                if (arg.StartsWith(flag, StringComparison.OrdinalIgnoreCase)
                    && DateTime.TryParseExact(arg.Substring(flag.Length), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None, out date))
                    return date.Date;
            }

            return DateTime.Today;
        }

        /// <summary>JUH-264, the screenshot hook: <c>--room-shot-hours=8,9.5,15.25</c> picks the shots' hours (default 8:00, 12:30, 18:00, 21:30).</summary>
        static float[] ShotHours(string[] args)
        {
            const string flag = "--room-shot-hours=";
            foreach (var arg in args)
            {
                if (!arg.StartsWith(flag, StringComparison.OrdinalIgnoreCase))
                    continue;
                var parts = arg.Substring(flag.Length).Split(',');
                var hours = new List<float>();
                foreach (var part in parts)
                {
                    float hour;
                    if (float.TryParse(part, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out hour)
                        && hour >= 0f && hour < 24f)
                        hours.Add(hour);
                }

                return hours.Count > 0 ? hours.ToArray() : null;
            }

            return null;
        }

        static string ShotsDirectory(string[] args)
        {
            for (var i = 0; i < args.Length; i++)
            {
                var arg = args[i];
                if (arg.StartsWith(ShotsFlag + "=", StringComparison.OrdinalIgnoreCase))
                    return arg.Substring(ShotsFlag.Length + 1).Trim('"');
            }

            return null;
        }

        /// <summary>
        /// JUH-259, a test hook for the side-by-side comparison (synthetic clicks don't open the door,
        /// JUH-253): opens the room, holds both figures still in the lamp's corner, and saves the
        /// room window at 8:00, 12:30, 18:00 and 21:30 with the old layers and the new lit look.
        /// The saved lighting switch isn't changed.
        /// </summary>
        // Attach already requires a separate QA data folder for scene captures.
        IEnumerator EnterYardForCapture(string folder)
        {
            Directory.CreateDirectory(folder);
            yield return new WaitForSecondsRealtime(4f);
            GetComponent<SetupWizard>()?.Hide();
            _hourOverride = SceneHour(12f);
            Open();
            var deadline = Time.unscaledTime + 10f;
            while (_built && !_door.IsOpen && Time.unscaledTime < deadline)
                yield return null;

            EnsureVisit();
            OnPlaceDoor("cabin-door");
            if (_places == null || !_places.WalkingYardShown)
            {
                Debug.LogError("Yard capture could not enter the walking yard.");
                Application.Quit(1);
            }
        }

        // Start at the real cabin door, stop with the dock in view, then capture fixed-camera
        // reference frames and moving frames.
        IEnumerator TakeYardWeatherShots(string folder)
        {
            yield return EnterYardForCapture(folder);
            if (_places == null || !_places.WalkingYardShown)
                yield break;

            yield return WalkToYardCapture(new Vector2(0.29f, 0.43f));
            yield return CaptureYardStill(folder, "dock");

            _places.SetYardCapture(true, true, 0f);
            yield return CaptureYardMotion(folder, "yard-breeze", 18);
            _places.SetYardCapture(true, true);
            yield return CaptureYardMotion(folder, "yard-motion", 26);

            yield return WalkToYardCapture(new Vector2(0.70f, 0.72f));
            yield return CaptureYardStill(folder, "woodshed");
            Application.Quit();
        }

        IEnumerator TakeYardRoofShots(string folder)
        {
            yield return EnterYardForCapture(folder);
            if (_places == null || !_places.WalkingYardShown)
                yield break;

            yield return WalkToYardCapture(new Vector2(498f / YardWalk.TileWidth, 692f / YardWalk.TileHeight));
            _places.SetYardCapture(false, true);
            yield return null;
            yield return new WaitForEndOfFrame();
            SaveShot(Path.Combine(folder, "roof-reference.png"));

            _places.SetYardCapture(true, true, 0f);
            yield return CaptureYardMotion(folder, "roof-breeze", 22);
            _places.SetYardCapture(true, true);
            yield return CaptureYardMotion(folder, "roof-gust", 32);
            Application.Quit();
        }

        IEnumerator TakeYardPowderShots(string folder)
        {
            yield return EnterYardForCapture(folder);
            if (_places == null || !_places.WalkingYardShown)
                yield break;

            yield return CaptureYardPowderAt(folder, "shore", new Vector2(0.23f, 0.398f));
            yield return CaptureYardPowderAt(folder, "yard", new Vector2(0.50f, 0.68f));
            yield return CaptureYardPowderAt(folder, "grove", new Vector2(0.62f, 0.331f));
            yield return CaptureYardPowderAt(folder, "spruce", new Vector2(0.15f, 0.79f));
            Application.Quit();
        }

        IEnumerator CaptureYardPowderAt(string folder, string name, Vector2 position)
        {
            yield return WalkToYardCapture(position);
            _places.SetYardCapture(false, true);
            yield return null;
            yield return new WaitForEndOfFrame();
            SaveShot(Path.Combine(folder, name + "-still.png"));

            _places.SetYardCapture(true, true, 0f);
            yield return CaptureYardMotion(folder, name + "-breeze", 30, 0.066f);
            _places.SetYardCapture(true, true);
            yield return CaptureYardMotion(folder, name + "-gust", 40, 0.066f);
        }

        IEnumerator TakeYardRouteShots(string folder)
        {
            yield return EnterYardForCapture(folder);
            if (_places == null || !_places.WalkingYardShown)
                yield break;

            var recorder = gameObject.AddComponent<YardRouteMix>();
            var recording = recorder.Begin(Path.Combine(folder, "yard-route.wav"));
            var initial = _places.YardStepsPlayed;
            yield return new WaitForSecondsRealtime(1.0f);
            var silentAtRest = _places.YardStepsPlayed == initial;
            var ambience = GetComponent<AmbienceManager>();
            var west = ambience != null && ambience.PlayYardEmitterForCapture(YardSpatialAudio.Emitter.WestGrove);
            yield return new WaitForEndOfFrame();
            SaveShot(Path.Combine(folder, "cabin-yard-exit.png"));

            yield return WalkToYardCapture(new Vector2(444f / YardWalk.TileWidth, 692.4f / YardWalk.TileHeight));
            yield return new WaitForEndOfFrame();
            SaveShot(Path.Combine(folder, "cabin-to-sauna.png"));
            _holdFigures = false;
            var started = _places.WalkYardDoorForCapture("dressing-door");
            var deadline = Time.unscaledTime + 20f;
            while (started && _places.WalkingYardShown && Time.unscaledTime < deadline)
                yield return null;

            var saunaSteps = _places.YardStepsPlayed - initial;
            var reachedSauna = _visit.UserPlace == "dressing-room";
            if (!reachedSauna || saunaSteps == 0)
            {
                recorder.Finish();
                Debug.LogError("Yard route did not reach the sauna with audible foot contacts.");
                Application.Quit(1);
                yield break;
            }

            OnPlaceDoor("sauna-door");
            var insideSauna = _visit.UserPlace == "sauna";
            yield return new WaitForEndOfFrame();
            SaveShot(Path.Combine(folder, "inside-sauna.png"));
            yield return new WaitForSecondsRealtime(0.65f);
            var silentInside = _places.YardStepsPlayed - initial == saunaSteps;
            OnPlaceDoor("sauna-door");
            OnPlaceDoor("dressing-door");
            if (!_places.WalkingYardShown)
            {
                recorder.Finish();
                Debug.LogError("Yard route could not return outdoors from the sauna.");
                Application.Quit(1);
                yield break;
            }

            yield return WalkToYardCapture(new Vector2(0.23f, 0.398f));
            var reachedDock = Vector2.Distance(_places.YardFeet, new Vector2(0.23f, 0.398f)) < 0.04f;
            var dockSteps = _places.YardStepsPlayed - initial - saunaSteps;
            var east = ambience != null && ambience.PlayYardEmitterForCapture(YardSpatialAudio.Emitter.EastGrove);
            yield return new WaitForSecondsRealtime(1.25f);
            var lake = ambience != null && ambience.PlayYardEmitterForCapture(YardSpatialAudio.Emitter.Lake);
            yield return new WaitForEndOfFrame();
            SaveShot(Path.Combine(folder, "dock.png"));
            yield return new WaitForSecondsRealtime(2.0f);
            var samples = recorder.Finish();
            var pass = insideSauna && reachedDock && silentAtRest && silentInside && dockSteps > 0
                && west && east && lake && recording && samples > 0;
            Debug.Log($"Yard route: sauna steps {saunaSteps}, dock steps {dockSteps}, idle quiet {silentAtRest}, indoor quiet {silentInside}, dock reached {reachedDock}, mix samples {samples}.");
            if (!pass)
                Debug.LogError("Yard route did not pass all movement and audio checks.");
            Application.Quit(pass ? 0 : 1);
        }

        IEnumerator TakeYardPathShots(string folder)
        {
            yield return EnterYardForCapture(folder);
            if (_places == null || !_places.WalkingYardShown)
                yield break;

            yield return WalkToYardCapture(new Vector2(444f / YardWalk.TileWidth, 692.4f / YardWalk.TileHeight));
            yield return new WaitForEndOfFrame();
            SaveShot(Path.Combine(folder, "cabin-to-sauna-path.png"));

            _holdFigures = false;
            var started = _places.WalkYardDoorForCapture("dressing-door");
            var deadline = Time.unscaledTime + 20f;
            while (started && _places.WalkingYardShown && Time.unscaledTime < deadline)
                yield return null;
            if (_visit.UserPlace != "dressing-room")
            {
                Debug.LogError("Yard path capture did not reach the sauna dressing room.");
                Application.Quit(1);
                yield break;
            }

            yield return new WaitForEndOfFrame();
            SaveShot(Path.Combine(folder, "sauna-dressing-room-arrival.png"));
            Application.Quit();
        }

        IEnumerator CaptureYardMotion(string folder, string name, int frames, float interval = 0.12f)
        {
            yield return new WaitForSecondsRealtime(1.7f);
            for (var i = 0; i < frames; i++)
            {
                yield return new WaitForEndOfFrame();
                SaveShot(Path.Combine(folder, $"{name}-{i:00}.png"));
                yield return new WaitForSecondsRealtime(interval);
            }
        }

        IEnumerator WalkToYardCapture(Vector2 point)
        {
            _holdFigures = false;
            _places.WalkYardForCapture(point);
            var deadline = Time.unscaledTime + 20f;
            while (_places.YardWalking && Time.unscaledTime < deadline)
                yield return null;
            _holdFigures = true;
            Debug.Log($"Yard capture: feet {_places.YardFeet:F4}, camera {_places.YardCaptureCamera:F4}, frame {_frameRect:F2}, content {_content.rect:F2}.");
        }

        IEnumerator CaptureYardStill(string folder, string name)
        {
            _places.SetYardCapture(false, false);
            yield return null;
            yield return new WaitForEndOfFrame();
            SaveShot(Path.Combine(folder, name + "-reference.png"));

            _places.SetYardCapture(false, true);
            yield return null;
            yield return new WaitForEndOfFrame();
            SaveShot(Path.Combine(folder, name + "-detail.png"));
        }

        IEnumerator TakeShots(string folder)
        {
            Directory.CreateDirectory(folder);
            yield return new WaitForSecondsRealtime(5f);
            // The desktop overlay has been running for 5 s: it must not have made any normal maps.
            Debug.Log("Her room: normal maps made before the room opened (desktop overlay only): " + HerRoomLitShading.TotalMade);
            Open();
            while (_built && !_door.IsOpen)
                yield return null;
            if (!_built)
                yield break;

            _holdFigures = true;
            _herWalk.Place(FreeNear(new RoomTile(4, 2)), RoomFacing.Down);
            _playerWalk.Place(FreeNear(new RoomTile(7, 5)), RoomFacing.Up);
            var saved = _lighting;
            Debug.Log("Her room: canvas vertexColorAlwaysGammaSpace = " + _canvas.vertexColorAlwaysGammaSpace);
            var hours = ShotHours(Environment.GetCommandLineArgs()) ?? new[] { 8f, 12.5f, 18f, 21.5f };
            var names = new string[hours.Length];
            for (var i = 0; i < hours.Length; i++)
                names[i] = ((int)hours[i]).ToString("D2") + Mathf.RoundToInt((hours[i] % 1f) * 60f).ToString("D2");
            for (var h = 0; h < hours.Length; h++)
            {
                for (var m = 0; m < 2; m++)
                {
                    var mode = m == 0 ? RoomLightingMode.Layers : RoomLightingMode.Lit;
                    _hourOverride = hours[h];
                    SetLighting(mode, false);
                    yield return new WaitForSecondsRealtime(0.6f);
                    yield return new WaitForEndOfFrame();
                    SaveShot(Path.Combine(folder, "her-room-" + names[h] + "-" + (m == 0 ? "old" : "new") + ".png"));
                    if (m == 1)
                        Debug.Log($"Her room: shot clock {Now():yyyy-MM-dd HH:mm}, latitude {_shotSun.Latitude:F1}, sunrise {_shotSun.SunriseHour:F2}, sunset {_shotSun.SunsetHour:F2}, polar night {_shotSun.PolarNight}, direct sun intensity {_shotSunIntensity:F3}, lamp {_shotLamp:F2}.");
                }
            }

            Debug.Log("Her room: screenshots saved to " + folder + ".");
            Debug.Log("Her room: normal maps made after the four shots: " + HerRoomLitShading.TotalMade);

            if (Array.Exists(Environment.GetCommandLineArgs(), arg => arg == "--room-v2-walk"))
            {
                yield return TakeV2Walk(folder);
                _hourOverride = -1f;
                SetLighting(saved, false);
                Application.Quit();
                yield break;
            }

            // The maps are made once: walk her about in the lit look for 300 frames (her frames
            // change every step), then close and reopen the room; the count must not move.
            _holdFigures = false;
            _hourOverride = 21.5f;
            SetLighting(RoomLightingMode.Lit, false);
            _herWalk.WalkTo(FreeNear(new RoomTile(8, 6)));
            _playerWalk.WalkTo(FreeNear(new RoomTile(2, 7)));
            for (var f = 0; f < 300; f++)
                yield return null;
            Debug.Log("Her room: normal maps made after 300 more frames of walking in the lit look: " + HerRoomLitShading.TotalMade);
            Close();
            while (!_door.IsClosed)
                yield return null;
            yield return new WaitForSecondsRealtime(0.5f);
            Open();
            while (!_door.IsOpen)
                yield return null;
            for (var f = 0; f < 120; f++)
                yield return null;
            Debug.Log("Her room: normal maps made after closing and reopening the room: " + HerRoomLitShading.TotalMade);

            _hourOverride = -1f;
            SetLighting(saved, false);
            yield return new WaitForSecondsRealtime(0.5f);
            Application.Quit();
        }

        // JUH-266: a repeatable, fixed-time capture of the hearth approach and the entryway.
        IEnumerator TakeV2Walk(string folder)
        {
            _hourOverride = 21.5f;
            SetLighting(RoomLightingMode.Lit, false);
            _herWalk.Place(new RoomTile(9, 5), RoomFacing.Right);
            var destinations = new[] { new RoomTile(12, 4), new RoomTile(12, 0) };
            var step = 1f / 12f;
            var frame = 0;
            foreach (var goal in destinations)
            {
                var reached = _herWalk.WalkTo(goal);
                Debug.Log("Her Room v2 walk requested " + goal + ", will reach " + reached + ".");
                while (_herWalk.Walking)
                {
                    _herWalk.Tick(step);
                    yield return new WaitForEndOfFrame();
                    SaveShot(Path.Combine(folder, "walk-" + (frame++).ToString("D3") + ".png"));
                }
            }

            foreach (var piece in new[] { "room_bed", HearthCushion })
            {
                if (!_routine.Request(RoomActivity.Read, _playerWalk.Tile, false, out var goal, _hourOverride, piece))
                    continue;
                _herWalk.WalkTo(goal);
                _herWalk.Tick(60f);
                _routine.TryNext(Time.unscaledTime, _herWalk.Tile, false, _playerWalk.Tile, RoomActivity.None,
                    _hourOverride, false, CompanionMoodNow.Effective, out _);
                yield return new WaitForEndOfFrame();
                SaveShot(Path.Combine(folder, "reading-" + piece + ".png"));
            }

            _routine.Stop(Time.unscaledTime);
            _hourOverride = 12.5f;
            Light(Now());
            var firebox = RoomLayout.V2Point(1335, 500);
            UseFloorPoint(firebox, false);
            if (!_fireOn)
                Debug.LogError("Her Room v2 hearth check: the player could not light the fireplace.");
            UseFloorPoint(firebox, false);
            if (_fireOn)
                Debug.LogError("Her Room v2 hearth check: the player could not extinguish the fireplace.");
            UseFloorPoint(firebox, false);
            UseFloorPoint(RoomLayout.V2Point(1182, 600), false);
            _playerWalk.Tick(60f);
            if (_playerUse.Arrive(_slots, _playerWalk.Tile, _playerWalk.Walking, out var seat)
                && seat.Activity == RoomActivity.HearthSit)
            {
                _playerWalk.Place(seat.Stand, seat.Facing);
                Debug.Log("Her Room v2 hearth check: fireplace toggled and player reached the cushion.");
            }
            else
                Debug.LogError("Her Room v2 hearth check: the player could not sit on the cushion.");
            yield return new WaitForEndOfFrame();
            SaveShot(Path.Combine(folder, "player-hearth.png"));

            UseFloorPoint(RoomLayout.V2Point(1270, 615), false);
            _playerWalk.Tick(60f);
            if (_playerUse.Arrive(_slots, _playerWalk.Tile, _playerWalk.Walking, out var redSeat)
                && redSeat.Activity == RoomActivity.HearthSitRed)
            {
                _playerWalk.Place(redSeat.Stand, redSeat.Facing);
                Debug.Log("Her Room v2 hearth check: player reached the red cushion.");
            }
            else
                Debug.LogError("Her Room v2 hearth check: the player could not sit on the red cushion.");
            yield return new WaitForEndOfFrame();
            SaveShot(Path.Combine(folder, "player-red-cushion.png"));
        }

        /// <summary>JUH-250: <c>--room-scene=sit</c> with <c>--room-shots</c> runs the sit-down scene instead of the lighting shots.</summary>
        const string SceneFlag = "--room-scene";

        /// <summary>
        /// JUH-250 (the bouquet), test hook only: <c>--room-gift=&lt;catalogue id&gt;</c> is the gift the
        /// place, gift and memory scenes give (default the potted plant).
        /// </summary>
        static string SceneGift()
        {
            const string flag = "--room-gift=";
            foreach (var arg in Environment.GetCommandLineArgs())
            {
                if (arg.StartsWith(flag, StringComparison.OrdinalIgnoreCase) && arg.Length > flag.Length)
                    return arg.Substring(flag.Length);
            }

            return GiftKinds.PottedPlant;
        }

        /// <summary>
        /// JUH-250 (the bouquet), test hook only: <c>--room-scene-hour=&lt;h&gt;</c> is the clock for the place
        /// scene (default <paramref name="fallback"/>), so it can be checked at night in the lit look too.
        /// </summary>
        static float SceneHour(float fallback)
        {
            const string flag = "--room-scene-hour=";
            foreach (var arg in Environment.GetCommandLineArgs())
            {
                float hour;
                if (arg.StartsWith(flag, StringComparison.OrdinalIgnoreCase)
                    && float.TryParse(arg.Substring(flag.Length), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out hour)
                    && hour >= 0f && hour < 24f)
                    return hour;
            }

            return fallback;
        }

        /// <summary>
        /// JUH-250, the player check for "she notices you" (synthetic clicks don't open the door,
        /// JUH-253). At 15:00 it opens the room, lets her settle into her routine, then seats the
        /// player on the rug the way a click on the rug does, and saves a frame every half second
        /// while she decides and (if she comes) walks over and sits. He stays seated to show there
        /// is no new roll, gets up, and sits again; each sit-down is a new moment, up to
        /// <paramref name="moments"/> of them until she has come over once. Once she has, the next
        /// sit-down is cut short while she is walking (the cancel). Last, at 23:00 he sits at her
        /// bedtime. Every step logs the chat snapshot the next turn would carry.
        /// </summary>
        IEnumerator TakeSitShots(string folder, int moments = 6)
        {
            Directory.CreateDirectory(folder);
            yield return new WaitForSecondsRealtime(5f);
            _hourOverride = 15f;
            Open();
            while (_built && !_door.IsOpen)
                yield return null;
            if (!_built)
                yield break;

            var frame = 0;
            var came = false;
            var cancelled = false;
            yield return SitFrames(folder, "0-room", 6f, () => frame++, () => false);
            for (var m = 1; m <= moments && !(came && cancelled); m++)
            {
                SitDown();
                var rolls = _notice.Rolls;
                // He walks to the rug and sits; she decides once, then follows through.
                yield return SitFrames(folder, m + "a-sit", 25f, () => frame++,
                    () => _routine.Doing == RoomActivity.SitWithYou
                        || (_notice.Choice == RoomNoticeChoice.Stays && _playerUse.Doing == RoomActivity.Sit && Time.unscaledTime - _notice.EventAt > 6f)
                        || (came && _routine.Heading == RoomActivity.SitWithYou && _herWalk.Walking));
                LogSnapshot("moment " + m + ", " + _notice.Choice);

                if (came && _routine.Heading == RoomActivity.SitWithYou)
                {
                    // The cancel: he gets up while she is on her way.
                    GetUp();
                    cancelled = true;
                    yield return SitFrames(folder, m + "b-cancel", 4f, () => frame++, () => false);
                    LogSnapshot("moment " + m + ", got up while she walked over");
                    continue;
                }

                // He stays seated: no new roll.
                yield return SitFrames(folder, m + "b-stay", 8f, () => frame++, () => false);
                Debug.Log("Her room: rolls while he stayed seated: " + (_notice.Rolls - rolls) + " (1 means one decision, no re-roll).");
                if (_routine.Doing == RoomActivity.SitWithYou)
                    came = true;
                GetUp();
                yield return SitFrames(folder, m + "c-up", 12f, () => frame++, () => false);
                LogSnapshot("moment " + m + ", after he got up");
            }

            // Bedtime: she goes to bed, and a sit-down on the rug is not a reason to come over.
            _hourOverride = 23f;
            yield return SitFrames(folder, "9a-bedtime", 20f, () => frame++,
                () => _routine.Doing == RoomActivity.Sleep && !_herWalk.Walking);
            SitDown();
            yield return SitFrames(folder, "9b-bedtime-sit", 8f, () => frame++, () => false);
            LogSnapshot("bedtime, " + _notice.Choice);

            Debug.Log("Her room: sit-down scene saved to " + folder + ".");
            _hourOverride = -1f;
            yield return new WaitForSecondsRealtime(0.5f);
            Application.Quit();
        }

        /// <summary>The scene named by <c>--room-scene=</c> (sit or invite), or empty for the lighting shots.</summary>
        static string SceneName(string[] args)
        {
            for (var i = 0; i < args.Length; i++)
            {
                if (args[i].StartsWith(SceneFlag + "=", StringComparison.OrdinalIgnoreCase))
                    return args[i].Substring(SceneFlag.Length + 1).Trim().ToLowerInvariant();
            }

            return string.Empty;
        }

        /// <summary>
        /// A recorded reply from the JUH-250 live check (cloud, she was reading on the pouf and was
        /// asked "Come sit with me?"). The model call itself is measured there; this replays its tag
        /// and spoken line through the room's own path.
        /// </summary>
        const string InviteTag = "<animation emotion=\"happy\" room=\"sit_near_you\" />";
        const string InviteLine = "Coming. So how was your day?";

        /// <summary>
        /// JUH-250 phase 3, the player check for sit_near_you. At 15:00 she reads on her pouf and he
        /// sits on the rug, again until she decides to stay (one roll each time). Then her recorded
        /// reply chooses sit_near_you: the tag is read with <see cref="RoomModelActions.FromTag"/>,
        /// handed over with <see cref="HerRoomNow.Request"/>, checked against the room and carried
        /// out, and a frame is saved every half second while she walks over. Then the same reply
        /// arrives after he got up (dropped, and the snapshot says she missed him), and once more at
        /// her bedtime (dropped). Each step logs the snapshot the next turn would carry.
        /// </summary>
        IEnumerator TakeInviteShots(string folder, int tries = 10)
        {
            Directory.CreateDirectory(folder);
            yield return new WaitForSecondsRealtime(5f);
            _hourOverride = 15f;
            Open();
            while (_built && !_door.IsOpen)
                yield return null;
            if (!_built)
                yield break;

            var frame = 0;
            RoomTile target;
            var stayed = false;
            for (var t = 1; t <= tries && !stayed; t++)
            {
                if (_routine.Request(RoomActivity.Read, _playerWalk.Tile, false, out target))
                    _herWalk.WalkTo(target);
                var until = Time.unscaledTime + 20f;
                while (_routine.Doing != RoomActivity.Read && Time.unscaledTime < until)
                    yield return null;
                SitDown();
                until = Time.unscaledTime + 15f;
                while (_notice.Choice == RoomNoticeChoice.None && Time.unscaledTime < until)
                    yield return null;
                Debug.Log("Her room: invite scene, sit-down " + t + ": she decided " + _notice.Choice + ".");
                if (_notice.Choice == RoomNoticeChoice.Stays)
                {
                    stayed = true;
                    break;
                }

                // She came anyway: let her sit, then he gets up and they try again.
                until = Time.unscaledTime + 20f;
                while (_routine.Doing != RoomActivity.SitWithYou && Time.unscaledTime < until)
                    yield return null;
                GetUp();
                until = Time.unscaledTime + 12f;
                while (_routine.Doing == RoomActivity.SitWithYou && Time.unscaledTime < until)
                    yield return null;
            }

            if (!stayed)
            {
                Debug.Log("Her room: invite scene: she came over every time; no invite to show.");
                _hourOverride = -1f;
                Application.Quit();
                yield break;
            }

            yield return SitFrames(folder, "1-stayed", 2f, () => frame++, () => false);
            LogSnapshot("she stayed; sit_near_you offered: " + RoomModelActions.Offered(true, HerRoomNow.Scene));

            // He asks her over; her reply chooses to come.
            HerRoomNow.Say(InviteLine);
            Debug.Log("Her room: invite scene: her reply chose sit_near_you, handed over: "
                + HerRoomNow.Request(RoomModelActions.FromTag(InviteTag)) + ".");
            yield return SitFrames(folder, "2-invite", 15f, () => frame++, () => _routine.Doing == RoomActivity.SitWithYou);
            LogSnapshot("after the invite");
            yield return SitFrames(folder, "3-beside", 3f, () => frame++, () => false);
            HerRoomNow.Say(null);

            // A late reply: he got up before it arrived.
            GetUp();
            var wait = Time.unscaledTime + 12f;
            while ((_routine.Doing == RoomActivity.SitWithYou || _playerWalk.Walking) && Time.unscaledTime < wait)
                yield return null;
            HerRoomNow.Request(RoomModelActions.FromTag(InviteTag));
            yield return SitFrames(folder, "4-late", 2f, () => frame++, () => false);
            LogSnapshot("a reply that chose sit_near_you arrived after he got up");

            // At bedtime: the night rule wins.
            _hourOverride = 23f;
            wait = Time.unscaledTime + 25f;
            while (!(_routine.Doing == RoomActivity.Sleep && !_herWalk.Walking) && Time.unscaledTime < wait)
                yield return null;
            SitDown();
            wait = Time.unscaledTime + 10f;
            while (_playerUse.Doing != RoomActivity.Sit && Time.unscaledTime < wait)
                yield return null;
            HerRoomNow.Request(RoomModelActions.FromTag(InviteTag));
            yield return SitFrames(folder, "5-bedtime", 3f, () => frame++, () => false);
            LogSnapshot("a reply that chose sit_near_you arrived at her bedtime");

            Debug.Log("Her room: invite scene saved to " + folder + ".");
            _hourOverride = -1f;
            yield return new WaitForSecondsRealtime(0.5f);
            Application.Quit();
        }

        /// <summary>
        /// JUH-250, the player check for sleeping together (synthetic clicks don't open the door,
        /// JUH-253). At 22:40 she goes to bed and falls asleep. He goes to the bedside and asks to
        /// sleep together: first at the profile's own affection (a QA profile below the in-love band is
        /// refused), then, as a test step logged as such, at affection 85. They settle and the view
        /// fades to the pillow-level still. He holds her hand; she drifts off; ordinary lines ("goodnight",
        /// "OK") leave her asleep and "HAPPI, WAKE UP!" wakes her with a start; she drifts off again and
        /// "Wake her gently" wakes her. He lets go and gets up. Then the room reopens the next
        /// morning (the waking-up POV, once) and again (nothing). Every step logs the chat snapshot.
        /// The chat line for the morning isn't sent: the hook has no model.
        /// </summary>
        IEnumerator TakeBedShots(string folder)
        {
            Directory.CreateDirectory(folder);
            _hookGreeting = new MorningGreeting();
            yield return new WaitForSecondsRealtime(5f);
            _hourOverride = 22.67f;
            Open();
            while (_built && !_door.IsOpen)
                yield return null;
            if (!_built)
                yield break;

            var frame = 0;
            Func<int> next = () => frame++;
            yield return SitFrames(folder, "0-bedtime", 30f, next, () => _routine.Doing == RoomActivity.Sleep && !_herWalk.Walking);

            // He goes to the bedside: "Sleep together" shows.
            UseFloorPoint(RoomLayout.V2Point(216f, 330f), false);
            yield return SitFrames(folder, "1-bedside", 10f, next, () => !_playerWalk.Walking && !_bedOfferPending);
            OnSleepTogether();
            yield return SitFrames(folder, "2-asked", 3f, next, () => false);
            LogSnapshot("asked at the profile's affection");
            if (!_bed.Busy)
            {
                if (_relationship == null)
                    _relationship = GetComponent<RelationshipKeeper>();
                Debug.Log("Her room: bed scene: TEST STEP, the hook asks again as if affection were 85 (in memory only; the profile is unchanged).");
                _hookAffection = 85f;
                _bed.SetOffer(true);
                yield return SitFrames(folder, "3-offer", 1f, next, () => false);
                OnSleepTogether();
            }

            yield return SitFrames(folder, "4-settle", 12f, next, () => _bed.InBed);
            yield return SitFrames(folder, "5-pillow", 2f, next, () => false);
            LogSnapshot("settled, awake");
            ClickBed("Hold her hand");
            yield return SitFrames(folder, "6-hand", 2f, next, () => false);
            yield return SitFrames(folder, "7-drift", 90f, next, () => _bed.Scene.Asleep);
            LogSnapshot("asleep, holding hands");

            foreach (var line in new[] { "goodnight", "OK" })
            {
                HerRoomNow.Hear(line);
                Debug.Log("Her room: bed scene: he typed \"" + line + "\": asleep " + _bed.Scene.Asleep + ".");
            }

            HerRoomNow.Hear("HAPPI, WAKE UP!");
            Debug.Log("Her room: bed scene: he typed \"HAPPI, WAKE UP!\": asleep " + _bed.Scene.Asleep + ".");
            yield return SitFrames(folder, "8-shout", 2f, next, () => false);
            LogSnapshot("woken by a shout");
            yield return SitFrames(folder, "9-drift-again", 90f, next, () => _bed.Scene.Asleep);
            ClickBed("Wake her gently");
            yield return SitFrames(folder, "10-gently", 2f, next, () => false);
            LogSnapshot("woken gently");
            ClickBed("Let go");
            ClickBed("Get up");
            yield return SitFrames(folder, "11-up", 3f, next, () => false);
            LogSnapshot("he got up");

            // The next morning: reopen the room twice.
            for (var open = 1; open <= 2; open++)
            {
                Close();
                while (!_door.IsClosed)
                    yield return null;
                yield return new WaitForSecondsRealtime(0.5f);
                _hourOverride = 24f + 8f + open * 0.25f;
                _holdFigures = true;
                Open();
                _holdFigures = false;
                TryMorning(false);
                while (!_door.IsOpen)
                    yield return null;
                yield return SitFrames(folder, "12-morning-" + open, 3f, next, () => false);
                LogSnapshot("the next morning, open " + open + ": the morning view is " + (_bed.InBed ? "shown" : "not shown"));
                _bed.GetUp();
            }

            Debug.Log("Her room: bed scene saved to " + folder + ".");
            _hourOverride = -1f;
            yield return new WaitForSecondsRealtime(0.5f);
            Application.Quit();
        }

        /// <summary>
        /// JUH-250 phase 4, the player check for placing by hand. Run it with <c>--data-folder</c>.
        /// Synthetic clicks can't reach the room (JUH-253), so the hook moves a synthetic pointer through the
        /// same placing path (<see cref="TickPlacing"/> hover, <see cref="RoomPlacing.Click"/>, cancel).
        /// It opens the catalogue and presses Place in room: the spots glow and the cursor is the plant. The
        /// pointer glides to the bench (the spot glows brighter, the preview snaps in) and clicks: placed.
        /// Then Move, glide toward the desk, Esc: back to the catalogue. Then Move again, the desk, click.
        /// </summary>
        IEnumerator TakePlaceShots(string folder)
        {
            Directory.CreateDirectory(folder);
            yield return new WaitForSecondsRealtime(5f);
            _hourOverride = SceneHour(15f);
            _quietGifts = true;
            Open();
            while (_built && !_door.IsOpen)
                yield return null;
            if (!_built)
                yield break;

            var frame = 0;
            Func<int> next = () => frame++;
            yield return SitFrames(folder, "0-room", 1f, next, () => false);
            _gifts.SetPanel(true);
            _gifts.Select(SceneGift());
            yield return SitFrames(folder, "1-catalogue", 1f, next, () => false);

            ClickBed("+  Place in room");
            _hookPointing = true;
            _hookPointer = new Vector2(0.42f, 0.62f);
            yield return Glide(folder, next, "2-placing", _hookPointer, 6);
            yield return Glide(folder, next, "3-to-bench", TargetCentre("bench"), 10);
            yield return SitFrames(folder, "4-hover-bench", 1f, next, () => false);
            if (_placing.Click(_hookPointer) == PlacingResult.Placed)
                FinishPlacing();
            yield return SitFrames(folder, "5-placed-bench", 1.5f, next, () => false);
            LogSnapshot("placed on the bench by hand");

            _hookPointing = false;
            _gifts.SetPanel(true);
            _gifts.Select(SceneGift());
            ClickBed("Move");
            _hookPointing = true;
            yield return Glide(folder, next, "6-toward-desk", TargetCentre("desk"), 10);
            CancelPlacing();
            _hookPointing = false;
            yield return SitFrames(folder, "7-esc-catalogue", 1.5f, next, () => false);

            ClickBed("Move");
            _hookPointing = true;
            yield return Glide(folder, next, "8-to-desk", TargetCentre("desk"), 8);
            yield return SitFrames(folder, "9-hover-desk", 1f, next, () => false);
            if (_placing.Click(_hookPointer) == PlacingResult.Placed)
                FinishPlacing();
            _hookPointing = false;
            yield return SitFrames(folder, "10-placed-desk", 1.5f, next, () => false);
            LogSnapshot("moved to the desk by hand");

            Debug.Log("Her room: placing scene saved to " + folder + ".");
            _hourOverride = -1f;
            yield return new WaitForSecondsRealtime(0.5f);
            Application.Quit();
        }

        /// <summary>The test hook's pointer glides to a room point, a frame saved at each step.</summary>
        IEnumerator Glide(string folder, Func<int> next, string step, Vector2 to, int steps)
        {
            var from = _hookPointer;
            for (var i = 1; i <= steps; i++)
            {
                _hookPointer = Vector2.Lerp(from, to, i / (float)steps);
                yield return new WaitForSecondsRealtime(0.12f);
                yield return new WaitForEndOfFrame();
                SaveShot(Path.Combine(folder, "sit-" + next().ToString("000") + "-" + step + ".png"));
            }
        }

        Vector2 TargetCentre(string id)
        {
            for (var i = 0; i < _placing.Count; i++)
            {
                if (_placing[i].Id == id)
                    return _placing[i].Draw.center;
            }

            return _hookPointer;
        }

        /// <summary>
        /// JUH-250 phase 5, the player check that she remembers her room in ordinary chat. Run it with
        /// <c>--data-folder</c> and synthetic settings only. At 15:00 it places the plant (or the
        /// <c>--room-gift</c>) on the bench by the placing path (her chat line goes to the model), waits for
        /// her reply, and closes the room.
        /// <list type="bullet">
        /// <item>Public (default): the transcript is cleared, as in a later conversation, so only her memory can
        /// tell her; then "Do you remember the plant I gave you?" (the gift's own name: "the flowers").</item>
        /// <item><c>--room-private</c>: the plant is given in private mode; then private mode goes off and the
        /// same question is asked in public. The public request must carry the private-chapter sentence and
        /// not the memory.</item>
        /// </list>
        /// The transcript is saved to the shots folder (synthetic QA data), never to Player.log.
        /// </summary>
        IEnumerator TakeMemoryShots(string folder)
        {
            Directory.CreateDirectory(folder);
            var privately = Array.IndexOf(Environment.GetCommandLineArgs(), "--room-private") >= 0;
            yield return new WaitForSecondsRealtime(5f);
            _hourOverride = 15f;
            var chat = GetComponent<ChatPanel>();
            if (chat == null)
                chat = FindFirstObjectByType<ChatPanel>();
            if (chat == null || _settingsPanel == null || _settingsPanel.CurrentSettings == null)
            {
                Debug.LogWarning("Her room: memory scene: no chat or settings.");
                Application.Quit();
                yield break;
            }

            _settingsPanel.CurrentSettings.PrivateMode = privately;
            Debug.Log("Her room: memory scene: private mode " + privately + ".");
            Open();
            while (_built && !_door.IsOpen)
                yield return null;
            if (!_built)
                yield break;

            var frame = 0;
            Func<int> next = () => frame++;
            yield return SitFrames(folder, "0-room", 1f, next, () => false);
            _gifts.SetPanel(true);
            _gifts.Select(SceneGift());
            ClickBed("+  Place in room");
            _hookPointing = true;
            _hookPointer = TargetCentre("bench");
            yield return null;
            yield return null;
            if (_placing.Click(_hookPointer) == PlacingResult.Placed)
                FinishPlacing();
            _hookPointing = false;
            yield return SitFrames(folder, "1-given", 1f, next, () => false);
            yield return WaitForChat(chat, 180f);
            Close();
            while (!_door.IsClosed)
                yield return null;

            if (privately)
            {
                _settingsPanel.CurrentSettings.PrivateMode = false;
                Debug.Log("Her room: memory scene: private mode off; asking in public.");
            }
            else
            {
                // Her reaction to the gift itself, kept before the transcript is cleared.
                File.WriteAllText(Path.Combine(folder, "transcript-given.json"), chat.ExportTranscript());
                chat.ClearTranscript();
                Debug.Log("Her room: memory scene: transcript cleared, as in a later conversation.");
            }

            yield return new WaitForSecondsRealtime(1f);
            // The gift the scene gave, in its catalogue words: "the plant", or (--room-gift=gift_bouquet) "the flowers".
            chat.SubmitUserText("Do you remember " + GiftKinds.Name(_catalog != null ? _catalog.Find(SceneGift()) : null) + " I gave you?");
            yield return new WaitForSecondsRealtime(0.5f);
            yield return WaitForChat(chat, 180f);
            File.WriteAllText(Path.Combine(folder, "transcript.json"), chat.ExportTranscript());
            var store = MemoryRuntime.Store;
            var dump = new System.Text.StringBuilder();
            if (store != null)
            {
                foreach (var entry in store.Entries)
                {
                    if (entry != null && entry.origin == MemoryOrigins.Room)
                        dump.Append(entry.id).Append(" private=").Append(entry.isPrivate).Append(" times=").Append(entry.times).Append(" | ").Append(entry.text).Append('\n');
                }
            }

            File.WriteAllText(Path.Combine(folder, "room-memories.txt"), dump.ToString());
            Debug.Log("Her room: memory scene saved to " + folder + ".");
            _hourOverride = -1f;
            yield return new WaitForSecondsRealtime(0.5f);
            Application.Quit();
        }

        static IEnumerator WaitForChat(ChatPanel chat, float seconds)
        {
            var until = Time.unscaledTime + seconds;
            yield return new WaitForSecondsRealtime(0.5f);
            while (chat.TranscriptBusy && Time.unscaledTime < until)
                yield return null;
        }

        /// <summary>The test hook presses one of the bed buttons by its label, the way a click does.</summary>
        void ClickBed(string label)
        {
            foreach (var button in _frame.GetComponentsInChildren<Button>(false))
            {
                var text = button.GetComponentInChildren<TMP_Text>();
                if (text != null && text.text == label)
                {
                    button.onClick.Invoke();
                    Debug.Log("Her room: bed scene: pressed \"" + label + "\".");
                    return;
                }
            }

            Debug.LogWarning("Her room: bed scene: no visible \"" + label + "\" button.");
        }

        void SitDown()
        {
            RoomSlot slot;
            if (!_slots.TryGet(RoomActivity.Sit, out slot))
                return;
            _playerUse.Plan(RoomActivity.Sit);
            _playerWalk.WalkTo(slot.Stand);
            Debug.Log("Her room: scene: he walks to the rug to sit.");
        }

        void GetUp()
        {
            _playerUse.Cancel();
            _playerWalk.WalkTo(FreeNear(new RoomTile(6, 6)));
            Debug.Log("Her room: scene: he gets up.");
        }

        void LogSnapshot(string when)
        {
            var text = RoomSnapshot.Text(HerRoomNow.Scene, Time.unscaledTime);
            Debug.Log("Her room: snapshot (" + when + ", " + RoomSnapshot.Words(text) + " words): " + text);
        }

        /// <summary>Saves a frame every half second for up to <paramref name="seconds"/>, or until <paramref name="done"/>.</summary>
        IEnumerator SitFrames(string folder, string step, float seconds, Func<int> next, Func<bool> done)
        {
            var end = Time.unscaledTime + seconds;
            while (Time.unscaledTime < end && _built && _door.IsOpen)
            {
                yield return new WaitForEndOfFrame();
                SaveShot(Path.Combine(folder, "sit-" + next().ToString("000") + "-" + step + ".png"));
                if (done())
                {
                    // One more frame after it happened, so the result shows.
                    yield return new WaitForSecondsRealtime(0.6f);
                    yield return new WaitForEndOfFrame();
                    SaveShot(Path.Combine(folder, "sit-" + next().ToString("000") + "-" + step + ".png"));
                    yield break;
                }

                yield return new WaitForSecondsRealtime(0.5f);
            }
        }

        RoomTile FreeNear(RoomTile wanted)
        {
            for (var r = 0; r < 6; r++)
            {
                for (var dy = -r; dy <= r; dy++)
                {
                    for (var dx = -r; dx <= r; dx++)
                    {
                        var tile = new RoomTile(wanted.X + dx, wanted.Y + dy);
                        if (_layout.IsFree(tile))
                            return tile;
                    }
                }
            }

            return _layout.HerEntry;
        }

        void SaveShot(string path)
        {
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            var x = Mathf.Clamp(Mathf.RoundToInt(_frameRect.x), 0, shot.width - 1);
            var y = Mathf.Clamp(Mathf.RoundToInt(Screen.height - _frameRect.yMax), 0, shot.height - 1);
            var w = Mathf.Clamp(Mathf.RoundToInt(_frameRect.width), 1, shot.width - x);
            var h = Mathf.Clamp(Mathf.RoundToInt(_frameRect.height), 1, shot.height - y);
            var crop = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var pixels = shot.GetPixels(x, y, w, h);
            for (var i = 0; i < pixels.Length; i++)
                pixels[i].a = 1f;
            crop.SetPixels(pixels);
            crop.Apply(false);
            File.WriteAllBytes(path, crop.EncodeToPNG());
            Destroy(crop);
            Destroy(shot);
            Debug.Log("Her room: saved " + path);
        }
    }
}

