using System;
using System.Collections.Generic;
using System.Text;
using AICompanion.Core;
using UnityEngine;

namespace AICompanion.AnimationDirector
{
    /// <summary>
    /// Data-driven list of animations the companion can play. Chat providers read
    /// the compact prompt list; the animation director resolves ids and gestures to
    /// Animator states. Adding an animation is a new entry, not a code change.
    /// </summary>
    [CreateAssetMenu(fileName = "AnimationCatalog", menuName = "AI Companion/Animation Catalog")]
    public sealed class AnimationClipCatalog : ScriptableObject
    {
        [SerializeField] private List<AnimationEntry> entries = new List<AnimationEntry>();

        // JUH-288: situation sets live in the catalogue, not in code. Each set is a list of ids:
        // core, location_*, scene_*, mood_*. A row can be in more than one set.
        [Serializable]
        public sealed class AnimationSet
        {
            public string name = string.Empty;
            public string[] ids = Array.Empty<string>();
        }

        [SerializeField] private List<AnimationSet> situationSets = new List<AnimationSet>();

        public IReadOnlyList<AnimationEntry> Entries
        {
            get { return entries; }
        }

        public IReadOnlyList<AnimationSet> SituationSets
        {
            get { return situationSets; }
        }

        public bool TryGetById(string id, out AnimationEntry entry)
        {
            if (!string.IsNullOrWhiteSpace(id))
            {
                string trimmed = id.Trim();
                for (int i = 0; i < entries.Count; i++)
                {
                    AnimationEntry candidate = entries[i];
                    if (candidate != null && !GatedOut(candidate) &&
                        string.Equals(candidate.id, trimmed, StringComparison.OrdinalIgnoreCase))
                    {
                        entry = candidate;
                        return true;
                    }
                }
            }

            entry = null;
            return false;
        }

        /// <summary>
        /// Last resort lookup: a row whose tags contain the token. A near-miss cue lands on the
        /// closest family instead of falling back to neutral.
        /// </summary>
        public bool TryGetByTag(string tag, out AnimationEntry entry)
        {
            if (!string.IsNullOrWhiteSpace(tag))
            {
                string trimmed = tag.Trim();
                for (int i = 0; i < entries.Count; i++)
                {
                    AnimationEntry candidate = entries[i];
                    if (candidate == null || candidate.tags == null || GatedOut(candidate))
                        continue;

                    for (int t = 0; t < candidate.tags.Length; t++)
                    {
                        if (string.Equals(candidate.tags[t], trimmed, StringComparison.OrdinalIgnoreCase))
                        {
                            entry = candidate;
                            return true;
                        }
                    }
                }
            }

            entry = null;
            return false;
        }

        /// <summary>
        /// True when a row's gesture field matches. The director also tries
        /// <see cref="TryGetById"/> first, because the prompt asks for catalog ids.
        /// A miss on both is not an error; the director plays neutral.
        /// </summary>
        public bool TryGetByGesture(string gesture, out AnimationEntry entry)
        {
            if (!string.IsNullOrWhiteSpace(gesture))
            {
                string trimmed = gesture.Trim();
                for (int i = 0; i < entries.Count; i++)
                {
                    AnimationEntry candidate = entries[i];
                    if (candidate != null && !GatedOut(candidate) && candidate.HasGesture &&
                        string.Equals(candidate.gesture, trimmed, StringComparison.OrdinalIgnoreCase))
                    {
                        entry = candidate;
                        return true;
                    }
                }
            }

            entry = null;
            return false;
        }

        /// <summary>
        /// The entry that carries this emotion. Gesture rows describe an action, not a
        /// resting face, so they are skipped here.
        /// </summary>
        public bool TryGetByEmotion(Emotion emotion, out AnimationEntry entry)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                AnimationEntry candidate = entries[i];
                if (candidate != null && !GatedOut(candidate) && candidate.emotion == emotion && !candidate.HasGesture)
                {
                    entry = candidate;
                    return true;
                }
            }

