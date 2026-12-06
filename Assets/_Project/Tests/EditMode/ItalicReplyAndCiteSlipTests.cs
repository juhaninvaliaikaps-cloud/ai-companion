using System.Collections.Generic;
using AICompanion.Core;
using AICompanion.NewUI.VisualNovel;
using AICompanion.Voice;
using NUnit.Framework;

namespace AICompanion.Tests.EditMode
{
    /// <summary>
    /// JUH-287: single-bracket memory citations from local models, and "emote mode" replies written
    /// entirely inside *asterisks* that were shown but never spoken.
    /// </summary>
    public sealed class ItalicReplyAndCiteSlipTests
    {
        // ---- memory citation slips ---------------------------------------------------------------

        [Test]
        public void SingleBracketMarkers_FromTheQaRun_NeverReachTheReply()
        {
            var raw = "That was [mem:r5]significant for me, and [mem:r3]less lonely too. I [mem:r4]find it [mem:r2]efficient.";
            var spans = new List<MemoryCiteSpan>();

            var visible = MemoryCiteMarkup.Strip(raw, spans);

            Assert.AreEqual("That was significant for me, and less lonely too. I find it efficient.", visible);
            Assert.IsEmpty(spans, "an opening that is never closed is removed, not guessed at");
        }

        [Test]
        public void SlippedMarkers_WithAClose_StillMakeASpan()
        {
            foreach (var raw in new[]
            {
                "Your [mem:r2]teal Vespa[/mem] again!",
                "Your [[mem:r2]teal Vespa[[/mem] again!",
                "Your [mem:r2]]teal Vespa[/mem]] again!",
                "Your [[mem:r2]]teal Vespa[/mem] again!",
            })
            {
                var spans = new List<MemoryCiteSpan>();
                Assert.AreEqual("Your teal Vespa again!", MemoryCiteMarkup.Strip(raw, spans), raw);
                Assert.AreEqual(1, spans.Count, raw);
                Assert.AreEqual(2, spans[0].Alias, raw);
                Assert.AreEqual("teal Vespa", spans[0].Phrase, raw);
            }
        }

        [Test]
        public void OrdinaryBrackets_AndLongHeaders_StayText()
        {
            Assert.AreEqual("Item [3] and [memo] stay.", MemoryCiteMarkup.Strip("Item [3] and [memo] stay.", null));
            Assert.AreEqual("Keep [mem:not a header at all] text", MemoryCiteMarkup.Strip("Keep [mem:not a header at all] text", null));
        }

        [Test]
        public void StreamFilter_HoldsASingleBracketMarkerSplitAcrossPieces()
        {
            var filter = new MemoryCiteStreamFilter();
            var shown = "";
            foreach (var piece in new[] { "It felt ", "[", "me", "m:r", "5", "]", "significant", " and [/", "mem", "]", " good. Item [", "3] stays." })
            {
                var delta = filter.Push(piece);
                StringAssert.DoesNotContain("mem", delta);
                shown += delta;
            }

            shown += filter.Flush();
            Assert.AreEqual("It felt significant and good. Item [3] stays.", shown);
        }

        // ---- all-italic replies --------------------------------------------------------------------

        const string EmoteReply = "<animation emotion=\"flustered\" />\n*She leans closer, cheeks warm. I missed you so much today. Come here and hold me?*";

        [Test]
        public void AllInsideAsterisks_OnlyForRepliesWithNothingOutside()
        {
            Assert.IsTrue(ItalicReply.AllInsideAsterisks(EmoteReply));
            Assert.IsFalse(ItalicReply.AllInsideAsterisks("*smiles* Hi there, I missed you."));
            Assert.IsFalse(ItalicReply.AllInsideAsterisks("*nods*"), "a short action is not a reply to speak");
            Assert.IsFalse(ItalicReply.AllInsideAsterisks("Just talking."));
            Assert.IsFalse(ItalicReply.AllInsideAsterisks(null));
        }

        [Test]
        public void SpokenText_KeepsHerWords_AndDropsNarrationAndThoughts()
        {
            Assert.AreEqual("I missed you so much today. Come here and hold me?", ItalicReply.SpokenText(EmoteReply));
            Assert.AreEqual(string.Empty, ItalicReply.SpokenText("*She smiles softly and pulls the blanket over both of you.*"));
            Assert.AreEqual(string.Empty, ItalicReply.SpokenText("*She thinks, \"I want him to stay tonight.\"*"));
            Assert.AreEqual(string.Empty, ItalicReply.SpokenText("*smiles* I missed you so much."), "a reply with spoken words is left alone");
            Assert.AreEqual("Don't stop, please!", ItalicReply.SpokenText("*\"Don't stop, please!\"*"));
        }

