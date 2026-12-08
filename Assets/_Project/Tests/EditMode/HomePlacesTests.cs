using System;
using System.Collections.Generic;
using System.IO;
using AICompanion.Core;
using NUnit.Framework;
using UnityEngine;

namespace AICompanion.Tests.EditMode
{
    /// <summary>
    /// JUH-300: places and doors in a home pack, and moving through a door.
    /// The cabin is pack data. These tests check the format, a refused door, and that she and the
    /// user can be in different places.
    /// </summary>
    public sealed class HomePlacesTests
    {
        static string CabinFolder => Path.Combine(Application.streamingAssetsPath, "Packs", "lapland-cabin");

        static HomePack Cabin()
        {
            var load = HomePacks.Load(CabinFolder, path => Resources.Load(path) != null);
            Assert.IsTrue(load.Ok, string.Join("\n", load.Problems));
            return load.Pack;
        }

        static void AssertRefused(HomePackManifest manifest, string expected)
        {
            var problems = HomePacks.Validate(manifest, "lapland-cabin", path => Resources.Load(path) != null);
            CollectionAssert.Contains(problems, expected, "got:\n" + string.Join("\n", problems));
        }

        [Test]
        public void Cabin_HasTheRoomTheYardTheSaunaAndTheKitchen()
        {
            var pack = Cabin();
            var m = pack.Manifest;
            Assert.AreEqual(5, m.places.Length);
            Assert.AreEqual("main-room", m.places[0].id);
            Assert.AreEqual("HerRoom/v2/room_shell", m.places[0].art);
            Assert.AreEqual("yard", m.places[1].id);
            Assert.AreEqual("sauna", m.places[2].id);
            Assert.AreEqual("kitchen", m.places[3].id);
            Assert.AreEqual("dressing-room", m.places[4].id);
            Assert.IsNotNull(Resources.Load<Texture2D>(m.places[4].art));
            Assert.IsNotNull(Resources.Load<Texture2D>(m.places[1].art));
            Assert.IsNotNull(Resources.Load<Texture2D>(m.places[2].art));
            Assert.IsNotNull(Resources.Load<Texture2D>(m.places[3].art));
            Assert.AreEqual(4, m.doors.Length);
            Assert.IsTrue(string.IsNullOrEmpty(m.places[2].adultArt), "the sauna ships with no adult picture");
            Assert.AreEqual("main-room", HomeVisit.RoomPlace(pack));

            var visit = HomeVisit.Begin(pack);
            Assert.AreEqual("main-room", visit.UserPlace);
            Assert.AreEqual("main-room", visit.HerPlace);
            Assert.IsTrue(visit.ShownIsRoom);
            Assert.AreEqual(pack, HomeVisit.PackForRoom(new List<HomePack> { pack }, m.room.layout));
            Assert.IsNull(HomeVisit.PackForRoom(new List<HomePack> { pack }, "HerRoom/somewhere-else"));
        }

        [Test]
        public void CabinDoor_IsTheEntryDoor_AndNotTheFloor()
        {
            var pack = Cabin();
            var visit = HomeVisit.Begin(pack);
            var door = visit.DoorAt("main-room", new Vector2(0.817f, 0.156f));
            Assert.IsNotNull(door);
            Assert.AreEqual("cabin-door", door.id);
            Assert.IsNull(visit.DoorAt("main-room", new Vector2(0.50f, 0.55f)), "a click on the floor still walks");
            Assert.IsNull(visit.DoorAt("main-room", new Vector2(0.80f, 0.31f)), "the mat under the door is not the door");
            var kitchen = visit.DoorAt("main-room", new Vector2(0.070f, 0.842f));
            Assert.IsNotNull(kitchen);
            Assert.AreEqual("kitchen-door", kitchen.id);
            Assert.IsNull(visit.DoorAt("main-room", new Vector2(0.16f, 0.85f)), "the floor beside the lower door still walks");
            Rect kitchenSpot;
            Assert.IsTrue(HomeVisit.TrySpot(kitchen, "kitchen", out kitchenSpot));
            Assert.AreEqual(0.868f, kitchenSpot.x, 0.001f);
            Assert.AreEqual(0.617f, kitchenSpot.y, 0.001f);
            Assert.AreEqual(0.083f, kitchenSpot.width, 0.001f);
            Assert.AreEqual(0.283f, kitchenSpot.height, 0.001f);
            Assert.AreEqual("kitchen-door", visit.DoorAt("kitchen", kitchenSpot.center).id);
            Assert.IsNull(visit.DoorAt("kitchen", new Vector2(0.45f, 0.50f)), "the empty kitchen floor is not a door");
        }

