using AICompanion.Core;
using NUnit.Framework;

namespace AICompanion.Tests.EditMode
{
    public sealed class YardWindTests
    {
        [Test]
        public void StormAndPreviewDriveTheSameBoundedGust()
        {
            var calm = new YardWind();
            var storm = new YardWind();
            var preview = new YardWind();
            for (var i = 0; i < 80; i++)
            {
                calm.Advance(0f, 0.02f, false);
                storm.Advance(0f, 0.02f, true);
                preview.Advance(0f, 0.02f, false, 1f);
            }

            Assert.That(calm.Gust, Is.LessThan(storm.Gust));
            Assert.That(storm.Gust, Is.LessThan(preview.Gust));
            Assert.That(preview.Gust, Is.InRange(0f, 1f));
            Assert.That(calm.Travel, Is.LessThan(storm.Travel));
        }

        [Test]
        public void ALongSuspensionDoesNotJumpTheSnowOrSnapTheGust()
        {
            var wind = new YardWind();
            wind.Advance(0f, 60f, true);

            Assert.That(wind.Gust, Is.InRange(0f, 0.061f));
            Assert.That(wind.Travel, Is.InRange(0.025f, 0.05f));
        }

        [Test]
        public void WindTravelContinuesWhenAGustSubsides()
        {
            var wind = new YardWind();
            for (var i = 0; i < 40; i++)
                wind.Advance(0f, 0.1f, true);
            var priorTravel = wind.Travel;
            var priorGust = wind.Gust;

            wind.Advance(10f, 0.1f, false);

            Assert.That(wind.Travel, Is.GreaterThan(priorTravel));
            Assert.That(wind.Gust, Is.LessThan(priorGust));
        }
    }
}