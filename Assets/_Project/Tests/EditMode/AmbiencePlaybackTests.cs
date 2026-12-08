using AICompanion.Audio;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Audio;

namespace AICompanion.Tests.EditMode
{
    public sealed class AmbiencePlaybackTests
    {
        sealed class FixedRandom : IAmbienceRandom
        {
            public double NextDouble() { return 0.5; }
            public int Next(int max) { return 0; }
        }

        [Test]
        public void Mixer_HasTheFiveGroupsAndExposedVolumes()
        {
            var mixer = Resources.Load<AudioMixer>(AudioRouting.MixerResource);
            Assert.IsNotNull(mixer);
            foreach (var group in new[] { "Master", "Ambience", "Nature", "HappiVoice", "UI" })
            {
                var found = mixer.FindMatchingGroups(group);
                Assert.IsNotNull(found, group);
                Assert.Greater(found.Length, 0, group);
            }
            foreach (var parameter in new[] { "MasterVolume", "AmbienceVolume", "NatureVolume", "HappiVoiceVolume", "UIVolume" })
            {
                float value;
                Assert.IsTrue(mixer.GetFloat(parameter, out value), parameter);
            }
        }

        [Test]
        public void Crossfade_MovesFromOldToNewOverTwoSeconds()
        {
            var playback = new AmbiencePlayback(new FixedRandom());
            var a = Place("main-room");
            var b = Place("sauna");
            playback.SetPlace(a, 10f);
            playback.SetPlace(b, 20f);

            Assert.AreEqual(0f, playback.CurrentWeight(20f), 0.0001f);
            Assert.AreEqual(1f, playback.PreviousWeight(20f), 0.0001f);
            Assert.AreEqual(0.5f, playback.CurrentWeight(21f), 0.0001f);
            Assert.AreEqual(1f, playback.CurrentWeight(22f), 0.0001f);
            playback.Tick(22f);
            Assert.IsNull(playback.Previous);
        }

        [Test]
        public void FadeOut_ToSilence_ReachesZeroAfterTwoSeconds()
        {
            var playback = new AmbiencePlayback(new FixedRandom());
            playback.SetPlace(Place("main-room"), 0f);
            playback.Tick(2f);
            playback.SetPlace(null, 10f);

            Assert.AreEqual(0f, playback.CurrentWeight(10f), 0.0001f);
            Assert.AreEqual(1f, playback.PreviousWeight(10f), 0.0001f);
            Assert.AreEqual(0f, playback.CurrentWeight(11f), 0.0001f);
            Assert.AreEqual(0.5f, playback.PreviousWeight(11f), 0.0001f);
            Assert.AreEqual(0f, playback.PreviousWeight(12f), 0.0001f);
            playback.Tick(12f);
            Assert.IsNull(playback.Previous);
        }

        [Test]
        public void FadeIn_FromSilence_StartsAtZeroAndReachesOne()
        {
            var playback = new AmbiencePlayback(new FixedRandom());
            playback.SetPlace(Place("main-room"), 10f);

            Assert.AreEqual(0f, playback.CurrentWeight(10f), 0.0001f);
            Assert.AreEqual(0f, playback.PreviousWeight(10f), 0.0001f);
            Assert.AreEqual(0.5f, playback.CurrentWeight(11f), 0.0001f);
            Assert.AreEqual(1f, playback.CurrentWeight(12f), 0.0001f);
        }

        [Test]
        public void OneShot_EmptySlotsAreSkippedAndThePlayedEntrySetsTheInterval()
        {
            var playback = new AmbiencePlayback(new FixedRandom());
            var clip = AudioClip.Create("test", 16, 1, 44100, false);
            var place = Place("kitchen");
            place.oneShots = new[]
            {
                new PlaceAmbience.OneShot { minSeconds = 1f, maxSeconds = 1f },
                new PlaceAmbience.OneShot { clip = clip, minSeconds = 3f, maxSeconds = 3f },
            };
            playback.SetPlace(place, 0f);

            PlaceAmbience.OneShot shot;
            float volume;
            float pitch;
            Assert.IsTrue(playback.TryTakeOneShot(3f, out shot, out volume, out pitch));
            Assert.AreSame(clip, shot.clip);
            Assert.AreEqual(6f, playback.NextShotAt, 0.0001f);
        }

