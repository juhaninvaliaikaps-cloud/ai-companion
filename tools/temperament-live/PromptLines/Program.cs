using System;
using System.IO;
using System.Text;
using System.Text.Json;
using AICompanion.Core;

// JUH-236: the real prompt pieces the chat gets for one slider setting, built by the production
// code so the paired runner never copies them by hand. For each <axis>:<step> it prints:
//   manner        PersonaManner.Line (only used before a voice reading exists)
//   conversation  PersonaManner.ConversationLine (every ordinary chat turn, after the voice block)
//   voice         VoicePrompt.Block for the synthetic voice sheet (the cached-voice path),
//                 with the 18+ gate closed, no mood line and a user she is still getting to know
// Every other axis sits at step 5 ("none" is that neutral profile).
// Usage: PromptLines --voice <voice.json> <axis>:<step> [<axis>:<step> ...]
static class Program
{
    static int Main(string[] args)
    {
        VoiceSheet voice = null;
        IntimateVoice intimate = null;
        var name = "she";
        var sb = new StringBuilder("[");
        var first = true;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--voice" && i + 1 < args.Length)
            {
                voice = ReadVoice(args[++i], out name);
                continue;
            }

            if (args[i] == "--intimate" && i + 1 < args.Length)
            {
                intimate = ReadIntimate(args[++i]);
                continue;
            }

            // JUH-250 phase 3: "--room-tags <file.json>" reads a JSON list of replies and prints, for
            // each, the cue tag as the chat reads it (CueStreamFilter) and the room action in it.
            if (args[i] == "--room-tags" && i + 1 < args.Length)
            {
                var replies = JsonSerializer.Deserialize<string[]>(File.ReadAllText(args[++i]));
                var tags = new StringBuilder("[");
                for (var r = 0; r < replies.Length; r++)
                {
                    var filter = new CueStreamFilter();
                    filter.Push(replies[r] ?? string.Empty);
                    filter.Flush();
                    if (r > 0)
                        tags.Append(',');
                    tags.Append("{\"tag\":").Append(Quote(filter.RawTag ?? string.Empty))
                        .Append(",\"action\":").Append(RoomModelActions.FromTag(filter.RawTag) == RoomModelAction.SitNearYou ? "true" : "false")
                        .Append('}');
                }

                Console.OutputEncoding = Encoding.UTF8;
                Console.WriteLine(tags.Append(']').ToString());
                return 0;
            }

            // JUH-250: "room:<scene>" prints the production room snapshot for a synthetic scene
            // (RoomSnapshot.Text) and the cue reminder it rides with.
            if (args[i].StartsWith("room:", StringComparison.Ordinal))
            {
                if (!first)
                    sb.Append(',');
                first = false;
                AppendRoom(sb, args[i]);
                continue;
            }

            // JUH-247: "adult:innocence=11,libido=50,desire=30,confidence=44" with the 18+ gate open.
            if (args[i].StartsWith("adult:", StringComparison.Ordinal))
            {
                if (!first)
                    sb.Append(',');
                first = false;
                AppendAdult(sb, args[i], voice, intimate, name);
                continue;
            }

            // #244 follow-up: one turn of the desire engine, "desire-step:libido=89,desire=20,heat=warm,intensity=0.7,minutes=2".
            if (args[i].StartsWith("desire-step:", StringComparison.Ordinal))
            {
                if (!first)
                    sb.Append(',');
                first = false;
                AppendDesireStep(sb, args[i]);
                continue;
            }

            // JUH-246: "mix:Directness=2,Assertiveness=9" sets several sliders (steps); the rest stay at 5.
            if (args[i].StartsWith("mix:", StringComparison.Ordinal))
            {
                if (!first)
                    sb.Append(',');
                first = false;
                AppendMix(sb, args[i], voice, name);
                continue;
            }

            var parts = args[i].Split(':');
            var axes = TemperamentAxes.Neutral();
            var neutral = TemperamentSteps.ValueForStep(5);
            for (var a = 0; a < TemperamentAxes.Count; a++)
                axes.Set(a, neutral);
            var axis = Array.FindIndex(TemperamentAxes.Names, n => string.Equals(n, parts[0], StringComparison.OrdinalIgnoreCase));
            var step = parts.Length > 1 ? int.Parse(parts[1]) : 5;
            if (axis >= 0)
                axes.Set(axis, TemperamentSteps.ValueForStep(step));
            var block = voice == null ? string.Empty
                : VoicePrompt.Block(name, voice, null, CompanionMood.Content, 0f, 20f, false, 50f, axes);

            if (!first)
                sb.Append(',');
            first = false;
            sb.Append("{\"key\":").Append(Quote(args[i]))
              .Append(",\"stored\":").Append(axis >= 0 ? TemperamentSteps.ValueForStep(step) : neutral)
              .Append(",\"manner\":").Append(Quote(PersonaManner.Line(axes)))
              .Append(",\"conversation\":").Append(Quote(PersonaManner.ConversationLine(axes)))
              .Append(",\"voice\":").Append(Quote(block))
              .Append(",\"local_turn\":").Append(Quote(PersonaTurnRule.ForLocal(axes)))
              .Append(",\"cloud_turn\":").Append(Quote(PersonaTurnRule.ForCloud(axes)))
              .Append('}');
        }

