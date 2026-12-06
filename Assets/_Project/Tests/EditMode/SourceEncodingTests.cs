using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace AICompanion.Tests.EditMode
{
    /// <summary>
    /// JUH-292: a script re-saved in the wrong encoding turns UTF-8 characters into mojibake.
    /// PR #280 did this, and the UI showed "\u00E2\u0161\u2122" for the gear and "\u00C3\u2014" for the close
    /// button. This scan catches the pattern before it reaches main. The test writes every
    /// character as an escape, so the scan never flags its own file.
    /// </summary>
    public class SourceEncodingTests
    {
        // The Windows-1252 reading of a UTF-8 continuation byte (0x80-0xBF).
        const string Continuation =
            "[\u0080-\u00BF\u0152\u0153\u0160\u0161\u0178\u017D\u017E\u0192\u02C6\u02DC" +
            "\u2013\u2014\u2018-\u201A\u201C-\u201E\u2020-\u2022\u2026\u2030\u2039\u203A\u20AC\u2122]";

        // A UTF-8 lead byte read as Windows-1252, then its continuation bytes: two-byte
        // characters start with 0xC2-0xDF, three-byte ones with 0xE0-0xEF.
        static readonly Regex Mojibake = new Regex(
            "[\u00C2-\u00DF]" + Continuation + "|[\u00E0-\u00EF]" + Continuation + "{2}",
            RegexOptions.CultureInvariant);

        internal static bool LooksGarbled(string text) => Mojibake.IsMatch(text ?? "");

        [Test]
        public void Detector_CatchesTheCharactersPr280Broke()
        {
            Assert.IsTrue(LooksGarbled("\u00E2\u0161\u2122"), "gear");
            Assert.IsTrue(LooksGarbled("Latest \u00E2\u2020\u201C"), "down arrow");
            Assert.IsTrue(LooksGarbled("Next \u00E2\u20AC\u00BA"), "single guillemet");
            Assert.IsTrue(LooksGarbled("Write a message\u00E2\u20AC\u00A6"), "ellipsis");
            Assert.IsTrue(LooksGarbled("\u00C3\u2014"), "multiplication sign");
            Assert.IsTrue(LooksGarbled("affection \u00C2\u00B7 Compliment"), "middle dot");
            Assert.IsTrue(LooksGarbled("p\u00C3\u00A4iv\u00C3\u00A4"), "Finnish \u00E4");
            // A bare \u00C3 or \u00C2 is garbled too: its second byte shows as a no-break space.
            Assert.IsTrue(LooksGarbled("voil\u00C3\u00A0"), "a with grave");
            Assert.IsTrue(LooksGarbled("10\u00C2\u00A0km"), "no-break space");
        }

        [Test]
        public void Detector_LeavesRealCharactersAlone()
        {
            Assert.IsFalse(LooksGarbled("\u2699 Latest \u2193 Next \u203A message\u2026 \u00D7 \u00B7"));
            Assert.IsFalse(LooksGarbled("p\u00E4iv\u00E4 \u00F6isin \u00C4iti \u00D6rkki \u00C5land"));
            Assert.IsFalse(LooksGarbled("caf\u00E9\u2026 na\u00EFve \u2014 \u201Cquoted\u201D \u2019"));
            Assert.IsFalse(LooksGarbled(null));
        }

        [Test]
        public void EveryProjectScript_HoldsNoMojibake()
        {
            // Every .cs under Assets/_Project: Scripts, Tests and the Editor tools.
            var root = Path.Combine(Application.dataPath, "_Project");
            var found = new List<string>();
            foreach (var file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                var lines = File.ReadAllLines(file, Encoding.UTF8);
                for (var i = 0; i < lines.Length; i++)
                    if (LooksGarbled(lines[i]))
                        found.Add(file.Substring(root.Length + 1).Replace('\\', '/') + ":" + (i + 1));
            }

            Assert.IsEmpty(found, "Broken UTF-8 characters (saved in the wrong encoding). Restore the real " +
                "characters in:\n" + string.Join("\n", found));
        }
    }
}
