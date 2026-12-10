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
    }
}
