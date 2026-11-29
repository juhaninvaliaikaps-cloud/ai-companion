using AICompanion.Core;
using NUnit.Framework;
using UnityEngine;

namespace AICompanion.Tests.EditMode
{
    public sealed class RoomWindowMotionTests
    {
        [Test]
        public void AuroraFollowsSolarDarkness()
        {
            var day = RoomWindowMotion.Darkness(new Color(0.9f, 0.9f, 1f));
            var dusk = RoomWindowMotion.Darkness(new Color(0.2f, 0.2f, 0.35f));
            var night = RoomWindowMotion.Darkness(new Color(0.07f, 0.09f, 0.21f));
            Assert.That(RoomWindowMotion.Aurora(day, 8f), Is.Zero);
            Assert.That(RoomWindowMotion.Aurora(dusk, 8f), Is.InRange(0.1f, 0.9f));
            Assert.That(RoomWindowMotion.Aurora(night, 8f), Is.EqualTo(1f));
        }

        [Test]
        public void AuroraFadesAndLeavesAQuietInterval()
        {
            Assert.That(RoomWindowMotion.Aurora(1f, 21f), Is.InRange(0.1f, 0.9f));
            Assert.That(RoomWindowMotion.Aurora(1f, 40f), Is.Zero);
            Assert.That(RoomWindowMotion.Aurora(1f, 108f), Is.EqualTo(1f));
        }
    }
}
