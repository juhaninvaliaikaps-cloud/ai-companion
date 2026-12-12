using System.Collections.Generic;
using AICompanion.AI;
using AICompanion.Core;
using AICompanion.Memory;
using NUnit.Framework;

namespace AICompanion.Tests.EditMode
{
    public class MemoryCiteTests
    {
        static List<MemoryCiteSpan> Spans(string raw, out string visible)
        {
            var spans = new List<MemoryCiteSpan>();
            visible = MemoryCiteMarkup.Strip(raw, spans);
            return spans;
        }

        [Test]
        public void Strip_RemovesMarkersAndKeepsTheWrappedWords()
        {
            var spans = Spans("Oh! [[mem:r2]]Biscotto, the teal Vespa[[/mem]] is finally running?", out var visible);

            Assert.AreEqual("Oh! Biscotto, the teal Vespa is finally running?", visible);
            Assert.AreEqual(1, spans.Count);
            Assert.AreEqual(2, spans[0].Alias);
            Assert.AreEqual("Biscotto, the teal Vespa", spans[0].Phrase);
        }

        [Test]
        public void Strip_DropsStrayAndMalformedMarkersWithoutSpans()
        {
            Assert.AreEqual(0, Spans("A [[/mem]]close and [[mem:x]]bad alias[[/mem]].", out var visible).Count);
            Assert.AreEqual("A close and bad alias.", visible);
            Assert.AreEqual(0, Spans("Open [[mem:r1]]never closed", out visible).Count);
            Assert.AreEqual("Open never closed", visible);
            Assert.AreEqual("Keep [[mem:not a header at all]] text", MemoryCiteMarkup.Strip("Keep [[mem:not a header at all]] text", null));
        }

        [Test]
        public void StreamFilter_NeverShowsAMarkerEvenWhenSplitAcrossPieces()
        {
            var filter = new MemoryCiteStreamFilter();
            var shown = "";
            foreach (var piece in new[] { "I still think about ", "[", "[me", "m:r", "1]", "]your teal ", "Vespa[[/", "mem", "]] today." })
            {
                var delta = filter.Push(piece);
                StringAssert.DoesNotContain("[", delta);
                shown += delta;
            }
            shown += filter.Flush();

            Assert.AreEqual("I still think about your teal Vespa today.", shown);
        }

        [Test]
        public void StreamFilter_ReleasesOrdinaryBrackets()
        {
            var filter = new MemoryCiteStreamFilter();
            var shown = filter.Push("Item [") + filter.Push("3] is fine");
            Assert.AreEqual("Item [3] is fine", shown + filter.Flush());
        }

        static ChatMemorySources Sources(params string[] texts)
        {
            var sources = new ChatMemorySources("memory-happi.json");
            for (var i = 0; i < texts.Length; i++)
                sources.Add("id" + (i + 1), texts[i], false, false);
            return sources;
        }

        [Test]
        public void Verify_AcceptsADistinctiveDetailFromTheCitedEntry()
        {
            var sources = Sources("Likes oat milk in coffee.", "The neighbour Aurelio restores a teal 1962 Vespa called Biscotto.");
            var reply = "Did Aurelio get the teal Vespa running yet?";
            var spans = new List<MemoryCiteSpan> { new MemoryCiteSpan { Alias = 2, Phrase = "the teal Vespa" } };

            var links = sources.Verify(reply, spans, new[] { "Any news from next door?" }, null);

            Assert.AreEqual(1, links.Length);
            Assert.AreEqual("id2", links[0].id);
            Assert.AreEqual("the teal Vespa", links[0].phrase);
        }

        [Test]
        public void Verify_RejectsWhatTheUserSaidInTheRequestWindow()
        {
            var sources = Sources("The neighbour restores a teal Vespa.");
            var spans = new List<MemoryCiteSpan> { new MemoryCiteSpan { Alias = 1, Phrase = "your teal Vespa" } };

            var links = sources.Verify("How is your teal Vespa?", spans,
                new[] { "I bought a teal Vespa today.", "Guess what I rode?" }, null);
            Assert.IsNull(links);
        }