        [Test]
        public void OneShot_UsesTheConfiguredIntervalAndRandomRange()
        {
            var playback = new AmbiencePlayback(new FixedRandom());
            var clip = AudioClip.Create("test", 16, 1, 44100, false);
            var place = Place("yard");
            place.oneShots = new[]
            {
                new PlaceAmbience.OneShot
                {
                    clip = clip,
                    minSeconds = 5f,
                    maxSeconds = 5f,
                    minVolume = 0.2f,
                    maxVolume = 0.8f,
                    minPitch = 0.8f,
                    maxPitch = 1.2f,
                },
            };
            playback.SetPlace(place, 0f);

            PlaceAmbience.OneShot shot;
            float volume;
            float pitch;
            Assert.IsFalse(playback.TryTakeOneShot(4.9f, out shot, out volume, out pitch));
            Assert.IsTrue(playback.TryTakeOneShot(5f, out shot, out volume, out pitch));
            Assert.AreSame(clip, shot.clip);
            Assert.AreEqual(0.5f, volume, 0.0001f);
            Assert.AreEqual(1f, pitch, 0.0001f);
            Assert.AreEqual(10f, playback.NextShotAt, 0.0001f);
        }

        [Test]
        public void MissingClip_IsSkippedWithoutThrowing()
        {
            var playback = new AmbiencePlayback(new FixedRandom());
            var place = Place("kitchen");
            place.oneShots = new[] { new PlaceAmbience.OneShot { minSeconds = 1f, maxSeconds = 1f } };
            playback.SetPlace(place, 0f);

            PlaceAmbience.OneShot shot;
            float volume;
            float pitch;
            Assert.IsFalse(playback.TryTakeOneShot(1f, out shot, out volume, out pitch));
            Assert.IsNull(shot);
        }

        [Test]
        public void Music_FirstPhraseIsDueAfterTheFadeThenUsesTheLongGap()
        {
            var playback = new AmbiencePlayback(new ZeroRandom());
            var clip = AudioClip.Create("piano", 16, 1, 44100, false);
            var place = Place("main-room");
            place.oneShots = new[]
            {
                new PlaceAmbience.OneShot
                {
                    clip = clip,
                    minSeconds = 90f,
                    maxSeconds = 240f,
                    music = true,
                    minPitch = 1f,
                    maxPitch = 1f,
                },
            };
            playback.SetPlace(place, 10f);

            PlaceAmbience.OneShot shot;
            float volume;
            float pitch;
            Assert.AreEqual(12f, playback.NextShotAt, 0.0001f);
            Assert.IsFalse(playback.TryTakeOneShot(11.9f, out shot, out volume, out pitch));
            Assert.IsTrue(playback.TryTakeOneShot(12f, out shot, out volume, out pitch));
            Assert.AreSame(clip, shot.clip);
            Assert.AreEqual(1f, pitch, 0.0001f);
            Assert.AreEqual(102f, playback.NextShotAt, 0.0001f);
        }

        [Test]
        public void ConditionalLayer_FadesInAndOutOverTwoSeconds()
        {
            var playback = new AmbiencePlayback(new FixedRandom());
            playback.SetCondition("thunderstorm", true, 10f);

            Assert.AreEqual(0f, playback.ConditionWeight("thunderstorm", 10f), 0.0001f);
            Assert.AreEqual(0.5f, playback.ConditionWeight("thunderstorm", 11f), 0.0001f);
            Assert.AreEqual(1f, playback.ConditionWeight("thunderstorm", 12f), 0.0001f);
            Assert.IsTrue(playback.IsOn("thunderstorm"));

            playback.SetCondition("thunderstorm", false, 20f);
            Assert.IsFalse(playback.IsOn("thunderstorm"));
            Assert.AreEqual(1f, playback.ConditionWeight("thunderstorm", 20f), 0.0001f);
            Assert.AreEqual(0.5f, playback.ConditionWeight("thunderstorm", 21f), 0.0001f);
            Assert.AreEqual(0f, playback.ConditionWeight("thunderstorm", 22f), 0.0001f);
        }

