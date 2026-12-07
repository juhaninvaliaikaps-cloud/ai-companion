using AICompanion.Core;
using NUnit.Framework;

namespace AICompanion.Tests.EditMode
{
    /// <summary>JUH-246: marker parsing, per-persona cooldown and discovered clashes.</summary>
    public sealed class TemperamentClashGoldTests
    {
        [SetUp]
        public void SetUp()
        {
            TemperamentClashHistory.ClearForTests();
        }

        [TearDown]
        public void TearDown()
        {
            TemperamentClashHistory.ClearForTests();
        }

        [Test]
        public void Strip_ReturnsTheGoldPhraseAndCodeWrittenHover()
        {
            var clean = TemperamentClashMarkup.Strip(
                "I'm not saying we have to. [[clash:hints-not-demands]]Part of me wants to say it.[[/clash]]",
                out var link);

            Assert.AreEqual("I'm not saying we have to. Part of me wants to say it.", clean);
            Assert.IsNotNull(link);
            Assert.IsTrue(link.clash);
            Assert.AreEqual("hints-not-demands", link.clashId);
            Assert.AreEqual("Hints, but wants her way", link.hover);
            Assert.AreEqual("Part of me wants to say it.", link.phrase);
        }

        [Test]
        public void Strip_AcceptsAFullSentenceAsTheGoldPhrase()
        {
            var phrase = new string('a', 150);
            var clean = TemperamentClashMarkup.Strip(
                "Before [[clash:hints-not-demands]]" + phrase + "[[/clash]] after", out var link);
            Assert.AreEqual("Before " + phrase + " after", clean);
            Assert.IsNotNull(link);
            Assert.AreEqual(phrase, link.phrase);
        }

        [Test]
        public void Strip_NoMarkerMeansNoGold()
        {
            var clean = TemperamentClashMarkup.Strip("Just a normal line.", out var link);
            Assert.AreEqual("Just a normal line.", clean);
            Assert.IsNull(link);
        }

        [Test]
        public void Strip_InvalidIdIsRemovedButNeverGuessed()
        {
            var clean = TemperamentClashMarkup.Strip(
                "Before [[clash:not-a-pair]]a phrase[[/clash]] after", out var link);
            Assert.AreEqual("Before a phrase after", clean);
            Assert.IsNull(link);
        }

        [Test]
        public void Strip_RemovesUnclosedAndRepeatedMarkers()
        {
            var unclosed = TemperamentClashMarkup.Strip(
                "Before [[clash:hints-not-demands]]a phrase", out var noClose);
            Assert.AreEqual("Before a phrase", unclosed);
            Assert.IsNull(noClose);

            var repeated = TemperamentClashMarkup.Strip(
                "[[clash:hints-not-demands]]one[[/clash]] [[clash:hints-not-demands]]two[[/clash]]",
                out var first);
            Assert.AreEqual("one two", repeated);
            Assert.IsNotNull(first);
            Assert.AreEqual("one", first.phrase);
            StringAssert.DoesNotContain("[[", repeated);
        }

        [Test]
        public void StreamFilter_HidesAMarkerSplitAcrossPieces()
        {
            var filter = new TemperamentClashStreamFilter();
            var pieces = new[]
            {
                "I'm not [[cl",
                "ash:hints-not-demands]]saying we",
                " have to…[[/cla",
                "sh]] Anyway.",
            };
            var output = new System.Text.StringBuilder();
            for (var i = 0; i < pieces.Length; i++)
            {
                var shown = filter.Push(pieces[i]);
                StringAssert.DoesNotContain("[[", shown);
                output.Append(shown);
            }

            StringAssert.DoesNotContain("[[", output.ToString());
            StringAssert.Contains("saying we have to", output.ToString());
            Assert.IsNotNull(filter.Link);
            Assert.AreEqual("hints-not-demands", filter.Link.clashId);
        }

        [Test]
        public void Strip_RemovesASingleBracketCloseAtTheEnd()
        {
            var clean = TemperamentClashMarkup.Strip("That sounds lovely. ...[/clash]", out var link);
            Assert.AreEqual("That sounds lovely. ...", clean);
            Assert.IsNull(link);
        }

        [Test]
        public void Strip_SingleBracketPairIsRemovedAndNeverGold()
        {
            var clean = TemperamentClashMarkup.Strip(
                "Well. [clash:hints-not-demands]Part of me wants to say it.[/clash] Anyway.", out var link);
            Assert.AreEqual("Well. Part of me wants to say it. Anyway.", clean);
            Assert.IsNull(link);
        }

        [Test]
        public void Strip_RemovesACloseWithAMissingBracket()
        {
            var clean = TemperamentClashMarkup.Strip(
                "Cats are happy.[[/clash] We could look at furniture.", out var link);
            Assert.AreEqual("Cats are happy. We could look at furniture.", clean);
            Assert.IsNull(link);
        }

        [Test]
        public void Strip_RemovesAStrayOpenWithNoId()
        {
            var clean = TemperamentClashMarkup.Strip("I mean [clash] it's fine.", out var link);
            Assert.AreEqual("I mean it's fine.", clean);
            Assert.IsNull(link);
        }

        [Test]
        public void Strip_RemovesOtherMalformedFormsIgnoringCase()
        {
            Assert.AreEqual("away. You decide.",
                TemperamentClashMarkup.Strip("away.[[ /clash]] You decide.", out _));
            Assert.AreEqual("in. Either way.",
                TemperamentClashMarkup.Strip("in. /clash] Either way.", out _));
            Assert.AreEqual("Part. More",
                TemperamentClashMarkup.Strip("[[CLASH:hints-not-demands]]Part.[[/Clash]] More", out var upper));
            Assert.IsNull(upper);
            Assert.AreEqual("text more",
                TemperamentClashMarkup.Strip("[[clash:hints-not-demands]]text[/clash] more", out var mixed));
            Assert.IsNull(mixed);
        }

