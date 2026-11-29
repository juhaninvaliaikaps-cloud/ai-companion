using System;
using System.Collections.Generic;
using System.Text;

namespace AICompanion.Core
{
    /// <summary>
    /// JUH-171: one prompt line for how she carries herself, from her nine temperament sliders.
    /// Pisara read them (or the user set them), but before this only her mood and game remarks
    /// used them: a self-assured, assertive swordswoman still came out timid and stammering in
    /// romantic scenes, because the chat model never heard it and the mood and relationship lines
    /// (flustered, guarded) pulled the other way. Only clear traits are named (70 or more, 30 or
    /// less); a profile at 50 gives no line.
    /// </summary>
    public static class PersonaManner
    {
        public const int High = 70;
        public const int Low = 30;

        // Indexed by TemperamentAxes. The live conversation guidance works alongside this description.
        static readonly string[] HighWords = { "warm", "quick to react", "takes the lead", "teasing", "open about her feelings", "animated", "says what she means", "self-assured", null };
        static readonly string[] LowWords = { "cool and distant", "steady and hard to rattle", "lets others lead", "serious", "guarded about her feelings", "quiet", "speaks in hints", "insecure", null };

        public const string KeepIt = "Keep to this in every scene, romantic and intimate ones included: a mood, a blush or a guarded moment colours it but does not replace it.";
        public const string NotTimid = "Being flustered, guarded or aroused never makes her timid or tongue-tied; she stays sure of herself and acts on what she wants.";
        public const string ConversationStyleHelp = "Assertiveness guides who leads. Directness guides how plainly she speaks. Openness guides how much she shares about herself. Playfulness guides teasing and jokes. Confidence guides how sure of herself she sounds. Warmth guides how affectionate she is. Energy guides how lively she sounds. Curiosity guides follow-up questions.";

        const string LowAssertiveness = "Initiative: Leave the next move with the user. Do not propose a specific action or plan of your own; reflect what they said and let them decide. If asked for ideas, present choices without taking charge of a plan or recommending one. Acknowledge a choice they have already made.";
        const string HighAssertiveness = "Initiative: When the user invites help moving forward, propose one specific action to try now. Say what it is in a statement they can accept or decline. Offer the action itself instead of asking whether they want suggestions. Follow their lead if they have chosen or are closing the topic.";
        // JUH-242: a cached voice block's own style ("clear", "plain words", "short sentences")
        // outranked the low line, so both lines now say they set how a reply opens, over any voice style.
        const string LowDirectness = "Directness: This sets how a reply opens, over any voice style above. Start with a relevant observation or condition before stating your take, with a gentle, natural lead-in: your first sentence holds no opinion or recommendation, and your take comes from the second sentence on. If the user asks for a clear answer, give it after that opening.";
        const string HighDirectness = "Directness: This sets how a reply opens, over any voice style above. State your take plainly in the first sentence, then give a short reason. If the answer depends on a missing fact, state that dependency plainly.";

        // JUH-236: Openness and Playfulness reached chat only through the manner line, which the
        // chat drops once a voice reading exists, so with a cached voice both sliders did nothing.
        const string LowOpenness = "Openness: Keep your own feelings, memories and private life mostly to yourself. If asked about yourself, answer briefly without personal detail and turn the focus back to the user.";
        const string HighOpenness = "Openness: Share a little of yourself in most replies: a feeling, memory, worry or preference of your own, in a sentence that is about you, not only a reaction to the user.";
        const string LowPlayfulness = "Playfulness: Keep a plain, sincere tone. Do not tease the user, joke or use wordplay, even about a small mishap or a funny situation; respond to what they said straightforwardly.";
        const string HighPlayfulness = "Playfulness: Add a light touch: one friendly tease or small joke about what the user said, then stay kind and helpful. Leave it out when they are upset or serious.";

        // JUH-247 / JUH-248: Confidence reached chat only through the manner line, dropped once a voice
        // reading exists, so a self-assured persona could still turn timid in intimate scenes (JUH-171).
        // JUH-248: Warmth and Energy reached chat only through the manner line, dropped once a voice
        // reading exists. The mood engine is unchanged; these lines only say how she talks.
        const string LowWarmth = "Warmth: Keep a cool, matter-of-fact distance: polite but reserved, without affectionate words or effusive encouragement.";
        const string HighWarmth = "Warmth: Be openly warm and affectionate toward the user: show that you're glad for them and care how they feel.";
        const string LowEnergy = "Energy: Keep it calm and low-key: an even tone, no exclamation marks and no excited reactions.";
        const string HighEnergy = "Energy: Be lively and animated: react with visible enthusiasm and vivid, energetic wording.";

