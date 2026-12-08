using AICompanion.Core;
using NUnit.Framework;
using UnityEngine;

namespace AICompanion.Tests.EditMode
{
    /// <summary>JUH-298: where a yard step lands and what the snow map may cover.</summary>
    public sealed class YardSnowTracksTests
    {
        [Test]
        public void Grid_IsTheSame16x9AsTheCabin_AndOnlyTheSnowFloorIsWalkable()
        {
            var grid = new YardGrid();
            Assert.AreEqual(16, grid.Layout.Columns);
            Assert.AreEqual(9, grid.Layout.Rows);
            Assert.IsTrue(grid.IsWalkable(new RoomTile(8, 8)), "the entry is on the snow");
            Assert.IsFalse(grid.TryTileAt(new Vector2(0.5f, 0.2f), out _), "the cabin and trees are not floor");
            Assert.IsTrue(grid.TryTileAt(new Vector2(0.5f, 0.75f), out var floor));
            Assert.IsTrue(grid.IsWalkable(floor));
        }

        [Test]
        public void Mark_OnTheSnow_AddsOnePrintAndIsDirty()
        {
            var grid = new YardGrid();
            var snow = new YardSnowTracks(grid);
            var at = grid.FeetOf(8, 8);
            Assert.IsTrue(snow.Mark(at, RoomFacing.Up, true));
            Assert.Greater(snow.StrengthAt(at), 0f);
            Assert.IsTrue(snow.Dirty);
            Assert.IsTrue(snow.HasTracks);
        }

        [Test]
        public void Mark_OnTheCabinOrOffTheFloor_IsIgnored()
        {
            var snow = new YardSnowTracks(new YardGrid());
            Assert.IsFalse(snow.Mark(new Vector2(0.5f, 0.2f), RoomFacing.Down, false));
            Assert.IsFalse(snow.Mark(new Vector2(0.005f, 0.75f), RoomFacing.Down, false));
            Assert.AreEqual(0f, snow.StrengthAt(new Vector2(0.5f, 0.2f)), 0.0001f);
            Assert.IsFalse(snow.HasTracks);
        }

        [Test]
        public void RepeatedSteps_StayBoundedAndClearResetsTheSnow()
        {
            var grid = new YardGrid();
            var snow = new YardSnowTracks(grid);
            var at = grid.FeetOf(8, 8);
            for (var i = 0; i < 20; i++)
                snow.Mark(at, RoomFacing.Down, (i & 1) == 0);
            Assert.LessOrEqual(snow.StrengthAt(at), 1f);
            snow.Clear();
            Assert.AreEqual(0f, snow.StrengthAt(at), 0.0001f);
            Assert.IsFalse(snow.HasTracks);
        }

        [Test]
        public void CopyTo_LeavesEverythingAboveTheFloorTransparent()
        {
            var grid = new YardGrid();
            var snow = new YardSnowTracks(grid);
            snow.Mark(new Vector2(0.5f, 0.75f), RoomFacing.Up, true);
            var pixels = new Color32[YardSnowTracks.MapWidth * YardSnowTracks.MapHeight];
            snow.CopyTo(pixels);
            var floorAlpha = 0;
            for (var y = (int)(0.55f * YardSnowTracks.MapHeight); y < (int)(0.95f * YardSnowTracks.MapHeight); y++)
            {
                for (var x = (int)(0.40f * YardSnowTracks.MapWidth); x < (int)(0.60f * YardSnowTracks.MapWidth); x++)
                    floorAlpha = Mathf.Max(floorAlpha, pixels[y * YardSnowTracks.MapWidth + x].a);
            }

            var cabin = pixels[(int)(0.2f * YardSnowTracks.MapHeight) * YardSnowTracks.MapWidth
                + (int)(0.5f * YardSnowTracks.MapWidth)];
            Assert.Greater(floorAlpha, 0);
            Assert.AreEqual(0, cabin.a);
            Assert.IsFalse(snow.Dirty);
        }
    }
}
