using System;
using AICompanion.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AICompanion.NewUI
{
    /// <summary>
    /// JUH-250 / JUH-175, sleeping together: the bed scene's buttons, the pillow-level view and its
    /// fades. The rules are in Core (<see cref="SleepTogether"/>, <see cref="BedScene"/>,
    /// <see cref="WakeCalls"/>, <see cref="MorningGreeting"/>); <see cref="HerRoomView"/> ticks this and
    /// keeps her routine still while it's busy.
    /// <list type="bullet">
    /// <item>He clicks the bed and walks to its side: "Sleep together" shows.</item>
    /// <item>If she agrees, she lies down, both figures settle in the bed, and after a moment the
    /// view fades into the pillow-level still.</item>
    /// <item>Hold her hand / Let go, Wake her gently (while she sleeps), Get up.</item>
    /// <item>The morning after a night together, the first open of the room shows the waking-up POV
    /// once (<see cref="ShowMorning"/>).</item>
    /// </list>
    /// </summary>
    public sealed class HerRoomBed
    {
        enum Mode
        {
            None,
            Settling,
            Pillow,
            Morning,
        }

        const float FadeSeconds = 0.8f;
        const float SettleSeconds = 1.4f;
        const float StillAspect = 1672f / 941f;

        readonly BedScene _scene = new BedScene(Environment.TickCount ^ 0x175);
        Mode _mode;
        float _settleAt = -1f;
        float _fade;
        float _fadeTarget;
        string _stillPath;
        Texture2D _still;
        bool _night;
        bool _handShown;

        RawImage _overlay;
        RectTransform _content;
        HappiButton _offer;
        HappiButton _hand;
        HappiButton _wake;
        HappiButton _getUp;

        /// <summary>Each event for the snapshot (the view notes it on <see cref="RoomNotice"/>).</summary>
        public Action<RoomEvent> Noted;

        /// <summary>He clicked "Sleep together" (the view asks her).</summary>
        public Action SleepTogetherClicked;

        /// <summary>He got up: the view puts him back beside the bed and lets her routine go on.</summary>
        public Action GotUp;

        /// <summary>She fell asleep beside him at night: the view saves the morning greeting.</summary>
        public Action SleptTheNight;

        public BedScene Scene => _scene;

        /// <summary>The routine stays still: a scene is going on.</summary>
        public bool Busy => _mode != Mode.None;

        /// <summary>Both figures are drawn lying in the bed.</summary>
        public bool FiguresInBed => _mode == Mode.Pillow || _mode == Mode.Morning || (_mode == Mode.Settling && _settleAt >= 0f);

        /// <summary>They lie together (for the snapshot).</summary>
        public bool InBed => _mode == Mode.Pillow || _mode == Mode.Morning;

        /// <summary>The pillow view covers the room (the speech bubble moves to the top).</summary>
        public bool Covering => _fade > 0.5f;

        public void Build(RectTransform frame, RectTransform content)
        {
            _content = content;
            _overlay = new GameObject("Pillow view", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            _overlay.transform.SetParent(content, false);
            _overlay.raycastTarget = true;
            HappiUiKit.Stretch(_overlay.rectTransform, 0f, 0f, 0f, 0f);
            _overlay.color = new Color(1f, 1f, 1f, 0f);
            _overlay.gameObject.SetActive(false);

            var font = HappiTheme.Current.FontBody * 0.9f;
            _offer = Bar(frame, "Sleep together", font, () => SleepTogetherClicked?.Invoke(), 0f);
            _hand = Bar(frame, "Hold her hand", font, ToggleHand, -1f);
            _wake = Bar(frame, "Wake her gently", font, WakeGently, 0f);
            _getUp = Bar(frame, "Get up", font, GetUp, 1f);
            _offer.SetVisible(false);
            ShowBar(false);
        }

        static HappiButton Bar(RectTransform frame, string label, float font, Action click, float slot)
        {
            var button = HappiUiKit.Button(frame, label, label, font, click);
            button.Rect.anchorMin = button.Rect.anchorMax = new Vector2(0.5f, 0f);
            button.Rect.pivot = new Vector2(0.5f, 0f);
            button.Rect.anchoredPosition = new Vector2(slot * 136f, 10f);
            button.Rect.sizeDelta = new Vector2(128f, 28f);
            return button;
        }

        /// <summary>The overlay sits under the speech bubble; call once the bubble exists.</summary>
        public void BelowBubble(RectTransform bubble)
        {
            _overlay.transform.SetSiblingIndex(bubble.GetSiblingIndex());
        }

        /// <summary>"Sleep together" shows while he stands at the bed and nothing else is going on.</summary>
        public void SetOffer(bool show)
        {
            _offer.SetVisible(show && _mode == Mode.None);
        }

        /// <summary>She agreed: both go to bed.</summary>
        public void Begin(float now)
        {
            _offer.SetVisible(false);
            _mode = Mode.Settling;
            _settleAt = -1f;
            Note(_scene.Start(now));
        }

        /// <summary>The room opened the morning after: the waking-up POV, until he gets up.</summary>
        public void ShowMorning(bool night)
        {
            _offer.SetVisible(false);
            _mode = Mode.Morning;
            _night = night;
            _scene.Start(Time.unscaledTime);
            _scene.Settled(Time.unscaledTime, false);
            SetStill(BedStills.MorningGreeting(night));
            _fade = _fadeTarget = 1f;
            ShowBar(true);
        }

        /// <summary>Called every frame while the room is open. <paramref name="herInBed"/>: she has reached the bed.</summary>
        public void Tick(float now, bool night, bool herInBed)
        {
            _night = night;
            if (_mode == Mode.Settling && herInBed)
            {
                if (_settleAt < 0f)
                    _settleAt = now + SettleSeconds;
                else if (now >= _settleAt)
                {
                    Note(_scene.Settled(now, night));
                    _mode = Mode.Pillow;
                    _fadeTarget = 1f;
                    ShowBar(true);
                }
            }

            if (_mode == Mode.Pillow)
            {
                var slept = _scene.SleptTheNight;
                var e = _scene.Tick(now, night);
                Note(e);
                if (!slept && _scene.SleptTheNight)
                    SleptTheNight?.Invoke();
                SetStill(BedStills.Bedside(night, _scene.Asleep, _scene.HoldingHands));
            }

            if (_mode != Mode.None)
            {
                if (_handShown != _scene.HoldingHands)
                {
                    _handShown = _scene.HoldingHands;
                    _hand.Text = _handShown ? "Let go" : "Hold her hand";
                }

                _hand.SetVisible(_mode == Mode.Pillow);
                _wake.SetVisible(_mode == Mode.Pillow && _scene.Asleep);
            }

            Fade();
        }

        /// <summary>A chat line he sent: a shout wakes her; anything else leaves her asleep.</summary>
        public void Hear(float now, string text)
        {
            if (_mode == Mode.Pillow)
                Note(_scene.Chat(now, text));
        }

        void ToggleHand()
        {
            var now = Time.unscaledTime;
            Note(_scene.HoldingHands ? _scene.LetGo(now) : _scene.Hold(now));
        }

        void WakeGently()
        {
            Note(_scene.WakeGently(Time.unscaledTime));
        }

        public void GetUp()
        {
            if (_mode == Mode.None)
                return;
            Note(_scene.GetUp(Time.unscaledTime));
            _mode = Mode.None;
            _settleAt = -1f;
            _fadeTarget = 0f;
            ShowBar(false);
            GotUp?.Invoke();
        }

        /// <summary>The room closed: no scene carries over (the morning greeting is saved apart).</summary>
        public void Reset()
        {
            _scene.GetUp(Time.unscaledTime);
            _mode = Mode.None;
            _settleAt = -1f;
            _fade = _fadeTarget = 0f;
            if (_offer != null)
            {
                _offer.SetVisible(false);
                ShowBar(false);
                ApplyFade();
            }
        }

        void ShowBar(bool show)
        {
            _hand.SetVisible(show && _mode == Mode.Pillow);
            _wake.SetVisible(show && _mode == Mode.Pillow && _scene.Asleep);
            _getUp.SetVisible(show);
        }

        void Note(RoomEvent e)
        {
            if (e != RoomEvent.None)
                Noted?.Invoke(e);
        }

        void SetStill(string path)
        {
            if (path == _stillPath)
                return;
            _stillPath = path;
            _still = Resources.Load<Texture2D>(path);
            _overlay.texture = _still;
            if (_still == null)
                Debug.LogWarning("Her room: the bed still is missing: " + path);
        }

        void Fade()
        {
            if (Mathf.Approximately(_fade, _fadeTarget))
            {
                ApplyFade();
                return;
            }

            var step = Time.unscaledDeltaTime / FadeSeconds;
            _fade = Mathf.MoveTowards(_fade, _fadeTarget, step);
            ApplyFade();
        }

        void ApplyFade()
        {
            var on = _fade > 0.001f && _overlay.texture != null;
            if (_overlay.gameObject.activeSelf != on)
                _overlay.gameObject.SetActive(on);
            if (!on)
                return;
            _overlay.color = new Color(1f, 1f, 1f, _fade);

            // Cover the room, keeping the still's shape (cropped at the sides).
            var rect = _content.rect;
            var aspect = rect.height > 0f ? rect.width / rect.height : StillAspect;
            if (aspect < StillAspect)
            {
                var w = aspect / StillAspect;
                _overlay.uvRect = new Rect((1f - w) * 0.5f, 0f, w, 1f);
            }
            else
            {
                var h = StillAspect / aspect;
                _overlay.uvRect = new Rect(0f, (1f - h) * 0.5f, 1f, h);
            }
        }
    }
}
