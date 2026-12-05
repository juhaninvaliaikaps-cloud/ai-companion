using AICompanion.AI;
using AICompanion.Core;
using AICompanion.UI;
using NUnit.Framework;

namespace AICompanion.Tests.EditMode
{
    /// <summary>
    /// JUH-286: a switch from private to public mode is a session boundary (JUH-188) that cuts
    /// the private lines out of the window. The next public request still gets the JUH-177
    /// sentence once, from a flag carried across the boundary, and still no private text.
    /// The steps below follow ChatPanel: SyncPrivacy notes the switch, EndSession moves the
    /// session start past the lines, SessionBeforeSend sets HistoryStart, TrySend asks for the sentence.
    /// </summary>
    public sealed class PrivateChapterSwitchTests
    {
        /// <summary>Everything the request would send: the system prompt and every message.</summary>
        static string Join(ChatRequest request)
        {
            var text = (request.SystemPrompt ?? string.Empty) + "\n";
            for (var i = 0; i < request.Messages.Count; i++)
                text += request.Messages[i].Content + "\n";
            return text;
        }

        /// <summary>A private chapter: one exchange in private mode, noted as intimate.</summary>
        static ChatConversation PrivateChapterOf(PrivateChapter chapter)
        {
            var conversation = new ChatConversation { MarkLocalNow = true };
            Assert.IsTrue(conversation.TryBeginSend("my secret plan", "persona", 0.5f, 64, out var _));
            conversation.Complete(ChatResult.Success("I'll keep it."));
            chapter.Note(LandingEvent.Neutral, DesireHeat.Hot, "neutral", CompanionMood.Content, false);
            return conversation;
        }

        /// <summary>The user switches to public: SyncPrivacy's note, then the boundary cuts the window.</summary>
        static int SwitchToPublicWithBoundary(ChatConversation conversation, PrivateChapter chapter, int sessionStart)
        {
            conversation.MarkLocalNow = false;
            chapter.NoteSwitch(false, conversation.AnyLocalOnlyFrom(sessionStart));
            // EndSession -> DropSession: the new session starts after every line so far.
            sessionStart = conversation.Lines.Count;
            conversation.HistoryStart = 0;
            conversation.AddSystem(PrivateChapterPrompt.SwitchNote(false, PrivateChapterHint.WhatKind));
            return sessionStart;
        }

        /// <summary>One public send as TrySend makes it. Returns the sentence; the request comes out.</summary>
        static string PublicSend(ChatConversation conversation, PrivateChapter chapter, PrivateChapterHint hint,
            int sessionStart, string text, out ChatRequest request)
        {
            conversation.HistoryStart = sessionStart;
            var sentence = chapter.ForPublicSend(hint, conversation.AnyLocalOnlyInWindow);
            var prompt = "persona";
            if (sentence.Length > 0)
                prompt += "\n\n" + sentence;
            Assert.IsTrue(conversation.TryBeginSend(text, prompt, 0.5f, 64, out request, new ChatTurnOptions { OmitLocalOnly = true }));
            conversation.Complete(ChatResult.Success("Hi."));
            return sentence;
        }

        [Test]
        public void SwitchThatEndsTheSession_TheNextPublicSendGetsTheSentenceOnce_AndNoPrivateText()
        {
            var chapter = new PrivateChapter();
            var conversation = PrivateChapterOf(chapter);
            var sessionStart = SwitchToPublicWithBoundary(conversation, chapter, 0);

            conversation.HistoryStart = sessionStart;
            Assert.IsFalse(conversation.AnyLocalOnlyInWindow, "JUH-188: the boundary cut the private lines out of the window");
            Assert.IsTrue(chapter.CarriedOver, "only the flag crossed the boundary");

            var sentence = PublicSend(conversation, chapter, PrivateChapterHint.WhatKind, sessionStart, "hello", out var first);
            Assert.AreEqual(PrivateChapterPrompt.Intimate, sentence, "the kind seen in private still decides the sentence");
            var sent = Join(first);
            StringAssert.Contains(PrivateChapterPrompt.Intimate, sent);
            StringAssert.DoesNotContain("secret plan", sent);
            StringAssert.DoesNotContain("keep it", sent);
            Assert.IsFalse(chapter.CarriedOver, "used up by the send that carried it");

            var again = PublicSend(conversation, chapter, PrivateChapterHint.WhatKind, sessionStart, "and now?", out var second);
            Assert.AreEqual(string.Empty, again, "once only: the next public send has no private lines and no flag");
            StringAssert.DoesNotContain("private", Join(second));
            Assert.IsFalse(chapter.Known, "and the chapter is forgotten");
        }