        const string LowConfidence = "Confidence: Sound a little unsure of yourself: hedge your opinions, second-guess yourself and check that you got it right.";
        const string HighConfidence = "Confidence: Sound sure of yourself in every scene, intimate ones included: say what you think and want plainly, without stammering, hedging or apologising for yourself.";

        public static string ConversationLine(TemperamentAxes axes)
        {
            if (axes == null)
                return string.Empty;
            var initiative = AtEnds(axes.Value(TemperamentAxes.Assertiveness), LowAssertiveness, HighAssertiveness);
            var directness = AtEnds(axes.Value(TemperamentAxes.Directness), LowDirectness, HighDirectness);
            var openness = AtEnds(axes.Value(TemperamentAxes.Openness), LowOpenness, HighOpenness);
            var playfulness = AtEnds(axes.Value(TemperamentAxes.Playfulness), LowPlayfulness, HighPlayfulness);
            var confidence = AtEnds(axes.Value(TemperamentAxes.Confidence), LowConfidence, HighConfidence);
            var warmth = AtEnds(axes.Value(TemperamentAxes.Warmth), LowWarmth, HighWarmth);
            var energy = AtEnds(axes.Value(TemperamentAxes.Energy), LowEnergy, HighEnergy);
            var curiosity = CuriosityLine(axes);
            var line = new StringBuilder();
            if (initiative.Length > 0)
                line.AppendLine(initiative);
            if (directness.Length > 0)
                line.AppendLine(directness);
            if (openness.Length > 0)
                line.AppendLine(openness);
            if (playfulness.Length > 0)
                line.AppendLine(playfulness);
            if (confidence.Length > 0)
                line.AppendLine(confidence);
            if (warmth.Length > 0)
                line.AppendLine(warmth);
            if (energy.Length > 0)
                line.AppendLine(energy);
            line.Append(curiosity);
            return line.ToString().TrimEnd();
        }

        static string AtEnds(float value, string low, string high) => value <= Low ? low : value >= High ? high : string.Empty;

        public static string CuriosityLine(TemperamentAxes axes)
        {
            if (axes == null)
                return string.Empty;
            var step = TemperamentSteps.DisplayStep(axes.Value(TemperamentAxes.Curiosity));
            if (step <= 3)
                return "Conversation curiosity: Let the user lead. Respond to what they said and end there, without a question. Ask one only if you cannot answer without it.";
            if (step >= 9)
                return "Conversation curiosity: When a detail the user just shared opens a natural thread, respond to them first, then explore it with one specific follow-up. Skip generic, repeated or intrusive questions and let a complete moment end.";
            if (step >= 7)
                return "Conversation curiosity: A specific follow-up is welcome when the user leaves an interesting thread open. Ask at most one and let a complete moment end.";
            return string.Empty;
        }

        /// <summary>The line, or empty when no slider is clear enough to name.</summary>
        public static string Line(TemperamentAxes axes)
        {
            if (axes == null)
                return string.Empty;
            var words = new List<string>(4);
            for (var i = 0; i < TemperamentAxes.Count; i++)
            {
                var value = axes.Value(i);
                var word = value >= High ? HighWords[i] : value <= Low ? LowWords[i] : null;
                if (word != null)
                    words.Add(word);
            }

            if (words.Count == 0)
                return string.Empty;
            var sb = new StringBuilder("Her manner: ");
            for (var i = 0; i < words.Count; i++)
            {
                if (i > 0)
                    sb.Append(", ");
                sb.Append(words[i]);
            }

            sb.Append(". ").Append(KeepIt);
            if (axes.Value(TemperamentAxes.Confidence) >= High || axes.Value(TemperamentAxes.Assertiveness) >= High)
                sb.Append(' ').Append(NotTimid);
            return sb.ToString();
        }
    }

