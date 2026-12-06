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
    /// a small potted plant, stands on one of two allowed surface spots, and the snapshot tells her about it.
    /// </summary>
    public sealed class RoomGiftTests
    {
        static RoomCatalog Catalog()
        {
            var path = Path.Combine(Application.dataPath, "_Project/Resources/HerRoom/v2/room_catalog.json");
            return RoomCatalog.Parse(File.ReadAllText(path));
        }

        // ---- the potted plant in the catalogue -----------------------------------------------------

        [Test]
        public void PottedPlant_IsAGift_WithTwoAllowedSurfaceSpots_OnTheBenchAndTheDesk()
        {
            var catalog = Catalog();
            var bouquet = catalog.Find(GiftKinds.PottedPlant);
            Assert.IsNotNull(bouquet);
            Assert.IsTrue(bouquet.gift);
            Assert.IsTrue(bouquet.OnSurface);
            Assert.AreEqual("Potted plant", bouquet.label);
            Assert.AreEqual("furniture/room_potted_plant.png", bouquet.file, "the sprite is a catalogue field");
            Assert.AreEqual("the plant", bouquet.giftName);
            Assert.AreEqual("a small potted plant", bouquet.giftPhrase);
            Assert.AreEqual(2, bouquet.spots.Length);
            Assert.AreEqual("room_book_plant_bench", catalog.FindSpot(GiftKinds.PottedPlant, "bench").on);
            Assert.AreEqual("room_desk_pc", catalog.FindSpot(GiftKinds.PottedPlant, "desk").on);
            Assert.IsNull(catalog.PlaceAt(GiftKinds.PottedPlant, "floor"), "only its allowed spots");
            foreach (var piece in catalog.RoomFor(RoomHobby.Piano))
                Assert.AreNotEqual(GiftKinds.PottedPlant, piece.id, "not in the room until it's given");
        }

        [Test]
        public void PottedPlant_StandsOnThePieceItsSpotNames_AndIsDrawnInFrontOfIt()
        {
            var catalog = Catalog();
            var room = catalog.RoomFor(RoomHobby.Piano);
            foreach (var spot in new[] { "bench", "desk" })
            {
                var placed = catalog.PlaceAt(GiftKinds.PottedPlant, spot);
                Assert.IsNotNull(placed, spot);
                Assert.AreEqual(spot, placed.Spot);
                var under = catalog.FindSpot(GiftKinds.PottedPlant, spot).on;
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
            var gift = book.Give(GiftKinds.PottedPlant, given, GiftFeeling.Loves, "houseplants");
            Assert.AreEqual(GiftMemory.FromUser, gift.giver);
            Assert.AreEqual(given, gift.GivenUtc);
            Assert.AreEqual(GiftFeeling.Loves, gift.Feeling);
            Assert.AreSame(gift, book.FirstOf(GiftKinds.PottedPlant));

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
                var gift = book.Give(GiftKinds.PottedPlant, DateTime.UtcNow, GiftFeeling.Likes, string.Empty);
                var placements = new RoomPlacements();
                placements.Place(gift.id, "bench");
                Assert.IsTrue(RoomGiftStore.Save(gifts, book));
                Assert.IsTrue(RoomPlacementStore.Save(places, placements));
                StringAssert.DoesNotContain("gift_potted_plant", File.ReadAllText(gifts), "encrypted");
                StringAssert.DoesNotContain("bench", File.ReadAllText(places), "encrypted");

                Assert.AreEqual(GiftKinds.PottedPlant, RoomGiftStore.Load(gifts).FirstOf(GiftKinds.PottedPlant).item);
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
            var words = GiftKinds.WordsFor(Catalog().Find(GiftKinds.PottedPlant));
            CollectionAssert.Contains(words, "plant", "the words come from the catalogue entry");
            string reason;
            Assert.AreEqual(GiftFeeling.Loves, GiftLikes.Judge(Sheet(winsHerOver: "A little plant for her windowsill"), null, words, out reason));
            Assert.AreEqual("A little plant for her windowsill", reason);
            Assert.AreEqual(GiftFeeling.Dislikes, GiftLikes.Judge(Sheet(touchy: "She kills every houseplant she owns"), null, words, out reason));
            Assert.AreEqual(GiftFeeling.Loves, GiftLikes.Judge(Sheet(backstory: "She has always loved gardening."), null, words, out reason));
            Assert.AreEqual(GiftFeeling.Dislikes, GiftLikes.Judge(Sheet(), "She is allergic to pollen from potted plants. She likes books.", words, out reason));
            Assert.AreEqual(GiftFeeling.Likes, GiftLikes.Judge(Sheet(winsHerOver: "Remembering her birthday"), "A shy student.", words, out reason));
            Assert.AreEqual(string.Empty, reason);
            Assert.AreEqual(GiftFeeling.Likes, GiftLikes.Judge(null, null, words, out reason));
            Assert.AreEqual(GiftFeeling.Dislikes, GiftLikes.Judge(Sheet(winsHerOver: "plants", touchy: "plants"), null, words, out reason), "touchy wins");
            Assert.AreEqual(GiftFeeling.Likes, GiftLikes.Judge(Sheet(winsHerOver: "plants"), null, GiftKinds.WordsFor(null), out reason), "no words, no judgement");
        }

        // ---- the snapshot --------------------------------------------------------------------

        [Test]
        public void Snapshot_TellsHerAboutTheGift_AndTheMoment_InTheEntrysWords_WithinTheWordLimit()
        {
            var plant = Catalog().Find(GiftKinds.PottedPlant);
            var given = new DateTime(2026, 12, 3, 18, 0, 0, DateTimeKind.Utc);
            var gift = new GiftBook().Give(GiftKinds.PottedPlant, given, GiftFeeling.Loves, string.Empty);
            var line = GiftKinds.Line(gift, plant, "on your desk", new DateTime(2026, 12, 5, 19, 0, 0, DateTimeKind.Utc));
            Assert.AreEqual("The plant the user gave you 2 days ago stands on your desk; you love it.", line);
            Assert.AreEqual("The plant the user gave you today stands on the bench.",
                GiftKinds.Line(new GiftBook().Give(GiftKinds.PottedPlant, given, GiftFeeling.Likes, ""), plant, "on the bench", given.AddHours(1)));
            Assert.AreEqual("*User gives you a small potted plant and puts it on your desk.*", GiftKinds.ChatLine(plant, "on your desk"));
            Assert.AreEqual("The user just moved the plant they gave you.", GiftKinds.Event(RoomEvent.GiftMoved, plant));

            var scene = new RoomScene
            {
                Her = new RoomTile(8, 2), HerDoing = RoomActivity.UsePc, Player = new RoomTile(5, 7), GiftLine = line,
                Event = RoomEvent.GiftLoved, EventAt = 10f, EventGift = plant,
            };
            var text = RoomSnapshot.Text(scene, 12f);
            StringAssert.Contains("The user just gave you a small potted plant, and you love it.", text);
            Assert.LessOrEqual(RoomSnapshot.Words(text), RoomSnapshot.MaxWords, "the gift line gives way when the moment is long");

            // On later turns (no fresh event) the gift line is there, so she can bring it up.
            scene.Event = RoomEvent.None;
            var later = RoomSnapshot.Text(scene, 12f);
            StringAssert.Contains(line, later);
            Assert.LessOrEqual(RoomSnapshot.Words(later), RoomSnapshot.MaxWords);

            // When the rest is already long, the gift line gives way rather than break the limit.
            var bed = new RoomScene { InBed = true, BedAsleep = true, HoldingHands = true, Event = RoomEvent.SleepRefusedMood, EventAt = 10f, GiftLine = line };
            var full = RoomSnapshot.Text(bed, 12f);
            Assert.LessOrEqual(RoomSnapshot.Words(full), RoomSnapshot.MaxWords, full);
        }

        [Test]
        public void ANewGift_IsDataOnly_ItsEntrySpeaksForIt()
        {
            // The bouquet, later: a catalogue entry is enough; the same code speaks of it.
            var bouquet = new RoomPiece
            {
                id = "gift_bouquet", gift = true, giftName = "the flowers", giftPhrase = "a bouquet of flowers", giftPlural = true,
                giftWords = new[] { "flower", "bouquet", "rose" },
            };
            var gift = new GiftBook().Give(bouquet.id, DateTime.UtcNow, GiftFeeling.Loves, string.Empty);
            Assert.AreEqual("The flowers the user gave you today stand on the bench; you love them.", GiftKinds.Line(gift, bouquet, "on the bench", DateTime.UtcNow));
            Assert.AreEqual("The user just gave you a bouquet of flowers, and you love them.", GiftKinds.Event(RoomEvent.GiftLoved, bouquet));
            Assert.AreEqual("*User gives you a bouquet of flowers and puts them on your desk.*", GiftKinds.ChatLine(bouquet, "on your desk"));
            string reason;
            Assert.AreEqual(GiftFeeling.Loves, GiftLikes.Judge(Sheet(winsHerOver: "Fresh flowers"), null, GiftKinds.WordsFor(bouquet), out reason));
        }

        // ---- the bouquet (Jussi's Meshy art, 2026-12-05): a catalogue entry and a sprite, no code ----

        const string Bouquet = "gift_bouquet";

        [Test]
        public void Bouquet_IsAGift_OnThePlantsSurfaceSpots()
        {
            var catalog = Catalog();
            var bouquet = catalog.Find(Bouquet);
            Assert.IsNotNull(bouquet, "the bouquet is in the catalogue");
            Assert.IsTrue(bouquet.gift);
            Assert.IsTrue(bouquet.OnSurface);
            Assert.AreEqual("Flowers", bouquet.label);
            Assert.AreEqual("furniture/room_gift_bouquet.png", bouquet.file);
            Assert.AreEqual("the flowers", bouquet.giftName);
            Assert.AreEqual("a bouquet of tulips and daisies", bouquet.giftPhrase);
            Assert.IsTrue(bouquet.giftPlural, "they, them");
            foreach (var word in new[] { "flowers", "tulips", "daisies", "bouquet", "florist" })
                CollectionAssert.Contains(bouquet.giftWords, word);

            // The same two spots as the plant, on the same pieces at the same anchors.
            Assert.AreEqual(2, bouquet.spots.Length);
            foreach (var spot in new[] { "bench", "desk" })
            {
                var mine = catalog.FindSpot(Bouquet, spot);
                var plant = catalog.FindSpot(GiftKinds.PottedPlant, spot);
                Assert.IsNotNull(mine, spot);
                Assert.AreEqual(plant.on, mine.on, spot);
                CollectionAssert.AreEqual(plant.anchorRoomPx, mine.anchorRoomPx, spot);
                Assert.AreEqual(plant.label, mine.label, spot);
                Assert.IsNotNull(catalog.PlaceAt(Bouquet, spot), spot);
            }

            Assert.IsNull(catalog.PlaceAt(Bouquet, "floor"), "only its allowed spots");
            foreach (var piece in catalog.RoomFor(RoomHobby.Piano))
                Assert.AreNotEqual(Bouquet, piece.id, "not in the room until it's given");
        }

        [Test]
        public void Bouquet_Sprite_HasThePlantsPixelDensity_AndStandsALittleTaller()
        {
            var catalog = Catalog();
            var plant = catalog.Find(GiftKinds.PottedPlant);
            var bouquet = catalog.Find(Bouquet);
            var plantPng = LoadSprite(plant.file);
            var bouquetPng = LoadSprite(bouquet.file);
            try
            {
                // The plant: 81 x 98 px drawn at 52 x 63. The bouquet uses the same px per drawn px.
                var plantDensity = plantPng.height / (float)plant.sizePx[1];
                var density = bouquetPng.height / (float)bouquet.sizePx[1];
                Assert.AreEqual(plantDensity, density, plantDensity * 0.02f, "same pixel density as the plant");
                Assert.AreEqual(bouquetPng.width / density, bouquet.sizePx[0], 1f, "width drawn at the same density");

                // About 10-20% taller than the plant.
                var taller = bouquet.sizePx[1] / (float)plant.sizePx[1];
                Assert.That(taller, Is.InRange(1.10f, 1.20f));

                // The anchor is the middle of the jar's bottom: inside, and at the bottom of the drawing.
                Assert.That(bouquet.anchorPx[0], Is.InRange(bouquet.sizePx[0] * 0.35f, bouquet.sizePx[0] * 0.65f));
                Assert.That(bouquet.anchorPx[1], Is.InRange(bouquet.sizePx[1] - 3, bouquet.sizePx[1]));

                // Cut out: transparent corners, and opaque under the anchor (the jar's base).
                Assert.AreEqual(0f, bouquetPng.GetPixel(0, 0).a, 1e-3f);
                Assert.AreEqual(0f, bouquetPng.GetPixel(bouquetPng.width - 1, bouquetPng.height - 1).a, 1e-3f);
                var baseX = Mathf.RoundToInt(bouquet.anchorPx[0] * density);
                var baseY = bouquetPng.height - 1 - Mathf.RoundToInt((bouquet.anchorPx[1] - 1) * density);
                Assert.Greater(bouquetPng.GetPixel(baseX, baseY).a, 0.9f, "the jar's base is opaque");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(plantPng);
                UnityEngine.Object.DestroyImmediate(bouquetPng);
            }
        }

        [Test]
        public void Bouquet_IsSpokenOfAsThey_AndHerSheetCanNameIt()
        {
            var bouquet = Catalog().Find(Bouquet);
            var gift = new GiftBook().Give(Bouquet, DateTime.UtcNow, GiftFeeling.Loves, string.Empty);
            Assert.AreEqual("The flowers the user gave you today stand on the bench; you love them.",
                GiftKinds.Line(gift, bouquet, "on the bench", DateTime.UtcNow));
            Assert.AreEqual("The user just gave you a bouquet of tulips and daisies, and you love them.", GiftKinds.Event(RoomEvent.GiftLoved, bouquet));
            Assert.AreEqual("*User gives you a bouquet of tulips and daisies and puts them on your desk.*", GiftKinds.ChatLine(bouquet, "on your desk"));
            string reason;
            Assert.AreEqual(GiftFeeling.Loves, GiftLikes.Judge(Sheet(winsHerOver: "Pink tulips"), null, GiftKinds.WordsFor(bouquet), out reason));
        }

        static Texture2D LoadSprite(string file)
        {
            var path = Path.Combine(Application.dataPath, "_Project/Resources/HerRoom", file);
            Assert.IsTrue(File.Exists(path), path);
            Assert.IsTrue(File.Exists(path + ".meta"), path + ".meta");
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            Assert.IsTrue(texture.LoadImage(File.ReadAllBytes(path)), path);
            return texture;
        }
    }
}
