using System;
using System.Globalization;
using System.Text;

namespace AICompanion.Core
{
    /// <summary>
    /// How a persona's temperament is chosen (JUH-118). Stored in the persona file as
    /// <c>temperamentMode</c>. Blank is the rule for files written before this key existed.
    /// </summary>
    public static class TemperamentModes
    {
        public const string Auto = "auto";
        public const string Manual = "manual";

        /// <summary>"auto", "manual" or "" (not set).</summary>
        public static string Normalize(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;
            var token = value.Trim();
            if (string.Equals(token, Auto, StringComparison.OrdinalIgnoreCase))
                return Auto;
            if (string.Equals(token, Manual, StringComparison.OrdinalIgnoreCase))
                return Manual;
            return string.Empty;
        }

        /// <summary>
        /// True when the temperament is picked by hand, so the sheet does not decide it.
        /// With no mode stored: a built-in persona keeps its hand-picked value, and a user
        /// persona is manual only when it names a preset.
        /// </summary>
        public static bool IsManual(string mode, string preset, bool builtIn)
        {
            var normal = Normalize(mode);
            if (normal == Manual)
                return true;
            if (normal == Auto)
                return false;
            if (builtIn)
                return true;
            return PersonaTemperaments.Normalize(preset).Length > 0;
        }
    }

    /// <summary>The temperament a persona runs on, and the line persona settings show for it.</summary>
    public struct TemperamentChoice
    {
        /// <summary>Never null.</summary>
        public PersonaTemperament Temperament;

        /// <summary>The nine sliders behind <see cref="Temperament"/>. Never null.</summary>
        public TemperamentAxes Axes;

        /// <summary>True when it comes from the sheet.</summary>
        public bool Auto;

        /// <summary>True when a hand-set profile is not one of the named presets.</summary>
        public bool Custom;

        /// <summary>"Temperament: Auto (Shy 60%, Cheerful 40%): reason" or "Temperament: Tsundere (your pick)".</summary>
        public string Line;
    }

    /// <summary>
    /// Pure helpers around one reading (JUH-118): which temperament applies, what persona
    /// settings and the log show, and how a sheet is stamped before it is saved.
    /// </summary>
    public static class PisaraReading
    {
        public const string LogPrefix = "Pisara reading: ";
        public const string WaitingText = "reading her description...";

        /// <summary>A manual pick wins; otherwise the sheet decides, and no sheet is Balanced.</summary>
        public static TemperamentChoice Choose(string mode, string preset, bool builtIn, CharacterSheet sheet)
        {
            return Choose(mode, preset, builtIn, sheet, null);
        }

        /// <summary>
        /// As <see cref="Choose(string, string, bool, CharacterSheet)"/>. <paramref name="manualAxes"/>
        /// is a custom profile saved on the persona. It wins over the sheet and over the preset id.
        /// A null value means the persona has no custom profile, so the preset id is the manual pick.
        /// </summary>
        public static TemperamentChoice Choose(string mode, string preset, bool builtIn, CharacterSheet sheet, TemperamentAxes manualAxes)
        {
            if (TemperamentModes.IsManual(mode, preset, builtIn))
            {
                if (manualAxes != null)
                {
                    var custom = TemperamentMood.From(manualAxes);
                    var named = custom.Id != TemperamentAxes.CustomId;
                    return new TemperamentChoice
                    {
                        Temperament = custom,
                        Axes = manualAxes.Clone(),
                        Auto = false,
                        Custom = !named,
                        Line = "Temperament: " + custom.Name + " (your pick)",
                    };
                }

                var picked = PersonaTemperaments.Get(preset);
                return new TemperamentChoice
                {
                    Temperament = picked,
                    Axes = TemperamentAxes.ForPreset(picked.Id),
                    Auto = false,
                    Line = "Temperament: " + picked.Name + (builtIn && TemperamentModes.Normalize(mode).Length == 0 ? " (built-in)" : " (your pick)"),
                };
            }

            if (sheet == null)
            {
                return new TemperamentChoice
                {
                    Temperament = PersonaTemperament.Default,
                    Axes = TemperamentAxes.Neutral(),
                    Auto = true,
                    Line = "Temperament: Auto (" + PersonaTemperament.Default.Name + "): " + WaitingText,
                };
            }

            var weights = sheet.temperament;
            if (weights != null && weights.axes != null && TemperamentAxes.HasOpinion(weights.axes))
            {
                var read = weights.axes.Clone();
                var fromAxes = TemperamentMood.From(read);
                return new TemperamentChoice
                {
                    Temperament = fromAxes,
                    Axes = read,
                    Auto = true,
                    Line = "Temperament: Auto (" + TemperamentMood.Label(read) + ")" + Reason(weights.reason, sheet),
                };
            }

            var reading = PersonaTemperamentBlend.From(weights);
            var axes = reading.Axes ?? TemperamentAxes.Neutral();
            // Curiosity does not choose the mood. A reading that names it still shows on the slider.
            if (weights != null && weights.axes != null && weights.axes.Value(TemperamentAxes.Curiosity) != TemperamentAxes.Middle)
            {
                axes = axes.Clone();
                axes.Set(TemperamentAxes.Curiosity, weights.axes.Value(TemperamentAxes.Curiosity));
            }

            return new TemperamentChoice
            {
                Temperament = reading.Temperament ?? PersonaTemperament.Default,
                Axes = axes,
                Auto = true,
                Line = "Temperament: Auto (" + reading.Summary + ")" + Reason(weights == null ? null : weights.reason, sheet),
            };
        }

