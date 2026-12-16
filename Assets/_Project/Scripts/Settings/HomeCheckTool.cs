using System;
using System.Collections;
using System.IO;
using System.Text;
using AICompanion.Core;
using AICompanion.Memory;
using AICompanion.Settings.Presenters;
using AICompanion.UI;
using UnityEngine;

namespace AICompanion.Settings
{
    /// <summary>
    /// JUH-279: a developer tool for checking living together by hand without clicking (synthetic clicks
    /// can't reach the app's windows, JUH-253). Start the app with <c>--data-folder=&lt;folder&gt; -home-check &lt;file&gt;</c>.
    /// Each line of the file is one step, run through the real code paths:
    /// <list type="bullet">
    /// <item><c>move-in &lt;pack&gt; &lt;framing&gt;</c>, <c>move-out</c>: the Home card's actions (<see cref="HomeKeeper"/>).</item>
    /// <item><c>persona &lt;id&gt;</c>: switch persona, as the persona menu does.</item>
    /// <item><c>private on|off</c>, <c>clear</c> (a new conversation), <c>wait &lt;seconds&gt;</c>.</item>
    /// <item><c>say &lt;text&gt;</c>: a user message through the real chat; the transcript after her reply is saved.</item>
    /// <item>JUH-279 phase 3: <c>clock &lt;yyyy-MM-ddTHH:mm&gt;</c> (life in the home runs on that local time; <c>clock off</c>
    /// for the real one), <c>away &lt;hours&gt;</c> (she arrives after that long away: a thread or a home moment),
    /// <c>need &lt;id&gt;</c> (the Home card's need button) and <c>needs on|off</c>.</item>
    /// </list>
    /// What it writes (the transcripts, the home block, her room memories) goes next to the file, never to
    /// Player.log, which gets step numbers and kinds only. Then it quits. Only for QA data folders.
    /// </summary>
    public sealed class HomeCheckTool : MonoBehaviour
    {
        public const string Flag = "-home-check";
        public const float ReplyTimeoutSeconds = 300f;

        public static bool Requested(string[] args)
        {
            return PisaraReadingTool.Value(args, Flag) != null;
        }

        /// <summary>
        /// The tool switches persona, flips private mode, moves her in and out, and writes plain-text
        /// transcripts, so it runs only on a QA data folder (<c>--data-folder</c>), never on the real profile.
        /// </summary>
        public static bool MayRun()
        {
            return QaGuard.Allowed;
        }

