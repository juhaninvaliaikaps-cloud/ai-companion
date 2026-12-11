using System;
using AICompanion.Core;
using NUnit.Framework;

namespace AICompanion.Tests.EditMode
{
    public class YardLightingTests
    {
        static readonly RoomSun StandardSun = new RoomSun { SunriseHour = 6d, SunsetHour = 18d };

        [TestCase(4.875f, RoomDayPart.Night, RoomDayPart.Dawn, 0.078125f)]
        [TestCase(6.375f, RoomDayPart.Dawn, RoomDayPart.Day, 0.578125f)]
        [TestCase(16.875f, RoomDayPart.Day, RoomDayPart.Dusk, 0.921875f)]
        [TestCase(18.375f, RoomDayPart.Dusk, RoomDayPart.Night, 0.421875f)]
        public void TwilightUsesSmoothstepForBothPlatesAndDaylight(
            float hour, RoomDayPart from, RoomDayPart to, float daylight)
        {
            var sample = YardLighting.Sample(hour, StandardSun);

            Assert.That(sample.From, Is.EqualTo(from));
            Assert.That(sample.To, Is.EqualTo(to));
            Assert.That(sample.Blend, Is.EqualTo(0.15625f).Within(0.00001f));
            Assert.That(sample.Daylight, Is.EqualTo(daylight).Within(0.00001f));
        }

        [TestCase(4.5f, RoomDayPart.Night, 0f)]
        [TestCase(6f, RoomDayPart.Dawn, 0.5f)]
        [TestCase(7.5f, RoomDayPart.Day, 1f)]
        [TestCase(16.5f, RoomDayPart.Day, 1f)]
        [TestCase(18f, RoomDayPart.Dusk, 0.5f)]
        [TestCase(19.5f, RoomDayPart.Night, 0f)]
        public void KeyframesAreContinuous(float hour, RoomDayPart part, float daylight)
        {
            AssertKey(StandardSun, hour, part, daylight);
        }

        [TestCase(0f, RoomDayPart.Night, 0f)]
        [TestCase(12f, RoomDayPart.Day, 1f)]
        public void OutsideTwilightHoldsOnePlate(float hour, RoomDayPart part, float daylight)
        {
            AssertHold(YardLighting.Sample(hour, StandardSun), part, daylight);
        }

        [TestCase(6, 21, RoomDayPart.Day, 1f)]
        [TestCase(12, 21, RoomDayPart.Night, 0f)]
        public void PolarSunHoldsOnePlateAllDay(int month, int day, RoomDayPart part, float daylight)
        {
            var sun = RoomDaylight.ForDate(new DateTime(2026, month, day), 90d, 25.7d, TimeSpan.FromHours(2));

            Assert.That(sun.HasSunrise, Is.False);
            AssertHold(YardLighting.Sample(0f, sun), part, daylight);
            AssertHold(YardLighting.Sample(12f, sun), part, daylight);
            AssertHold(YardLighting.Sample(23.99f, sun), part, daylight);
        }

        [Test]
        public void SunsetAfterMidnightUsesTheSameCurveOnBothSides()
        {
            var sun = RoomDaylight.ForDate(new DateTime(2026, 6, 21), 65.5d, 25.7d, TimeSpan.FromHours(3));
            Assert.That(sun.SunsetHour, Is.GreaterThan(24d));

            var atMidnight = YardLighting.Sample(0f, sun);
            Assert.That(atMidnight.From, Is.EqualTo(RoomDayPart.Day));
            Assert.That(atMidnight.To, Is.EqualTo(RoomDayPart.Dusk));
            Assert.That(atMidnight.Blend, Is.InRange(0.01f, 0.99f));
            AssertClose(YardLighting.Sample(24f, sun), atMidnight, 0f);
            AssertClose(YardLighting.Sample(23.999f, sun), YardLighting.Sample(0.001f, sun), 0.01f);
            AssertClose(YardLighting.Sample(-0.25f, sun), YardLighting.Sample(23.75f, sun), 0f);

            var wrappedSun = sun;
            wrappedSun.SunsetHour -= 24d;
            AssertClose(YardLighting.Sample(0f, wrappedSun), atMidnight, 0.00001f);
        }

        [Test]
        public void ShortDayFadesMeetAtFullDaylight()
        {
            var sun = new RoomSun { SunriseHour = 11.5d, SunsetHour = 12.5d };

            AssertKey(sun, 12f, RoomDayPart.Day, 1f);
            Assert.That(YardLighting.Sample(11.75f, sun).Daylight, Is.EqualTo(0.75f));
            Assert.That(YardLighting.Sample(12.25f, sun).Daylight, Is.EqualTo(0.75f));
        }

        [Test]
        public void ShortNightFadesMeetAtFullDark()
        {
            var sun = new RoomSun { SunriseHour = 0.5d, SunsetHour = 23.5d };

            AssertKey(sun, 0f, RoomDayPart.Night, 0f);
            Assert.That(YardLighting.Sample(23.75f, sun).Daylight, Is.EqualTo(0.25f));
            Assert.That(YardLighting.Sample(0.25f, sun).Daylight, Is.EqualTo(0.25f));
        }

        [TestCase(12d, 12d, RoomDayPart.Night, 0f)]
        [TestCase(0d, 24d, RoomDayPart.Day, 1f)]
        public void DegenerateSolarIntervalsHoldOnePlate(double sunrise, double sunset, RoomDayPart part, float daylight)
        {
            var sun = new RoomSun { SunriseHour = sunrise, SunsetHour = sunset };

            AssertHold(YardLighting.Sample(12f, sun), part, daylight);
        }

        static void AssertHold(YardLightingSample sample, RoomDayPart part, float daylight)
        {
            Assert.That(sample.From, Is.EqualTo(part));
            Assert.That(sample.To, Is.EqualTo(part));
            Assert.That(sample.Blend, Is.Zero);
            Assert.That(sample.Daylight, Is.EqualTo(daylight));
        }

        static void AssertKey(RoomSun sun, float hour, RoomDayPart part, float daylight)
        {
            var key = YardLighting.Sample(hour, sun);
            Assert.That(PlateWeight(key, part), Is.EqualTo(1f));
            Assert.That(key.Daylight, Is.EqualTo(daylight));
            AssertClose(YardLighting.Sample(hour - 0.001f, sun), key, 0.0001f);
            AssertClose(YardLighting.Sample(hour + 0.001f, sun), key, 0.0001f);
        }

        static void AssertClose(YardLightingSample actual, YardLightingSample expected, float tolerance)
        {
            Assert.That(actual.Blend, Is.InRange(0f, 1f));
            Assert.That(actual.Daylight, Is.InRange(0f, 1f));
            Assert.That(Math.Abs(actual.Daylight - expected.Daylight), Is.LessThanOrEqualTo(tolerance));
            foreach (RoomDayPart part in Enum.GetValues(typeof(RoomDayPart)))
            {
                Assert.That(Math.Abs(PlateWeight(actual, part) - PlateWeight(expected, part)),
                    Is.LessThanOrEqualTo(tolerance), part.ToString());
            }
        }

        static float PlateWeight(YardLightingSample sample, RoomDayPart part)
        {
            return (sample.From == part ? 1f - sample.Blend : 0f)
                + (sample.To == part ? sample.Blend : 0f);
        }
    }
}