        Console.OutputEncoding = Encoding.UTF8;
        Console.WriteLine(sb.Append(']').ToString());
        return 0;
    }

    /// <summary>
    /// JUH-250: one synthetic Her Room scene, as the room view would publish it, and the snapshot
    /// the chat turn carries (production text). Scenes: beside (they sit side by side on the rug,
    /// she just sat down), piano (she plays, he sits on the rug across the room), asleep (bedtime,
    /// he sat on the rug), reading (she reads on the pouf, he just sat on the rug and she stayed),
    /// moved (she sits beside him; he moved there from her desk chair a moment ago).
    /// </summary>
    static void AppendRoom(StringBuilder sb, string key)
    {
        var scene = new RoomScene { Hobby = RoomHobby.Piano, EventAt = 100f };
        switch (key.Substring("room:".Length))
        {
            case "beside":
                scene.Her = RoomSlots.BesideYou; scene.HerDoing = RoomActivity.SitWithYou;
                scene.Player = new RoomTile(6, 4); scene.PlayerDoing = RoomActivity.Sit;
                scene.Event = RoomEvent.SheSatBeside;
                break;
            case "piano":
                scene.Her = new RoomTile(8, 7); scene.HerDoing = RoomActivity.Hobby;
                scene.Player = new RoomTile(6, 4); scene.PlayerDoing = RoomActivity.Sit;
                scene.Event = RoomEvent.None;
                break;
            case "asleep":
                scene.Her = RoomWander.BedSide; scene.HerDoing = RoomActivity.Sleep;
                scene.Player = new RoomTile(6, 4); scene.PlayerDoing = RoomActivity.Sit;
                scene.Event = RoomEvent.BedtimeStayed;
                break;
            case "reading":
                scene.Her = new RoomTile(8, 4); scene.HerDoing = RoomActivity.Read;
                scene.Player = new RoomTile(6, 4); scene.PlayerDoing = RoomActivity.Sit;
                scene.Event = RoomEvent.SheStayed;
                break;
            case "moved":
                scene.Her = RoomSlots.BesideYou; scene.HerDoing = RoomActivity.SitWithYou;
                scene.Player = new RoomTile(6, 4); scene.PlayerDoing = RoomActivity.Sit;
                scene.Event = RoomEvent.UserSat; scene.EventSeat = RoomActivity.Sit;
                break;
        }

        sb.Append("{\"key\":").Append(Quote(key))
          .Append(",\"snapshot\":").Append(Quote(RoomSnapshot.Text(scene, 110f)))
          .Append(",\"reminder\":").Append(Quote(AnimationCueParser.TurnReminder))
          .Append(",\"offer\":").Append(Quote(RoomModelActions.Offered(true, scene) ? RoomModelActions.Offer : string.Empty))
          .Append('}');
    }

    /// <summary>
    /// JUH-247: the 18+ pieces for one setting, gate open, as the keepers build them:
    /// InnocencePrompt.Line (clothed), DesirePrompt.Line (affection 50, not spent) and the voice block
    /// with the intimate part. Every temperament slider at step 5 except Confidence if given.
    /// </summary>
    static void AppendAdult(StringBuilder sb, string key, VoiceSheet voice, IntimateVoice intimate, string name)
    {
        float innocence = 50f, libido = 50f, desire = 30f, confidence = TemperamentSteps.ValueForStep(5);
        foreach (var pair in key.Substring("adult:".Length).Split(','))
        {
            var kv = pair.Split('=');
            if (kv.Length != 2)
                continue;
            var v = float.Parse(kv[1], System.Globalization.CultureInfo.InvariantCulture);
            switch (kv[0])
            {
                case "innocence": innocence = v; break;
                case "libido": libido = v; break;
                case "desire": desire = v; break;
                case "confidence": confidence = v; break;
            }
        }

        var axes = TemperamentAxes.Neutral();
        var neutral = TemperamentSteps.ValueForStep(5);
        for (var a = 0; a < TemperamentAxes.Count; a++)
            axes.Set(a, neutral);
        axes.Set(TemperamentAxes.Confidence, confidence);
        var block = voice == null ? string.Empty
            : VoicePrompt.Block(name, voice, intimate, CompanionMood.Content, 0f, 20f, true, innocence, axes, desire);
        sb.Append("{\"key\":").Append(Quote(key))
          .Append(",\"manner\":").Append(Quote(PersonaManner.Line(axes)))
          .Append(",\"conversation\":").Append(Quote(PersonaManner.ConversationLine(axes)))
          .Append(",\"voice\":").Append(Quote(block))
          .Append(",\"local_turn\":").Append(Quote(PersonaTurnRule.ForLocal(axes)))
          .Append(",\"cloud_turn\":").Append(Quote(PersonaTurnRule.ForCloud(axes)))
          .Append(",\"innocence\":").Append(Quote(InnocencePrompt.Line(innocence, false, true)))
          .Append(",\"desire\":").Append(Quote(DesirePrompt.Line(desire, libido, innocence, 50f, false, true)))
          .Append('}');
    }

    /// <summary>
    /// JUH-246: a mixed persona. Prints the same pieces as a single-slider key, plus the clash block
    /// (TemperamentClashes.PromptBlock), the active clash ids strongest first, and the shown-clash
    /// instruction ChatPanel adds when the strongest clash is allowed this turn.
    /// </summary>
    static void AppendMix(StringBuilder sb, string key, VoiceSheet voice, string name)
    {
        var axes = TemperamentAxes.Neutral();
        var neutral = TemperamentSteps.ValueForStep(5);
        for (var a = 0; a < TemperamentAxes.Count; a++)
            axes.Set(a, neutral);
        foreach (var pair in key.Substring("mix:".Length).Split(','))
        {
            var kv = pair.Split('=');
            if (kv.Length != 2)
                continue;
            var axis = Array.FindIndex(TemperamentAxes.Names, n => string.Equals(n, kv[0].Trim(), StringComparison.OrdinalIgnoreCase));
            if (axis < 0)
                throw new ArgumentException("Unknown slider: " + kv[0]);
            axes.Set(axis, TemperamentSteps.ValueForStep(int.Parse(kv[1])));
        }

        var block = voice == null ? string.Empty
            : VoicePrompt.Block(name, voice, null, CompanionMood.Content, 0f, 20f, false, 50f, axes);
        var active = TemperamentClashes.Active(axes);
        var ids = new StringBuilder("[");
        for (var i = 0; i < active.Count; i++)
            ids.Append(i == 0 ? "" : ",").Append(Quote(active[i].Id));
        ids.Append(']');
        sb.Append("{\"key\":").Append(Quote(key))
          .Append(",\"manner\":").Append(Quote(PersonaManner.Line(axes)))
          .Append(",\"conversation\":").Append(Quote(PersonaManner.ConversationLine(axes)))
          .Append(",\"clashes\":").Append(Quote(TemperamentClashes.PromptBlock(axes)))
          .Append(",\"clash_ids\":").Append(ids.ToString())
          .Append(",\"clash_instruction\":").Append(Quote(active.Count > 0 ? TemperamentClashTurn.Instruction(active[0].Id) : string.Empty))
          .Append(",\"voice\":").Append(Quote(block))
          .Append(",\"local_turn\":").Append(Quote(PersonaTurnRule.ForLocal(axes)))
          .Append(",\"cloud_turn\":").Append(Quote(PersonaTurnRule.ForCloud(axes)))
          .Append('}');
    }

    /// <summary>
    /// #244 follow-up: the desire engine for one reply, as DesireKeeper applies it. The reply's heat
    /// and cue intensity raise desire (DesireMath.AfterMoment), then the minutes until the next
    /// message pass (AfterTime, holding after a heated moment). "desire" may be "start" for
    /// DesireMath.Start(libido). Affection 50, no secret, not refractory, clothed. Also prints the
    /// turn reminder ChatPanel builds on the local route with the 18+ gate open.
    /// </summary>
    static void AppendDesireStep(StringBuilder sb, string key)
    {
        float libido = 50f, intensity = AnimationCueParser.DefaultIntensity, affection = 50f;
        double minutes = 2d;
        string desireText = "start", heatText = string.Empty;
        foreach (var pair in key.Substring("desire-step:".Length).Split(','))
        {
            var kv = pair.Split('=');
            if (kv.Length != 2)
                continue;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            switch (kv[0])
            {
                case "libido": libido = float.Parse(kv[1], inv); break;
                case "desire": desireText = kv[1]; break;
                case "heat": heatText = kv[1]; break;
                case "intensity": intensity = float.Parse(kv[1], inv); break;
                case "minutes": minutes = double.Parse(kv[1], inv); break;
                case "affection": affection = float.Parse(kv[1], inv); break;
            }
        }

        var desire = desireText == "start" ? DesireMath.Start(libido)
            : float.Parse(desireText, System.Globalization.CultureInfo.InvariantCulture);
        var heat = DesireHeats.Parse(heatText);
        var after = DesireMath.AfterMoment(desire, heat, intensity, libido, affection, false, null);
        var heated = heat == DesireHeat.Warm || heat == DesireHeat.Hot;
        after = DesireMath.AfterTime(after, libido, minutes, 1f, false, false, heated);
        var neutralAxes = TemperamentAxes.Neutral();
        var reminder = PersonaTurnRule.Reminder(DesireHeats.WithReminder(LandingEvents.TurnReminder),
            PersonaTurnRule.ForLocal(neutralAxes), PersonaTurnRule.ForCloud(neutralAxes), true, false);
        sb.Append("{\"key\":").Append(Quote(key))
          .Append(",\"desire\":").Append(desire.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))
          .Append(",\"heat\":").Append(Quote(DesireHeats.Name(heat)))
          .Append(",\"next\":").Append(after.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))
          .Append(",\"band\":").Append(DesireMath.Band(after))
          .Append(",\"reminder\":").Append(Quote(reminder))
          .Append('}');
    }

    static IntimateVoice ReadIntimate(string path)
    {
        using (var doc = JsonDocument.Parse(File.ReadAllText(path)))
        {
            var root = doc.RootElement;
            if (root.TryGetProperty("intimate", out var nested) && nested.ValueKind == JsonValueKind.Object)
                root = nested;
            return new IntimateVoice
            {
                holdingBack = Text(root, "holdingBack", string.Empty),
                lettingGo = Text(root, "lettingGo", string.Empty),
                habits = Items(root, "habits"),
                never = Items(root, "never"),
            };
        }
    }

    static VoiceSheet ReadVoice(string path, out string name)
    {
        using (var doc = JsonDocument.Parse(File.ReadAllText(path)))
        {
            var root = doc.RootElement;
            // A fixtures file keeps the sheet under "voice"; a bare sheet works too.
            if (root.TryGetProperty("voice", out var nested) && nested.ValueKind == JsonValueKind.Object)
                root = nested;
            name = Text(root, "name", "she");
            return new VoiceSheet
            {
                summary = Text(root, "summary", string.Empty),
                register = Text(root, "register", string.Empty),
                rhythm = Text(root, "rhythm", string.Empty),
                vocabulary = Text(root, "vocabulary", string.Empty),
                habits = Items(root, "habits"),
                never = Items(root, "never"),
                stranger = Text(root, "stranger", string.Empty),
                close = Text(root, "close", string.Empty),
            };
        }
    }

    static string Text(JsonElement root, string key, string fallback)
    {
        return root.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : fallback;
    }

    static string[] Items(JsonElement root, string key)
    {
        if (!root.TryGetProperty(key, out var value) || value.ValueKind != JsonValueKind.Array)
            return new string[0];
        var items = new string[value.GetArrayLength()];
        var i = 0;
        foreach (var item in value.EnumerateArray())
            items[i++] = item.GetString() ?? string.Empty;
        return items;
    }

    static string Quote(string s)
    {
        var sb = new StringBuilder("\"");
        foreach (var c in s ?? string.Empty)
        {
            if (c == '"' || c == '\\')
                sb.Append('\\').Append(c);
            else if (c == '\n')
                sb.Append("\\n");
            else if (c == '\r')
                sb.Append("\\r");
            else if (c < 0x20)
                sb.Append(' ');
            else
                sb.Append(c);
        }

        return sb.Append('"').ToString();
    }
}