    /// <summary>
    /// JUH-236: the local model ignored the low end of Openness, Playfulness and Curiosity even with
    /// the lines in the system prompt (measured in docs/TEMPERAMENT_LIVE_RESULTS.md). On the local
    /// route only, code decides for the turn and gives one plain instruction at the end of the
    /// user's message, where local models listen most (the turn reminder). The cloud model keeps
    /// its own judgment. Only the low ends get a rule; the middle and the high ends add nothing.
    /// JUH-242 adds the low ends of Directness (a cached voice block's own style outranked the line)
    /// and Assertiveness (low still proposed a next step in half the local replies).
    /// JUH-248: the cloud route gets its own rule for the one slider the cloud model still ignored
    /// with a cached voice reading: Warmth, at both ends.
    /// </summary>
    public static class PersonaTurnRule
    {
        public const string NothingAboutHerself = "say nothing about your own feelings, memories or life";
        public const string NoJokes = "no jokes or teasing";
        public const string NoQuestion = "do not end with a question";
        public const string ObservationFirst = "start with a short observation before your opinion";
        public const string NoNextStep = "do not suggest what they should do next; leave that to them";
        // JUH-248 review: the effect, not a phrase; a per-turn instruction that names a phrase gets the same
        // sentence back every reply (the stock-line repetition of JUH-171).
        public const string WarmthHigh = "let your warmth and affection for them show in how you respond to what they said, in your own words; don't repeat an affectionate phrase from your earlier replies";
        public const string WarmthLow = "keep it reserved and matter-of-fact, with no affectionate words or effusive encouragement";

        /// <summary>
        /// JUH-261: low Confidence faded over a long cloud chat (50% to 80% of replies sounded sure of
        /// herself). Like <see cref="WarmthHigh"/>, it describes the effect, not a phrase to repeat.
        /// </summary>
        public const string ConfidenceLow = "let some self-doubt show in how you answer, holding your view loosely and checking that you read them right, in your own words; don't reuse a hedge from your earlier replies";

        /// <summary>The instruction for this turn on the local route, or empty.</summary>
        public static string ForLocal(TemperamentAxes axes)
        {
            if (axes == null)
                return string.Empty;
            var parts = new List<Part>(5);
            Add(parts, axes.Value(TemperamentAxes.Openness) <= PersonaManner.Low,
                NothingAboutHerself, TemperamentAxes.Middle - axes.Value(TemperamentAxes.Openness));
            Add(parts, axes.Value(TemperamentAxes.Playfulness) <= PersonaManner.Low,
                NoJokes, TemperamentAxes.Middle - axes.Value(TemperamentAxes.Playfulness));
            Add(parts, TemperamentSteps.DisplayStep(axes.Value(TemperamentAxes.Curiosity)) <= 3,
                NoQuestion, TemperamentAxes.Middle - axes.Value(TemperamentAxes.Curiosity));
            Add(parts, axes.Value(TemperamentAxes.Directness) <= PersonaManner.Low,
                ObservationFirst, TemperamentAxes.Middle - axes.Value(TemperamentAxes.Directness));
            Add(parts, axes.Value(TemperamentAxes.Assertiveness) <= PersonaManner.Low,
                NoNextStep, TemperamentAxes.Middle - axes.Value(TemperamentAxes.Assertiveness));
            if (parts.Count == 0)
                return string.Empty;

            // JUH-246: at most three rules, strongest first, so the local reminder stays short.
            parts.Sort((a, b) =>
            {
                var byStrength = b.Strength.CompareTo(a.Strength);
                return byStrength != 0 ? byStrength : a.Order.CompareTo(b.Order);
            });
            var count = Math.Min(3, parts.Count);
            var text = new StringBuilder(count * 48);
            for (var i = 0; i < count; i++)
            {
                if (i > 0)
                    text.Append("; ");
                text.Append(parts[i].Text);
            }

            return "(For this reply: " + text + ".)";
        }

        struct Part
        {
            public string Text;
            public int Strength;
            public int Order;
        }

        static void Add(List<Part> parts, bool active, string text, int strength)
        {
            if (!active)
                return;
            parts.Add(new Part { Text = text, Strength = Math.Max(0, strength), Order = parts.Count });
        }