        [Test]
        public void Verify_AcceptsADetailFromOutsideTheRequestWindow()
        {
            var sources = Sources("The neighbour restores a teal Vespa.");
            var spans = new List<MemoryCiteSpan> { new MemoryCiteSpan { Alias = 1, Phrase = "your teal Vespa" } };

            // The session said it earlier, but this request's user lines do not.
            var links = sources.Verify("How is your teal Vespa?", spans,
                new[] { "What did you do today?" }, null);
            Assert.AreEqual(1, links.Length);
        }

        [Test]
        public void Verify_AcceptsWhenOnlyOneOfSeveralDetailsWasHeard()
        {
            var sources = Sources("Mittens the cat hates the vacuum.");
            var phrase = "Mittens, the cat who hates the vacuum";
            var spans = new List<MemoryCiteSpan> { new MemoryCiteSpan { Alias = 1, Phrase = phrase } };

            var links = sources.Verify(phrase + ".", spans,
                new[] { "Mittens was sleeping on the sofa." }, null);

            Assert.AreEqual(1, links.Length);
            Assert.AreEqual("id1", links[0].id);
            Assert.AreEqual(phrase, links[0].phrase);
        }

        [Test]
        public void HistoryCitations_UseThisTurnsAliasAndSkipEntriesNotOffered()
        {
            var sources = new ChatMemorySources("memory.json");
            sources.Add("oat", "Likes oat milk.", false, false);
            sources.Add("vespa", "The neighbour restores a teal Vespa.", false, false);
            var vespa = new ChatMemoryLink { store = "memory.json", id = "vespa", phrase = "teal Vespa" };
            var museum = new ChatMemoryLink { store = "memory.json", id = "museum", phrase = "the museum" };
            var messages = new List<ChatMessage>
            {
                new ChatMessage(ChatRole.User, "Hi"),
                new ChatMessage(ChatRole.Assistant, "Your teal Vespa and the museum!"),
                new ChatMessage(ChatRole.User, "Again?"),
            };
            var history = new List<KeyValuePair<string, IReadOnlyList<ChatMemoryLink>>>
            {
                new KeyValuePair<string, IReadOnlyList<ChatMemoryLink>>("Your teal Vespa and the museum!", new[] { vespa, museum }),
            };

            var outgoing = MemoryChatProvider.WithHistoryCitations(messages, history, sources);

            Assert.AreEqual("Your [[mem:r2]]teal Vespa[[/mem]] and the museum!", outgoing[1].Content);
            Assert.AreEqual("Your teal Vespa and the museum!", messages[1].Content);
            Assert.AreSame(messages, MemoryChatProvider.WithHistoryCitations(messages, history, new ChatMemorySources("memory.json")));
        }

        [Test]
        public void Verify_RejectsAPhraseTwoEntriesShareEqually()
        {
            var sources = Sources("Restoring a teal Vespa in the garage.", "Sold the old teal Vespa last spring.");
            var spans = new List<MemoryCiteSpan> { new MemoryCiteSpan { Alias = 1, Phrase = "the teal Vespa" } };

            Assert.IsNull(sources.Verify("How is the teal Vespa?", spans, new string[0], null));
        }

        [Test]
        public void Verify_PrefersTheEntryWithMoreMatchingDetails()
        {
            var sources = Sources("Restoring a teal Vespa in the garage.", "Sold the old Vespa last spring.");
            var spans = new List<MemoryCiteSpan> { new MemoryCiteSpan { Alias = 1, Phrase = "the teal Vespa" } };

            Assert.AreEqual("id1", sources.Verify("How is the teal Vespa?", spans, new string[0], null)[0].id);
        }

        [Test]
        public void Verify_RejectsBadAliasesGenericWordsAndRepeatedPhrases()
        {
            var sources = Sources("We met on Friday at the museum.");
            Assert.IsNull(sources.Verify("See you Friday", new List<MemoryCiteSpan> { new MemoryCiteSpan { Alias = 1, Phrase = "Friday" } }, null, null));
            Assert.IsNull(sources.Verify("The museum", new List<MemoryCiteSpan> { new MemoryCiteSpan { Alias = 4, Phrase = "museum" } }, null, null));
            Assert.IsNull(sources.Verify("museum, museum", new List<MemoryCiteSpan> { new MemoryCiteSpan { Alias = 1, Phrase = "museum" } }, null, null));
        }
    }
}
