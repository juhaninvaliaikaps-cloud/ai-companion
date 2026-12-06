using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AICompanion.AI;
using AICompanion.Core;
using AICompanion.Settings.Presenters;
using AICompanion.UI;
using UnityEngine;

namespace AICompanion.Settings
{
    /// <summary>
    /// JUH-279 phase 2: the blind distinctness test, a QA tool. Start the app with
    /// <c>--data-folder=&lt;qa folder&gt; -home-distinctness &lt;plan.json&gt;</c> (<see cref="DistinctnessPlan"/>).
    /// <list type="number">
    /// <item>It saves the plan's synthetic personas (ids start with <c>qa-</c>) and puts each in her own world.</item>
    /// <item><b>Before:</b> each persona answers every prompt, each in a new conversation, through the real chat.</item>
    /// <item><b>The move:</b> each gets the move-in reading (<see cref="HomeKeeper.ReadDraftAsync"/>) and moves in
    /// with it, as "Save and move in" does.</item>
    /// <item><b>After:</b> the same prompts again.</item>
    /// <item><b>The judge</b> (<see cref="DistinctnessJudge"/>, the local model only) reads each blinded reply with
    /// every persona's card and guesses who wrote it. The report gives the accuracy before and after the move.</item>
    /// </list>
    /// The replies, readings and guesses go next to the plan file, never to Player.log, which gets step kinds,
    /// counts and scores only. Then it quits. Only for QA data folders.
    /// </summary>
    public sealed class HomeDistinctnessTool : MonoBehaviour
    {
        public const string Flag = "-home-distinctness";
        public const float ReplyTimeoutSeconds = 300f;
        public const string ReportName = "distinctness.txt";

        public static bool Requested(string[] args)
        {
            return PisaraReadingTool.Value(args, Flag) != null;
        }

