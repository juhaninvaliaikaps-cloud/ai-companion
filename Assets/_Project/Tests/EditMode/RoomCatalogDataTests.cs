using System;
using System.Collections.Generic;
using System.IO;
using AICompanion.Core;
using NUnit.Framework;
using UnityEngine;

namespace AICompanion.Tests.EditMode
{
    /// <summary>
    /// JUH-250 phase 4: the v2 room's positions and spots moved from code into the catalogue. The
    /// room must look and behave exactly as before, so these compare the catalogue-built layout and
    /// slots with the values the code had (kept here as the oracle) for every hobby.
    /// </summary>
    public sealed class RoomCatalogDataTests
    {
        static RoomCatalog Catalog()
        {
            var path = Path.Combine(Application.dataPath, "_Project/Resources/HerRoom/v2/room_catalog.json");
            return RoomCatalog.Parse(File.ReadAllText(path));
        }

        // ---- the oracle: the v2 room as the code had it (JUH-266/267, before phase 4) ----------

        static Rect R(float x, float y, float w, float h) => RoomLayout.V2Rect(x, y, w, h);

        static RoomLayout LegacyLayout(RoomHobby hobby)
        {
            var floor = R(94, 265, 1313, 679);
            var window = R(399, 91, 225, 106);
            var layout = new RoomLayout(16, 9, floor.xMin, floor.yMin, floor.xMax, floor.yMax,
                window.xMin, window.yMin, window.xMax, window.yMax, new RoomTile(4, 8), new RoomTile(5, 8));
            layout.Block(0, 0, 3, 3);
            layout.Block(7, 0, 2, 2);
            layout.Block(7, 3, 1, 1);
            layout.Block(0, 3, 2, 4);
            layout.Block(10, 0, 1, 1);
            layout.Block(14, 1, 2, 3);
            layout.Block(13, 4, 3, 1);
            layout.Block(9, 8, 3, 1);
            layout.Block(15, 5, 1, 4);
            if (hobby == RoomHobby.Piano)
                layout.Block(14, 7, 1, 1);
            return layout;
        }

        static readonly Rect[] LegacyWalls = { R(952, 265, 48, 80), R(952, 344, 190, 36), R(1247, 344, 160, 36) };

        static RoomSlot S(RoomActivity a, int x, int y, RoomFacing f, Vector2 point, string pose, string piece, float min, float max, bool sits)
        {
            return new RoomSlot
            {
                Activity = a, Stand = new RoomTile(x, y), Facing = f, PosePoint = point, Pose = pose, Piece = piece,
                MinSeconds = min, MaxSeconds = max, PlayerSits = sits,
            };
        }

        static List<RoomSlot> LegacySlots(RoomLayout layout, RoomHobby hobby)
        {
            Vector2 P(int x, int y) => RoomLayout.V2Point(x, y);
            var piano = hobby == RoomHobby.Piano;
            return new List<RoomSlot>
            {
                S(RoomActivity.Sit, 6, 4, RoomFacing.Down, layout.FeetOf(6, 4), "sit", "room_rug", 20f, 45f, true),
                S(RoomActivity.Read, 2, 3, RoomFacing.Left, P(215, 359), "read_bed", "room_bed", 40f, 90f, false),
                S(RoomActivity.Read, 12, 4, RoomFacing.Right, P(1182, 621), "read_fireplace_cushion", "room_hearth_cushion_oatmeal", 40f, 90f, false),
                S(RoomActivity.HearthSit, 12, 4, RoomFacing.Right, P(1182, 621), string.Empty, "room_hearth_cushion_oatmeal", 0f, 0f, true),
                S(RoomActivity.HearthSitRed, 14, 5, RoomFacing.Up, P(1274, 646), string.Empty, "room_hearth_cushion_terracotta", 0f, 0f, true),
                S(RoomActivity.SitWithYouHearth, 12, 4, RoomFacing.Right, P(1182, 621), "sit", "room_hearth_cushion_oatmeal", 0f, 0f, false),
                S(RoomActivity.UsePc, 8, 2, RoomFacing.Up, P(753, 421), "use_pc", "room_desk_chair", 40f, 90f, true),
                S(RoomActivity.LookWindow, 5, 0, RoomFacing.Up, layout.FeetOf(5, 0), "look_window", string.Empty, 12f, 25f, false),
                S(RoomActivity.Wardrobe, 2, 5, RoomFacing.Left, P(243, 712), "wardrobe", "room_wardrobe", 6f, 10f, false),
                S(RoomActivity.Hobby, 13, 7, RoomFacing.Right, piano ? P(1269, 850) : P(1364, 877), RoomHobbies.Pose(hobby), RoomHobbies.PieceId(hobby), 30f, 70f, false),
                S(RoomActivity.Sleep, 2, 3, RoomFacing.Up, P(215, 344), "sleep", "room_bed", 0f, 0f, false),
                S(RoomActivity.SitWithYou, 5, 4, RoomFacing.Down, layout.FeetOf(5, 4), "sit", "room_rug", 0f, 0f, false),
            };
        }

        // ---- the comparisons ------------------------------------------------------------------