        [Test]
        public void SteppingThroughADoor_MovesTheUser_AndLeavesHer()
        {
            var visit = HomeVisit.Begin(Cabin());
            Assert.IsTrue(visit.MoveUser("cabin-door"));
            Assert.AreEqual("yard", visit.UserPlace);
            Assert.AreEqual("main-room", visit.HerPlace, "she stays where she was");
            Assert.IsFalse(visit.ShownIsRoom);

            Assert.IsTrue(visit.MoveUser("dressing-door"));
            Assert.AreEqual("dressing-room", visit.UserPlace);
            Assert.AreEqual("main-room", visit.HerPlace);

            Assert.IsTrue(visit.MoveUser("sauna-door"));
            Assert.AreEqual("sauna", visit.UserPlace);
            Assert.AreEqual("main-room", visit.HerPlace);

            Assert.IsFalse(visit.MoveHer("sauna-door"), "she is not on either side of that door");
            Assert.AreEqual("main-room", visit.HerPlace);

            Assert.IsTrue(visit.MoveHer("cabin-door"));
            Assert.AreEqual("yard", visit.HerPlace);
            Assert.AreEqual("sauna", visit.UserPlace, "he stays in the sauna");

            Assert.IsTrue(visit.MoveUser("sauna-door"));
            Assert.AreEqual("dressing-room", visit.UserPlace);
            Assert.AreEqual("yard", visit.HerPlace);

            visit.Reset();
            Assert.AreEqual("main-room", visit.UserPlace);
            Assert.AreEqual("main-room", visit.HerPlace);
            Assert.IsNull(visit.UserDoor);
        }

