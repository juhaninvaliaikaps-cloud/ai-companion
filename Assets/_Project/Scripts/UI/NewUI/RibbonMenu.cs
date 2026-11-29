using System;
using AICompanion.Core;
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
    /// <summary>Opt-in Ribbon menu. Uses the same presenters as the existing Happi views.</summary>
    sealed class RibbonMenu : MonoBehaviour, IOverlayKeepAwake, IOverlayDecoration
    {
        public const string LaunchArgument = "--ribbon-ui";
        public static bool Enabled { get; } = Array.IndexOf(Environment.GetCommandLineArgs(), LaunchArgument) >= 0;
        internal static readonly Color Ink = new Color32(16, 19, 24, 255);
        internal static readonly Color Cyan = new Color32(38, 230, 255, 255);
        static readonly Color Yellow = new Color32(255, 202, 34, 255);
        const float HoverGrace = 0.22f;
        const float PaperRevealSeconds = 0.21f;
        const float TriggerSize = 32f;
        const float HeadControlGap = 5f;
        const float MainWidth = 186f;
        const float MainRowHeight = 38f;
        const float MainRowPitch = 41f;
        const float CloseGap = 9f;
        const int CloseRow = 5;
        const float FlyoutRowHeight = 33f;
        const float FlyoutRowPitch = 37f;
        const float FlyoutMinWidth = 158f;

        internal static int PreferredSideRoom(float scale)
        {
            return Mathf.CeilToInt((RibbonMenuPlacement.PreferredFlyoutWidth + MainWidth * 0.5f + 36f) * scale);
        }

        Canvas _canvas;
        HeadLocator _head;
        OverlayWindow _window;
        IScreenCursor _cursor;
        ChatPanel _chat;
        SettingsPanel _settings;
        HappiSettingsView _settingsView;
        HappiChatView _chatView;
        HappiWheelHost _wheel;
        HappiButton _trigger;
        HappiButton _showChat;
        RibbonGlyph _menuGlyph;
        RibbonGlyph _chatGlyph;
        RibbonGlyph _doorGlyph;
        RibbonGlyph _moodGlyph;
        RectTransform _moodBadge;
        Rect _moodBounds;
        CompanionMoodKeeper _moodKeeper;
        RectTransform _roomPreview;
        RectTransform _controlHint;
        TextMeshProUGUI _controlHintText;
        HerRoomView _room;
        RibbonClickAccent _clickAccent;
        Action _pendingSelection;
        float _selectionReadyAt;
        HappiButton[] _rows;
        RibbonGlyph[] _rowIcons;
        readonly Rect[] _rowBounds = new Rect[6];
        readonly Rect[] _destinationBounds = new Rect[AiPages.Length];
        RibbonGlyph _profileArrow;
        RibbonGlyph _aiArrow;
        RibbonGlyph _settingsArrow;
        RectTransform _menu;
        RectTransform _flyout;
        Image _paper;
        RibbonShape _paperShape;
        RibbonScrollArt _painting;
        RibbonScrollFinish _scrollFinish;
        RawImage _scrollRoll;
        float _flyoutShownAt;
        Texture2D _screenArt;
        Texture2D _profileArt;
        Texture2D _aiArt;
        Texture2D _settingsArt;
        HappiButton[] _destinations;
        // Flyouts sit next to the main row with the same index.
        enum Flyout { None = -1, Look = 1, Profile = 2, Ai = 3, Settings = 4 }
        Flyout _activeFlyout = Flyout.None;

        static readonly ProfilePanel.Tab[] ProfileTabs =
        {
            ProfilePanel.Tab.Feelings, ProfilePanel.Tab.Personality,
            ProfilePanel.Tab.World, ProfilePanel.Tab.Memories
        };
        static readonly string[] ProfileLabels = { "Feelings", "Personality", "Her world", "Memories" };
        static readonly SettingsPage[] AiPages =
        {
            SettingsPage.AiChat, SettingsPage.AiPrivate, SettingsPage.VoiceEngine,
            SettingsPage.VoiceListening, SettingsPage.SensesScreen, SettingsPage.AiPisara
        };
        static readonly string[] AiLabels =
        {
            "Chat model", "Private model", "Voice engine", "Listening", "Vision", "Pisara"
        };
        static readonly string[] SettingsLabels = { "All settings", "Chat layout", "Window" };
        static readonly SettingsPage?[] SettingsPages = { null, SettingsPage.ChatText, SettingsPage.LookWindow };

        Rect _triggerBounds;
        Rect _roomBounds;
        Rect _showChatBounds;
        Rect _menuBounds;
        Rect _visiblePaperBounds;
        Rect _openPaperBounds;
        bool _flyoutOpensRight;
        Vector2 _flyoutPointerOrigin;
        float _flyoutPointerAt;
        float _closeAt;
        bool _closedOverTrigger;
        bool _closeHighlighted;
        bool _leftWasHeld;
        int _hoveredDestination = -1;
        RibbonAudio _audio;
        RectTransform _soundedRow;
        RibbonFlyoutPress _destinationPress;
        RibbonFlyoutPress _showChatPress;
        readonly RibbonKeyboard _keyboard = new RibbonKeyboard();
        Vector2 _keyboardPointer;
        RectTransform _keyboardMark;

        public bool KeepFrameRateActive => _menu != null && _menu.gameObject.activeInHierarchy;

        public bool ContainsDecoration(Vector2 unityScreen)
        {
            var point = new Vector2(unityScreen.x, Screen.height - unityScreen.y);
            return (_flyout != null && _flyout.gameObject.activeInHierarchy && _visiblePaperBounds.Contains(point))
                || (_moodBadge != null && _moodBadge.gameObject.activeInHierarchy && _moodBounds.Contains(point));
        }

        public void Attach(ChatPanel chat, SettingsPanel settings)
        {
            _audio = GetComponent<RibbonAudio>();
            _chat = chat;
            _settings = settings;
            _settingsView = GetComponent<HappiSettingsView>();
            _chatView = GetComponent<HappiChatView>();
            _wheel = GetComponent<HappiWheelHost>();
            _room = GetComponent<HerRoomView>();
            _head = new HeadLocator(gameObject);
            _window = GetComponent<OverlayWindow>();
            _cursor = GetComponent<IScreenCursor>();
            _moodKeeper = GetComponent<CompanionMoodKeeper>();
            if (_moodKeeper != null)
                _moodKeeper.SuppressDesktopReadout = true;
            var root = HappiUiKit.CreateCanvas(transform, "HappiRibbon", 65, out _canvas).transform;
            _clickAccent = RibbonClickAccent.Create(root);
            _trigger = HeadButton(root, "Ribbon menu", RibbonGlyph.Mark.Menu, out _menuGlyph);
            _trigger.Button.onClick.AddListener(() =>
            {
                if (!_keyboard.Active)
                    OpenWithKeyboard();
            });
            _keyboardMark = HappiUiKit.Panel(root, "Ribbon keyboard focus", Cyan, false).rectTransform;
            var room = HappiUiKit.Panel(root, "Her Room preview", new Color32(16, 19, 24, 110), true);
            _roomPreview = room.rectTransform;
            RibbonShape.Apply(room, RibbonShape.Kind.HeadControl);
            RibbonChatFrameEdge.Add(_roomPreview, RibbonShape.Kind.HeadControl);
            _doorGlyph = RibbonGlyph.Add(_roomPreview, "Door glyph", RibbonGlyph.Mark.Door, HappiTheme.Current.Text);
            HappiUiKit.Stretch(_doorGlyph.rectTransform, 6f, 6f, 6f, 6f);
            _showChat = HeadButton(root, "Show Chat", RibbonGlyph.Mark.Chat, out _chatGlyph);
            _showChat.Button.onClick.AddListener(ShowChat);
            _showChat.SetVisible(false);
            var hint = HappiUiKit.Panel(root, "Ribbon shortcut hint", Ink, false);
            _controlHint = hint.rectTransform;
            RibbonShape.Apply(hint, false);
            _controlHintText = HappiUiKit.Text(_controlHint, "Label", "Her Room", 13f,
                HappiTheme.Current.Text, TextAlignmentOptions.Center, false);
            HappiUiKit.Stretch(_controlHintText.rectTransform, 4f, 0f, 4f, 0f);
            _controlHint.gameObject.SetActive(false);
            var mood = HappiUiKit.Panel(root, "Mood indicator", new Color32(16, 19, 24, 100), false);
            _moodBadge = mood.rectTransform;
            RibbonShape.Apply(mood, false);
            _moodGlyph = RibbonGlyph.Add(_moodBadge, "Current mood", RibbonGlyph.Mark.MoodContent, Cyan);
            _moodGlyph.raycastTarget = false;
            HappiUiKit.Stretch(_moodGlyph.rectTransform, 4f, 4f, 4f, 4f);
            _moodBadge.gameObject.SetActive(false);
            _menu = HappiUiKit.Rect(root, "Ribbon tabs");
            _rows = new[]
            {
                Button(_menu, "Mute", () => _chat.Presenter.ToggleMute()),
                Button(_menu, "Look now", () => _settings.ScreenLook.LookNow()),
                Button(_menu, "Profile", () => OpenProfile(ProfilePanel.Tab.Feelings)),
                Button(_menu, "AI", () => ShowFlyout(Flyout.Ai)),
                Button(_menu, "Settings", () => OpenSettings(null)),
                Button(_menu, "Close", Close)
            };

            _rowIcons = new[]
            {
                AddRowGlyph(_rows[0], RibbonGlyph.Mark.Voice),
                AddRowGlyph(_rows[1], RibbonGlyph.Mark.Screen),
                AddRowGlyph(_rows[2], RibbonGlyph.Mark.Profile),
                AddRowGlyph(_rows[3], RibbonGlyph.Mark.Model),
                AddRowGlyph(_rows[4], RibbonGlyph.Mark.Settings),
                AddRowGlyph(_rows[5], RibbonGlyph.Mark.Close)
            };
            _profileArrow = AddRowGlyph(_rows[2], RibbonGlyph.Mark.Chevron);
            _aiArrow = AddRowGlyph(_rows[3], RibbonGlyph.Mark.Chevron);
            _settingsArrow = AddRowGlyph(_rows[4], RibbonGlyph.Mark.Chevron);

            foreach (var row in _rows)
            {
                row.Label.alignment = TextAlignmentOptions.MidlineLeft;
                row.Label.overflowMode = TextOverflowModes.Ellipsis;
                var accent = HappiUiKit.Panel(row.Rect, "Mint edge", new Color32(114, 238, 207, 255), false);
                HappiUiKit.Stretch(accent.rectTransform, 0f, 0f, 0f, 0f);
                accent.transform.SetAsFirstSibling();
                RibbonShape.Apply(accent, RibbonShape.Kind.MenuStripe);
            }

            _screenArt = Resources.Load<Texture2D>("RibbonArt/Happi-Screen");
            _profileArt = Resources.Load<Texture2D>("RibbonArt/Profile");
            _aiArt = Resources.Load<Texture2D>("RibbonArt/AI");
            _settingsArt = Resources.Load<Texture2D>("RibbonArt/Settings");
            _flyout = HappiUiKit.Rect(root, "Illustrated flyout");
            _paper = HappiUiKit.Panel(_flyout, "Yellow paper", Yellow, false);
            _paperShape = RibbonShape.Apply(_paper, RibbonShape.Kind.ScrollPaper);
            _paper.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            _painting = HappiUiKit.Rect(_paper.transform, "Painting").gameObject.AddComponent<RibbonScrollArt>();
            _painting.raycastTarget = false;
            _scrollFinish = HappiUiKit.Rect(_paper.transform, "Scroll shadow and brush finish").gameObject.AddComponent<RibbonScrollFinish>();
            _scrollFinish.raycastTarget = false;
            HappiUiKit.Stretch(_scrollFinish.rectTransform, 0f, 0f, 0f, 0f);
            _scrollRoll = HappiUiKit.Rect(_flyout, "Illustrated scroll roll").gameObject.AddComponent<RawImage>();
            _scrollRoll.texture = Resources.Load<Texture2D>("RibbonArt/ScrollRoll");
            _scrollRoll.enabled = _scrollRoll.texture != null;
            _scrollRoll.raycastTarget = false;

            _destinations = new HappiButton[AiPages.Length];
            for (var i = 0; i < _destinations.Length; i++)
            {
                var index = i;
                var destination = Button(_flyout, string.Empty, () => OpenDestination(index));
                destination.Button.transition = Selectable.Transition.None;
                destination.Button.GetComponent<HappiHoverText>().enabled = false;
                destination.Image.canvasRenderer.SetColor(Ink);
                destination.Label.alignment = TextAlignmentOptions.MidlineLeft;
                destination.Label.overflowMode = TextOverflowModes.Ellipsis;
                destination.Label.enableAutoSizing = true;
                _destinations[i] = destination;
            }
            _controlHint.SetAsLastSibling();
            Close();
            _window?.RefreshClickTargets();
        }

        HappiButton Button(Transform parent, string label, Action action)
        {
            var button = HappiUiKit.Button(parent, label, label, 15f, null);
            if (action != null)
            {
                button.Button.onClick.AddListener(() =>
                {
                    if (_pendingSelection != null)
                        return;
                    _clickAccent.Play(button);
                    _audio?.Activate();
                    _pendingSelection = action;
                    _selectionReadyAt = Time.unscaledTime + RibbonClickAccent.ReadableSeconds;
                });
            }
            RibbonShape.Apply(button.Image, RibbonShape.Kind.MenuTab);
            var colors = button.Button.colors;
            colors.normalColor = Ink;
            colors.highlightedColor = Cyan;
            colors.pressedColor = Yellow;
            colors.selectedColor = Ink;
            button.Button.colors = colors;
            var hover = button.Button.GetComponent<HappiHoverText>();
            hover.Hover = Ink;
            return button;
        }

        static HappiButton HeadButton(Transform parent, string label, RibbonGlyph.Mark mark, out RibbonGlyph glyph)
        {
            var button = HappiUiKit.Button(parent, label, label, 13f, null);
            button.Label.gameObject.SetActive(false);
            RibbonShape.Apply(button.Image, RibbonShape.Kind.HeadControl);
            RibbonChatFrameEdge.Add(button.Rect, RibbonShape.Kind.HeadControl);
            glyph = RibbonGlyph.Add(button.Rect, label + " glyph", mark, HappiTheme.Current.Text);
            HappiUiKit.Stretch(glyph.rectTransform, 6f, 6f, 6f, 6f);
            var colors = button.Button.colors;
            colors.normalColor = new Color32(16, 19, 24, 110);
            colors.highlightedColor = Cyan;
            colors.pressedColor = Yellow;
            colors.selectedColor = colors.normalColor;
            button.Button.colors = colors;
            return button;
        }

        void ShowChat()
        {
            if (_chat.ChatVisible)
                return;
            Close();
            _audio?.Activate();
            _chat.ShowChat(true);
            _showChat.SetVisible(false);
            _controlHint.gameObject.SetActive(false);
            _showChatPress.Clear();
        }

        static RibbonGlyph AddRowGlyph(HappiButton row, RibbonGlyph.Mark mark)
        {
            var glyph = RibbonGlyph.Add(row.Rect, mark.ToString(), mark, row.Label.color);
            glyph.Label = row.Label;
            return glyph;
        }

        void OpenProfile(ProfilePanel.Tab tab)
        {
            Close();
            if (_wheel != null)
                _wheel.OpenProfileFromRibbon(tab);
        }

        void OpenDestination(int index)
        {
            if (index < 0 || index >= LabelsFor(_activeFlyout).Length)
                return;

            switch (_activeFlyout)
            {
                case Flyout.Profile: OpenProfile(ProfileTabs[index]); break;
                case Flyout.Ai: OpenSettings(AiPages[index]); break;
                case Flyout.Settings: OpenSettings(SettingsPages[index]); break;
            }
        }

        void OpenSettings(SettingsPage? page)
        {
            Close();
            if (!page.HasValue || _settingsView == null || !_settingsView.TryOpenPage(page.Value))
                _settings.Open();
        }

        static Flyout FlyoutAtRow(int row) =>
            row >= (int)Flyout.Look && row <= (int)Flyout.Settings ? (Flyout)row : Flyout.None;

        static string[] LabelsFor(Flyout flyout) => flyout switch
        {
            Flyout.Profile => ProfileLabels,
            Flyout.Ai => AiLabels,
            Flyout.Settings => SettingsLabels,
            _ => Array.Empty<string>()
        };

        void ShowFlyout(Flyout flyout)
        {
            if (_activeFlyout == flyout)
                return;
            ClearDestinationPointer();
            SetParentTabHighlight(_activeFlyout, false);
            _activeFlyout = flyout;
            _flyoutPointerAt = float.NegativeInfinity;
            SetParentTabHighlight(flyout, true);
            _flyoutShownAt = Time.unscaledTime;
            var labels = LabelsFor(flyout);
            _painting.texture = flyout switch
            {
                Flyout.Look => _screenArt,
                Flyout.Profile => _profileArt,
                Flyout.Ai => _aiArt,
                Flyout.Settings => _settingsArt,
                _ => null
            };
            _painting.enabled = _painting.texture != null;
            for (var i = 0; i < _destinations.Length; i++)
            {
                var visible = i < labels.Length;
                _destinations[i].Button.gameObject.SetActive(visible);
                if (visible)
                {
                    _destinations[i].Label.text = labels[i];
                    _destinations[i].Image.CrossFadeColor(Ink, 0f, true, true);
                }
            }
            _flyout.gameObject.SetActive(true);
        }

        void SetParentTabHighlight(Flyout flyout, bool active)
        {
            if (flyout == Flyout.None)
                return;

            SetRowHighlight((int)flyout, active);
        }

        void HighlightClose(bool highlighted)
        {
            if (_closeHighlighted == highlighted)
                return;
            _closeHighlighted = highlighted;
            SetRowHighlight(CloseRow, highlighted);
        }

        void SetRowHighlight(int row, bool active)
        {
            var parent = _rows[row];
            var colors = parent.Button.colors;
            colors.normalColor = active ? Cyan : Ink;
            colors.selectedColor = colors.normalColor;
            parent.Button.colors = colors;
            parent.Button.GetComponent<HappiHoverText>().HoldHoverColor = active;
        }

        void HideFlyout()
        {
            ClearDestinationPointer();
            SetParentTabHighlight(_activeFlyout, false);
            _activeFlyout = Flyout.None;
            _flyout.gameObject.SetActive(false);
        }

        void Close()
        {
            _soundedRow = null;
            _pendingSelection = null;
            _clickAccent.Stop();
            EndKeyboard();
            HighlightClose(false);
            _closedOverTrigger = true;
            _menu.gameObject.SetActive(false);
            HideFlyout();
        }

        void OpenWithKeyboard(int row = 0)
        {
            GetComponent<ITypingFocus>()?.FocusForTyping();
            EventSystem.current?.SetSelectedGameObject(null);
            ClearDestinationPointer();
            _keyboard.Open(row);
            _keyboardPointer = ReadPointer();
            _closedOverTrigger = false;
            _menu.gameObject.SetActive(true);
            _closeAt = Time.unscaledTime + HoverGrace;
            HideFlyout();
            ShowKeyboardMark();
        }

        void EndKeyboard()
        {
            _keyboard.Close();
            _keyboardMark.gameObject.SetActive(false);
        }

        Vector2 ReadPointer()
        {
            var pointer = (Vector2)Input.mousePosition;
            if (_cursor != null && _cursor.TryGetUnityScreenCursor(out var x, out var y))
                pointer = new Vector2(x, y);
            return new Vector2(pointer.x, Screen.height - pointer.y);
        }

        void UpdateKeyboard(Rect area, float scale)
        {
            var parentRow = _keyboard.Row;
            var inFlyout = _keyboard.Destination >= 0;
            var openRight = RibbonMenuPlacement.OpensRight(area, _menuBounds, RibbonMenuPlacement.PreferredFlyoutWidth * scale);
            var enterSide = openRight ? KeyCode.RightArrow : KeyCode.LeftArrow;
            var backSide = openRight ? KeyCode.LeftArrow : KeyCode.RightArrow;
            var confirm = Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);

            if (Input.GetKeyDown(KeyCode.Escape) || (inFlyout && Input.GetKeyDown(backSide)))
            {
                if (inFlyout)
                {
                    _keyboard.LeaveFlyout();
                    HideFlyout();
                    ShowKeyboardMark();
                }
                else
                    Close();
                return;
            }

            var direction = Input.GetKeyDown(KeyCode.UpArrow) ? -1 : Input.GetKeyDown(KeyCode.DownArrow) ? 1 : 0;
            var destinationCount = LabelsFor(_activeFlyout).Length;
            var parentFlyout = FlyoutAtRow(parentRow);
            if (direction != 0)
            {
                _keyboardPointer = ReadPointer();
                _keyboard.Move(direction, _rows.Length, destinationCount, _rows[1].Button.interactable);
            }
            else if (!inFlyout && LabelsFor(parentFlyout).Length > 0 && (confirm || Input.GetKeyDown(enterSide)))
            {
                ShowFlyout(parentFlyout);
                _keyboard.EnterFlyout();
                PlaceFlyout(area, scale);
            }
            else if (confirm)
            {
                var choice = inFlyout ? _destinations[_keyboard.Destination] : _rows[parentRow];
                if (choice.Button.IsInteractable())
                    choice.Button.onClick.Invoke();
            }

            if (_keyboard.Destination < 0 && (Flyout)_keyboard.Row == Flyout.Look)
            {
                ShowFlyout(Flyout.Look);
                PlaceFlyout(area, scale);
            }
            else if (_activeFlyout == Flyout.Look)
                HideFlyout();
            ShowKeyboardMark();
        }

        void ShowKeyboardMark()
        {
            if (!_keyboard.Active)
                return;
            HighlightClose(_keyboard.Row == CloseRow);
            var row = _keyboard.Destination >= 0 ? _destinations[_keyboard.Destination] : _rows[_keyboard.Row];
            SoundRow(row.Button.IsInteractable() ? row.Rect : null);
            if (_keyboardMark.parent != row.Rect)
            {
                _keyboardMark.SetParent(row.Rect, false);
                _keyboardMark.anchorMin = new Vector2(0.08f, 0f);
                _keyboardMark.anchorMax = new Vector2(0.92f, 0f);
                _keyboardMark.offsetMin = new Vector2(0f, 2f);
                _keyboardMark.offsetMax = new Vector2(0f, 5f);
            }
            _keyboardMark.gameObject.SetActive(true);
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused && _keyboard.Active && _canvas != null)
                Close();
        }

        void Update()
        {
            if (_canvas == null)
                return;
            var chrome = _window != null ? _window.Chrome : null;
            var nativePointer = chrome != null && chrome.IsSupported;
            var left = nativePointer ? chrome.IsLeftButtonHeld() : Input.GetMouseButton(0);
            var leftDown = left && !_leftWasHeld;
            var leftUp = !left && _leftWasHeld;
            _leftWasHeld = left;
            if ((_window != null && !_window.IsCompanionVisible) || !_head.TryGet(Time.unscaledDeltaTime, out var head))
            {
                Close();
                _trigger.Button.gameObject.SetActive(false);
                _roomPreview.gameObject.SetActive(false);
                _showChat.SetVisible(false);
                _showChatPress.Clear();
                _controlHint.gameObject.SetActive(false);
                _moodBadge.gameObject.SetActive(false);
                return;
            }

            HappiUiKit.FollowCamera(_canvas, 0.42f);
            _trigger.Button.gameObject.SetActive(true);
            _roomPreview.gameObject.SetActive(true);
            var chatHidden = !_chat.ChatVisible;
            var visible = OverlayVisibleArea.Get(_window);
            var area = new Rect(visible.xMin, Screen.height - visible.yMax, visible.width, visible.height);
            var mainHeight = (_rows.Length - 1) * MainRowPitch + MainRowHeight + CloseGap;
            var scale = RibbonMenuPlacement.FitScale(area.size, new Vector2(MainWidth + FlyoutMinWidth, mainHeight + TriggerSize),
                HappiTheme.Current.UiScale(Screen.dpi));
            Place(head, area, mainHeight, scale);
            _showChat.SetVisible(chatHidden && _showChatBounds.width > 0f);
            var pointer = ReadPointer();
            UpdateMoodBadge(_moodBounds.Contains(pointer));

            // Keep the selected row and its flyout on screen until the stamp has registered.
            if (_pendingSelection != null)
            {
                if (_activeFlyout != Flyout.None)
                    PlaceFlyout(area, scale);
                if (Time.unscaledTime < _selectionReadyAt)
                    return;

                var selected = _pendingSelection;
                _pendingSelection = null;
                selected();
                return;
            }
            var overTrigger = _triggerBounds.Contains(pointer);
            var overRoom = _roomBounds.Contains(pointer);
            var overShowChat = _showChat.Rect.gameObject.activeSelf && _showChatBounds.Contains(pointer);
            var overMood = _moodBadge.gameObject.activeSelf && _moodBounds.Contains(pointer);
            if (nativePointer && _showChatPress.Update(overShowChat && chrome.IsWindowUnderPointer() ? 0 : -1, leftDown, leftUp) >= 0)
            {
                ShowChat();
                return;
            }
            // JUH-228: the door glyph opens her room, or closes it.
            if (leftDown && _room != null && overRoom)
            {
                Close();
                _room.Toggle();
                return;
            }

            var keyboardShortcut = Input.GetKeyDown(KeyCode.DownArrow) && CanTakeKeyboard()
                && (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt));
            if (keyboardShortcut || (leftDown && overTrigger))
            {
                // Windows can deliver the initial press before the overlay receives Unity UI focus.
                OpenWithKeyboard();
                return;
            }
            var glyphColor = overTrigger ? Ink : HappiTheme.Current.Text;
            if (_menuGlyph.color != glyphColor)
                _menuGlyph.color = glyphColor;
            _chatGlyph.color = overShowChat ? Ink : HappiTheme.Current.Text;
            _doorGlyph.color = overRoom ? Cyan : HappiTheme.Current.Text;
            UpdateControlHint(overShowChat, overRoom, overMood, area, scale);
            if (!overTrigger)
                _closedOverTrigger = false;
            if (!_keyboard.Active && Input.GetKeyDown(KeyCode.Escape))
            {
                Close();
                return;
            }
            if (overTrigger && !_closedOverTrigger)
            {
                _menu.gameObject.SetActive(true);
                _closeAt = Time.unscaledTime + HoverGrace;
            }
            if (!_menu.gameObject.activeSelf)
                return;

            var muted = _chat.Presenter.Muted;
            var muteLabel = muted ? "Unmute" : "Mute";
            _rowIcons[0].Shape = muted ? RibbonGlyph.Mark.Muted : RibbonGlyph.Mark.Voice;
            if (_rows[0].Label.text != muteLabel)
                _rows[0].Label.text = muteLabel;
            _rows[1].Button.interactable = _settings.ScreenLook.Enabled;
            var overMain = _menuBounds.Contains(pointer);
            var pointerRow = overMain ? MainRowAt(pointer) : -1;
            if (_activeFlyout != Flyout.None)
                PlaceFlyout(area, scale);
            var overFlyout = _activeFlyout != Flyout.None && _visiblePaperBounds.Contains(pointer);
            var destination = overFlyout ? DestinationAt(pointer) : -1;
            if (destination >= 0 && nativePointer && !chrome.IsWindowUnderPointer())
                destination = -1;
            if (leftDown && !overTrigger && pointerRow < 0 && destination < 0)
            {
                Close();
                return;
            }

            var verticalKey = (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.DownArrow))
                && CanTakeKeyboard();
            if (!_keyboard.Active && verticalKey)
                OpenWithKeyboard(Mathf.Max(0, pointerRow));
            if (_keyboard.Active && !verticalKey && !overTrigger
                && (pointer - _keyboardPointer).sqrMagnitude > 144f)
            {
                EndKeyboard();
                _closeAt = Time.unscaledTime + HoverGrace;
            }
            if (_keyboard.Active)
            {
                if (Application.isFocused)
                    UpdateKeyboard(area, scale);
                return;
            }

            SetDestinationHover(destination);
            if (destination >= 0 && _destinations[destination].Button.IsInteractable())
                SoundRow(_destinations[destination].Rect);
            else
                SoundRow(pointerRow >= 0 && _rows[pointerRow].Button.IsInteractable() ? _rows[pointerRow].Rect : null);
            if (nativePointer)
            {
                var clicked = _destinationPress.Update(destination, leftDown, leftUp);
                if (clicked >= 0)
                {
                    _destinations[clicked].Button.onClick.Invoke();
                    return;
                }
            }

            HighlightClose(pointerRow == CloseRow);
            if (overMain || overFlyout)
                _closeAt = Time.unscaledTime + HoverGrace;
            else if (!overTrigger && Time.unscaledTime >= _closeAt)
            {
                Close();
                return;
            }

            if (pointerRow < 0)
                return;

            var target = FlyoutAtRow(pointerRow);
            if (pointerRow != CloseRow && target != _activeFlyout && _activeFlyout != Flyout.None
                && Time.unscaledTime - _flyoutPointerAt < HoverGrace
                && RibbonMenuPlacement.AimsAtFlyout(_flyoutPointerOrigin, pointer, _openPaperBounds, _flyoutOpensRight, 8f * scale))
                return;

            if (target == Flyout.None)
            {
                if (_activeFlyout != Flyout.None)
                    HideFlyout();
                return;
            }

            if (_activeFlyout != target)
            {
                ShowFlyout(target);
                PlaceFlyout(area, scale);
            }
            _flyoutPointerOrigin = pointer;
            _flyoutPointerAt = Time.unscaledTime;
        }

        bool CanTakeKeyboard()
        {
            if (!Application.isFocused || (_settingsView != null && _settingsView.IsOpen) || (_wheel != null && _wheel.IsOpen))
                return false;
            if (_chatView != null && _chatView.ChatMenuOwnsKeyboard)
                return false;

            var selected = EventSystem.current?.currentSelectedGameObject;
            return selected == null || !selected.TryGetComponent<TMP_InputField>(out var input) || !input.isFocused;
        }

        int DestinationAt(Vector2 pointer)
        {
            var count = LabelsFor(_activeFlyout).Length;
            for (var i = 0; i < count; i++)
                if (_destinationBounds[i].Contains(pointer) && _destinations[i].Button.IsInteractable())
                    return i;
            return -1;
        }

        void ClearDestinationPointer()
        {
            SetDestinationHover(-1);
            _destinationPress.Clear();
        }

        void SoundRow(RectTransform row)
        {
            if (_soundedRow == row)
                return;
            _soundedRow = row;
            if (row != null)
                _audio?.Navigate();
        }

        void SetDestinationHover(int index)
        {
            if (index == _hoveredDestination)
                return;
            if (_hoveredDestination >= 0)
                TintDestination(_hoveredDestination, false);
            _hoveredDestination = index;
            if (index >= 0)
                TintDestination(index, true);
        }

        void TintDestination(int index, bool over)
        {
            var destination = _destinations[index];
            destination.Image.CrossFadeColor(over ? Cyan : Ink, destination.Button.colors.fadeDuration, true, true);
            destination.Label.color = over ? Ink : HappiTheme.Current.Text;
        }

        int MainRowAt(Vector2 pointer)
        {
            for (var i = 0; i < _rowBounds.Length; i++)
            {
                if (_rowBounds[i].Contains(pointer))
                    return i;
            }
            return -1;
        }

        void Place(Vector2 head, Rect area, float mainHeight, float scale)
        {
            var trigger = TriggerSize * scale;
            var menuWidth = MainWidth * scale;
            var menuHeight = mainHeight * scale;
            var gap = HeadControlGap * scale;
            var (triggerY, menuY) = RibbonMenuPlacement.Stack(Screen.height - head.y, area, trigger, menuHeight);
            var controls = RibbonMenuPlacement.HeadControls(area, head.x, triggerY, trigger, gap, 24f * scale);
            var triggerX = controls.xMin;
            _triggerBounds = new Rect(triggerX, triggerY, trigger, trigger);
            HappiUiKit.Place(_trigger.Rect, triggerX, triggerY, trigger, trigger);
            (_showChatBounds, _moodBounds) = RibbonMenuPlacement.MoodControls(area, head.x, controls,
                24f * scale, trigger, 26f * scale, gap);
            var roomX = triggerX + trigger + gap;
            _roomBounds = new Rect(roomX, triggerY, trigger, trigger);
            HappiUiKit.Place(_roomPreview, roomX, triggerY, trigger, trigger);
            HappiUiKit.Place(_showChat.Rect, _showChatBounds.x, _showChatBounds.y, trigger, trigger);
            var menuX = RibbonMenuPlacement.MenuX(area, triggerX, menuWidth, FlyoutMinWidth * scale);
            _menuBounds = new Rect(menuX, menuY, menuWidth, menuHeight);
            HappiUiKit.Place(_menu, menuX, menuY, menuWidth, menuHeight);
            for (var i = 0; i < _rows.Length; i++)
            {
                var row = _rows[i];
                var tab = RibbonMenuPlacement.MenuTab(MainWidth, MainRowHeight, MainRowPitch, i, CloseGap);
                _rowBounds[i] = new Rect(menuX + tab.x * scale, menuY + tab.y * scale, tab.width * scale, tab.height * scale);
                HappiUiKit.Place(row.Rect, tab.x * scale, tab.y * scale, tab.width * scale, tab.height * scale);
                HappiUiKit.Place(_rowIcons[i].rectTransform, 19f * scale, 7f * scale, 24f * scale, 24f * scale);
                var trailing = LabelsFor(FlyoutAtRow(i)).Length > 0 ? 33f : 15f;
                HappiUiKit.Stretch(row.Label.rectTransform, 51f * scale, 0f, trailing * scale, 0f);
                row.Label.fontSize = (i == CloseRow ? 18f : 20f) * scale;
            }

            var openRight = RibbonMenuPlacement.OpensRight(area, _menuBounds, RibbonMenuPlacement.PreferredFlyoutWidth * scale);
            PlaceArrow(_profileArrow, _rows[2], openRight, scale);
            PlaceArrow(_aiArrow, _rows[3], openRight, scale);
            PlaceArrow(_settingsArrow, _rows[4], openRight, scale);
        }

        void UpdateControlHint(bool overShowChat, bool overRoom, bool overMood, Rect area, float scale)
        {
            var visible = overShowChat || overMood || overRoom && !_menu.gameObject.activeSelf;
            if (_controlHint.gameObject.activeSelf != visible)
                _controlHint.gameObject.SetActive(visible);
            if (!visible)
                return;
            var label = overShowChat ? "Show Chat" : overMood ? MoodLabel(CompanionMoodNow.Effective) : "Her Room";
            if (_controlHintText.text != label)
                _controlHintText.text = label;
            var anchor = overShowChat ? _showChatBounds : overMood ? _moodBounds : _roomBounds;
            var width = 108f * scale;
            var height = 24f * scale;
            var x = Fit(anchor.center.x - width * 0.5f, area.xMin, area.xMax - width);
            var y = anchor.yMax + height <= area.yMax ? anchor.yMax : anchor.yMin - height;
            _controlHintText.fontSize = 13f * scale;
            HappiUiKit.Place(_controlHint, x, Fit(y, area.yMin, area.yMax - height), width, height);
        }

        CompanionMood _lastHintMood;
        string _lastMoodLabel;

        string MoodLabel(CompanionMood mood)
        {
            if (_lastMoodLabel == null || _lastHintMood != mood)
            {
                _lastHintMood = mood;
                _lastMoodLabel = ProfileFeelings.Capital(CompanionMoodNames.Name(mood));
            }
            return _lastMoodLabel;
        }

        void UpdateMoodBadge(bool hovered)
        {
            var visible = _moodBounds.width > 0f
                && (!_menu.gameObject.activeSelf || !_moodBounds.Overlaps(_menuBounds))
                && (_activeFlyout == Flyout.None || !_moodBounds.Overlaps(_visiblePaperBounds));
            if (_moodBadge.gameObject.activeSelf != visible)
                _moodBadge.gameObject.SetActive(visible);
            if (!visible)
                return;
            HappiUiKit.Place(_moodBadge, _moodBounds.x, _moodBounds.y, _moodBounds.width, _moodBounds.height);
            var mood = CompanionMoodNow.Effective;
            _moodGlyph.Shape = RibbonGlyph.MoodMark(mood);
            var tint = HappiTheme.WithAlpha(RibbonGlyph.MoodTint(mood), hovered ? 1f : 0.88f);
            if (_moodGlyph.color != tint)
                _moodGlyph.color = tint;
        }

        static void PlaceArrow(RibbonGlyph arrow, HappiButton row, bool openRight, float scale)
        {
            var rect = arrow.rectTransform;
            const float size = 13f;
            var inset = openRight ? 23f : 23f - size;
            HappiUiKit.Place(rect, row.Rect.rect.width - inset * scale, (MainRowHeight - size) * 0.5f * scale, size * scale, size * scale);
            rect.localScale = new Vector3(openRight ? 1f : -1f, 1f, 1f);
        }

        void PlaceFlyout(Rect area, float scale)
        {
            var preferredWidth = RibbonMenuPlacement.PreferredFlyoutWidth * scale;
            var openRight = RibbonMenuPlacement.OpensRight(area, _menuBounds, preferredWidth);
            var count = LabelsFor(_activeFlyout).Length;
            var artPreview = _activeFlyout == Flyout.Look;
            var rollHeight = (artPreview ? 117f : count * FlyoutRowPitch + 13f) * scale;
            var row = _rowBounds[(int)_activeFlyout];
            var width = RibbonMenuPlacement.FlyoutWidth(area, row, preferredWidth, openRight);
            var flare = RibbonMenuPlacement.ScrollFlare(width, scale, area.height - rollHeight);
            var height = rollHeight + flare.x + flare.y;
            var bounds = RibbonMenuPlacement.Flyout(area, row, new Vector2(preferredWidth, height), -flare.x, openRight);
            _openPaperBounds = bounds;
            _flyoutOpensRight = openRight;
            HappiUiKit.Place(_flyout, bounds.x, bounds.y, width, height);
            var rollWidth = _scrollRoll.enabled ? Mathf.Min(rollHeight * 0.34f, width * 0.23f) : 0f;
            var (rollOverlap, paperEdge) = RibbonMenuPlacement.ScrollJoin(rollWidth);
            var curlWidthInFlyout = rollWidth - rollOverlap;
            var buttonWidth = Mathf.Min(width, Mathf.Max(FlyoutMinWidth * scale,
                Mathf.Max(Mathf.Min(width * 0.34f, 252f * scale), curlWidthInFlyout + 146f * scale)));
            var remaining = 1f - Mathf.Clamp01((Time.unscaledTime - _flyoutShownAt) / PaperRevealSeconds);
            var eased = 1f - remaining * remaining * remaining;
            // Leave room for the tapered outer edge beyond the buttons in the opening frame.
            var initialWidth = Mathf.Min(width, artPreview ? 70f * scale : buttonWidth + 40f * scale);
            var shownWidth = Mathf.Lerp(initialWidth, width, eased);
            var revealX = openRight ? 0f : width - shownWidth;
            var spread = Mathf.Lerp(0.3f, 1f, eased);
            var unspread = 1f - spread;
            _visiblePaperBounds = new Rect(bounds.x + revealX, bounds.y + flare.x * unspread, shownWidth,
                rollHeight + (flare.x + flare.y) * spread);
            _paperShape.SetScrollPaper(!openRight, paperEdge, flare, spread);
            HappiUiKit.Place(_paper.rectTransform, revealX, 0f, shownWidth, height);
            if (artPreview)
                PlaceScreenPainting(width, height, rollHeight, curlWidthInFlyout, revealX, openRight, scale);
            else
                PlaceFlyoutPainting(width, height, buttonWidth, revealX, openRight, scale);
            _scrollFinish.SetPaper(!openRight, paperEdge, flare, spread, rollWidth);
            if (_scrollRoll.enabled)
            {
                var roll = _scrollRoll.rectTransform;
                HappiUiKit.Place(roll, openRight ? -rollOverlap : width + rollOverlap, flare.x, rollWidth, rollHeight);
                roll.localScale = new Vector3(openRight ? 1f : -1f, 1f, 1f);
            }
            var curlInset = Mathf.Max(4f * scale, curlWidthInFlyout - 3f * scale);
            var actionX = openRight ? curlInset : width - buttonWidth + 4f * scale;
            var actionWidth = Mathf.Max(1f, buttonWidth - curlInset - 4f * scale);
            var actionHeight = FlyoutRowHeight * scale;
            for (var i = 0; i < count; i++)
            {
                var destination = _destinations[i];
                destination.Label.fontSizeMin = 14f * scale;
                destination.Label.fontSizeMax = 18f * scale;
                HappiUiKit.Stretch(destination.Label.rectTransform, 17f * scale, 0f, 13f * scale, 0f);
                var actionY = flare.x + (8f + i * FlyoutRowPitch) * scale;
                _destinationBounds[i] = new Rect(bounds.x + actionX, bounds.y + actionY, actionWidth, actionHeight);
                HappiUiKit.Place(destination.Rect, actionX, actionY, actionWidth, actionHeight);
            }
        }

        void PlaceScreenPainting(float width, float height, float rollHeight, float curlWidth, float revealX, bool openRight, float scale)
        {
            if (_painting.texture == null)
                return;

            // The first quarter of the source is blank yellow. Keep the entire figure and monitor.
            const float trim = 0.27f;
            var aspect = (float)_painting.texture.width / _painting.texture.height * (1f - trim);
            var outerInset = Mathf.Min(42f * scale, width * 0.17f);
            var availableWidth = width - curlWidth - outerInset - 6f * scale;
            var maxHeight = Mathf.Lerp(rollHeight, height, Mathf.InverseLerp(230f * scale, 660f * scale, width));
            var artWidth = Mathf.Min(availableWidth, (maxHeight - 12f * scale) * aspect);
            _painting.enabled = artWidth > 0f;
            if (!_painting.enabled)
                return;

            var artHeight = artWidth / aspect;
            _painting.SetFadeSide(true);
            _painting.uvRect = new Rect(trim, 0f, 1f - trim, 1f);
            var x = openRight ? width - outerInset - artWidth : outerInset;
            HappiUiKit.Place(_painting.rectTransform, x - revealX, (height - artHeight) * 0.5f, artWidth, artHeight);
        }

        void PlaceFlyoutPainting(float width, float height, float buttonWidth, float revealX, bool openRight, float scale)
        {
            var visible = _painting.texture != null && width - buttonWidth >= 55f * scale;
            _painting.enabled = visible;
            if (!visible)
                return;

            // The artwork is fixed to the open scroll. The moving paper mask supplies the reveal.
            var seam = buttonWidth - 16f * scale;
            var artWidth = width - seam;
            var aspect = (float)_painting.texture.width / _painting.texture.height;
            var (focalX, sourceStart) = _activeFlyout switch
            {
                Flyout.Profile => (0.64f, 0.30f),
                Flyout.Settings => (0.65f, 0.24f),
                _ => (0.71f, 0.17f)
            };
            var frameAspect = artWidth / height;
            // Keep the painting close to the buttons while limiting vertical cropping on wide scrolls.
            sourceStart = Mathf.Min(sourceStart, Mathf.Max(0f, 1f - 0.80f * frameAspect / aspect));
            _painting.SetFadeSide(openRight);
            _painting.uvRect = RibbonMenuPlacement.IllustrationUv(aspect, frameAspect, focalX, sourceStart);
            HappiUiKit.Place(_painting.rectTransform, (openRight ? seam : 0f) - revealX, 0f, artWidth, height);
        }

        static float Fit(float value, float min, float max) => Mathf.Clamp(value, min, Mathf.Max(min, max));

        void OnDestroy()
        {
            if (_moodKeeper != null)
                _moodKeeper.SuppressDesktopReadout = false;
            if (_canvas != null)
                Destroy(_canvas.gameObject);
            _window?.RefreshClickTargets();
        }
    }
}