        /// <summary>"Relationship: stepsister (family), affection 25, familiarity 70: grew up together".</summary>
        /// <summary>
        /// JUH-275: the relationship for Player.log. Role and numbers only: the label and the
        /// model's written reason can carry details from her description, so they stay on screen.
        /// </summary>
        public static string RelationshipLogLine(CharacterSheet sheet)
        {
            if (sheet == null || sheet.relationship == null)
                return "Relationship: none";
            var r = sheet.relationship;
            return "Relationship: " + RelationshipRoles.Normalize(r.role)
                + ", affection " + Whole(r.affection)
                + ", familiarity " + Whole(r.familiarity)
                + (r.sharedHistory ? ", shared past" : string.Empty);
        }

        public static string RelationshipLine(CharacterSheet sheet)
        {
            if (sheet == null || sheet.relationship == null)
                return "Relationship: " + WaitingText;
            var r = sheet.relationship;
            var role = RelationshipRoles.Normalize(r.role).Replace('_', ' ');
            var who = string.IsNullOrWhiteSpace(r.label) ? role : r.label.Trim() + " (" + role + ")";
            return "Relationship: " + who
                + ", affection " + Whole(r.affection)
                + ", familiarity " + Whole(r.familiarity)
                + (r.sharedHistory ? ", shared past" : string.Empty)
                + Reason(r.reason, sheet);
        }

        /// <summary>Where the sheet came from, for persona settings.</summary>
        public static string SourceLine(CharacterSheet sheet)
        {
            if (sheet == null)
                return "Not read yet.";
            if (sheet.source == CharacterSheet.SourceModel)
                return "Read by the model" + When(sheet) + ".";
            if (sheet.source == CharacterSheet.SourceKeywords)
                return "The model did not answer, so this is a keyword guess" + When(sheet) + ". Re-read tries the model again.";
            return "The model did not answer, so these are neutral defaults" + When(sheet) + ". Re-read tries the model again.";
        }

        /// <summary>The short text after "Pisara reading: persona = ". No backstory: the log is not encrypted.</summary>
        public static string Summary(CharacterSheet sheet)
        {
            if (sheet == null)
                return "none";
            var sb = new StringBuilder();
            sb.Append(TemperamentText(sheet));
            var r = sheet.relationship ?? new SheetRelationship();
            sb.Append("; ").Append(RelationshipRoles.Normalize(r.role));
            sb.Append(", affection ").Append(Whole(r.affection));
            sb.Append(", familiarity ").Append(Whole(r.familiarity));
            var world = sheet.world ?? new SheetWorld();
            sb.Append("; world ").Append(world.backstory == null ? 0 : world.backstory.Count).Append(" facts, ");
            sb.Append(world.lastWeek == null ? 0 : world.lastWeek.Count).Append(" week entries, ");
            sb.Append(world.openThreads == null ? 0 : world.openThreads.Count).Append(" threads");
            sb.Append("; source ").Append(string.IsNullOrEmpty(sheet.source) ? CharacterSheet.SourceDefault : sheet.source);
            return sb.ToString();
        }

