using AICompanion.Core;
using NUnit.Framework;
using UnityEngine;

namespace AICompanion.Tests.EditMode
{
    public sealed class YardFootprintsTests
    {
        [Test]
        public void Prints_AreSpacedByTheStepDistance()
        {
            var tracks = new YardSnowTracks(_ => true);
            var stepper = new YardFootprintStepper(tracks);
            var start = new Vector2(0.2f, 0.7f);
            stepper.Reset(start);

            Assert.IsFalse(stepper.Observe(start + new Vector2(0.004f, 0f), RoomFacing.Right));
            Assert.IsFalse(stepper.Observe(start + new Vector2(0.008f, 0f), RoomFacing.Right));
            Assert.IsTrue(stepper.Observe(start + new Vector2(0.012f, 0f), RoomFacing.Right));
            Assert.AreEqual(1, stepper.Steps);
        }

        [Test]
        public void StandingStill_DoesNotLeavePrints()
        {
            var tracks = new YardSnowTracks(_ => true);
            var stepper = new YardFootprintStepper(tracks);
            var feet = new Vector2(0.4f, 0.72f);
            stepper.Reset(feet);

            for (var i = 0; i < 20; i++)
                Assert.IsFalse(stepper.Observe(feet, RoomFacing.Down));

            Assert.AreEqual(0, stepper.Steps);
            Assert.IsFalse(tracks.HasTracks);
        }

        [Test]
        public void CrossingTheHalfwaySeam_KeepsThePrintOnTheSameTrackMap()
        {
            var tracks = new YardSnowTracks(_ => true);
            var stepper = new YardFootprintStepper(tracks);
            stepper.Reset(new Vector2(0.49f, 0.7f));

            for (var i = 1; i <= 10; i++)
                stepper.Observe(new Vector2(0.49f + i * 0.002f, 0.7f), RoomFacing.Right);

            Assert.Greater(stepper.Steps, 0);
            Assert.Greater(tracks.StrengthAt(new Vector2(0.5f, 0.7f)), 0f);
        }

        [Test]
        public void Boot_DepressionHasDistinctHeelAndToeAtFootScale()
        {
            var tracks = new YardSnowTracks(_ => true);
            Assert.IsTrue(tracks.Mark(new Vector2(0.5f, 0.5f), RoomFacing.Down, true));

            var pixels = new byte[YardSnowTracks.MapWidth * YardSnowTracks.MapHeight];
            tracks.CopyTo(pixels);
            var row = YardSnowTracks.MapHeight / 2;
            var column = YardSnowTracks.MapWidth / 2 - 2;

            Assert.Greater(pixels[(row - 3) * YardSnowTracks.MapWidth + column], 145);
            Assert.Greater(pixels[row * YardSnowTracks.MapWidth + column], 145);
            Assert.Less(pixels[(row - 2) * YardSnowTracks.MapWidth + column], 132);
            Assert.Zero(pixels[(row + 4) * YardSnowTracks.MapWidth + column]);
            Assert.Zero(pixels[row * YardSnowTracks.MapWidth + column + 3]);
        }

        [Test]
        public void Boot_DepressionStopsAtTheSnowBoundary()
        {
            var tracks = new YardSnowTracks(point => point.x < 0.5f);
            Assert.IsTrue(tracks.Mark(new Vector2(0.499f, 0.5f), RoomFacing.Right, true));
            var pixels = new byte[YardSnowTracks.MapWidth * YardSnowTracks.MapHeight];
            tracks.CopyTo(pixels);
            var center = YardSnowTracks.MapHeight / 2;

            for (var y = center - 6; y <= center + 6; y++)
                for (var x = YardSnowTracks.MapWidth / 2; x < YardSnowTracks.MapWidth / 2 + 6; x++)
                    Assert.Zero(pixels[y * YardSnowTracks.MapWidth + x]);
        }

        [Test]
        public void Footprints_HaveEqualSpacingInWorldPixelsOnBothAxes()
        {
            var start = new Vector2(0.5f, 0.5f);
            var horizontal = new YardFootprintStepper(new YardSnowTracks(_ => true));
            var vertical = new YardFootprintStepper(new YardSnowTracks(_ => true));
            horizontal.Reset(start);
            vertical.Reset(start);
            horizontal.Observe(start + new Vector2(0.025f, 0f), RoomFacing.Right);
            vertical.Observe(start + new Vector2(0f, 0.025f * YardSnowTracks.MapWidth / YardSnowTracks.MapHeight), RoomFacing.Down);

            Assert.AreEqual(2, horizontal.Steps);
            Assert.AreEqual(horizontal.Steps, vertical.Steps);
        }
    }
}
