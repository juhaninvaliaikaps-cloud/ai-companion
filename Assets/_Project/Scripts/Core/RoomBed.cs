using System;

namespace AICompanion.Core
{
    /// <summary>JUH-250 / JUH-175: her answer when the user asks to sleep together.</summary>
    public enum SleepTogetherAnswer
    {
        Yes = 0,

        /// <summary>Not close enough yet: below the in-love band (<see cref="SleepTogether.InLove"/>).</summary>
        NotClose = 1,

        /// <summary>Close enough, but not in the mood (annoyed or anxious).</summary>
        NotInTheMood = 2,
    }

    /// <summary>
    /// JUH-175 phase 3 / JUH-250: who may sleep together. Sharing a bed isn't 18+: cuddling and lights
    /// out. With the 18+ gate open, more is up to the two of them in chat (JUH-280: 18+ follows the
    /// gate). Code decides who may, so it works on every model:
    /// <list type="bullet">
    /// <item>She has to be in love with him: affection in the in-love band, 80 or more (JUH-190).</item>
    /// <item>She can still say no when she's annoyed or anxious. Intimate is a yes too.</item>
    /// </list>
    /// It works by day too (a nap together) and at night (the night rule doesn't apply: he isn't
    /// asking her over, he is joining her).
    /// </summary>
    public static class SleepTogether
    {
        public const float InLove = 80f;

        public static SleepTogetherAnswer Ask(float affection, CompanionMood mood)
        {
            if (float.IsNaN(affection) || affection < InLove)
                return SleepTogetherAnswer.NotClose;
            if (mood == CompanionMood.Annoyed || mood == CompanionMood.Anxious)
                return SleepTogetherAnswer.NotInTheMood;
            return SleepTogetherAnswer.Yes;
        }
    }

    /// <summary>JUH-250: how a chat line sent while she sleeps beside him counts.</summary>
    public enum WakeCall
    {
        /// <summary>Ordinary text: she sleeps on.</summary>
        Ordinary = 0,

        /// <summary>A clearly shouted message ("HAPPI, WAKE UP!"): she wakes with a start.</summary>
        Shout = 1,
    }

    /// <summary>
    /// JUH-250: which typed lines count as a shout. A shout is mostly capitals (80% of the letters),
    /// has at least two capitalised words of two or more letters, and either calls her (her name,
    /// WAKE, UP, HEY, OI) or is long (10 capital letters or more). So "HAPPI, WAKE UP!" and
    /// "WAKE UP" are shouts; a lone "OK", "LOL", "BRB TTYL" or "I saw NASA today" are not. Spoken
    /// yelling needs a reliable audio cue first and is not handled here.
    /// </summary>
    public static class WakeCalls
    {
        static readonly string[] Callers = { "WAKE", "UP", "HEY", "OI" };

        public static WakeCall Classify(string text, string herName = null)
        {
            if (string.IsNullOrWhiteSpace(text))
                return WakeCall.Ordinary;
            var letters = 0;
            var upper = 0;
            var capsWords = 0;
            var calls = false;
            var name = string.IsNullOrWhiteSpace(herName) ? string.Empty : herName.Trim().ToUpperInvariant();
            var i = 0;
            while (i < text.Length)
            {
                if (!char.IsLetter(text[i]))
                {
                    i++;
                    continue;
                }

                var start = i;
                var wordUpper = 0;
                while (i < text.Length && char.IsLetter(text[i]))
                {
                    letters++;
                    if (char.IsUpper(text[i]))
                    {
                        upper++;
                        wordUpper++;
                    }

                    i++;
                }

                var length = i - start;
                if (length >= 2 && wordUpper == length)
                {
                    capsWords++;
                    var word = text.Substring(start, length);
                    if (Array.IndexOf(Callers, word) >= 0 || (name.Length > 0 && word == name))
                        calls = true;
                }
            }

            if (letters < 2 || upper < letters * 0.8f || capsWords < 2)
                return WakeCall.Ordinary;
            return calls || upper >= 10 ? WakeCall.Shout : WakeCall.Ordinary;
        }
    }

    /// <summary>JUH-250: where the sleep-together scene is.</summary>
    public enum BedPhase
    {
        None = 0,

        /// <summary>She said yes; both walk to the bed and settle (the room view shows both in the bed).</summary>
        Settling = 1,

        /// <summary>They lie together: the pillow-level view.</summary>
        Together = 2,
    }

    /// <summary>
    /// JUH-250, sleeping together: the scene after she says yes. Plain logic: the room view drives
    /// the figures and the fades, and notes the events this returns (<see cref="RoomNotice.Note"/>).
    /// <list type="bullet">
    /// <item>Approach the bed and choose Sleep together. If she agrees (<see cref="SleepTogether.Ask"/>),
    /// both settle (<see cref="Start"/>), then a short fade into the pillow-level view (<see cref="Settled"/>).</item>
    /// <item>She lies awake at first and falls asleep on her own (sooner at night) unless you keep
    /// talking. Ordinary chat leaves her asleep. "Wake her gently" wakes her (<see cref="WakeGently"/>);
    /// a clearly shouted line wakes her with a start (<see cref="Chat"/>, <see cref="WakeCalls"/>).</item>
    /// <item>Hold her hand / Let go switch the still (<see cref="BedStills"/>) and are told to her once.</item>
    /// <item>Get up ends the scene.</item>
    /// </list>
    /// Cuddling and holding hands; with the 18+ gate open the chat in bed may go further (JUH-280).
    /// </summary>
    public sealed class BedScene
    {
        /// <summary>How long she lies awake before she drifts off, at night and by day (a nap).</summary>
        public const float MinDrowseNight = 40f;
        public const float MaxDrowseNight = 80f;
        public const float MinDrowseDay = 120f;
        public const float MaxDrowseDay = 180f;

