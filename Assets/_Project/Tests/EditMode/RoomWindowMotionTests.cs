using System;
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
        public void NorthernLights_OnlyOnSomeWinterNights()
        {
            // Every night of three winters: some have them, most don't.
            var nights = 0;
            var aurora = 0;
            for (var year = 2026; year < 2029; year++)
            {
                for (var night = new DateTime(year, 12, 1, 22, 0, 0); night < new DateTime(year + 1, 3, 1); night = night.AddDays(1))
                {
                    nights++;
                    if (RoomWindowMotion.AuroraTonight(night, RoomSeason.Winter))
                        aurora++;
                }
            }

            Assert.That(aurora, Is.GreaterThan(0), "some winter nights");
            Assert.That(aurora, Is.LessThan(nights), "not every night");
            Assert.That(aurora / (float)nights, Is.InRange(RoomWindowMotion.AuroraNightChance - 0.12f, RoomWindowMotion.AuroraNightChance + 0.12f));
        }

        [Test]
        public void NorthernLights_StayTheSameAllNight_AndAfterReopening()
        {
            // The answer comes from the night's date only, so evening, midnight and early morning
            // agree, and asking again (reopening the room, restarting) gives the same answer.
            for (var day = 0; day < 90; day++)
            {
                var evening = new DateTime(2026, 12, 1, 18, 0, 0).AddDays(day);
                var tonight = RoomWindowMotion.AuroraTonight(evening, RoomSeason.Winter);
                Assert.That(RoomWindowMotion.AuroraTonight(evening.AddHours(5), RoomSeason.Winter), Is.EqualTo(tonight));
                Assert.That(RoomWindowMotion.AuroraTonight(evening.AddHours(11.5), RoomSeason.Winter), Is.EqualTo(tonight));
                Assert.That(RoomWindowMotion.AuroraTonight(evening.AddMinutes(17), RoomSeason.Winter), Is.EqualTo(tonight));
            }

            Assert.That(RoomWindowMotion.NightOf(new DateTime(2026, 12, 22, 3, 0, 0)), Is.EqualTo(new DateTime(2026, 12, 21)));
            Assert.That(RoomWindowMotion.NightOf(new DateTime(2026, 12, 21, 21, 0, 0)), Is.EqualTo(new DateTime(2026, 12, 21)));
        }

        [Test]
        public void NorthernLights_NeverOutsideWinter()
        {
            for (var day = 0; day < 365; day++)
            {
                var night = new DateTime(2027, 1, 1, 23, 0, 0).AddDays(day);
                Assert.That(RoomWindowMotion.AuroraTonight(night, RoomSeason.Spring), Is.False);
                Assert.That(RoomWindowMotion.AuroraTonight(night, RoomSeason.Summer), Is.False);
                Assert.That(RoomWindowMotion.AuroraTonight(night, RoomSeason.Autumn), Is.False);
            }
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