        [Test]
        public void Arriving_StandsJustInsideTheDoor_OnAFreeTile()
        {
            var pack = Cabin();
            var visit = HomeVisit.Begin(pack);
            visit.MoveUser("cabin-door");
            Rect spot;
            Assert.IsTrue(HomeVisit.TrySpot(visit.Find("cabin-door"), "yard", out spot));
            var feet = visit.StandUser();
            Assert.Less(feet.y, spot.center.y, "the yard door is at the bottom, so he stands up into the yard");
            Assert.AreEqual(0.549f, spot.x, 0.001f);
            Assert.AreEqual(0.826f, spot.y, 0.001f);
            Assert.AreEqual(0.035f, spot.width, 0.001f);
            Assert.AreEqual(0.037f, spot.height, 0.001f);
            Rect dressing;
            Assert.IsTrue(HomeVisit.TrySpot(visit.Find("dressing-door"), "yard", out dressing));
            Assert.AreEqual(0.220f, dressing.x, 0.001f);
            Assert.AreEqual(0.597f, dressing.y, 0.001f);
            Assert.AreEqual(0.026f, dressing.width, 0.001f);
            Assert.AreEqual(0.065f, dressing.height, 0.001f);
            Assert.AreEqual("dressing-door", visit.DoorAt("yard", dressing.center).id);
            Assert.IsNull(visit.DoorAt("yard", new Vector2(0.50f, 0.45f)), "empty snow is not a door");

            Rect toYard;
            Assert.IsTrue(HomeVisit.TrySpot(visit.Find("dressing-door"), "dressing-room", out toYard));
            Assert.AreEqual(0.052f, toYard.x, 0.001f);
            Assert.AreEqual(0.315f, toYard.y, 0.001f);
            Assert.AreEqual(0.083f, toYard.width, 0.001f);
            Assert.AreEqual(0.285f, toYard.height, 0.001f);
            Rect toSauna;
            Assert.IsTrue(HomeVisit.TrySpot(visit.Find("sauna-door"), "dressing-room", out toSauna));
            Assert.AreEqual(0.450f, toSauna.x, 0.001f);
            Assert.AreEqual(0.831f, toSauna.y, 0.001f);
            Assert.AreEqual(0.177f, toSauna.width, 0.001f);
            Assert.AreEqual(0.123f, toSauna.height, 0.001f);
            Assert.IsNull(visit.DoorAt("dressing-room", new Vector2(0.55f, 0.50f)), "the empty dressing-room floor is not a door");

            Rect saunaDoor;
            Assert.IsTrue(HomeVisit.TrySpot(visit.Find("sauna-door"), "sauna", out saunaDoor));
            Assert.AreEqual(0.458f, saunaDoor.x, 0.001f);
            Assert.AreEqual(0.023f, saunaDoor.y, 0.001f);
            Assert.AreEqual(0.273f, saunaDoor.width, 0.001f);
            Assert.AreEqual(0.134f, saunaDoor.height, 0.001f);
            Assert.IsNull(visit.DoorAt("sauna", new Vector2(0.35f, 0.55f)), "the empty sauna floor is not a door");

            var layout = RoomLayout.V2(RoomHobby.Piano);
            Assert.IsNotNull(layout);
            Rect roomSpot;
            Assert.IsTrue(HomeVisit.TrySpot(visit.Find("cabin-door"), "main-room", out roomSpot));
            var tile = layout.NearestFree(roomSpot.center);
            Assert.IsTrue(layout.IsFree(tile));
            var doorDist = (layout.FeetOf(tile.X, tile.Y) - roomSpot.center).sqrMagnitude;
            var entry = layout.PlayerEntry;
            var entryDist = (layout.FeetOf(entry.X, entry.Y) - roomSpot.center).sqrMagnitude;
            Assert.Less(doorDist, entryDist, "he comes in by the door, not at the front of the room");
        }

        [Test]
        public void ANewPlace_IsData_AndABrokenDoorIsRefused()
        {
            var m = JsonUtility.FromJson<HomePackManifest>(File.ReadAllText(Path.Combine(CabinFolder, HomePacks.ManifestName)));
            var places = new List<HomePlace>(m.places);
            places.Add(new HomePlace { id = "pantry", name = "the pantry", art = "HerRoom/places/sauna" });
            m.places = places.ToArray();
            var doors = new List<HomeDoor>(m.doors);
            doors.Add(new HomeDoor
            {
                id = "pantry-door",
                from = "main-room",
                to = "pantry",
                fromSpot = new[] { 0.05f, 0.80f, 0.04f, 0.10f },
                toSpot = new[] { 0.40f, 0.78f, 0.20f, 0.16f },
            });
            m.doors = doors.ToArray();
            CollectionAssert.IsEmpty(HomePacks.Validate(m, "lapland-cabin", path => Resources.Load(path) != null));

            m = JsonUtility.FromJson<HomePackManifest>(File.ReadAllText(Path.Combine(CabinFolder, HomePacks.ManifestName)));
            m.places[1].art = "HerRoom/places/not-a-picture";
            AssertRefused(m, "pack.json: place 'yard' art 'HerRoom/places/not-a-picture' wasn't found");

            m = JsonUtility.FromJson<HomePackManifest>(File.ReadAllText(Path.Combine(CabinFolder, HomePacks.ManifestName)));
            m.places[1].art = string.Empty;
            AssertRefused(m, "pack.json: place 'yard' also uses the room picture; only 'main-room' can");

            m = JsonUtility.FromJson<HomePackManifest>(File.ReadAllText(Path.Combine(CabinFolder, HomePacks.ManifestName)));
            m.doors[0].to = "cellar";
            AssertRefused(m, "pack.json: door 'cabin-door' goes to 'cellar', which isn't a place");

            m = JsonUtility.FromJson<HomePackManifest>(File.ReadAllText(Path.Combine(CabinFolder, HomePacks.ManifestName)));
            m.doors[0].to = m.doors[0].from;
            AssertRefused(m, "pack.json: door 'cabin-door' starts and ends at 'main-room'");

            m = JsonUtility.FromJson<HomePackManifest>(File.ReadAllText(Path.Combine(CabinFolder, HomePacks.ManifestName)));
            m.doors[0].fromSpot = new[] { 0f, 0f, 1f, 1.2f };
            AssertRefused(m, "pack.json: door 'cabin-door' fromSpot should be x, y, width and height inside the picture (each from 0 to 1)");

            m = JsonUtility.FromJson<HomePackManifest>(File.ReadAllText(Path.Combine(CabinFolder, HomePacks.ManifestName)));
            m.doors[1].id = m.doors[0].id;
            AssertRefused(m, "pack.json: door 'cabin-door' is listed twice");

            m = JsonUtility.FromJson<HomePackManifest>(File.ReadAllText(Path.Combine(CabinFolder, HomePacks.ManifestName)));
            m.doors = new HomeDoor[0];
            m.places = new[] { new HomePlace { id = "only", name = "the only room" } };
            CollectionAssert.IsEmpty(HomePacks.Validate(m, "lapland-cabin"), "a home with one place and no doors still loads");
        }

