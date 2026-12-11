using System.IO;
using AICompanion.Core;
using NUnit.Framework;
using UnityEngine;

namespace AICompanion.Tests.EditMode
{
    public sealed class YardWalkTests
    {
        static HomeVisit Cabin()
        {
            var folder = Path.Combine(Application.streamingAssetsPath, "Packs", "lapland-cabin");
            var load = HomePacks.Load(folder, path => Resources.Load(path) != null);
            Assert.IsTrue(load.Ok, string.Join("\n", load.Problems));
            return HomeVisit.Begin(load.Pack);
        }

        [Test]
        public void CabinToSaunaAndBack_WalksAcrossTheTileBoundaryBeforeOpeningEachYardDoor()
        {
            var visit = Cabin();
            var yard = new YardWalk();
            Assert.IsTrue(visit.MoveUser("cabin-door"));
            yard.Enter(visit.UserDoor);
            Assert.Greater(yard.Feet.x, 0.5f);
            WalkThrough(yard, visit, "dressing-door", false);
            Assert.AreEqual("dressing-room", visit.UserPlace);
            Assert.IsTrue(visit.MoveUser("sauna-door"));
            Assert.AreEqual("sauna", visit.UserPlace);
            Assert.IsTrue(visit.MoveUser("sauna-door"));
            Assert.IsTrue(visit.MoveUser("dressing-door"));
            yard.Enter(visit.UserDoor);
            Assert.Less(yard.Feet.x, 0.5f);
            WalkThrough(yard, visit, "cabin-door", true);
            Assert.AreEqual("main-room", visit.UserPlace);
        }

        static void WalkThrough(YardWalk yard, HomeVisit visit, string id, bool east)
        {
            Rect spot;
            Assert.IsTrue(HomeVisit.TrySpot(visit.Find(id), "yard", out spot));
            var camera = YardWalk.Camera(yard.Feet, (float)RoomLayout.V2Width / RoomLayout.V2Height);
            var viewDoor = YardWalk.ToView(camera, spot.center);
            Assert.AreEqual(id, visit.DoorAt("yard", YardWalk.ToMap(camera, viewDoor)).id);
            yard.WalkToDoor(id, spot);
            Assert.IsNull(yard.Tick(0.1f), "the door waits while the player is still walking");
            var visitedBothSides = false;
            string reached = null;
            for (var i = 0; i < 200 && reached == null; i++)
            {
                reached = yard.Tick(0.1f);
                visitedBothSides |= east ? yard.Feet.x > 0.5f : yard.Feet.x < 0.5f;
            }

            Assert.IsTrue(visitedBothSides);
            Assert.AreEqual(id, reached);
            Assert.IsNull(yard.Tick(0.1f), "the arrival is raised once");
            Assert.IsTrue(visit.MoveUser(reached));
        }

        [Test]
        public void YardGaitAndFootContactsFollowTravelAndResetOnArrival()
        {
            var yard = new YardWalk();
            yard.Enter("cabin-door");
            Assert.AreEqual(RoomFrames.StandFrame, yard.GaitFrame);
            Assert.IsFalse(yard.FootPlanted);

            var start = yard.Feet;
            var target = start + new Vector2(3f * 24f / YardWalk.TileWidth, 0f);
            yard.WalkTo(target);
            yard.Tick(0.0625f);
            Assert.IsFalse(yard.FootPlanted);
            yard.Tick(0.0625f);
            Assert.IsTrue(yard.FootPlanted);
            Assert.AreEqual(2, yard.GaitFrame);
            yard.Tick(0.125f);
            Assert.IsFalse(yard.FootPlanted);
            Assert.AreEqual(3, yard.GaitFrame);
            yard.Tick(0.25f);
            Assert.IsTrue(yard.FootPlanted);
            Assert.AreEqual(1, yard.GaitFrame);
            yard.Tick(0f);
            Assert.IsFalse(yard.FootPlanted);
            yard.Tick(3f);
            Assert.IsTrue(yard.FootPlanted);
            Assert.IsFalse(yard.Walking);
            yard.Tick(3f);
            Assert.IsFalse(yard.FootPlanted);

            yard.Enter("dressing-door");
            Assert.AreEqual(RoomFrames.StandFrame, yard.GaitFrame);
            Assert.IsFalse(yard.FootPlanted);
        }