        /// <summary>
        /// JUH-248: the instruction for this turn on the cloud route (the Cloud AI API), or empty.
        /// The system prompt's lines work there for everything else, so this covers only what a
        /// cached voice reading still outranked: Warmth at both ends, and (JUH-261) low Confidence,
        /// which faded over a long chat. Both in one line when both apply.
        /// </summary>
        public static string ForCloud(TemperamentAxes axes)
        {
            if (axes == null)
                return string.Empty;
            var warmth = axes.Value(TemperamentAxes.Warmth);
            var warmthRule = warmth >= PersonaManner.High ? WarmthHigh : warmth <= PersonaManner.Low ? WarmthLow : string.Empty;
            // JUH-261: low Confidence only; the high end held over a long chat.
            var confidenceRule = axes.Value(TemperamentAxes.Confidence) <= PersonaManner.Low ? ConfidenceLow : string.Empty;
            if (warmthRule.Length == 0 && confidenceRule.Length == 0)
                return string.Empty;
            var both = warmthRule.Length > 0 && confidenceRule.Length > 0;
            return "(For this reply: " + warmthRule + (both ? "; " : string.Empty) + confidenceRule + ".)";
        }

        /// <summary>
        /// The turn reminder with the route's rule after it: <see cref="ForLocal"/> for any provider
        /// that is not the Cloud AI API (the local model, or a private custom endpoint, even one that is
        /// itself a cloud service; harmless, since that rule only adds restraint), <see cref="ForCloud"/>
        /// for the Cloud AI API. Avatar interactions keep their reminder as it is.
        /// </summary>
        public static string Reminder(string reminder, string localRule, string cloudRule, bool localRoute, bool interaction)
        {
            var body = reminder ?? string.Empty;
            var rule = localRoute ? localRule : cloudRule;
            if (interaction || string.IsNullOrEmpty(rule))
                return body;
            return body.Trim().Length == 0 ? rule : body.TrimEnd() + "\n" + rule;
        }
    }

    /// <summary>
    /// JUH-171: the hand-off for <see cref="PersonaManner"/>, set by the mood keeper when it
    /// resolves her temperament and read by chat, like <see cref="InnocenceNow"/>. Main thread only.
    /// </summary>
    public static class PersonaMannerNow
    {
        static string _line = string.Empty;
        static string _conversation = string.Empty;
        static string _localTurn = string.Empty;
        static string _cloudTurn = string.Empty;
        static string _clashes = string.Empty;
        static TemperamentAxes _axes;

        /// <summary>The sliders last published by the mood keeper; null before the first set.</summary>
        public static TemperamentAxes Axes
        {
            get { return _axes; }
        }

        /// <summary>JUH-236: <see cref="PersonaTurnRule.ForLocal"/> for her current sliders.</summary>
        public static string LocalTurnRule
        {
            get { return _localTurn; }
        }

        /// <summary>JUH-248: <see cref="PersonaTurnRule.ForCloud"/> for her current sliders.</summary>
        public static string CloudTurnRule
        {
            get { return _cloudTurn; }
        }

        public static string PromptLine
        {
            get { return _line; }
        }

        public static void Set(TemperamentAxes axes)
        {
            _axes = axes;
            _line = PersonaManner.Line(axes);
            _conversation = PersonaManner.ConversationLine(axes);
            _localTurn = PersonaTurnRule.ForLocal(axes);
            _clashes = TemperamentClashes.PromptBlock(axes);
            _cloudTurn = PersonaTurnRule.ForCloud(axes);
        }

        /// <summary>The prompt with her manner after it, or unchanged when there is none.</summary>
        public static string Append(string prompt)
        {
            var body = prompt == null ? string.Empty : prompt.TrimEnd();
            if (_line.Length == 0 && _clashes.Length == 0)
                return body;
            var tail = _line;
            if (_clashes.Length > 0)
                tail = tail.Length == 0 ? _clashes : tail + "\n" + _clashes;
            return body.Length == 0 ? tail : body + "\n" + tail;
        }

        public static void Reset()
        {
            _axes = null;
            _line = string.Empty;
            _conversation = string.Empty;
            _localTurn = string.Empty;
            _clashes = string.Empty;
            _cloudTurn = string.Empty;
        }

        public static string AppendConversation(string prompt)
        {
            var tail = _conversation;
            if (_clashes.Length > 0)
                tail = tail.Length == 0 ? _clashes : tail + "\n" + _clashes;
            if (tail.Length == 0)
                return prompt;
            return string.IsNullOrEmpty(prompt) ? tail : prompt + "\n\n" + tail;
        }
    }
}