        [Test]
        public void AdultArt_IsUsedOnlyWhileTheGateIsOpen_AndMissingMeansTheOrdinaryPicture()
        {
            var sauna = Cabin().Manifest.places[2];
            Assert.AreEqual(sauna.art, HomeVisit.Picture(sauna, false));
            Assert.AreEqual(sauna.art, HomeVisit.Picture(sauna, true), "no adult path: the gate still shows the ordinary picture");

            sauna.adultArt = "HerRoom/places/kitchen";
            Assert.AreEqual(sauna.art, HomeVisit.Picture(sauna, false), "the gate is closed, so the adult picture stays hidden");
            Assert.AreEqual("HerRoom/places/kitchen", HomeVisit.Picture(sauna, true));
            sauna.adultArt = "  ";
            Assert.AreEqual(sauna.art, HomeVisit.Picture(sauna, true), "a blank path counts as missing");

            var m = JsonUtility.FromJson<HomePackManifest>(File.ReadAllText(Path.Combine(CabinFolder, HomePacks.ManifestName)));
            m.places[2].adultArt = "HerRoom/places/not-in-the-build";
            AssertRefused(m, "pack.json: place 'sauna' adultArt 'HerRoom/places/not-in-the-build' wasn't found");

            m = JsonUtility.FromJson<HomePackManifest>(File.ReadAllText(Path.Combine(CabinFolder, HomePacks.ManifestName)));
            m.places[0].adultArt = "HerRoom/places/sauna";
            AssertRefused(m, "pack.json: place 'main-room' is the room, so it has no adultArt");
        }