        [Test]
        public void Layout_FromTheCatalogue_IsTheSameRoom_ForEveryHobby()
        {
            var catalog = Catalog();
            Assert.IsNotNull(catalog.Shape, "the v2 catalogue has its room");
            foreach (RoomHobby hobby in Enum.GetValues(typeof(RoomHobby)))
            {
                var expected = LegacyLayout(hobby);
                var actual = RoomLayout.FromCatalog(catalog, catalog.RoomFor(hobby));
                Assert.AreEqual(expected.Columns, actual.Columns);
                Assert.AreEqual(expected.Rows, actual.Rows);
                Assert.AreEqual(expected.FloorLeft, actual.FloorLeft, 1e-6f);
                Assert.AreEqual(expected.FloorTop, actual.FloorTop, 1e-6f);
                Assert.AreEqual(expected.FloorRight, actual.FloorRight, 1e-6f);
                Assert.AreEqual(expected.FloorBottom, actual.FloorBottom, 1e-6f);
                Assert.AreEqual(expected.WindowLeft, actual.WindowLeft, 1e-6f);
                Assert.AreEqual(expected.WindowTop, actual.WindowTop, 1e-6f);
                Assert.AreEqual(expected.WindowRight, actual.WindowRight, 1e-6f);
                Assert.AreEqual(expected.WindowBottom, actual.WindowBottom, 1e-6f);
                Assert.AreEqual(expected.HerEntry, actual.HerEntry);
                Assert.AreEqual(expected.PlayerEntry, actual.PlayerEntry);
                for (var y = 0; y < expected.Rows; y++)
                for (var x = 0; x < expected.Columns; x++)
                    Assert.AreEqual(expected.IsBlocked(new RoomTile(x, y)), actual.IsBlocked(new RoomTile(x, y)), hobby + " tile " + x + "," + y);

                Assert.AreEqual(LegacyWalls.Length, actual.Walls.Count);
                for (var i = 0; i < LegacyWalls.Length; i++)
                {
                    Assert.AreEqual(LegacyWalls[i].xMin, actual.Walls[i].xMin, 1e-6f);
                    Assert.AreEqual(LegacyWalls[i].yMin, actual.Walls[i].yMin, 1e-6f);
                    Assert.AreEqual(LegacyWalls[i].width, actual.Walls[i].width, 1e-6f);
                    Assert.AreEqual(LegacyWalls[i].height, actual.Walls[i].height, 1e-6f);
                }
            }
        }

        [Test]
        public void Slots_FromTheCatalogue_AreTheSameSpots_InTheSameOrder_ForEveryHobby()
        {
            var catalog = Catalog();
            foreach (RoomHobby hobby in Enum.GetValues(typeof(RoomHobby)))
            {
                var layout = RoomLayout.FromCatalog(catalog, catalog.RoomFor(hobby));
                var expected = LegacySlots(layout, hobby);
                var actual = RoomSlots.FromCatalog(catalog, layout, catalog.RoomFor(hobby), hobby);
                Assert.AreEqual(expected.Count, actual.Count, hobby.ToString());
                for (var i = 0; i < expected.Count; i++)
                {
                    var e = expected[i];
                    var a = actual[i];
                    var where = hobby + " slot " + i + " " + e.Activity;
                    Assert.AreEqual(e.Activity, a.Activity, where);
                    Assert.AreEqual(e.Stand, a.Stand, where);
                    Assert.AreEqual(e.Facing, a.Facing, where);
                    Assert.AreEqual(e.PosePoint.x, a.PosePoint.x, 1e-6f, where);
                    Assert.AreEqual(e.PosePoint.y, a.PosePoint.y, 1e-6f, where);
                    Assert.AreEqual(e.Pose, a.Pose, where);
                    Assert.AreEqual(e.Piece, a.Piece, where);
                    Assert.AreEqual(e.MinSeconds, a.MinSeconds, where);
                    Assert.AreEqual(e.MaxSeconds, a.MaxSeconds, where);
                    Assert.AreEqual(e.PlayerSits, a.PlayerSits, where);
                }
            }
        }

        [Test]
        public void V2_ReadsTheBundledCatalogue()
        {
            var layout = RoomLayout.V2(RoomHobby.Easel);
            Assert.IsNotNull(layout);
            Assert.IsTrue(layout.IsFree(new RoomTile(14, 7)), "no piano bench with another hobby");
            Assert.AreEqual(RoomHobby.Easel, RoomSlots.V2(layout, RoomHobby.Easel).Hobby);
            Assert.IsTrue(RoomLayout.V2(RoomHobby.Piano).IsBlocked(new RoomTile(14, 7)), "the bench with the piano");
        }

        // ---- allowed spots ------------------------------------------------------------------

        [Test]
        public void Pieces_PlaceOnlyOnTheirAllowedSpots()
        {
            var catalog = Catalog();
            var bed = catalog.PlaceAt("room_bed", RoomCatalog.DefaultSpot);
            Assert.IsNotNull(bed);
            Assert.AreEqual(RoomCatalog.DefaultSpot, bed.Spot);
            Assert.AreEqual(catalog.Find("room_bed").defaultAnchorRoomPx, bed.defaultAnchorRoomPx);
            Assert.IsNull(catalog.PlaceAt("room_bed", "by_the_window"), "no free placement");
            Assert.IsNull(catalog.PlaceAt("room_lamp", RoomCatalog.DefaultSpot), "a piece without spots can't be moved");
            Assert.IsNull(catalog.PlaceAt("no_such_piece", RoomCatalog.DefaultSpot));
        }
    }
}