        IEnumerator Start()
        {
            if (!QaGuard.Require("Home check"))
            {
                Application.Quit(QaGuard.RefusedExitCode);
                yield break;
            }

            var file = PisaraReadingTool.Value(Environment.GetCommandLineArgs(), Flag);
            if (string.IsNullOrEmpty(file) || !File.Exists(file))
            {
                Debug.LogError("Home check: file not found.");
                Application.Quit(2);
                yield break;
            }

            var folder = Path.GetDirectoryName(Path.GetFullPath(file));
            var lines = File.ReadAllLines(file);
            var results = new StringBuilder();

            // Let the persona, the keepers and the chat load first.
            yield return new WaitForSecondsRealtime(12f);
            var chat = GetComponent<ChatPanel>();
            var home = GetComponent<HomeKeeper>();
            var settings = GetComponent<SettingsPanel>();
            if (chat == null || home == null || settings == null)
            {
                Debug.LogError("Home check: the chat, home keeper or settings are missing.");
                Application.Quit(3);
                yield break;
            }

            var step = 0;
            foreach (var raw in lines)
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    continue;
                step++;
                var space = line.IndexOf(' ');
                var command = space < 0 ? line : line.Substring(0, space);
                var rest = space < 0 ? string.Empty : line.Substring(space + 1).Trim();
                Debug.Log("Home check: step " + step + " (" + command + ").");
                results.Append("## step ").Append(step).Append(": ").Append(line).Append('\n');

                switch (command)
                {
                    case "move-in":
                    {
                        var parts = rest.Split(' ');
                        var move = home.MoveIn(parts[0], parts.Length > 1 ? parts[1] : HomeFramings.Default);
                        results.Append("move: ").Append(move.Kind).Append('\n');
                        WriteBlock(results);
                        break;
                    }
                    case "move-out":
                        results.Append("move: ").Append(home.MoveOut().Kind).Append('\n');
                        WriteBlock(results);
                        break;
                    case "persona":
                        ((IPersonaHost)settings).UsePersona(rest);
                        yield return new WaitForSecondsRealtime(4f);
                        results.Append("persona now: ").Append(settings.CurrentSettings.PersonaId)
                            .Append(", lives at home: ").Append(HomeNow.LivesAtHome).Append('\n');
                        break;
                    case "private":
                        settings.CurrentSettings.PrivateMode = rest == "on";
                        yield return new WaitForSecondsRealtime(1f);
                        break;
                    case "clear":
                        chat.ClearTranscript();
                        break;
                    case "wait":
                        float seconds;
                        if (float.TryParse(rest, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out seconds))
                            yield return new WaitForSecondsRealtime(seconds);
                        break;
                    case "clock":
                    {
                        DateTime at;
                        if (rest == "off")
                            HomeKeeper.ClockOverride = null;
                        else if (DateTime.TryParseExact(rest, "yyyy-MM-ddTHH:mm", System.Globalization.CultureInfo.InvariantCulture,
                                     System.Globalization.DateTimeStyles.AssumeLocal, out at))
                            HomeKeeper.ClockOverride = at;
                        else
                        {
                            results.Append("clock: use yyyy-MM-ddTHH:mm or off\n");
                            break;
                        }

                        home.Tick();
                        results.Append("world: ").Append(home.WorldLogLine).Append('\n');
                        WriteBlock(results);
                        break;
                    }
                    case "away":
                    {
                        double awayHours;
                        if (!double.TryParse(rest, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out awayHours))
                            awayHours = 8d;
                        var memories = MemoryRuntime.Store;
                        var awayNow = DateTime.UtcNow;
                        var awayPrivate = settings.CurrentSettings.PrivateMode;
                        // As her arrival does (PisaraReadingKeeper): one of her threads first, else a moment at the home.
                        var awayEvent = WorldMemory.ResolveThread(memories, awayHours * 3600d, UnityEngine.Random.value, awayNow, awayPrivate);
                        var awayKind = "thread";
                        if (awayEvent.Happened)
                            home.ThreadResolved(settings.CurrentSettings.PersonaId, awayEvent.ThreadId);
                        else
                        {
                            awayEvent = home.AwayMoment(settings.CurrentSettings.PersonaId, memories, awayNow, awayPrivate);
                            awayKind = "home moment";
                        }

                        if (awayEvent.Happened)
                            WorldPromptNow.SetAway(awayEvent.PromptLine, awayEvent.Text);
                        results.Append("away ").Append(awayHours.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)).Append(" h: ")
                            .Append(awayEvent.Happened ? awayKind + ": " + awayEvent.Text : "nothing").Append('\n');
                        break;
                    }
                    case "need":
                        results.Append("need ").Append(rest).Append(": ").Append(home.UseNeedAction(rest) ?? "nothing to do").Append('\n');
                        WriteBlock(results);
                        break;
                    case "needs":
                        settings.SetHomeNeeds(rest == "on");
                        yield return new WaitForSecondsRealtime(0.5f);
                        home.Tick();
                        WriteBlock(results);
                        break;
                    case "say":
                    {
                        if (!chat.SubmitUserText(rest))
                        {
                            results.Append("the chat did not take it\n");
                            break;
                        }

                        var waited = 0f;
                        yield return null;
                        while (chat.TranscriptBusy && waited < ReplyTimeoutSeconds)
                        {
                            waited += Time.unscaledDeltaTime;
                            yield return null;
                        }

                        yield return new WaitForSecondsRealtime(1f);
                        var name = "transcript-" + step.ToString("00") + ".json";
                        File.WriteAllText(Path.Combine(folder, name), chat.ExportTranscript() ?? string.Empty, Encoding.UTF8);
                        results.Append("reply after ").Append(waited.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture))
                            .Append(" s, transcript ").Append(name).Append('\n');
                        break;
                    }
                    default:
                        results.Append("unknown step\n");
                        break;
                }
            }

            results.Append("## her room memories (").Append(settings.CurrentSettings.PersonaId).Append(")\n");
            var store = MemoryRuntime.Store;
            if (store != null)
            {
                foreach (var entry in store.Entries)
                {
                    if (entry != null && entry.origin == MemoryOrigins.Room)
                        results.Append(entry.id).Append(" private=").Append(entry.isPrivate).Append(" | ").Append(entry.text).Append('\n');
                }
            }

            HomeKeeper.ClockOverride = null;
            File.WriteAllText(Path.Combine(folder, "home-check.txt"), results.ToString(), Encoding.UTF8);
            Debug.Log("Home check: done, " + step + " steps.");
            yield return new WaitForSecondsRealtime(1f);
            Application.Quit(0);
        }

        static void WriteBlock(StringBuilder results)
        {
            results.Append("block (").Append(HomeNow.PackId).Append(", ").Append(HomeNow.Framing).Append("):\n")
                .Append(HomeNow.Block).Append('\n');
        }
    }
}
