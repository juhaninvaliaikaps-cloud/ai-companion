using System;
using System.Collections.Generic;
using System.IO;
using AICompanion.Core;
using NUnit.Framework;
using UnityEngine;

namespace AICompanion.Tests.EditMode
{
    /// <summary>
    /// JUH-250 phase 4: gifts and room memory. What she owns and how she felt (the gift memory) is kept
    /// apart from where it stands; both are encrypted per persona and in wipe and export. The first gift,
    /// a bouquet, stands on one of two allowed surface spots, and the snapshot tells her about it.
    /// </summary>
    public sealed class RoomGiftTests
    {
        static RoomCatalog Catalog()
        {
            var path = Path.Combine(Application.dataPath, "_Project/Resources/HerRoom/v2/room_catalog.json");
            return RoomCatalog.Parse(File.ReadAllText(path));
        }

        // ---- the bouquet in the catalogue -----------------------------------------------------

        [Test]
        public void Bouquet_IsAGift_WithTwoAllowedSurfaceSpots_OnTheBenchAndTheDesk()
        {
            var catalog = Catalog();
            var bouquet = catalog.Find(GiftKinds.Bouquet);
            Assert.IsNotNull(bouquet);
            Assert.IsTrue(bouquet.gift);
            Assert.IsTrue(bouquet.OnSurface);
            Assert.AreEqual("Bouquet", bouquet.label);
            Assert.AreEqual(2, bouquet.spots.Length);
            Assert.AreEqual("room_book_plant_bench", catalog.FindSpot(GiftKinds.Bouquet, "bench").on);
            Assert.AreEqual("room_desk_pc", catalog.FindSpot(GiftKinds.Bouquet, "desk").on);
            Assert.IsNull(catalog.PlaceAt(GiftKinds.Bouquet, "floor"), "only its allowed spots");
            foreach (var piece in catalog.RoomFor(RoomHobby.Piano))
                Assert.AreNotEqual(GiftKinds.Bouquet, piece.id, "not in the room until it's given");
        }

        [Test]
        public void Bouquet_StandsOnThePieceItsSpotNames_AndIsDrawnInFrontOfIt()
        {
            var catalog = Catalog();
            var room = catalog.RoomFor(RoomHobby.Piano);
            foreach (var spot in new[] { "bench", "desk" })
            {
                var placed = catalog.PlaceAt(GiftKinds.Bouquet, spot);
                Assert.IsNotNull(placed, spot);
                Assert.AreEqual(spot, placed.Spot);
                var under = catalog.FindSpot(GiftKinds.Bouquet, spot).on;
                RoomPiece support = null;
                foreach (var piece in room)
                {
                    if (piece.id == under)
                        support = piece;
                }

                Assert.IsNotNull(support, spot);
                var feet = new Vector2(placed.defaultAnchorRoomPx[0] / catalog.Canvas.x, placed.defaultAnchorRoomPx[1] / catalog.Canvas.y);
                Assert.IsTrue(RoomCatalog.RectOf(support).Contains(feet), spot + ": its feet are on the " + under);
                var withGift = new List<RoomPiece>(room) { placed };
                Assert.Greater(RoomCatalog.DepthOf(placed, withGift), RoomCatalog.DepthOf(support, withGift), spot + ": drawn in front");
            }
        }

        // ---- memory apart from placement ------------------------------------------------------

        [Test]
        public void Gift_IsRememberedOnce_MovingItChangesOnlyWhereItStands()
        {
            var book = new GiftBook();
            var given = new DateTime(2026, 12, 5, 18, 0, 0, DateTimeKind.Utc);
            var gift = book.Give(GiftKinds.Bouquet, given, GiftFeeling.Loves, "fresh flowers");
            Assert.AreEqual(GiftMemory.FromUser, gift.giver);
            Assert.AreEqual(given, gift.GivenUtc);
            Assert.AreEqual(GiftFeeling.Loves, gift.Feeling);
            Assert.AreSame(gift, book.FirstOf(GiftKinds.Bouquet));

            var places = new RoomPlacements();
            places.Place(gift.id, "bench");
            var memoryBefore = book.ToJson();
            places.Place(gift.id, "desk");
            Assert.AreEqual("desk", places.SpotOf(gift.id));
            Assert.AreEqual(1, places.placed.Count, "moved, not copied");
            Assert.AreEqual(memoryBefore, book.ToJson(), "moving never rewrites the memory");
        }

        [Test]
        public void Placement_OneGiftPerSpot()
        {
            var places = new RoomPlacements();
            places.Place("a", "desk");
            places.Place("b", "desk");
            Assert.IsNull(places.SpotOf("a"), "the desk spot holds one gift");
            Assert.AreEqual("desk", places.SpotOf("b"));
            places.Remove("b");
            Assert.AreEqual(0, places.placed.Count);
        }

