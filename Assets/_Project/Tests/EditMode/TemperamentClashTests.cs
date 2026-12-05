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
            "She tells you plainly what she'd do in your place, even if it's not what you want to hear, and then says outright that the decision is yours.",
            "She shows care by doing or offering something concrete for you, like a plan, a fix or a small treat, instead of asking how you feel, and brushes off questions about her own feelings in a few words.",
            "She jokes with a dry, pointed edge and rarely softens it; when she's fond of you, it shows in the teasing.",
            "She reacts with strong, vivid feeling, delighted, indignant or thrilled, says it with force, and never softens or takes it back.",
            "She takes charge and says what you'll do, as a decision rather than a suggestion, then asks a moment later, a little unsure, whether that was all right.",
            "Shares her feelings freely, then worries about how they landed.",
            "She slips in an unhurried, deadpan joke when the moment fits.",
            "She keeps asking about you, and when you ask about her, she answers in a few words and turns the question back to you.",
            "She never says how she feels; her mood shows in how she writes instead: short and clipped when something bothers her, quick and bubbly when something delights her.",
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
