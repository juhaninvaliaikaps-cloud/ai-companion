using System;
using AICompanion.Audio;
using AICompanion.Core;
using NUnit.Framework;
using UnityEngine;

namespace AICompanion.Tests.EditMode
{
    public sealed class YardSpatialAudioTests
    {
        [TestCase(YardSpatialAudio.Emitter.WestGrove, 0.08f, 0.42f)]
        [TestCase(YardSpatialAudio.Emitter.EastGrove, 0.82f, 0.32f)]
        [TestCase(YardSpatialAudio.Emitter.Lake, 0.29f, 0.23f)]
        public void AtEmitter_TheSoundIsCenteredAndAtFullGain(YardSpatialAudio.Emitter emitter, float x, float y)
        {
            YardSpatialAudio.Mix(emitter, new Vector2(x, y), out var pan, out var gain);

            Assert.That(pan, Is.EqualTo(0f).Within(0.001f));
            Assert.That(gain, Is.EqualTo(1f).Within(0.001f));
        }

        [Test]
        public void CrossingTheLakeEmitter_ReversesPan()
        {
            YardSpatialAudio.Mix(YardSpatialAudio.Emitter.Lake, new Vector2(0.19f, 0.42f), out var fromWest, out _);
            YardSpatialAudio.Mix(YardSpatialAudio.Emitter.Lake, new Vector2(0.39f, 0.42f), out var fromEast, out _);

            Assert.That(fromWest, Is.GreaterThan(0f));
            Assert.That(fromEast, Is.EqualTo(-fromWest).Within(0.001f));
        }

        [Test]
        public void MovingSouthOfTheLake_ReducesGainWithoutChangingPan()
        {
            YardSpatialAudio.Mix(YardSpatialAudio.Emitter.Lake, new Vector2(0.29f, 0.35f), out var nearPan, out var nearGain);
            YardSpatialAudio.Mix(YardSpatialAudio.Emitter.Lake, new Vector2(0.29f, 0.85f), out var farPan, out var farGain);

            Assert.That(nearGain, Is.GreaterThan(farGain));
            Assert.That(farPan, Is.EqualTo(nearPan).Within(0.001f));
        }

        [Test]
        public void AcrossTheYard_PanAndGainStayBounded()
        {
            YardSpatialAudio.Mix(YardSpatialAudio.Emitter.WestGrove, new Vector2(1f, 1f), out var pan, out var gain);

            Assert.That(pan, Is.EqualTo(-0.8f).Within(0.001f));
            Assert.That(gain, Is.EqualTo(0.35f).Within(0.001f));
        }

        [Test]
        public void UnassignedEmitter_KeepsTheAuthoredMix()
        {
            YardSpatialAudio.Mix(YardSpatialAudio.Emitter.None, Vector2.one, out var pan, out var gain);

            Assert.That(pan, Is.Zero);
            Assert.That(gain, Is.EqualTo(1f));
        }

        [TestCase(-1f, 1f)]
        [TestCase(0f, 1f)]
        [TestCase(0.5f, 1.1f)]
        [TestCase(1f, 1.2f)]
        [TestCase(2f, 1.2f)]
        public void WindGain_UsesTheBoundedSharedGust(float gust, float gain)
        {
            Assert.That(YardSpatialAudio.WindGain(gust), Is.EqualTo(gain).Within(0.001f));
        }

        [Test]
        public void YardAsset_UsesBothGrovesForBirdsAndTheLakeForIce()
        {
            var yard = Resources.Load<PlaceAmbience>("Ambience/Yard");
            Assert.That(yard, Is.Not.Null);
            Assert.That(yard.loops[0].yardWind, Is.True);

            var west = 0;
            var east = 0;
            var lake = 0;
            foreach (var shot in yard.oneShots)
            {
                if (shot.clip.name.StartsWith("yard_lake_ice_boom", StringComparison.Ordinal))
                {
                    Assert.That(shot.yardEmitter, Is.EqualTo(YardSpatialAudio.Emitter.Lake), shot.clip.name);
                    lake++;
                }
                else
                {
                    Assert.That(shot.yardEmitter, Is.EqualTo(YardSpatialAudio.Emitter.WestGrove)
                        .Or.EqualTo(YardSpatialAudio.Emitter.EastGrove), shot.clip.name);
                    if (shot.yardEmitter == YardSpatialAudio.Emitter.WestGrove)
                        west++;
                    else
                        east++;
                }
            }

            Assert.That(west, Is.Positive);
            Assert.That(east, Is.Positive);
            Assert.That(lake, Is.EqualTo(2));
        }
    }
}
