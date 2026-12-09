using System;
using System.Collections.Generic;
using AICompanion.P2lGpu;
using AICompanion.P2lRuntime;
using NUnit.Framework;

namespace AICompanion.Tests.EditMode
{
    public class P2lRigTests
    {
        [Test]
        public void NormalOver_MatchesTheRuntimeCase()
        {
            var destination = new[] { 0f, 0f, 1f, 1f };
            P2lBlend.Composite(P2lBlend.Normal, P2lBlend.AlphaOver, destination, 0, 0.5f, 0f, 0f, 0.5f);
            Assert.AreEqual(0.5f, destination[0]);
            Assert.AreEqual(0f, destination[1]);
            Assert.AreEqual(0.5f, destination[2]);
            Assert.AreEqual(1f, destination[3]);
        }

        [Test]
        public void CubismAdd_KeepsDestinationAlpha()
        {
            var empty = new float[4];
            P2lBlend.Composite(P2lBlend.CubismAdd, P2lBlend.AlphaOver, empty, 0, 1f, 0f, 0f, 1f);
            Assert.AreEqual(0f, empty[3]);
            var glow = new float[4];
            P2lBlend.Composite(P2lBlend.AddGlow, P2lBlend.AlphaOver, glow, 0, 1f, 0f, 0f, 1f);
            Assert.AreEqual(1f, glow[0]);
            Assert.AreEqual(1f, glow[3]);
        }

        [Test]
        public void Out_ErasesWhereTheSourceCovers()
        {
            var destination = new[] { 0f, 0f, 1f, 1f };
            P2lBlend.Composite(P2lBlend.Normal, P2lBlend.AlphaOut, destination, 0, 1f, 0f, 0f, 1f);
            Assert.AreEqual(0f, destination[0]);
            Assert.AreEqual(0f, destination[3]);
        }

        [Test]
        public void StraightOutput_Unpremultiplies()
        {
            var rgba = new byte[4];
            P2lBlend.ToRgba8(new[] { 0.25f, 0f, 0f, 0.5f }, true, rgba);
            Assert.AreEqual(128, rgba[0]);
            Assert.AreEqual(128, rgba[3]);
            P2lBlend.ToRgba8(new[] { 0.25f, 0f, 0f, 0.5f }, false, rgba);
            Assert.AreEqual(64, rgba[0]);
            Assert.AreEqual(128, rgba[3]);
        }

        [Test]
        public void PassChoice_UsesHardwareForTheOverlayBlends()
        {
            Assert.AreEqual(P2lGpuSchedule.PassOver, P2lGpuSchedule.ChoosePass(P2lBlend.Normal, P2lBlend.AlphaOver));
            Assert.AreEqual(P2lGpuSchedule.PassAdd, P2lGpuSchedule.ChoosePass(P2lBlend.CubismAdd, P2lBlend.AlphaOver));
            Assert.AreEqual(P2lGpuSchedule.PassMultiply, P2lGpuSchedule.ChoosePass(P2lBlend.CubismMultiply, P2lBlend.AlphaAtop));
            Assert.AreEqual(P2lGpuSchedule.PassErase, P2lGpuSchedule.ChoosePass(P2lBlend.Screen, P2lBlend.AlphaOut));
            Assert.AreEqual(P2lGpuSchedule.PassShader, P2lGpuSchedule.ChoosePass(P2lBlend.Screen, P2lBlend.AlphaOver));
        }

        [Test]
        public void Schedule_CopiesTheBackdropOnlyForShaderBlends()
        {
            var frame = new P2lFrame
            {
                MeshCount = 2,
                CommandCount = 2,
                Commands = new[] { 0, 1 },
                Meshes = new[]
                {
                    Mesh(P2lBlend.Normal, 1f),
                    Mesh(P2lBlend.Screen, 1f)
                }
            };
            var ops = new List<P2lGpuSchedule.Op>();
            new P2lGpuSchedule().Build(frame, ops);
            Assert.AreEqual(P2lGpuSchedule.Draw, ops[0].Kind);
            Assert.AreEqual(P2lGpuSchedule.PassOver, ops[0].Pass);
            Assert.AreEqual(P2lGpuSchedule.CopyBackdrop, ops[1].Kind);
            Assert.AreEqual(P2lGpuSchedule.Draw, ops[2].Kind);
            Assert.AreEqual(P2lGpuSchedule.PassShader, ops[2].Pass);
        }

        [Test]
        public void Schedule_OpensAnIsolatedGroupAndPreparesItsMask()
        {
            var masked = Mesh(P2lBlend.Normal, 1f);
            masked.MaskCount = 1;
            masked.Masks = new[] { 2 };
            var frame = new P2lFrame
            {
                MeshCount = 3,
                PartCount = 1,
                CommandCount = 4,
                Commands = new[] { -2, 1, -1, 0 },
                Meshes = new[] { Mesh(P2lBlend.Normal, 1f), masked, Mesh(P2lBlend.Normal, 0f) },
                Groups = new[] { new P2lGroupView() }
            };
            var ops = new List<P2lGpuSchedule.Op>();
            new P2lGpuSchedule().Build(frame, ops);
            Assert.AreEqual(P2lGpuSchedule.BeginGroup, ops[0].Kind);
            Assert.AreEqual(P2lGpuSchedule.DrawMask, ops[1].Kind);
            Assert.AreEqual(2, ops[1].Index);
            Assert.AreEqual(1, ops[1].ClearMask);
            Assert.AreEqual(P2lGpuSchedule.EndGroup, ops[3].Kind);
        }

        [Test]
        public void Raster_FillsAQuadWithThePageColour()
        {
            var frame = new P2lFrame
            {
                CanvasWidth = 4f,
                CanvasHeight = 4f,
                MeshCount = 1,
                PageCount = 1,
                CommandCount = 1,
                Commands = new[] { 0 },
                Pages = new[] { new P2lPageView { Width = 1, Height = 1, Rgba = new byte[] { 255, 0, 0, 255 } } },
                Meshes = new[] { Quad() }
            };
            var rgba = new byte[4 * 4 * 4];
            P2lRaster.Render(frame, 4, 4, rgba, false);
            for (var i = 0; i < rgba.Length; i += 4)
            {
                Assert.AreEqual(255, rgba[i], "pixel " + (i / 4));
                Assert.AreEqual(0, rgba[i + 1]);
                Assert.AreEqual(255, rgba[i + 3]);
            }
        }

        static P2lMeshView Mesh(int blend, float opacity)
        {
            return new P2lMeshView
            {
                Opacity = opacity,
                ColorBlend = blend,
                AlphaBlend = P2lBlend.AlphaOver,
                MultiplyR = 1f,
                MultiplyG = 1f,
                MultiplyB = 1f,
                Masks = Array.Empty<int>()
            };
        }

        static P2lMeshView Quad()
        {
            var mesh = Mesh(P2lBlend.Normal, 1f);
            mesh.VertexCount = 4;
            mesh.Vertices = new[] { 0f, 0f, 4f, 0f, 4f, 4f, 0f, 4f };
            mesh.Uvs = new[] { 0f, 0f, 1f, 0f, 1f, 1f, 0f, 1f };
            mesh.IndexCount = 6;
            mesh.Indices = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.Page = 0;
            return mesh;
        }
    }
}