        [Test]
        public void Yard_FollowsTheSolarDay_AndKeepsItsOwnLight()
        {
            var pack = Cabin();
            var yard = pack.Manifest.places[1];
            var kitchen = pack.Manifest.places[3];
            Assert.AreEqual("HerRoom/places/yard_dawn", HomeVisit.Picture(yard, false, RoomDayPart.Dawn));
            Assert.AreEqual("HerRoom/places/yard_day", HomeVisit.Picture(yard, false, RoomDayPart.Day));
            Assert.AreEqual("HerRoom/places/yard_dusk", HomeVisit.Picture(yard, false, RoomDayPart.Dusk));
            Assert.AreEqual("HerRoom/places/yard_night", HomeVisit.Picture(yard, false, RoomDayPart.Night));
            Assert.IsNotNull(Resources.Load<Texture2D>(yard.dayPictures.dawn));
            Assert.IsNotNull(Resources.Load<Texture2D>(yard.dayPictures.day));
            Assert.IsNotNull(Resources.Load<Texture2D>(yard.dayPictures.dusk));
            Assert.IsNotNull(Resources.Load<Texture2D>(yard.dayPictures.night));
            Assert.IsTrue(HomeVisit.KeepsOwnLight(yard, false));
            Assert.IsFalse(HomeVisit.KeepsOwnLight(kitchen, false), "the kitchen has one picture, so the clock still tints it");
            Assert.AreEqual(kitchen.art, HomeVisit.Picture(kitchen, false, RoomDayPart.Night));

            yard.adultArt = "HerRoom/places/kitchen";
            Assert.AreEqual("HerRoom/places/kitchen", HomeVisit.Picture(yard, true, RoomDayPart.Night), "an adult picture replaces the time pictures");
            Assert.IsFalse(HomeVisit.KeepsOwnLight(yard, true));
            Assert.AreEqual("HerRoom/places/yard_night", HomeVisit.Picture(yard, false, RoomDayPart.Night));

            var sun = RoomDaylight.ForDate(new DateTime(2026, 3, 21), 60.17, 24.94, TimeSpan.FromHours(2));
            Assert.IsTrue(sun.HasSunrise);
            var rise = (float)sun.SunriseHour;
            var set = (float)sun.SunsetHour;
            Assert.Greater(set - rise, 4f, "the equinox at this latitude has a day between the shoulders");
            Assert.AreEqual(RoomDayPart.Night, RoomClock.PartHour(rise - 2f, sun));
            Assert.AreEqual(RoomDayPart.Dawn, RoomClock.PartHour(rise - 1f, sun));
            Assert.AreEqual(RoomDayPart.Dawn, RoomClock.PartHour(rise + 1f, sun));
            Assert.AreEqual(RoomDayPart.Day, RoomClock.PartHour(rise + 2f, sun));
            Assert.AreEqual(RoomDayPart.Day, RoomClock.PartHour(set - 2f, sun));
            Assert.AreEqual(RoomDayPart.Dusk, RoomClock.PartHour(set - 1f, sun));
            Assert.AreEqual(RoomDayPart.Dusk, RoomClock.PartHour(set + 1f, sun));
            Assert.AreEqual(RoomDayPart.Night, RoomClock.PartHour(set + 2f, sun));

            var polarNight = new RoomSun { PolarNight = true };
            var polarDay = new RoomSun { PolarDay = true };
            Assert.AreEqual(RoomDayPart.Night, RoomClock.PartHour(12f, polarNight));
            Assert.AreEqual(RoomDayPart.Day, RoomClock.PartHour(3f, polarDay));

            var m = JsonUtility.FromJson<HomePackManifest>(File.ReadAllText(Path.Combine(CabinFolder, HomePacks.ManifestName)));
            m.places[1].dayPictures.night = string.Empty;
            AssertRefused(m, "pack.json: place 'yard' dayPictures needs dawn, day, dusk and night");

            m = JsonUtility.FromJson<HomePackManifest>(File.ReadAllText(Path.Combine(CabinFolder, HomePacks.ManifestName)));
            m.places[1].dayPictures.dusk = "HerRoom/places/not-in-the-build";
            AssertRefused(m, "pack.json: place 'yard' dusk 'HerRoom/places/not-in-the-build' wasn't found");

            m = JsonUtility.FromJson<HomePackManifest>(File.ReadAllText(Path.Combine(CabinFolder, HomePacks.ManifestName)));
            m.places[0].dayPictures = m.places[1].dayPictures;
            AssertRefused(m, "pack.json: place 'main-room' is the room, so it has no dayPictures");
        }

        [Test]
        public void NearestFree_SkipsABlockedTile()
        {
            var layout = new RoomLayout(4, 3, 0f, 0f, 1f, 1f, 0f, 0f, 0.1f, 0.1f, new RoomTile(0, 2), new RoomTile(1, 2));
            layout.Block(0, 0, 1, 1);
            var tile = layout.NearestFree(new Vector2(0.1f, 0.1f));
            Assert.IsTrue(layout.IsFree(tile));
            Assert.AreEqual(new RoomTile(1, 0), tile);
        }
    }
}
