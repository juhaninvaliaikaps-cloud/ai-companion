using System;
using System.Collections.Generic;
using System.IO;
using AICompanion.P2lGpu;
using AICompanion.P2lRuntime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace AICompanion.Tests.EditMode
{
    // JUH-309 review: premultiplied pages, group depth, physics steps.
    public sealed class P2lGpuQualityTests
    {
        [Test]
        public void Premultiply_RoundsEveryChannelLikeCTimesAOver255()
        {
            var pixels = new Color32[256 * 256];
            for (var c = 0; c < 256; c++)
            {
                for (var a = 0; a < 256; a++)
                    pixels[c * 256 + a] = new Color32((byte)c, (byte)(255 - c), (byte)(c / 2), (byte)a);
            }

            P2lPages.Premultiply(pixels);
            for (var c = 0; c < 256; c++)
            {
                for (var a = 0; a < 256; a++)
                {
                    var p = pixels[c * 256 + a];
                    Assert.AreEqual(Expected(c, a), p.r, "r c=" + c + " a=" + a);
                    Assert.AreEqual(Expected(255 - c, a), p.g, "g c=" + c + " a=" + a);
                    Assert.AreEqual(Expected(c / 2, a), p.b, "b c=" + c + " a=" + a);
                    Assert.AreEqual(a, p.a);
                }
            }
        }

        static int Expected(int c, int a)
        {
            return (int)Math.Floor(c * a / 255.0 + 0.5);
        }

        [Test]
        public void Premultiply_ClearsTheColourOfInvisiblePixels_AndKeepsOpaqueOnes()
        {
            var pixels = new[] { new Color32(255, 40, 7, 0), new Color32(12, 34, 56, 255) };
            P2lPages.Premultiply(pixels);
            Assert.AreEqual(new Color32(0, 0, 0, 0), pixels[0]);
            Assert.AreEqual(new Color32(12, 34, 56, 255), pixels[1]);
            Assert.DoesNotThrow(() => P2lPages.Premultiply(null));
        }

        [Test]
        public void UpdateSteps_SplitTheOverlaysFrameIntoThirtyHertzSteps()
        {
            Assert.AreEqual(1, P2lUpdateSteps.Plan(1f / 60f, out var step));
            Assert.AreEqual(1f / 60f, step, 1e-6f);

            Assert.AreEqual(2, P2lUpdateSteps.Plan(1f / 15f, out step), "15 fps");
            Assert.AreEqual(1f / 30f, step, 1e-6f);

            Assert.AreEqual(1, P2lUpdateSteps.Plan(1f / 30f, out step));
            Assert.AreEqual(1f / 30f, step, 1e-6f);
        }

        [Test]
        public void UpdateSteps_ClampAHitch_AndStillStepOnceOnABadFrameTime()
        {
            Assert.AreEqual(P2lUpdateSteps.MaxSteps, P2lUpdateSteps.Plan(2f, out var step));
            Assert.AreEqual(P2lUpdateSteps.MaxStep, step, 1e-6f);

            foreach (var bad in new[] { 0f, -1f, float.NaN })
            {
                Assert.AreEqual(1, P2lUpdateSteps.Plan(bad, out step), bad.ToString());
                Assert.AreEqual(0f, step);
            }

            for (var ms = 1; ms <= 400; ms++)
            {
                var dt = ms / 1000f;
                var count = P2lUpdateSteps.Plan(dt, out step);
                Assert.That(step, Is.LessThanOrEqualTo(P2lUpdateSteps.MaxStep + 1e-6f), ms + " ms");
                Assert.AreEqual(Math.Min(dt, P2lUpdateSteps.MaxSteps * P2lUpdateSteps.MaxStep), count * step, 1e-5f, ms + " ms");
            }
        }

        [Test]
        public void Display_DecodesStraightGammaThenPremultipliesAgain()
        {
            Assert.AreEqual(0f, P2lDisplay.SrgbToLinear(0f), 1e-6f);
            Assert.AreEqual(1f, P2lDisplay.SrgbToLinear(1f), 1e-6f);
            Assert.AreEqual(0.003130805f, P2lDisplay.SrgbToLinear(0.04045f), 1e-6f);
            Assert.AreEqual(0.21404114f, P2lDisplay.SrgbToLinear(0.5f), 1e-5f);

            var edge = P2lDisplay.ToLinearPremultiplied(0.125f, 0f, 0f, 0.25f);
            Assert.AreEqual(0.25f, edge.w, 1e-6f);
            Assert.AreEqual(0.053510285f, edge.x, 1e-5f, "straight gamma 0.5 at alpha 0.25");
            Assert.Greater(Math.Abs(edge.x - P2lDisplay.SrgbToLinear(0.125f)), 0.03f, "decoding the premultiplied channel darkens the edge");

            var clear = P2lDisplay.ToLinearPremultiplied(0.2f, 0.2f, 0.2f, 0f);
            Assert.AreEqual(0f, clear.x);
            Assert.AreEqual(0f, clear.w);
        }

        [Test]
        public void PremulStorePass_IsNotACameraPass_AndFlipsWithTheQuad()
        {
            var shader = Shader.Find("Happi/P2lPremul");
            Assert.IsNotNull(shader, "Happi/P2lPremul did not import");
            Assert.Greater(shader.passCount, P2lDisplayPass.Store);
            var forward = shader.FindPassTagValue(0, new ShaderTagId("LightMode"));
            Assert.AreEqual("UniversalForward", forward.name);
            var store = shader.FindPassTagValue(P2lDisplayPass.Store, new ShaderTagId("LightMode"));
            Assert.AreEqual(P2lDisplayPass.StoreLightMode, store.name);
            Assert.AreNotEqual("SRPDefaultUnlit", store.name);
            Assert.AreNotEqual("UniversalForward", store.name);
            Assert.AreNotEqual("UniversalForwardOnly", store.name);

            var source = File.ReadAllText(Path.Combine(Application.dataPath, "_Project/Resources/P2l/P2lPremul.shader"));
            var at = source.IndexOf("Name \"ToLinear\"", StringComparison.Ordinal);
            Assert.Greater(at, 0);
            var pass = source.Substring(at);
            var end = pass.IndexOf("ENDHLSL", StringComparison.Ordinal);
            Assert.Greater(end, 0);
            pass = pass.Substring(0, end);
            StringAssert.Contains("_Flip", pass);
            StringAssert.Contains("lerp(input.uv.y, 1.0 - input.uv.y, _Flip)", pass);
        }

        [Test]
        public void TargetSize_StaysOnTheDrawThatSetIt()
        {
            var wide = new MaterialPropertyBlock();
            var tall = new MaterialPropertyBlock();
            P2lTargetSize.Apply(wide, 1024, 512);
            P2lTargetSize.Apply(tall, 256, 768);
            Assert.AreEqual(1024f, wide.GetVector(P2lTargetSize.Property).x);
            Assert.AreEqual(512f, wide.GetVector(P2lTargetSize.Property).y);
            Assert.AreEqual(256f, tall.GetVector(P2lTargetSize.Property).x);
            Assert.AreEqual(768f, tall.GetVector(P2lTargetSize.Property).y);

            P2lTargetSize.Apply(wide, 0, 0);
            Assert.AreEqual(1f, wide.GetVector(P2lTargetSize.Property).x);
            Assert.AreEqual(768f, tall.GetVector(P2lTargetSize.Property).y, "the other draw keeps its own size");
        }

        [Test]
        public void Winding_DropsBackFacesOnlyWhenCullingIsOn()
        {
            Assert.IsTrue(P2lWinding.Draw(0f, 0f, 0f, 1f, 1f, 0f, true), "front face, negative area");
            Assert.IsFalse(P2lWinding.Draw(0f, 0f, 1f, 0f, 0f, 1f, true), "back face");
            Assert.IsTrue(P2lWinding.Draw(0f, 0f, 1f, 0f, 0f, 1f, false), "culling off keeps the back face");
            Assert.IsFalse(P2lWinding.Draw(0f, 0f, 1f, 0f, 2f, 0f, true), "a flat triangle is dropped");
            Assert.IsFalse(P2lWinding.Draw(float.NaN, 0f, 1f, 0f, 0f, 1f, false));
        }

        [Test]
        public void MaxDepth_CountsNestedGroups()
        {
            Assert.AreEqual(0, P2lGpuSchedule.MaxDepth(null, 0));
            Assert.AreEqual(0, P2lGpuSchedule.MaxDepth(new[] { 0, 1 }, 2));
            Assert.AreEqual(1, P2lGpuSchedule.MaxDepth(new[] { -2, 0, -1, -3, 1, -1 }, 6));
            Assert.AreEqual(3, P2lGpuSchedule.MaxDepth(new[] { -2, -3, -4, 0, -1, -1, -1 }, 7));
            Assert.AreEqual(1, P2lGpuSchedule.MaxDepth(new[] { -1, -1, -2, -1 }, 4), "a stray end does not go below zero");
            Assert.AreEqual(1, P2lGpuSchedule.MaxDepth(new[] { -2, -1, -2, -3 }, 2), "only count entries are read");
        }

        [Test]
        public void Schedule_AGroupTooDeepDrawsIntoItsParent_AndDoesNotCloseItEarly()
        {
            // Eight nested groups (one more than the layer stack), a mesh in the deepest,
            // then a mesh that belongs to the seventh group, then the remaining ends.
            var depth = P2lGpuSchedule.MaxGroupDepth + 1;
            var commands = new List<int>();
            for (var g = 0; g < depth; g++)
                commands.Add(-2 - g);
            commands.Add(0);
            commands.Add(-1);
            commands.Add(1);
            for (var g = 1; g < depth; g++)
                commands.Add(-1);

            var groups = new P2lGroupView[depth];
            for (var g = 0; g < depth; g++)
                groups[g] = new P2lGroupView();
            var frame = new P2lFrame
            {
                MeshCount = 2,
                PartCount = depth,
                CommandCount = commands.Count,
                Commands = commands.ToArray(),
                Meshes = new[] { Mesh(), Mesh() },
                Groups = groups
            };

            var ops = new List<P2lGpuSchedule.Op>();
            new P2lGpuSchedule().Build(frame, ops);

            var begins = 0;
            var ends = 0;
            var open = 0;
            var drawsAtDeepest = 0;
            for (var i = 0; i < ops.Count; i++)
            {
                if (ops[i].Kind == P2lGpuSchedule.BeginGroup)
                {
                    begins++;
                    open++;
                }
                else if (ops[i].Kind == P2lGpuSchedule.EndGroup)
                {
                    ends++;
                    open--;
                }
                else if (ops[i].Kind == P2lGpuSchedule.Draw && open == P2lGpuSchedule.MaxGroupDepth)
                {
                    drawsAtDeepest++;
                }
            }

            Assert.AreEqual(P2lGpuSchedule.MaxGroupDepth, begins);
            Assert.AreEqual(P2lGpuSchedule.MaxGroupDepth, ends);
            Assert.AreEqual(2, drawsAtDeepest, "both meshes draw in the seventh group; the skipped group's end closed nothing");
            Assert.AreEqual(P2lGpuSchedule.MaxGroupDepth - 1, ops[ops.Count - P2lGpuSchedule.MaxGroupDepth].Index, "the first end closes the seventh group");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Schedule_RestoresMeshMaskOnlyWhenGroupOverwritesIt(bool maskedGroup)
        {
            var child = Mesh();
            child.MaskCount = 1;
            child.Masks = new[] { 2 };
            var sibling = Mesh();
            sibling.MaskCount = 1;
            sibling.Masks = new[] { 2 };
            var frame = new P2lFrame
            {
                MeshCount = 4,
                Meshes = new[] { child, sibling, Mesh(), Mesh() },
                PartCount = 1,
                Groups = new[] { new P2lGroupView { MaskCount = maskedGroup ? 1 : 0, Masks = new[] { 3 } } },
                CommandCount = 4,
                Commands = new[] { -2, 0, -1, 1 }
            };

            var ops = new List<P2lGpuSchedule.Op>();
            new P2lGpuSchedule().Build(frame, ops);
            Assert.AreEqual(maskedGroup ? 6 : 5, ops.Count);
            Assert.AreEqual(P2lGpuSchedule.EndGroup, ops[3].Kind);
            if (maskedGroup)
            {
                Assert.AreEqual(P2lGpuSchedule.DrawMask, ops[4].Kind);
                Assert.AreEqual(2, ops[4].Index);
                Assert.AreEqual(1, ops[4].ClearMask);
            }
            Assert.AreEqual(P2lGpuSchedule.Draw, ops[ops.Count - 1].Kind);
            Assert.AreEqual(1, ops[ops.Count - 1].Index);
        }

        static P2lMeshView Mesh()
        {
            return new P2lMeshView
            {
                Opacity = 1f,
                ColorBlend = P2lBlend.Normal,
                AlphaBlend = P2lBlend.AlphaOver,
                MultiplyR = 1f,
                MultiplyG = 1f,
                MultiplyB = 1f,
                Masks = Array.Empty<int>()
            };
        }
    }
}
