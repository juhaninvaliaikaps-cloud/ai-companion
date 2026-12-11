using AICompanion.LivePortrait;
using AICompanion.P2lRuntime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AICompanion.Tests.EditMode
{
    public sealed class LivePortraitTests
    {
        [Test]
        public void BlinkClosesAndReturnsToOpen()
        {
            var motion = new PortraitMotion();
            motion.Advance(0.1f, 0);
            Assert.AreEqual(0, motion.Blink);
            motion.BlinkNow();
            motion.Advance(0.06f, 0);
            Assert.AreEqual(1, motion.Blink);
            motion.Advance(0.16f, 0);
            Assert.AreEqual(0, motion.Blink);
        }

        [Test]
        public void AudioOpensTheMouthAndSilenceClosesIt()
        {
            var motion = new PortraitMotion();
            motion.Advance(0.1f, 0.001f);
            Assert.AreEqual(0, motion.MouthOpen);
            motion.Advance(0.1f, 0.17f);
            Assert.Greater(motion.MouthOpen, 0.5f);
            motion.Advance(0.2f, 0);
            Assert.AreEqual(0, motion.MouthOpen);
        }

        [Test]
        public void TurnIsSmoothedAndBounded()
        {
            var motion = new PortraitMotion();
            motion.Advance(0.01f, 0, 9f);
            Assert.That(motion.HeadTurn, Is.InRange(0.01f, 0.2f));
            motion.Advance(1f, 0, -9f);
            Assert.That(motion.HeadTurn, Is.InRange(-1f, -0.9f));
        }

        [Test]
        public void NativeRigCombinesBlinkMouthAndTurn()
        {
            const string path = "Assets/_Project/Spikes/LivePortrait/happi_portrait.bytes";
            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
            Assert.IsNotNull(asset);
            var frame = P2lFrame.Load(asset.bytes);
            try
            {
                var turn = frame.ParameterIndex("HeadTurn");
                var blink = frame.ParameterIndex("Blink");
                var mouth = frame.ParameterIndex("MouthOpen");
                Assert.GreaterOrEqual(turn, 0);
                Assert.GreaterOrEqual(blink, 0);
                Assert.GreaterOrEqual(mouth, 0);
                var mid = (frame.Meshes[0].VertexCount / 2 + 20) * 2;
                var origin = frame.Meshes[0].Vertices[mid];
                frame.SetParameter(turn, 1f);
                frame.SetParameter(blink, 1f);
                frame.SetParameter(mouth, 1f);
                frame.Update(1f / 60f);
                frame.Pull();
                Assert.AreEqual(1f, frame.Meshes[1].Opacity, 0.001f);
                Assert.AreEqual(0f, frame.Meshes[2].Opacity, 0.001f);
                Assert.Greater(frame.Meshes[0].Vertices[mid], origin + 1f);
                Assert.AreEqual(frame.Meshes[0].Vertices[mid], frame.Meshes[1].Vertices[mid], 0.001f);
                Assert.AreEqual(0f, frame.Meshes[0].Vertices[0], 0.001f, "the image edge is anchored");
            }
            finally
            {
                frame.Free();
            }
        }
    }
}