        /// <summary>While she's awake, each chat line keeps her up at least this long.</summary>
        public const float ChatKeepsAwake = 60f;

        readonly Func<double> _roll;
        float _asleepAt;

        public BedScene(int seed)
        {
            var random = new Random(seed);
            _roll = random.NextDouble;
        }

        public BedScene(Func<double> roll)
        {
            _roll = roll ?? throw new ArgumentNullException(nameof(roll));
        }

        public BedPhase Phase { get; private set; }
        public bool Asleep { get; private set; }
        public bool HoldingHands { get; private set; }

        /// <summary>She fell asleep beside him at night in this scene: the morning greeting is earned.</summary>
        public bool SleptTheNight { get; private set; }

        /// <summary>She said yes: both go to the bed.</summary>
        public RoomEvent Start(float now)
        {
            Phase = BedPhase.Settling;
            Asleep = false;
            HoldingHands = false;
            SleptTheNight = false;
            return RoomEvent.SleepAgreed;
        }

        /// <summary>Both lie in the bed: fade into the pillow-level view. She is awake for now.</summary>
        public RoomEvent Settled(float now, bool night)
        {
            if (Phase != BedPhase.Settling)
                return RoomEvent.None;
            Phase = BedPhase.Together;
            Asleep = false;
            _asleepAt = now + (night ? Between(MinDrowseNight, MaxDrowseNight) : Between(MinDrowseDay, MaxDrowseDay));
            return RoomEvent.BedSettled;
        }

        /// <summary>Called every frame: she drifts off when it's time.</summary>
        public RoomEvent Tick(float now, bool night)
        {
            if (Phase != BedPhase.Together || Asleep || now < _asleepAt)
                return RoomEvent.None;
            Asleep = true;
            if (night)
                SleptTheNight = true;
            return RoomEvent.FellAsleep;
        }

        /// <summary>
        /// A chat line he sent in the scene (before it goes to the model, so this turn's snapshot
        /// already says what happened). Asleep: a shout wakes her with a start, anything else leaves
        /// her asleep. Awake: talking keeps her up a while longer.
        /// </summary>
        public RoomEvent Chat(float now, string text, string herName = null)
        {
            if (Phase != BedPhase.Together)
                return RoomEvent.None;
            if (!Asleep)
            {
                _asleepAt = Math.Max(_asleepAt, now + ChatKeepsAwake);
                return RoomEvent.None;
            }

            if (WakeCalls.Classify(text, herName) != WakeCall.Shout)
                return RoomEvent.None;
            Wake(now);
            return RoomEvent.WokeAbruptly;
        }

        /// <summary>The "Wake her gently" button.</summary>
        public RoomEvent WakeGently(float now)
        {
            if (Phase != BedPhase.Together || !Asleep)
                return RoomEvent.None;
            Wake(now);
            return RoomEvent.WokeGently;
        }

        public RoomEvent Hold(float now)
        {
            if (Phase != BedPhase.Together || HoldingHands)
                return RoomEvent.None;
            HoldingHands = true;
            return RoomEvent.HandTaken;
        }

        public RoomEvent LetGo(float now)
        {
            if (Phase != BedPhase.Together || !HoldingHands)
                return RoomEvent.None;
            HoldingHands = false;
            return RoomEvent.HandReleased;
        }

        /// <summary>He gets up: the scene ends (the view fades back to the room).</summary>
        public RoomEvent GetUp(float now)
        {
            if (Phase == BedPhase.None)
                return RoomEvent.None;
            Phase = BedPhase.None;
            Asleep = false;
            HoldingHands = false;
            return RoomEvent.GotUpFromBed;
        }

        void Wake(float now)
        {
            Asleep = false;
            _asleepAt = now + ChatKeepsAwake;
        }

        float Between(float min, float max)
        {
            return min + (float)_roll() * (max - min);
        }
    }

    /// <summary>
    /// JUH-250: the approved bed stills (Codex, approved by Jussi 2026-11-28), in
    /// <c>Resources/HerRoom/bed</c>. The pillow-level view uses the bedside stills, by the time of
    /// day, whether she's asleep, and whether he holds her hand. The morning greeting uses the
    /// waking-up POV. The wider cuddle stills are kept out of the build until they are used.
    /// </summary>
    public static class BedStills
    {
        public const string Folder = "HerRoom/bed/";

        public static string Bedside(bool night, bool asleep, bool holdingHands)
        {
            return Folder + (night ? "night" : "morning") + "_bedside_" + (asleep ? "asleep" : "awake") + "_"
                + (holdingHands ? "holding_hands" : "no_hand_hold");
        }

        public static string MorningGreeting(bool night)
        {
            return Folder + (night ? "night" : "morning") + "_cuddle_waking_up_pov";
        }
    }
}
