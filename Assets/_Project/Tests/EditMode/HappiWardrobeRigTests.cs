using AICompanion.P2lRuntime;
using NUnit.Framework;
using PSD2Live.Runtime;
using UnityEditor;
using UnityEngine;

namespace AICompanion.Tests.EditMode
{
    public sealed class HappiWardrobeRigTests
    {
        [Test]
        public void WardrobeVariantsAreIndependentOnOneRig()
        {
            if (!P2l.Compatible())
                Assert.Ignore("The PSD2Live native runtime is not installed for this editor.");
            var art = AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Assets/_Project/Spikes/FullBodyHappi/happi_full_body.bytes");
            Assert.IsNotNull(art);
            var frame = P2lFrame.Load(art.bytes);
            try
            {
                var outfit = frame.ParameterIndex("Outfit");
                var hair = frame.ParameterIndex("Hairstyle");
                var breath = frame.ParameterIndex("Breath");
                Assert.That(outfit, Is.GreaterThanOrEqualTo(0));
                Assert.That(hair, Is.GreaterThanOrEqualTo(0));
                Assert.That(breath, Is.GreaterThanOrEqualTo(0));
                Assert.That(frame.MeshCount, Is.EqualTo(8));

                for (var clothes = 0; clothes < 2; clothes++)
                for (var style = 0; style < 3; style++)
                {
                    frame.SetParameter(outfit, clothes);
                    frame.SetParameter(hair, style);
                    frame.Evaluate();
                    frame.Pull();
                    var straight = style == 0 ? 1f : 0f;
                    var waves = style == 1 ? 1f : 0f;
                    Assert.That(frame.Meshes[0].Opacity, Is.EqualTo(straight));
                    Assert.That(frame.Meshes[1].Opacity, Is.EqualTo(waves));
                    Assert.That(frame.Meshes[2].Opacity, Is.EqualTo(1f));
                    Assert.That(frame.Meshes[3].Opacity, Is.EqualTo(1 - clothes));
                    Assert.That(frame.Meshes[4].Opacity, Is.EqualTo(clothes));
                    Assert.That(frame.Meshes[5].Opacity, Is.EqualTo(1f));
                    Assert.That(frame.Meshes[6].Opacity, Is.EqualTo(straight));
                    Assert.That(frame.Meshes[7].Opacity, Is.EqualTo(waves));
                }

                var rest = frame.Meshes[4].Vertices[1];
                frame.SetParameter(hair, 1f);
                frame.SetParameter(breath, 1f);
                frame.Evaluate();
                frame.Pull();
                Assert.That(frame.Meshes[4].Vertices[1], Is.Not.EqualTo(rest));
                Assert.That(frame.Meshes[4].Opacity, Is.EqualTo(1f));
                Assert.That(frame.Meshes[7].Opacity, Is.EqualTo(1f));
            }
            finally
            {
                frame.Free();
            }
        }
    }
}