        [Test]
        public void ConditionalLayer_PicksANewClipEachTimeItComesOnFromSilence()
        {
            var random = new CountingRandom();
            var playback = new AmbiencePlayback(random);
            playback.SetCondition("fireplace", true, 0f);
            Assert.AreEqual(0, playback.ClipIndex("fireplace", 2));
            Assert.AreEqual(0, playback.ClipIndex("fireplace", 2));

            playback.SetCondition("fireplace", false, 2f);
            Assert.AreEqual(0, playback.ClipIndex("fireplace", 2), "the clip stays while it fades out");

            playback.SetCondition("fireplace", true, 4f);
            Assert.AreEqual(1, playback.ClipIndex("fireplace", 2));
        }

        [Test]
        public void MusicOneShot_NeverPitchShifts()
        {
            var clip = AudioClip.Create("music", 16, 1, 44100, false);
            var music = new AmbiencePlayback(new ZeroRandom());
            var place = Place("main-room");
            place.oneShots = new[]
            {
                new PlaceAmbience.OneShot
                {
                    clip = clip,
                    minSeconds = 2f,
                    maxSeconds = 2f,
                    minVolume = 0.5f,
                    maxVolume = 0.5f,
                    minPitch = 0.25f,
                    maxPitch = 1.75f,
                    music = true,
                },
            };
            music.SetPlace(place, 0f);

            PlaceAmbience.OneShot shot;
            float volume;
            float pitch;
            Assert.IsTrue(music.TryTakeOneShot(2f, out shot, out volume, out pitch));
            Assert.AreEqual(1f, pitch, 0.0001f);

            var shifted = new AmbiencePlayback(new ZeroRandom());
            var other = Place("yard");
            other.oneShots = new[]
            {
                new PlaceAmbience.OneShot
                {
                    clip = clip,
                    minSeconds = 2f,
                    maxSeconds = 2f,
                    minVolume = 0.5f,
                    maxVolume = 0.5f,
                    minPitch = 0.25f,
                    maxPitch = 1.75f,
                },
            };
            shifted.SetPlace(other, 0f);
            Assert.IsTrue(shifted.TryTakeOneShot(2f, out shot, out volume, out pitch));
            Assert.AreEqual(0.25f, pitch, 0.0001f);
        }

        [Test]
        public void ConditionalOneShot_PlaysOnlyWhileItsConditionIsOn()
        {
            var playback = new AmbiencePlayback(new FixedRandom());
            var clip = AudioClip.Create("settle", 16, 1, 44100, false);
            var place = Place("main-room");
            place.oneShots = new[]
            {
                new PlaceAmbience.OneShot
                {
                    clip = clip,
                    condition = "fireplace",
                    minSeconds = 5f,
                    maxSeconds = 5f,
                    minPitch = 1f,
                    maxPitch = 1f,
                },
            };
            playback.SetPlace(place, 0f);

            PlaceAmbience.OneShot shot;
            float volume;
            float pitch;
            Assert.IsFalse(playback.TryTakeOneShot(5f, out shot, out volume, out pitch));
            playback.SetCondition("fireplace", true, 5f);
            Assert.IsFalse(playback.TryTakeOneShot(5f, out shot, out volume, out pitch));
            Assert.IsTrue(playback.TryTakeOneShot(10f, out shot, out volume, out pitch));
            Assert.AreSame(clip, shot.clip);
            playback.SetCondition("fireplace", false, 10f);
            Assert.IsFalse(playback.TryTakeOneShot(20f, out shot, out volume, out pitch));
        }

        sealed class ZeroRandom : IAmbienceRandom
        {
            public double NextDouble() { return 0; }
            public int Next(int max) { return 0; }
        }

        sealed class CountingRandom : IAmbienceRandom
        {
            int _index;

            public double NextDouble() { return 0; }
            public int Next(int max)
            {
                if (max <= 0)
                    return 0;
                var value = _index % max;
                _index++;
                return value;
            }
        }

        static PlaceAmbience Place(string id)
        {
            var place = ScriptableObject.CreateInstance<PlaceAmbience>();
            place.placeId = id;
            return place;
        }
    }
}