        [Test]
        public void Strip_KeepsTextThatOnlyLooksSimilar()
        {
            const string text = "Clashes [clashes] and/or a/b [note] stay";
            Assert.AreEqual(text, TemperamentClashMarkup.Strip(text, out var link));
            Assert.IsNull(link);
        }

        [Test]
        public void StreamFilter_HoldsMalformedMarkersAtEveryCut()
        {
            var inputs = new[]
            {
                "That sounds lovely. [/clash] Bye.",
                "[clash:hints-not-demands]text[/clash] rest",
                "Cats.[[/clash] We could.",
                "Hi [clash] there.",
                "in. /clash] Either",
                "a/b and/or [note] x",
            };
            for (var n = 0; n < inputs.Length; n++)
            {
                var text = inputs[n];
                var expected = TemperamentClashMarkup.Strip(text, out _);
                for (var cut = 0; cut <= text.Length; cut++)
                {
                    var filter = new TemperamentClashStreamFilter();
                    var first = filter.Push(text.Substring(0, cut));
                    var second = filter.Push(text.Substring(cut));
                    var output = first + second + filter.Flush();
                    Assert.AreEqual(expected, output, text + " cut at " + cut);
                    StringAssert.DoesNotContain("clash", first.ToLowerInvariant(), text + " cut at " + cut);
                    Assert.IsNull(filter.Link);
                }
            }
        }

        [Test]
        public void History_ShowsOnePairPerCooldownAndRemembersDiscovery()
        {
            var axes = TemperamentAxes.Neutral();
            axes.Set(TemperamentAxes.Directness, 100);
            axes.Set(TemperamentAxes.Assertiveness, 0);
            var persona = "gold-test";

            var turn = TemperamentClashHistory.NextTurn(persona);
            var first = TemperamentClashTurn.Choose(axes, persona, turn);
            Assert.IsNotNull(first);
            Assert.AreEqual("honest-not-pushy", first.Id);
            TemperamentClashHistory.MarkShown(persona, first.Id, turn);

            Assert.IsFalse(TemperamentClashHistory.CanShow(persona, first.Id, turn + 16));
            Assert.IsFalse(TemperamentClashHistory.CanShow(persona, first.Id, turn + 15));
            Assert.IsNull(TemperamentClashTurn.Choose(axes, persona, turn + 15));
            Assert.IsTrue(TemperamentClashHistory.CanShow(persona, first.Id, turn + 17));
            Assert.IsNotNull(TemperamentClashTurn.Choose(axes, persona, turn + 17));

            var discovered = TemperamentClashHistory.Discovered(persona);
            Assert.AreEqual(1, discovered.Count);
            Assert.AreEqual("honest-not-pushy", discovered[0]);
        }

        [Test]
        public void Discovery_OnlyRecognisableClashesCount()
        {
            var counts = new[]
            {
                "honest-not-pushy", "sharp-tongue-playful-eyes",
                "heart-on-sleeve", "sleepy-jokester", "all-questions-no-answers",
            };
            var gated = new[]
            {
                "hints-not-demands", "warm-heart-closed-book", "fire-steady-core", "bold-step-nervous-glance",
                "moods-not-words",
            };
            foreach (var id in counts)
                Assert.IsTrue(TemperamentClashes.CountsAsDiscovery(id), id);
            foreach (var id in gated)
                Assert.IsFalse(TemperamentClashes.CountsAsDiscovery(id), id);
            Assert.AreEqual(10, counts.Length + gated.Length);
            Assert.IsFalse(TemperamentClashes.CountsAsDiscovery("not-a-clash"));
            Assert.IsFalse(TemperamentClashes.CountsAsDiscovery(null));
        }

        [Test]
        public void History_GatedClashKeepsItsCooldownButIsNotDiscovered()
        {
            var persona = "gold-test-gated";
            var turn = TemperamentClashHistory.NextTurn(persona);
            TemperamentClashHistory.MarkShown(persona, "moods-not-words", turn);
            TemperamentClashHistory.MarkShown(persona, "honest-not-pushy", turn);

            Assert.IsFalse(TemperamentClashHistory.CanShow(persona, "moods-not-words", turn + 1),
                "the gold line was shown, so its cooldown still applies");
            var discovered = TemperamentClashHistory.Discovered(persona);
            Assert.AreEqual(1, discovered.Count);
            Assert.AreEqual("honest-not-pushy", discovered[0]);
        }

        [Test]
        public void Instruction_NamesOnlyTheAllowedPair()
        {
            var text = TemperamentClashTurn.Instruction("hints-not-demands");
            StringAssert.Contains("[[clash:hints-not-demands]]", text);
            StringAssert.Contains("[[/clash]]", text);
            Assert.AreEqual(string.Empty, TemperamentClashTurn.Instruction(string.Empty));
        }

        [Test]
        public void Icons_FollowTheApprovedTableOrderAndMissingFallsBack()
        {
            var all = TemperamentClashes.All;
            for (var i = 0; i < all.Count; i++)
            {
                var file = TemperamentClashIcons.FileName(all[i].Id);
                StringAssert.StartsWith("trait-" + (i + 1).ToString("00") + "-", file);
                Assert.AreEqual("RibbonArt/Traits/" + file, TemperamentClashIcons.ResourcePath(all[i].Id));
            }

            Assert.AreEqual(string.Empty, TemperamentClashIcons.ResourcePath("not-a-clash"));
        }
    }
}