            entry = null;
            return false;
        }

        /// <summary>
        /// The catalog as compact prompt text: one line per named entry, in list order.
        /// Rows without an id are skipped so a half-filled draft cannot confuse the model.
        /// </summary>
        public string BuildPromptList()
        {
            var builder = new StringBuilder();
            for (int i = 0; i < entries.Count; i++)
                AppendFullLine(builder, entries[i]);
            return builder.ToString();
        }

        /// <summary>
        /// JUH-288: the rows for this situation. The local route gets a compact one-line
        /// format; the cloud route keeps the full lines. Core is always included. A scene
        /// set replaces the location/mood extras; the situation extras are optional so a
        /// budget pass can drop them in the required order.
        /// </summary>
        public string BuildPromptList(AnimationSituation situation, bool localFormat)
        {
            return BuildPromptList(situation, localFormat, true, true);
        }

        public string BuildPromptList(AnimationSituation situation, bool localFormat,
            bool includeMood, bool includeLocation)
        {
            var selected = SelectEntries(situation, includeMood, includeLocation);
            var builder = new StringBuilder();
            for (var i = 0; i < selected.Count; i++)
            {
                if (localFormat)
                    AppendCompactLine(builder, selected[i]);
                else
                    AppendFullLine(builder, selected[i]);
            }
            return builder.ToString();
        }

        /// <summary>The selected rows in catalogue order, without duplicates.</summary>
        public List<AnimationEntry> SelectEntries(AnimationSituation situation, bool includeMood, bool includeLocation)
        {
            var selected = new List<AnimationEntry>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AddSet("core", situation, selected, seen);
            if (situation.Scene == AnimationScene.BedOrAsleep)
            {
                AddSet("scene_bed_or_asleep", situation, selected, seen);
            }
            else if (situation.Scene == AnimationScene.Intimate)
            {
                if (situation.GateOpen)
                    AddSet("scene_intimate", situation, selected, seen);
            }
            else
            {
                if (includeLocation)
                    AddSet("location_" + LocationName(situation.Location), situation, selected, seen);
                if (includeMood)
                    AddMood(situation, selected, seen);
            }

            // The catalogue may lose its sets in a data migration; never send an empty local list.
            if (selected.Count == 0)
            {
                for (var i = 0; i < entries.Count; i++)
                {
                    var entry = entries[i];
                    if (entry != null && !string.IsNullOrWhiteSpace(entry.id) &&
                        (!IntimateExpressions.IsIntimateId(entry.id) || situation.GateOpen))
                        selected.Add(entry);
                }
            }
            return selected;
        }

        void AddMood(AnimationSituation situation, List<AnimationEntry> selected, HashSet<string> seen)
        {
            var set = FindSet("mood_" + CompanionMoodNames.Name(situation.Mood));
            if (set == null)
                return;
            var added = 0;
            for (var i = 0; i < set.ids.Length && added < 3; i++)
            {
                var entry = FindSelectable(set.ids[i], situation);
                if (entry == null || seen.Contains(entry.id))
                    continue;
                selected.Add(entry);
                seen.Add(entry.id);
                added++;
            }
        }

        void AddSet(string name, AnimationSituation situation, List<AnimationEntry> selected, HashSet<string> seen)
        {
            var set = FindSet(name);
            if (set == null)
                return;
            for (var i = 0; i < set.ids.Length; i++)
            {
                var entry = FindSelectable(set.ids[i], situation);
                if (entry == null || !seen.Add(entry.id))
                    continue;
                selected.Add(entry);
            }
        }

        AnimationSet FindSet(string name)
        {
            if (string.IsNullOrEmpty(name))
                return null;
            for (var i = 0; i < situationSets.Count; i++)
            {
                if (situationSets[i] != null &&
                    string.Equals(situationSets[i].name, name, StringComparison.OrdinalIgnoreCase))
                    return situationSets[i];
            }
            return null;
        }

        AnimationEntry FindSelectable(string id, AnimationSituation situation)
        {
            if (string.IsNullOrWhiteSpace(id))
                return null;
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (entry == null || string.IsNullOrWhiteSpace(entry.id) ||
                    (IntimateExpressions.IsIntimateId(entry.id) && !situation.GateOpen))
                    continue;
                if (!string.Equals(entry.id.Trim(), id.Trim(), StringComparison.OrdinalIgnoreCase))
                    continue;
                // 2D portraits and the video avatar have no 3D gesture rows.
                if (situation.AvatarMode != AnimationAvatarMode.Model3D && entry.HasGesture)
                    return null;
                return entry;
            }
            return null;
        }

        static string LocationName(AnimationLocation location)
        {
            switch (location)
            {
                case AnimationLocation.HerRoom: return "her_room";
                case AnimationLocation.GameInFront: return "game_in_front";
                default: return "desktop";
            }
        }

        void AppendFullLine(StringBuilder builder, AnimationEntry entry)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.id) || GatedOut(entry))
                return;
            if (builder.Length > 0)
                builder.Append('\n');
            builder.Append("- ").Append(entry.id.Trim()).Append(": ").Append(entry.description);
            if (entry.HasGesture)
                builder.Append("; gesture: ").Append(entry.gesture.Trim());
            builder.Append("; emotion: ").Append(entry.emotion.ToString().ToLowerInvariant());
            if (!string.IsNullOrWhiteSpace(entry.portrait))
                builder.Append("; face: ").Append(entry.portrait.Trim());
            var tags = JoinTags(entry.tags);
            if (tags.Length > 0)
                builder.Append("; tags: ").Append(tags);
        }

        static void AppendCompactLine(StringBuilder builder, AnimationEntry entry)
        {
            if (builder.Length > 0)
                builder.Append('\n');
            var face = string.IsNullOrWhiteSpace(entry.portrait)
                ? entry.emotion.ToString().ToLowerInvariant()
                : entry.portrait.Trim();
            builder.Append("- ").Append(entry.id.Trim()).Append(" (").Append(face).Append(')');
        }

        /// <summary>
        /// Returns false and fills <paramref name="problems"/> when the catalog would
        /// produce a broken prompt or an ambiguous lookup.
        /// </summary>
        public bool Validate(out List<string> problems)
        {
            problems = new List<string>();
            if (entries == null)
            {
                problems.Add("Catalog has no entry list.");
                return false;
            }

            HashSet<string> seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> seenGestures = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < entries.Count; i++)
            {
                AnimationEntry entry = entries[i];
                if (entry == null)
                {
                    problems.Add("Entry " + i + " is null.");
                    continue;
                }

                string id = entry.id == null ? string.Empty : entry.id.Trim();
                if (id.Length == 0)
                {
                    problems.Add("Entry " + i + " has no id.");
                }
                else if (!seenIds.Add(id))
                {
                    problems.Add("Duplicate id '" + id + "'.");
                }
                else if (string.IsNullOrWhiteSpace(entry.description))
                {
                    problems.Add("Entry '" + id + "' has no description.");
                }
                else if (!AnimationCueParser.IsCueToken(id))
                {
                    problems.Add("Entry '" + id + "' has an id that cannot be written in a cue tag.");
                }

                if (HasLineBreak(entry.description))
                {
                    problems.Add("Entry '" + id + "' has a line break in its description.");
                }

                if (entry.intensity < AnimationCue.MinIntensity || entry.intensity > AnimationCue.MaxIntensity ||
                    float.IsNaN(entry.intensity))
                {
                    problems.Add("Entry '" + id + "' has intensity outside 0 to 1.");
                }

                if (entry.durationSeconds < 0f)
                {
                    problems.Add("Entry '" + id + "' has a negative duration.");
                }

                if (entry.HasGesture)
                {
                    string gesture = entry.gesture.Trim();
                    if (!AnimationCueParser.IsCueToken(gesture))
                    {
                        problems.Add("Entry '" + id + "' has a gesture that cannot be written in a cue tag.");
                    }
                    else if (!seenGestures.Add(gesture))
                    {
                        problems.Add("Duplicate gesture '" + gesture + "'.");
                    }
                }

                if (entry.HasAnimatorState &&
                    (entry.animatorState != entry.animatorState.Trim() || HasLineBreak(entry.animatorState)))
                {
                    problems.Add("Entry '" + id + "' has an animator state name with surrounding space or a line break.");
                }

                if (entry.tags != null)
                {
                    for (int t = 0; t < entry.tags.Length; t++)
                    {
                        if (HasLineBreak(entry.tags[t]))
                        {
                            problems.Add("Entry '" + id + "' has a line break in a tag.");
                            break;
                        }
                    }
                }
            }

            for (int i = 0; i < entries.Count; i++)
            {
                AnimationEntry entry = entries[i];
                if (entry == null || !entry.HasGesture)
                {
                    continue;
                }

                string gesture = entry.gesture.Trim();
                string id = entry.id == null ? string.Empty : entry.id.Trim();
                if (seenIds.Contains(gesture) && !string.Equals(gesture, id, StringComparison.OrdinalIgnoreCase))
                {
                    problems.Add("Gesture '" + gesture + "' is another row's id, so an id lookup hides this gesture.");
                }
            }

            return problems.Count == 0;
        }

        static bool GatedOut(AnimationEntry entry)
        {
            return !IntimateExpressions.Active && IntimateExpressions.IsIntimateId(entry.id);
        }

        private static bool HasLineBreak(string value)
        {
            return value != null && (value.IndexOf('\n') >= 0 || value.IndexOf('\r') >= 0);
        }

        /// <summary>
        /// Replaces every entry. Used by the editor menu that writes the starter
        /// catalog and by tests; runtime code only reads the asset.
        /// </summary>
        public void SetEntries(IEnumerable<AnimationEntry> newEntries)
        {
            entries.Clear();
            if (newEntries == null)
            {
                return;
            }

            foreach (AnimationEntry entry in newEntries)
            {
                entries.Add(entry);
            }
        }

        private static string JoinTags(string[] tags)
        {
            if (tags == null || tags.Length == 0)
            {
                return string.Empty;
            }

            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < tags.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(tags[i]))
                {
                    continue;
                }

                if (builder.Length > 0)
                {
                    builder.Append(", ");
                }

                builder.Append(tags[i].Trim());
            }

            return builder.ToString();
        }
    }
}
