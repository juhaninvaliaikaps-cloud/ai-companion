using System.IO;
using System.Text.RegularExpressions;
using AICompanion.Core;
using NUnit.Framework;
using UnityEngine;

namespace AICompanion.Tests.EditMode
{
    /// <summary>
    /// JUH-250 phase 4: placing a gift by hand (Jussi, 2026-12-05), and the review's log rule: where her
    /// feeling came from is logged, never the phrase.
    /// </summary>
    public sealed class RoomPlacingTests
    {
        static RoomCatalog Catalog()
        {
            var path = Path.Combine(Application.dataPath, "_Project/Resources/HerRoom/v2/room_catalog.json");
            return RoomCatalog.Parse(File.ReadAllText(path));
        }

        static Vector2 Centre(RoomPlacing placing, string id)
        {
            for (var i = 0; i < placing.Count; i++)
            {
                if (placing[i].Id == id)
                    return placing[i].Draw.center;
            }

            Assert.Fail("no target " + id);
            return Vector2.zero;
        }

        [Test]
        public void Begin_MakesOneTargetPerAllowedSpot_AtWhereTheItemWouldDraw()
        {
            var catalog = Catalog();
            var placing = new RoomPlacing();
            Assert.IsTrue(placing.Begin(catalog, GiftKinds.PottedPlant));
            Assert.IsTrue(placing.Active);
            Assert.AreEqual(GiftKinds.PottedPlant, placing.PieceId);
            Assert.AreEqual(2, placing.Count);
            for (var i = 0; i < placing.Count; i++)
            {
                var placed = catalog.PlaceAt(GiftKinds.PottedPlant, placing[i].Id);
                Assert.AreEqual(RoomCatalog.RectOf(placed), placing[i].Draw, "the preview stands at its real anchor");
                Assert.AreEqual(catalog.FindSpot(GiftKinds.PottedPlant, placing[i].Id).on, placing[i].On, "and on its piece, for the draw order");
                Assert.GreaterOrEqual(placing[i].Hit.width, RoomPlacing.MinHit);
                Assert.GreaterOrEqual(placing[i].Hit.height, RoomPlacing.MinHit);
                Assert.IsTrue(placing[i].Hit.Contains(placing[i].Draw.center));
            }

            Assert.IsFalse(new RoomPlacing().Begin(catalog, "room_lamp"), "a piece with no spots can't be placed");
            Assert.IsFalse(new RoomPlacing().Begin(catalog, "no_such_item"));
        }

        [Test]
        public void Hover_FindsTheSpotUnderThePointer_AndReportsOnlyChanges()
        {
            var placing = new RoomPlacing();
            placing.Begin(Catalog(), GiftKinds.PottedPlant);
            var bench = Centre(placing, "bench");
            var desk = Centre(placing, "desk");

            Assert.AreEqual(-1, placing.Hovered);
            Assert.IsFalse(placing.Hover(new Vector2(0.5f, 0.5f)), "the middle of the room is no spot");
            Assert.IsTrue(placing.Hover(bench));
            Assert.AreEqual("bench", placing[placing.Hovered].Id);
            Assert.IsFalse(placing.Hover(bench + new Vector2(0.001f, 0f)), "still the bench: nothing to redraw");
            Assert.IsTrue(placing.Hover(desk));
            Assert.AreEqual("desk", placing[placing.Hovered].Id);
            Assert.IsTrue(placing.Hover(new Vector2(0.5f, 0.5f)));
            Assert.AreEqual(-1, placing.Hovered);
        }

        [Test]
        public void Click_OnASpotPlaces_OutsideDoesNothing_EscCancels()
        {
            var catalog = Catalog();
            var placing = new RoomPlacing();
            placing.Begin(catalog, GiftKinds.PottedPlant);
            Assert.AreEqual(PlacingResult.None, placing.Click(new Vector2(0.5f, 0.5f)), "outside every spot");
            Assert.IsTrue(placing.Active, "still placing");

            Assert.AreEqual(PlacingResult.Placed, placing.Click(Centre(placing, "desk")));
            Assert.AreEqual("desk", placing.Chosen);
            Assert.IsFalse(placing.Active, "placing ends");
            Assert.AreEqual(0, placing.Count);
            Assert.AreEqual(PlacingResult.None, placing.Click(new Vector2(0.5f, 0.5f)), "not placing any more");

            placing.Begin(catalog, GiftKinds.PottedPlant);
            Assert.IsNull(placing.Chosen, "a new placing starts fresh");
            Assert.AreEqual(PlacingResult.Cancelled, placing.Cancel());
            Assert.IsFalse(placing.Active);
            Assert.IsNull(placing.Chosen);
            Assert.AreEqual(PlacingResult.None, placing.Cancel(), "once");
        }

        [Test]
        public void ItWorksForAnyPieceWithSpots_SoFurnitureCanUseItLater()
        {
            var placing = new RoomPlacing();
            Assert.IsTrue(placing.Begin(Catalog(), "room_bed"), "her bed has its default spot");
            Assert.AreEqual(1, placing.Count);
            Assert.AreEqual(RoomCatalog.DefaultSpot, placing[0].Id);
        }

        // ---- the log rule -------------------------------------------------------------------

        [Test]
        public void Likes_SaysWhereTheReasonCameFrom()
        {
            var words = GiftKinds.WordsFor(Catalog().Find(GiftKinds.PottedPlant));
            var sheet = new CharacterSheet();
            string reason;
            GiftReasonSource source;
            GiftLikes.Judge(sheet, null, words, out reason, out source);
            Assert.AreEqual(GiftReasonSource.None, source);

            sheet.landing.winsHerOver.Add("A plant for her desk");
            GiftLikes.Judge(sheet, null, words, out reason, out source);
            Assert.AreEqual(GiftReasonSource.WinsHerOver, source);

            sheet.landing.touchy.Add("She kills every houseplant");
            GiftLikes.Judge(sheet, null, words, out reason, out source);
            Assert.AreEqual(GiftReasonSource.Touchy, source);

            GiftLikes.Judge(new CharacterSheet(), "She loves gardening.", words, out reason, out source);
            Assert.AreEqual(GiftReasonSource.Description, source);
            var backstory = new CharacterSheet();
            backstory.world.backstory.Add("She has always loved her grandmother's garden.");
            GiftLikes.Judge(backstory, "A shy student.", words, out reason, out source);
            Assert.AreEqual(GiftReasonSource.Backstory, source);
        }

        [Test]
        public void TheGiftCode_NeverLogsTheReason()
        {
            var path = Path.Combine(Application.dataPath, "_Project/Scripts/UI/NewUI/HerRoomGifts.cs");
            var source = File.ReadAllText(path);
            foreach (Match log in Regex.Matches(source, @"Debug\.Log(Warning|Error)?\((?:[^;]|\n)*?\);"))
                StringAssert.DoesNotContain("reason", log.Value, "a log line must not print the reason: " + log.Value);
        }
    }
}