        IEnumerator Start()
        {
            if (!QaGuard.Require("Home distinctness"))
            {
                Application.Quit(QaGuard.RefusedExitCode);
                yield break;
            }

            var file = PisaraReadingTool.Value(Environment.GetCommandLineArgs(), Flag);
            if (string.IsNullOrEmpty(file) || !File.Exists(file))
            {
                Debug.LogError("Home distinctness: plan file not found.");
                Application.Quit(2);
                yield break;
            }

            var plan = DistinctnessPlan.Parse(File.ReadAllText(file));
            var problems = plan != null ? plan.Problems() : new List<string> { "plan: not valid JSON" };
            if (problems.Count > 0)
            {
                foreach (var problem in problems)
                    Debug.LogError("Home distinctness: " + problem);
                Application.Quit(2);
                yield break;
            }

            var folder = Path.GetDirectoryName(Path.GetFullPath(file));
            var personasFolder = SettingsLocations.PersonasFolder(SettingsLocations.Folder(UserDataFolder.ApplicationData, UserDataFolder.PersistentDataPath));
            foreach (var persona in plan.personas)
            {
                var definition = PersonaDefinition.CreateStarter(persona.id);
                definition.DisplayName = persona.name.Trim();
                definition.Personality = persona.personality.Trim();
                definition.SpeakingStyle = (persona.speakingStyle ?? string.Empty).Trim();
                PersonaStore.Save(personasFolder, definition);
            }

            // Let the persona, the keepers and the chat load first.
            yield return new WaitForSecondsRealtime(12f);
            var chat = GetComponent<ChatPanel>();
            var home = GetComponent<HomeKeeper>();
            var settings = GetComponent<SettingsPanel>();
            var pisara = GetComponent<PisaraReadingKeeper>();
            if (chat == null || home == null || settings == null || pisara == null)
            {
                Debug.LogError("Home distinctness: the chat, home keeper, settings or reading keeper are missing.");
                Application.Quit(3);
                yield break;
            }

            settings.CurrentSettings.PrivateMode = false;
            var count = plan.personas.Count;
            var before = new string[count, plan.prompts.Count];
            var after = new string[count, plan.prompts.Count];
            var report = new StringBuilder();
            report.Append("# Blind distinctness test\n")
                .Append("pack ").Append(plan.pack).Append(", framing ").Append(plan.framing)
                .Append(", personas ").Append(count).Append(", prompts ").Append(plan.prompts.Count).Append("\n\n");

            // Everyone starts in her own world.
            for (var p = 0; p < count; p++)
            {
                yield return Use(settings, plan.personas[p].id);
                if (HomeNow.LivesAtHome)
                    home.MoveOut();
            }

            Debug.Log("Home distinctness: before the move.");
            for (var p = 0; p < count; p++)
                yield return Answers(chat, settings, plan, p, before);

            Debug.Log("Home distinctness: moving in.");
            report.Append("## The move\n");
            for (var p = 0; p < count; p++)
            {
                var persona = plan.personas[p];
                yield return Use(settings, persona.id);
                yield return new WaitForSecondsRealtime(4f);
                var read = home.ReadDraftAsync(plan.pack, plan.framing, CancellationToken.None);
                while (!read.IsCompleted)
                    yield return null;
                var result = read.Status == TaskStatus.RanToCompletion ? read.Result : null;
                var reading = result != null && result.Ok ? result.Reading : null;
                var move = home.MoveIn(plan.pack, plan.framing, reading);
                report.Append(persona.id).Append(": move ").Append(move.Kind).Append(", reading ")
                    .Append(reading != null ? HomeReading.LogLine(reading) : "failed (" + (result != null ? result.Failure : "no result") + ")")
                    .Append('\n');
                if (reading != null)
                    File.WriteAllText(Path.Combine(folder, "reading-" + persona.id + ".json"), reading.ToJson(), Encoding.UTF8);
                Debug.Log("Home distinctness: persona " + (p + 1) + " moved in (" + move.Kind + ", reading " + (reading != null ? "ok" : "failed") + ").");
            }

            report.Append('\n');
            Debug.Log("Home distinctness: after the move.");
            for (var p = 0; p < count; p++)
                yield return Answers(chat, settings, plan, p, after);

            // The judge: the local model only.
            string readBy;
            var judge = pisara.LocalVoiceProvider(out readBy);
            if (judge == null || !judge.IsConfigured)
            {
                Debug.LogError("Home distinctness: no local model for the judge.");
                File.WriteAllText(Path.Combine(folder, ReportName), report.Append("No local model for the judge.\n").ToString(), Encoding.UTF8);
                Application.Quit(3);
                yield break;
            }

            var names = plan.Names();
            var cards = new List<string>();
            foreach (var persona in plan.personas)
                cards.Add(persona.Card(names));

            var scores = new DistinctnessScore[2];
            var phases = new[] { before, after };
            var titles = new[] { "Before the move", "After the move" };
            var question = 0;
            for (var phase = 0; phase < 2; phase++)
            {
                Debug.Log("Home distinctness: judging " + titles[phase].ToLowerInvariant() + ".");
                report.Append("## ").Append(titles[phase]).Append('\n');
                for (var q = 0; q < plan.prompts.Count; q++)
                {
                    for (var p = 0; p < count; p++)
                    {
                        var reply = phases[phase][p, q] ?? string.Empty;
                        var order = PersonaDistinctness.Order(question++, count);
                        var guess = DistinctnessJudge.GuessAsync(judge, cards, order, reply, names, CancellationToken.None);
                        while (!guess.IsCompleted)
                            yield return null;
                        var picked = guess.Status == TaskStatus.RanToCompletion ? guess.Result : -1;
                        scores[phase].Add(picked, p);
                        report.Append("- prompt ").Append(q + 1).Append(", ").Append(plan.personas[p].id).Append(", judge: ")
                            .Append(picked >= 0 ? plan.personas[picked].id : "no answer").Append(picked == p ? " (right)" : " (wrong)")
                            .Append("\n  ").Append(PersonaDistinctness.Blind(reply, names).Replace("\n", " ")).Append('\n');
                    }
                }

                report.Append('\n');
            }

            var passes = PersonaDistinctness.Passes(scores[0], scores[1]);
            var summary = string.Format(CultureInfo.InvariantCulture,
                "before {0}; after {1}; chance {2:0}%; judge {3}; {4}",
                scores[0], scores[1], PersonaDistinctness.Chance(count) * 100f, readBy,
                passes ? "passes" : "fails (the judge tells them apart less well after the move)");
            report.Insert(0, "Result: " + summary + "\n\n");
            File.WriteAllText(Path.Combine(folder, ReportName), report.ToString(), Encoding.UTF8);
            // Scores and counts only: the replies and readings are in the report next to the plan.
            Debug.Log("Home distinctness: done, " + summary + ".");
            yield return new WaitForSecondsRealtime(1f);
            Application.Quit(passes ? 0 : 1);
        }

        static IEnumerator Use(SettingsPanel settings, string personaId)
        {
            if (string.Equals(settings.CurrentSettings.PersonaId, personaId, StringComparison.Ordinal))
                yield break;
            ((IPersonaHost)settings).UsePersona(personaId);
            yield return new WaitForSecondsRealtime(4f);
        }

        IEnumerator Answers(ChatPanel chat, SettingsPanel settings, DistinctnessPlan plan, int persona, string[,] replies)
        {
            yield return Use(settings, plan.personas[persona].id);
            for (var q = 0; q < plan.prompts.Count; q++)
            {
                chat.ClearTranscript();
                yield return null;
                if (!chat.SubmitUserText(plan.prompts[q]))
                {
                    replies[persona, q] = string.Empty;
                    continue;
                }

                var waited = 0f;
                yield return null;
                while (chat.TranscriptBusy && waited < ReplyTimeoutSeconds)
                {
                    waited += Time.unscaledDeltaTime;
                    yield return null;
                }

                yield return new WaitForSecondsRealtime(0.5f);
                replies[persona, q] = chat.LastAssistantText ?? string.Empty;
                Debug.Log("Home distinctness: persona " + (persona + 1) + ", prompt " + (q + 1) + " answered ("
                    + replies[persona, q].Length + " characters).");
            }
        }
    }
}