        [Test]
        public void Stores_ArePerPersona_Encrypted_AndInWipeAndExport()
        {
            var folder = Path.Combine(Path.GetTempPath(), "juh250-gifts-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var gifts = RoomGiftStore.FileFor(folder, "Lola");
                var places = RoomPlacementStore.FileFor(folder, "Lola");
                Assert.AreEqual("room-gifts-lola.json", Path.GetFileName(gifts));
                Assert.AreEqual("room-places-lola.json", Path.GetFileName(places));

                var book = new GiftBook();
                var gift = book.Give(GiftKinds.Bouquet, DateTime.UtcNow, GiftFeeling.Likes, string.Empty);
                var placements = new RoomPlacements();
                placements.Place(gift.id, "bench");
                Assert.IsTrue(RoomGiftStore.Save(gifts, book));
                Assert.IsTrue(RoomPlacementStore.Save(places, placements));
                StringAssert.DoesNotContain("gift_bouquet", File.ReadAllText(gifts), "encrypted");
                StringAssert.DoesNotContain("bench", File.ReadAllText(places), "encrypted");

                Assert.AreEqual(GiftKinds.Bouquet, RoomGiftStore.Load(gifts).FirstOf(GiftKinds.Bouquet).item);
                Assert.AreEqual("bench", RoomPlacementStore.Load(places).SpotOf(gift.id));
                Assert.AreEqual(0, RoomGiftStore.Load(RoomGiftStore.FileFor(folder, "Mira")).gifts.Count, "another persona has none");
                foreach (var name in new[] { "room-gifts-lola.json", "room-places-lola.json" })
                {
                    Assert.IsTrue(LocalDataInventory.IsRoomName(name), name);
                    Assert.IsTrue(LocalDataInventory.IsEncryptedFile(name), name);
                }
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        // ---- does she like it ----------------------------------------------------------------

        static CharacterSheet Sheet(string winsHerOver = null, string touchy = null, string backstory = null)
        {
            var sheet = new CharacterSheet();
            if (winsHerOver != null)
                sheet.landing.winsHerOver.Add(winsHerOver);
            if (touchy != null)
                sheet.landing.touchy.Add(touchy);
            if (backstory != null)
                sheet.world.backstory.Add(backstory);
            return sheet;
        }

        [Test]
        public void Likes_FromHerSheet_ElseAKindGesture()
        {
            var words = GiftKinds.WordsFor(GiftKinds.Bouquet);
            string reason;
            Assert.AreEqual(GiftFeeling.Loves, GiftLikes.Judge(Sheet(winsHerOver: "Bringing her fresh flowers"), null, words, out reason));
            Assert.AreEqual("Bringing her fresh flowers", reason);
            Assert.AreEqual(GiftFeeling.Dislikes, GiftLikes.Judge(Sheet(touchy: "Cut flowers make her sneeze"), null, words, out reason));
            Assert.AreEqual(GiftFeeling.Loves, GiftLikes.Judge(Sheet(backstory: "She has always loved tulips."), null, words, out reason));
            Assert.AreEqual(GiftFeeling.Dislikes, GiftLikes.Judge(Sheet(), "She is allergic to roses. She likes books.", words, out reason));
            Assert.AreEqual(GiftFeeling.Likes, GiftLikes.Judge(Sheet(winsHerOver: "Remembering her birthday"), "A shy student.", words, out reason));
            Assert.AreEqual(string.Empty, reason);
            Assert.AreEqual(GiftFeeling.Likes, GiftLikes.Judge(null, null, words, out reason));
            Assert.AreEqual(GiftFeeling.Dislikes, GiftLikes.Judge(Sheet(winsHerOver: "flowers", touchy: "flowers"), null, words, out reason), "touchy wins");
        }

        // ---- the snapshot --------------------------------------------------------------------

        [Test]
        public void Snapshot_TellsHerAboutTheGift_AndTheMoment_WithinTheWordLimit()
        {
            var given = new DateTime(2026, 12, 3, 18, 0, 0, DateTimeKind.Utc);
            var gift = new GiftBook().Give(GiftKinds.Bouquet, given, GiftFeeling.Loves, string.Empty);
            var line = GiftKinds.Line(gift, "on your desk", new DateTime(2026, 12, 5, 19, 0, 0, DateTimeKind.Utc));
            Assert.AreEqual("The flowers the user gave you 2 days ago stand on your desk; you love them.", line);
            Assert.AreEqual("The flowers the user gave you today stand on the bench.",
                GiftKinds.Line(new GiftBook().Give(GiftKinds.Bouquet, given, GiftFeeling.Likes, ""), "on the bench", given.AddHours(1)));

            var scene = new RoomScene { Her = new RoomTile(8, 2), HerDoing = RoomActivity.UsePc, Player = new RoomTile(5, 7), GiftLine = line, Event = RoomEvent.GiftLoved, EventAt = 10f };
            var text = RoomSnapshot.Text(scene, 12f);
            StringAssert.Contains(line, text);
            StringAssert.Contains("The user just gave you flowers, and you love them.", text);
            Assert.LessOrEqual(RoomSnapshot.Words(text), RoomSnapshot.MaxWords);

            // When the rest is already long, the gift line gives way rather than break the limit.
            var bed = new RoomScene { InBed = true, BedAsleep = true, HoldingHands = true, Event = RoomEvent.SleepRefusedMood, EventAt = 10f, GiftLine = line };
            var full = RoomSnapshot.Text(bed, 12f);
            Assert.LessOrEqual(RoomSnapshot.Words(full), RoomSnapshot.MaxWords, full);
        }
    }
}