        [Test]
        public void ReadsAsSpeech_FirstPersonOrAQuestion_NotThirdPersonNarration()
        {
            Assert.IsTrue(ItalicReply.ReadsAsSpeech("I'm right here."));
            Assert.IsTrue(ItalicReply.ReadsAsSpeech("I’m right here."));
            Assert.IsTrue(ItalicReply.ReadsAsSpeech("Are you staying?"));
            Assert.IsFalse(ItalicReply.ReadsAsSpeech("She brushes my hair aside."));
            Assert.IsFalse(ItalicReply.ReadsAsSpeech("smiles softly at you."));
            Assert.IsFalse(ItalicReply.ReadsAsSpeech("Wow!"), "one word is an exclamation, not a line");
        }

        [Test]
        public void SpeechTurn_SpeaksAnAllItalicReply_AndStillSkipsActions()
        {
            // One italic sentence: the asterisk span is dropped whole, so nothing was queued before.
            var turn = new SpeechTurn();
            turn.Begin(true);
            turn.Append("*I missed you so much today, ");
            turn.Append("come here and hold me*");
            turn.Complete();
            var spoken = new List<string>();
            while (turn.TryTake(out _, out var sentence))
                spoken.Add(sentence);
            CollectionAssert.AreEqual(new[] { "I missed you so much today, come here and hold me" }, spoken);

            turn.Begin(true);
            turn.Append("*nods slowly*");
            turn.Complete();
            Assert.IsFalse(turn.TryTake(out _, out _), "a short action stays silent");

            turn.Begin(true);
            turn.Append("*smiles* Hi there.");
            turn.Complete();
            Assert.IsTrue(turn.TryTake(out _, out var normal));
            Assert.AreEqual("Hi there.", normal);
            Assert.IsFalse(turn.TryTake(out _, out _), "a reply with its own words is spoken as before");
        }

        static List<string> Describe(VnScript script)
        {
            var list = new List<string>();
            foreach (var s in script.Segments)
                list.Add((s.Kind == VnSegmentKind.Narration ? "N:" : "S:") + s.Text);
            return list;
        }

        [Test]
        public void VnParser_FinalAllItalicReply_TurnsHerWordsIntoSpeechLines()
        {
            var script = VnScriptParser.Parse(EmoteReply, true);
            CollectionAssert.AreEqual(new[] { "N:She leans closer, cheeks warm.", "S:I missed you so much today.", "S:Come here and hold me?" }, Describe(script));
            Assert.AreEqual(1, script.Segments[0].Cues.Count, "the cue stays on the first line");

            CollectionAssert.AreEqual(new[] { "N:She leans closer, cheeks warm. I missed you so much today. Come here and hold me?" },
                Describe(VnScriptParser.Parse(EmoteReply + "\n", false)), "while streaming, closed lines don't change");
            CollectionAssert.AreEqual(new[] { "N:smiles", "S:I missed you." }, Describe(VnScriptParser.Parse("*smiles* I missed you.", true)));
            CollectionAssert.AreEqual(new[] { "N:She thinks", "N:\"I want him.\"" }, Describe(VnScriptParser.Parse("*She thinks* \"I want him.\"", true)));
        }

        [Test]
        public void VnPlayer_ReadingTheItalicLine_SwitchesToSpeakingHerWords()
        {
            var voice = new FakeVnVoice { SupportsPrefetch = false };
            var cues = new FakeCues();
            var player = new VnPlayer(voice, cues, new VnTiming
            {
                NarrationSecondsPerChar = 0.01f,
                SilentSpeechSecondsPerChar = 0.01f,
                MinSeconds = 0.5f,
                MaxSeconds = 1f,
                VoiceStartGrace = 1f,
            }) { Mode = VnMode.Auto };
            player.Begin();

            // The single italic line closes while streaming and starts being read, unvoiced.
            player.Update(VnScriptParser.Parse(EmoteReply + "\n", false), false);
            Assert.IsEmpty(voice.Spoken);
            Assert.AreEqual(1, cues.Fired.Count);

            // The finished reply splits it: narration first, then her words, voiced.
            player.Update(VnScriptParser.Parse(EmoteReply, true), true);
            Assert.AreEqual(3, player.Segments.Count);
            Assert.AreEqual(VnSegmentKind.Speech, player.Segments[1].Kind);
            for (var i = 0; i < 400 && !player.Finished; i++)
            {
                player.Tick(0.05f);
                if (voice.IsSpeaking)
                    voice.Finish();
            }

            CollectionAssert.AreEqual(new[] { "I missed you so much today.", "Come here and hold me?" }, voice.Spoken);
            Assert.AreEqual(1, cues.Fired.Count, "the cue fires once, not again on the restart");
        }
    }
}
