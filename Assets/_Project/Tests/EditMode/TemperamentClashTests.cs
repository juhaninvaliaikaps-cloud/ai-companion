using AICompanion.Core;
using NUnit.Framework;

namespace AICompanion.Tests.EditMode
{
    /// <summary>
    /// JUH-246: the approved clash table, strongest-first selection, the prompt placement and
    /// the three-rule local cap.
    /// </summary>
    public sealed class TemperamentClashTests
    {
        static readonly string[] Ids =
        {
            "hints-not-demands",
            "honest-not-pushy",
            "warm-heart-closed-book",
            "sharp-tongue-playful-eyes",
            "fire-steady-core",
            "bold-step-nervous-glance",
            "heart-on-sleeve",
            "sleepy-jokester",
            "all-questions-no-answers",
            "moods-not-words",
        };

        static readonly string[] Prompts =
        {
            "She gets her way through hints and steering, not demands, and keeps coming back to it.",
            "Says exactly what she thinks when it matters, then leaves the choice to you.",
            "She shows care through practical help and noticing what you need, without asking many questions, and changes the subject when it turns to her own feelings.",
            "She jokes with a dry, pointed edge and rarely softens it; when she's fond of you, it shows in the teasing.",
            "She reacts out loud and in the moment, strongly, and stands by it without apologising or second-guessing.",
            "She proposes the plan first, then immediately checks that you're really fine with it, a little unsure of herself.",
            "Shares her feelings freely, then worries about how they landed.",
            "She slips in an unhurried, deadpan joke when the moment fits.",
            "She keeps asking about you, and when you ask about her, she answers in a few words and turns the question back to you.",
            "She doesn't name her feelings, but her replies visibly change in tone and length when something bothers or delights her.",
        };

        static readonly string[] Hovers =
        {
            "Hints, but wants her way",
            "Honest, never pushy",
            "Warm heart, closed book",
            "Sharp tongue, playful eyes",
            "Fire with a steady core",
            "Bold step, nervous glance",
            "Heart on her sleeve",
            "Sleepy jokester",
            "All questions, no answers",
            "Moods say what words don't",
        };

        [Test]
        public void All_CopiesTheApprovedSentenceAndHoverText()
        {
            var all = TemperamentClashes.All;
            Assert.AreEqual(10, all.Count);
            for (var i = 0; i < all.Count; i++)
            {
                Assert.AreEqual(Ids[i], all[i].Id);
                Assert.AreEqual(Prompts[i], all[i].Prompt, "prompt " + (i + 1));
                Assert.AreEqual(Hovers[i], all[i].Hover, "hover " + (i + 1));
                Assert.IsNotNull(TemperamentClashes.ById(Ids[i]));
            }
        }

        [Test]
        public void Active_RequiresBothEndsAndUsesTheStrongestTwo()
        {
            var axes = TemperamentAxes.Neutral();
            axes.Set(TemperamentAxes.Energy, 0);
            axes.Set(TemperamentAxes.Playfulness, 100);
            axes.Set(TemperamentAxes.Directness, 20);
            axes.Set(TemperamentAxes.Assertiveness, 80);

            var active = TemperamentClashes.Active(axes);
            Assert.AreEqual(2, active.Count);
            Assert.AreEqual("sleepy-jokester", active[0].Id, "strength 50 comes first");
            Assert.AreEqual("hints-not-demands", active[1].Id, "table order breaks the tie");

            axes.Set(TemperamentAxes.Directness, 30);
            axes.Set(TemperamentAxes.Assertiveness, 70);
            var boundary = TemperamentClashes.Active(axes);
            Assert.AreEqual(2, boundary.Count, "30/70 is still at the ends");

            axes.Set(TemperamentAxes.Directness, 31);
            Assert.IsFalse(Contains(TemperamentClashes.Active(axes), "hints-not-demands"));
        }

        [Test]
        public void Active_BothHighPairNeedsBothHigh()
        {
            var axes = TemperamentAxes.Neutral();
            axes.Set(TemperamentAxes.Confidence, 80);
            axes.Set(TemperamentAxes.Volatility, 90);
            Assert.IsTrue(Contains(TemperamentClashes.Active(axes), "fire-steady-core"));

            axes.Set(TemperamentAxes.Volatility, 60);
            Assert.IsFalse(Contains(TemperamentClashes.Active(axes), "fire-steady-core"));
        }

        [Test]
        public void PromptBlock_GoesAfterMannerOnBothRoutes()
        {
            var axes = TemperamentAxes.Neutral();
            axes.Set(TemperamentAxes.Directness, 0);
            axes.Set(TemperamentAxes.Assertiveness, 100);
            PersonaMannerNow.Set(axes);
            try
            {
                var prompt = PersonaMannerNow.Append("base prompt");
                var clash = TemperamentClashes.ById("hints-not-demands");
                StringAssert.Contains(clash.Prompt, prompt);
                Assert.Less(prompt.IndexOf("Her manner:", System.StringComparison.Ordinal),
                    prompt.IndexOf(clash.Prompt, System.StringComparison.Ordinal),
                    "the clash follows the manner line");

                var cached = PersonaMannerNow.AppendConversation("voice prompt");
                StringAssert.Contains(clash.Prompt, cached);
                StringAssert.Contains("Temperament clashes:", cached);
            }
            finally
            {
                PersonaMannerNow.Reset();
            }
        }

        [Test]
        public void LocalTurnRule_CapsAtThreeStrongest()
        {
            var axes = TemperamentAxes.Neutral();
            axes.Set(TemperamentAxes.Openness, 20);
            axes.Set(TemperamentAxes.Playfulness, 0);
            axes.Set(TemperamentAxes.Curiosity, 0);
            axes.Set(TemperamentAxes.Directness, 0);
            axes.Set(TemperamentAxes.Assertiveness, 10);

            var rule = PersonaTurnRule.ForLocal(axes);
            Assert.AreEqual("(For this reply: " + PersonaTurnRule.NoJokes + "; "
                + PersonaTurnRule.NoQuestion + "; " + PersonaTurnRule.ObservationFirst + ".)", rule);
            StringAssert.DoesNotContain(PersonaTurnRule.NothingAboutHerself, rule);
            StringAssert.DoesNotContain(PersonaTurnRule.NoNextStep, rule);
        }

        static bool Contains(System.Collections.Generic.IReadOnlyList<TemperamentClash> clashes, string id)
        {
            for (var i = 0; i < clashes.Count; i++)
            {
                if (clashes[i].Id == id)
                    return true;
            }

            return false;
        }
    }
}
