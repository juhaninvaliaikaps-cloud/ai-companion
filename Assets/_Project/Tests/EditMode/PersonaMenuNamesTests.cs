using AICompanion.Core;
using NUnit.Framework;

namespace AICompanion.Tests.EditMode
{
    public sealed class PersonaMenuNamesTests
    {
        [Test]
        public void Clean_TrimsAndCapsTheMenuName()
        {
            Assert.AreEqual("My Bestie", PersonaMenuNames.Clean("  My Bestie  "));
            Assert.AreEqual("one line", PersonaMenuNames.Clean("one\r\nline"));
            Assert.AreEqual(string.Empty, PersonaMenuNames.Clean("   "));
            Assert.LessOrEqual(PersonaMenuNames.Clean(new string('x', 100)).Length, PersonaMenuNames.MaxLength);
        }
    }
}
