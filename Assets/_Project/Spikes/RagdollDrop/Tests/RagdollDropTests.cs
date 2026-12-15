using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace AICompanion.RagdollDrop.Tests
{
    public class RagdollDropTests
    {
        static readonly string[] Required =
        {
            "torso", "head",
            "upper_arm_l", "upper_arm_r",
            "forearm_l", "forearm_r",
            "hand_l", "hand_r",
            "thigh_l", "thigh_r",
            "shin_l", "shin_r",
            "foot_l", "foot_r",
            "hair_l", "hair_r"
        };

        [Test]
        public void Catalog_HasEveryLimb_FromTheIdleSprite()
        {
            RagdollPiece[] pieces = RagdollCatalog.Create();
            Assert.AreEqual(Required.Length, pieces.Length);
            var ids = new HashSet<string>();
            for (int i = 0; i < pieces.Length; i++)
                ids.Add(pieces[i].Id);

            for (int i = 0; i < Required.Length; i++)
                Assert.IsTrue(ids.Contains(Required[i]), Required[i]);

            Assert.AreEqual(
                "Assets/_Project/Resources/HerRoom/characters/happi_idle_0.png",
                RagdollCatalog.ArtSource);
        }

        [Test]
        public void Joints_OverlapSlightly_AndStayInsideTheirLimits()
        {
            RagdollPiece[] pieces = RagdollCatalog.Create();
            int roots = 0;
            for (int i = 0; i < pieces.Length; i++)
            {
                RagdollPiece piece = pieces[i];
                if (piece.IsRoot)
                {
                    roots++;
                    Assert.IsNull(piece.ParentId);
                    continue;
                }

                Assert.IsNotNull(RagdollLayout.Find(pieces, piece.ParentId), piece.Id);
                Assert.GreaterOrEqual(piece.OverlapPixels, 3, piece.Id);
                Assert.LessOrEqual(piece.OverlapPixels, 8, piece.Id);
                Assert.GreaterOrEqual(piece.BoundsReachTowardParent(), piece.OverlapPixels - 1f, piece.Id);
                Assert.Less(piece.MinDegrees, piece.MaxDegrees, piece.Id);
                Assert.LessOrEqual(piece.MaxDegrees - piece.MinDegrees, 200f, piece.Id);
                Assert.Greater(piece.PivotNx, 0f, piece.Id);
                Assert.Less(piece.PivotNx, 1f, piece.Id);
                Assert.Greater(piece.PivotNy, 0f, piece.Id);
                Assert.Less(piece.PivotNy, 1f, piece.Id);
            }

            Assert.AreEqual(1, roots);
        }

        [Test]
        public void SolidPieces_HaveACollider_OnTheChildSideOfTheJoint()
        {
            RagdollPiece[] pieces = RagdollCatalog.Create();
            for (int i = 0; i < pieces.Length; i++)
            {
                RagdollPiece piece = pieces[i];
                if (!piece.Solid)
                {
                    StringAssert.StartsWith("hair_", piece.Id);
                    continue;
                }

                Assert.Greater(piece.ColMaxX - piece.ColMinX, 0f, piece.Id);
                Assert.Greater(piece.ColMaxY - piece.ColMinY, 0f, piece.Id);
                if (!piece.IsRoot)
                    Assert.LessOrEqual(piece.ColliderCenterTowardParent(), 1.5f, piece.Id);
            }
        }

        [Test]
        public void GrabHand_IsTheScreenRightHand_AndReachesTheTorso()
        {
            RagdollPiece[] pieces = RagdollCatalog.Create();
            RagdollPiece hand = null;
            int grabbable = 0;
            for (int i = 0; i < pieces.Length; i++)
            {
                if (!pieces[i].Grabbable)
                    continue;

                grabbable++;
                hand = pieces[i];
            }

            Assert.AreEqual(1, grabbable);
            Assert.AreEqual("hand_r", hand.Id);
            Assert.Greater(hand.PivotX, RagdollLayout.Find(pieces, "hand_l").PivotX);

            int steps = 0;
            RagdollPiece cursor = hand;
            while (cursor.ParentId != null && steps < 8)
            {
                cursor = RagdollLayout.Find(pieces, cursor.ParentId);
                Assert.IsNotNull(cursor);
                steps++;
            }

            Assert.AreEqual("torso", cursor.Id);
        }

        [Test]
        public void Feet_AreTheLowestPoint()
        {
            RagdollPiece[] pieces = RagdollCatalog.Create();
            float lowest = RagdollLayout.LowestPointY(pieces, RagdollCatalog.TorsoPivotX, RagdollCatalog.TorsoPivotY);
            Assert.Less(lowest, 0f);

            RagdollPiece head = RagdollLayout.Find(pieces, "head");
            float headBottom = (RagdollCatalog.TorsoPivotY - head.PivotY) + head.MinY;
            Assert.Less(lowest, headBottom);
        }

        [Test]
        public void Grab_HoldsOnlyANearbyPress_AndLetsGo()
        {
            var grab = new RagdollGrab();
            Assert.IsFalse(grab.TryBegin(true, 0f, 0f, 2f, 0f, 1f));
            Assert.IsFalse(grab.Holding);

            Assert.IsTrue(grab.TryBegin(true, 0.3f, 0.4f, 0f, 0f, 0.5f));
            Assert.IsTrue(grab.Holding);
            Assert.IsFalse(grab.TryBegin(true, 0f, 0f, 0f, 0f, 1f));
            Assert.IsFalse(grab.End(false));
            Assert.IsTrue(grab.Holding);

            Assert.IsTrue(grab.End(true));
            Assert.IsFalse(grab.Holding);
            Assert.IsFalse(grab.End(true));
            Assert.IsTrue(grab.TryBegin(true, 0f, 0f, 0f, 0f, 0.42f));
        }

        [Test]
        public void PhysicsStep_InScriptMode_UsesOneFixedTimestep()
        {
            RagdollPhysicsStep step = RagdollPhysicsStepper.Plan(SimulationMode2D.Script, 0.02f);
            Assert.IsTrue(step.Run);
            Assert.AreEqual(0.02f, step.Seconds);

            RagdollPhysicsStep other = RagdollPhysicsStepper.Plan(SimulationMode2D.Script, 0.01f);
            Assert.IsTrue(other.Run);
            Assert.AreEqual(0.01f, other.Seconds);
        }

        [Test]
        public void PhysicsStep_WhenUnityAlreadySteps_DoesNotStepAgain()
        {
            AssertNoStep(RagdollPhysicsStepper.Plan(SimulationMode2D.FixedUpdate, 0.02f));
            AssertNoStep(RagdollPhysicsStepper.Plan(SimulationMode2D.Update, 0.02f));
            AssertNoStep(RagdollPhysicsStepper.Plan(SimulationMode2D.Script, 0f));
            AssertNoStep(RagdollPhysicsStepper.Plan(SimulationMode2D.Script, -0.02f));
        }

        static void AssertNoStep(RagdollPhysicsStep step)
        {
            Assert.IsFalse(step.Run);
            Assert.AreEqual(0f, step.Seconds);
        }
    }
}