        /// <summary><c>Pisara reading: friend = Cheerful 72%; friend, affection 40, ...</c></summary>
        public static string LogLine(string personaId, CharacterSheet sheet)
        {
            var id = CompanionMoodStore.PersonaFileId(personaId);
            return LogPrefix + (id.Length == 0 ? "(default)" : id) + " = " + Summary(sheet);
        }

        static readonly string[] KinWords =
        {
            "sister", "brother", "sibling", "mother", "father", "mom", "mum", "dad", "parent", "daughter", "son",
            "cousin", "aunt", "uncle", "niece", "nephew", "grandmother", "grandfather", "grandma", "grandpa",
            "granddaughter", "grandson", "twin",
        };

        /// <summary>
        /// True when the label names a relative ("stepsister", "older brother", "mother-in-law").
        /// Whole words only, so "sorority sister" counts but "person" or "season" do not.
        /// </summary>
        public static bool IsKinLabel(string label)
        {
            if (string.IsNullOrWhiteSpace(label))
                return false;
            var words = label.ToLowerInvariant().Split(new[] { ' ', '-', '_', '/', ',', '.', '(', ')' }, StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < words.Length; i++)
            {
                var word = words[i];
                if (word.StartsWith("step", StringComparison.Ordinal) && word.Length > 4)
                    word = word.Substring(4);
                else if (word.StartsWith("half", StringComparison.Ordinal) && word.Length > 4)
                    word = word.Substring(4);
                for (var k = 0; k < KinWords.Length; k++)
                {
                    if (word == KinWords[k])
                        return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Local models often call a stepsister a "close friend". The label is the description's
        /// own word, so a kinship label makes the role family. A partner stays a partner.
        /// </summary>
        public static void ApplyKinship(CharacterSheet sheet)
        {
            if (sheet == null || sheet.relationship == null)
                return;
            var r = sheet.relationship;
            if (r.role == RelationshipRoles.Family || r.role == RelationshipRoles.Partner)
                return;
            if (IsKinLabel(r.label))
                r.role = RelationshipRoles.Family;
        }

        /// <summary>From this familiarity up, the model itself says they know each other well.</summary>
        public const float SharedHistoryFamiliarity = 50f;

        /// <summary>
        /// True when the reading needs a model call. A cached sheet of any source is used as-is;
        /// the Re-read button is the way to retry a fallback. This avoids one local-model call
        /// per app launch for every persona whose last reading fell back.
        /// </summary>
        public static bool NeedsModel(CharacterSheet cached, bool force)
        {
            return force || cached == null;
        }

        /// <summary>
        /// True when a cached fallback should be sent to the model once this launch. A model
        /// sheet is never re-read automatically; Re-read forces it.
        /// </summary>
        public static bool ShouldRetryFallback(CharacterSheet cached, bool force, bool providerReady, bool alreadyTried)
        {
            if (force || cached == null)
                return true;
            if (cached.source == CharacterSheet.SourceModel)
                return false;
            return providerReady && !alreadyTried;
        }

        /// <summary>The status line shown when the cached sheet is only a fallback.</summary>
        public const string FallbackStatus = "Her description could not be read. Press Re-read.";

        public static bool IsFallback(CharacterSheet sheet)
        {
            return sheet != null && sheet.source != CharacterSheet.SourceModel;
        }

        /// <summary>
        /// Makes the model's own answers agree: local models sometimes rate a stepsister of six
        /// years at familiarity 60 and still answer "no shared past". Someone who is not a
        /// stranger and is known this well shares a past. Never the other way round, and never
        /// for a stranger.
        /// </summary>
        public static void ApplySharedHistory(CharacterSheet sheet)
        {
            if (sheet == null || sheet.relationship == null)
                return;
            var r = sheet.relationship;
            if (r.role != RelationshipRoles.Stranger && r.familiarity >= SharedHistoryFamiliarity)
                r.sharedHistory = true;
        }

        /// <summary>
        /// Stamps the fields the model may not set, and clamps everything. Call before saving.
        /// </summary>
        public static CharacterSheet Finish(CharacterSheet sheet, string personaPrompt, string source, DateTime utcNow)
        {
            if (sheet == null)
                sheet = new CharacterSheet();
            sheet.version = CharacterSheet.CurrentVersion;
            sheet.promptHash = CharacterSheet.HashPrompt(personaPrompt);
            sheet.source = source == CharacterSheet.SourceModel || source == CharacterSheet.SourceKeywords
                ? source
                : CharacterSheet.SourceDefault;
            sheet.createdAtUtc = utcNow.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            sheet.Normalize();
            return sheet;
        }

        /// <summary>
        /// The sheet when the model gave nothing usable: the keyword scorer's temperament when
        /// there is one, neutral defaults for everything else.
        /// </summary>
        public static CharacterSheet Fallback(string personaPrompt, SheetTemperament keywords, DateTime utcNow)
        {
            var sheet = CharacterSheet.Neutral(personaPrompt);
            if (keywords == null)
                return Finish(sheet, personaPrompt, CharacterSheet.SourceDefault, utcNow);
            sheet.temperament = keywords;
            return Finish(sheet, personaPrompt, CharacterSheet.SourceKeywords, utcNow);
        }

        /// <summary>
        /// Which sheet to keep after a reading. A failed reading (a fallback sheet) never replaces
        /// a sheet the model already wrote for the same prompt: a Re-read while the model is
        /// unreachable must not throw a good reading away.
        /// </summary>
        public static CharacterSheet Keep(CharacterSheet existingForPrompt, CharacterSheet fresh)
        {
            if (fresh == null)
                return existingForPrompt;
            if (fresh.source != CharacterSheet.SourceModel
                && existingForPrompt != null
                && existingForPrompt.source == CharacterSheet.SourceModel)
                return existingForPrompt;
            return fresh;
        }

        static string TemperamentText(CharacterSheet sheet)
        {
            var weights = sheet == null ? null : sheet.temperament;
            if (weights != null && weights.axes != null && TemperamentAxes.HasOpinion(weights.axes))
                return TemperamentMood.Label(weights.axes);
            return PersonaTemperamentBlend.From(weights).Summary;
        }

        static string Reason(string reason, CharacterSheet sheet)
        {
            if (sheet != null && sheet.source != CharacterSheet.SourceModel)
                return string.Empty;
            return string.IsNullOrWhiteSpace(reason) ? string.Empty : ": " + reason.Trim();
        }

        static string When(CharacterSheet sheet)
        {
            DateTime at;
            if (string.IsNullOrEmpty(sheet.createdAtUtc)
                || !DateTime.TryParse(sheet.createdAtUtc, CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out at))
                return string.Empty;
            return " on " + at.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        }

        static string Whole(float value)
        {
            return ((int)Math.Round(value)).ToString(CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// The offline temperament guess for when no model answers: the JUH-114 keyword scorer
    /// (<see cref="TemperamentKeywordScorer"/>, #79) mapped into sheet weights the blend can use.
    /// </summary>
    public static class PisaraKeywords
    {
        /// <summary>Weights from the keyword scorer, or null when there is no scorer or no clear match.</summary>
        public static SheetTemperament Temperament(string personaPrompt)
        {
            var result = TemperamentKeywordScorer.Score(personaPrompt);
            if (result == null || result.IsBalanced)
                return null;

            // The scorer's raw scores are too low for the blend (one trait word is 0.33, under its
            // 0.35): the best preset goes in at 0.6, and the second only when it scored above 0.2.
            var second = string.Empty;
            var secondScore = 0f;
            for (var i = 0; i < PersonaTemperaments.Ids.Length; i++)
            {
                var id = PersonaTemperaments.Ids[i];
                if (id == PersonaTemperaments.DefaultId || id == result.BestId)
                    continue;
                var score = result.Score(id);
                if (score > secondScore)
                {
                    second = id;
                    secondScore = score;
                }
            }

            var weights = new SheetTemperament { reason = "keyword guess" };
            weights.Set(result.BestId, BestWeight);
            if (second.Length > 0 && secondScore > SecondMinScore)
                weights.Set(second, SecondWeight);
            return weights;
        }

        public const float BestWeight = 0.6f;
        public const float SecondWeight = 0.4f;
        public const float SecondMinScore = 0.2f;
    }
}
