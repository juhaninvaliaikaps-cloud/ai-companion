using System;
using System.Collections.Generic;
using System.IO;
using AICompanion.Audio;
using AICompanion.Core;
using NUnit.Framework;
using UnityEngine;

namespace AICompanion.Tests.EditMode
{
    /// <summary>
    /// JUH-303: the yard's winter sounds, and the place id the room view asks for.
    /// The sounds are data, so these tests check the data the build ships and the one rule that
    /// picks a place.
    /// </summary>
    public sealed class YardAmbienceTests
    {
        static string CabinFolder => Path.Combine(Application.streamingAssetsPath, "Packs", "lapland-cabin");

        static HomePack Cabin()
        {
            var load = HomePacks.Load(CabinFolder, path => Resources.Load(path) != null);
            Assert.IsTrue(load.Ok, string.Join("\n", load.Problems));
            return load.Pack;
        }

        static PlaceAmbience Yard()
        {
            var yard = Resources.Load<PlaceAmbience>("Ambience/Yard");
            Assert.IsNotNull(yard, "Resources/Ambience/Yard.asset");
            return yard;
        }

        [Test]
        public void PlaceAssets_NamePlacesTheCabinPackHas()
        {
            var pack = Cabin();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var place in pack.Manifest.places)
                ids.Add(place.id);

            var assets = Resources.LoadAll<PlaceAmbience>("Ambience");
            Assert.GreaterOrEqual(assets.Length, 4);
            foreach (var asset in assets)
            {
                Assert.IsFalse(string.IsNullOrEmpty(asset.placeId), asset.name);
                CollectionAssert.Contains(ids, asset.placeId, asset.name);
            }
        }

        [Test]
        public void Ambience_FollowsTheVisitsPlace_AndFallsBackToTheCabinRoom()
        {
            Assert.AreEqual("main-room", HomeAmbience.For(null), "a room without a pack keeps the cabin room");

            var visit = HomeVisit.Begin(Cabin());
            Assert.IsNotNull(visit);
            Assert.AreEqual("main-room", HomeAmbience.For(visit));

            Assert.IsTrue(visit.MoveUser("cabin-door"));
            Assert.AreEqual("yard", visit.UserPlace);
            Assert.AreEqual("yard", HomeAmbience.For(visit));
            Assert.AreEqual(HomeAmbience.For(visit), Yard().placeId, "the yard asset answers to the yard place");
        }

        [Test]
        public void Yard_HasTheWinterWindLoop()
        {
            var yard = Yard();
            Assert.AreEqual("yard", yard.placeId);
            Assert.IsTrue(yard.HasLoops);
            Assert.AreEqual(1, yard.loops.Length, "one always-on layer, like the cabin room tone");
            var wind = yard.loops[0];
            Assert.IsNotNull(wind.clip);
            Assert.AreEqual(0.6f, wind.volume, 0.001f);
            Assert.IsTrue(wind.nature, "the wind is nature, not the room's ambience");
        }

        [Test]
        public void Yard_SnowstormPicksOneOfTheFourStormLoops()
        {
            var yard = Yard();
            Assert.AreEqual(1, yard.conditionalLoops.Length);
            var storm = yard.conditionalLoops[0];
            Assert.AreEqual("snowstorm", storm.condition, "the event HomeNow already publishes");
            Assert.AreEqual(4, storm.clips.Length);
            foreach (var clip in storm.clips)
                Assert.IsNotNull(clip);
            Assert.AreEqual(0.9f, storm.volume, 0.001f);
            Assert.IsTrue(storm.nature);
        }

        [Test]
        public void Yard_WinterBirdsTheWaxwingAndTheIceBoomsAreOneShots()
        {
            var yard = Yard();
            Assert.IsTrue(yard.HasOneShots);
            Assert.AreEqual(9, yard.oneShots.Length);
            for (var i = 0; i < yard.oneShots.Length; i++)
            {
                var shot = yard.oneShots[i];
                var where = "one-shot " + i + " (" + (shot.clip != null ? shot.clip.name : "no clip") + ")";
                Assert.IsNotNull(shot.clip, where);
                Assert.IsTrue(shot.nature, where);
                Assert.IsFalse(shot.music, where);
                Assert.IsTrue(string.IsNullOrEmpty(shot.condition), where + " plays whenever the yard is current");
                Assert.GreaterOrEqual(shot.minSeconds, 40f, where);
                Assert.Less(shot.minSeconds, shot.maxSeconds, where);
                Assert.GreaterOrEqual(shot.minVolume, 0.4f, where);
                Assert.LessOrEqual(shot.maxVolume, 0.8f, where);
                Assert.GreaterOrEqual(shot.minPitch, 0.9f, where);
                Assert.LessOrEqual(shot.maxPitch, 1.1f, where);
            }
        }
    }
}