        [Test]
        public void SwitchThatKeepsTheSession_TheLinesStayInTheWindow_AndTheFlagAddsNothingLater()
        {
            // The switch did not end the session (a reply was still running, say), so the
            // private lines are still in the window and JUH-177's own path writes the sentence.
            var chapter = new PrivateChapter();
            var conversation = PrivateChapterOf(chapter);
            conversation.MarkLocalNow = false;
            chapter.NoteSwitch(false, conversation.AnyLocalOnlyFrom(0));
            const int sessionStart = 0;

            var first = PublicSend(conversation, chapter, PrivateChapterHint.WhatKind, sessionStart, "hello", out var request);
            Assert.AreEqual(PrivateChapterPrompt.Intimate, first);
            StringAssert.DoesNotContain("secret plan", Join(request), "the public request still leaves the private lines out");
            Assert.IsFalse(chapter.CarriedOver, "every public send uses up the flag");
            Assert.AreEqual(PrivateChapterPrompt.Intimate,
                PublicSend(conversation, chapter, PrivateChapterHint.WhatKind, sessionStart, "still here?", out var _),
                "while the lines are in the window the sentence stays, as before");

            // Later a long pause ends the session: no lines, no flag, no sentence.
            var afterPause = conversation.Lines.Count;
            Assert.AreEqual(string.Empty,
                PublicSend(conversation, chapter, PrivateChapterHint.WhatKind, afterPause, "back again", out var _));
        }

        [Test]
        public void Nothing_SendsNoSentence_AfterASwitch_AndUsesUpTheFlag()
        {
            var chapter = new PrivateChapter();
            var conversation = PrivateChapterOf(chapter);
            var sessionStart = SwitchToPublicWithBoundary(conversation, chapter, 0);

            var sentence = PublicSend(conversation, chapter, PrivateChapterHint.Nothing, sessionStart, "hello", out var request);
            Assert.AreEqual(string.Empty, sentence, "Nothing: the public model is not told anything happened");
            var sent = Join(request);
            StringAssert.DoesNotContain(PrivateChapterPrompt.Happened, sent);
            StringAssert.DoesNotContain(PrivateChapterPrompt.Intimate, sent);
            StringAssert.DoesNotContain("secret plan", sent);
            Assert.IsFalse(chapter.CarriedOver);

            // Changing the setting afterwards does not bring it back for this chapter.
            Assert.AreEqual(string.Empty,
                PublicSend(conversation, chapter, PrivateChapterHint.WhatKind, sessionStart, "again", out var _));
        }

        [Test]
        public void ThatItHappened_AfterASwitch_SaysOnlyThat()
        {
            var chapter = new PrivateChapter();
            var conversation = PrivateChapterOf(chapter);
            var sessionStart = SwitchToPublicWithBoundary(conversation, chapter, 0);
            Assert.AreEqual(PrivateChapterPrompt.Happened,
                PublicSend(conversation, chapter, PrivateChapterHint.ThatItHappened, sessionStart, "hello", out var _));
        }

        [Test]
        public void OnlyASwitchToPublic_WithPrivateLinesInThisSession_CarriesTheChapter()
        {
            var chapter = new PrivateChapter();
            chapter.NoteSwitch(true, true);
            Assert.IsFalse(chapter.CarriedOver, "a switch into private mode carries nothing");
            chapter.NoteSwitch(false, false);
            Assert.IsFalse(chapter.CarriedOver, "a public switch with no private lines carries nothing");

            // A private chapter that a long pause already ended is an earlier session: the switch
            // looks only from this session's first line, so it carries nothing.
            var conversation = PrivateChapterOf(chapter);
            var sessionStart = conversation.Lines.Count;
            conversation.MarkLocalNow = false;
            conversation.HistoryStart = 0;
            Assert.IsTrue(conversation.AnyLocalOnlyFrom(0));
            Assert.IsFalse(conversation.AnyLocalOnlyFrom(sessionStart));
            chapter.NoteSwitch(false, conversation.AnyLocalOnlyFrom(sessionStart));
            Assert.IsFalse(chapter.CarriedOver);
        }

        [Test]
        public void TheFlagWaitsForAPublicSend_AndAClearForgetsIt()
        {
            var chapter = new PrivateChapter();
            var conversation = PrivateChapterOf(chapter);
            SwitchToPublicWithBoundary(conversation, chapter, 0);
            Assert.IsTrue(chapter.CarriedOver, "private sends never ask for the sentence, so the flag waits for a public one");

            chapter.Reset();
            Assert.IsFalse(chapter.CarriedOver, "a cleared chat has no private chapter left to mention");
            Assert.AreEqual(string.Empty, chapter.ForPublicSend(PrivateChapterHint.WhatKind, false));
        }
    }
}