        [Test]
        public void FloorClick_ReplacesPendingDoorAndReachesSnow()
        {
            var yard = new YardWalk();
            yard.Enter("cabin-door");
            yard.WalkToDoor("dressing-door", new Rect(0.22f, 0.597f, 0.026f, 0.065f));
            Assert.IsNull(yard.Tick(0.1f));
            var before = yard.Feet;
            var target = new Vector2(0.55f, 0.68f);
            yard.WalkTo(target);
            Assert.AreEqual(before, yard.Feet, "retargeting mid-step never teleports");
            Assert.IsNull(yard.Tick(10f));
            Assert.That(Vector2.Distance(yard.Feet, target), Is.LessThan(0.03f));
        }

        [Test]
        public void SnowBelowTheSaunaIsReachableAndTheVisibleBushStillBlocks()
        {
            var yard = new YardWalk();
            yard.Enter("cabin-door");
            var openSnow = new Vector2(300f / YardWalk.TileWidth, 668.4f / YardWalk.TileHeight);
            yard.WalkTo(openSnow);
            yard.Tick(12f);
            Assert.That(Vector2.Distance(yard.Feet, openSnow), Is.LessThan(0.001f));

            var bush = new Vector2(228f / YardWalk.TileWidth, 668.4f / YardWalk.TileHeight);
            yard.WalkTo(bush);
            yard.Tick(12f);
            Assert.That(Vector2.Distance(yard.Feet, bush), Is.GreaterThan(0.015f));
        }

        [Test]
        public void Camera_UsesHalfMapHeightAndPreservesTileAspect()
        {
            var aspect = (float)RoomLayout.V2Width / RoomLayout.V2Height;
            var feet = new Vector2(0.5f, 0.5f);
            var centered = YardWalk.Camera(feet, aspect);
            Assert.AreEqual(YardWalk.CameraHeight, centered.height);
            Assert.AreEqual(aspect, centered.width * YardWalk.TileWidth / (centered.height * YardWalk.TileHeight), 0.0001f);
            Assert.That(Vector2.Distance(YardWalk.ToView(centered, feet), new Vector2(0.5f, 0.5f)), Is.LessThan(0.0001f));
            Assert.AreEqual(Vector2.zero, YardWalk.Camera(Vector2.zero, aspect).min);
            Assert.That(Vector2.Distance(YardWalk.Camera(Vector2.one, aspect).max, Vector2.one), Is.LessThan(0.0001f));
        }

        [Test]
        public void ArrowMovesAndLakeCannotBeReached()
        {
            var yard = new YardWalk();
            yard.Enter("cabin-door");
            var start = yard.Feet;
            Assert.IsTrue(yard.Step(RoomFacing.Up));
            yard.Tick(1f);
            Assert.Less(yard.Feet.y, start.y);
            Assert.AreEqual(RoomFacing.Up, yard.Facing);
            yard.WalkTo(new Vector2(0.3f, 0.05f));
            yard.Tick(30f);
            Assert.Greater(yard.Feet.y, 0.28f, "the route cannot end on the lake");
        }

        [TestCase(RoomDayPart.Dawn)]
        [TestCase(RoomDayPart.Day)]
        [TestCase(RoomDayPart.Dusk)]
        [TestCase(RoomDayPart.Night)]
        public void YardArt_HasFourNativeSizeTiles(RoomDayPart part)
        {
            var visit = Cabin();
            var yard = visit.Place("yard");
            Assert.IsTrue(yard.walkableYard);
            var art = HomeVisit.Picture(yard, false, part);
            foreach (var corner in new[] { "nw", "ne", "sw", "se" })
            {
                var path = YardWalk.TilePath(art, corner);
                var texture = Resources.Load<Texture2D>(path);
                Assert.IsNotNull(texture, path);
                Assert.AreEqual(YardWalk.TileWidth, texture.width, path);
                Assert.AreEqual(YardWalk.TileHeight, texture.height, path);
                Assert.AreEqual(1, texture.mipmapCount, path);
            }
        }
    }
}
