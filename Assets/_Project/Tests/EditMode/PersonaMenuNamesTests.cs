using AICompanion.Core;
using AICompanion.Settings;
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

        [Test]
        public void MenuName_IsStoredInThePersonaJson_NotInPrefs()
        {
            var persona = new PersonaDefinition { Id = "happi", DisplayName = "Happi", MenuName = "  My Bestie  " };
            persona.Normalize();
            var json = PersonaJson.Write(persona);
            StringAssert.Contains("\"menuName\": \"My Bestie\"", json);
            StringAssert.DoesNotContain("persona.menu.name", json);
            Assert.AreEqual("My Bestie", PersonaJson.Parse(json).MenuName);
        }
    }
}
