using System;
using System.Collections.Generic;
using System.IO;
using AICompanion.Avatar;
using AICompanion.Core;
using AICompanion.RigMotion;
using AICompanion.Settings;
using NUnit.Framework;
using UnityEngine;

namespace AICompanion.Tests.EditMode
{
    /// <summary>JUH-320: the live 2D rig on the full-body screen (LiveBodyRigModel).</summary>
    public sealed class LiveBodyRigTests
    {
        const float Dt = 1f / 60f;

        static List<RigParameterInfo> HeadTurnRig()
        {
            return new List<RigParameterInfo>
            {
                new RigParameterInfo("ParamBodyAngleX", -10f, 0f, 10f),
                new RigParameterInfo("ParamAngleZ", -10f, 0f, 10f),
                new RigParameterInfo("ParamAngleY", -10f, 0f, 10f),
                new RigParameterInfo("ParamAngleX", -20f, 0f, 20f),
                new RigParameterInfo("ParamHairSwing", -1f, 0f, 1f),
                new RigParameterInfo("ParamHairStyle", 0f, 0.5f, 1f),
                new RigParameterInfo("ParamMouthForm", -1f, 0f, 1f),
                new RigParameterInfo("ParamMouthOpenY", 0f, 0f, 1f),
                new RigParameterInfo("ParamEyeROpen", 0f, 1f, 1f),
                new RigParameterInfo("ParamEyeLOpen", 0f, 1f, 1f),
            };
        }

        static int Index(string id)
        {
            var rig = HeadTurnRig();
            for (var i = 0; i < rig.Count; i++)
            {
                if (rig[i].Id == id)
                    return i;
            }

            return -1;
        }

        static LiveBodyFrame Still(float dx = 0f, float dy = 0f)
        {
            return new LiveBodyFrame
            {
                PointerX = 500f + dx,
                PointerY = 400f + dy,
                MaxJawOpen = LipSyncTuning.DefaultMaxJawOpen,
            };
        }

        [TestCase(-1)]
        [TestCase(1)]
        public void HandWalk_PreservesGripAndTracksRelativeToMovingWindow(int side)
        {
            var walk = new HandWalk();
            var body = new Rect(300, 10, 198, 687);
            var grip = new Vector2(97 * side, 473);
            var mouse = new Vector2(399 + side * 73, 350);
            walk.Start(body, mouse, side, grip);
            Assert.AreEqual(grip, walk.Goal);
            walk.Move(body, mouse + new Vector2(side * 150, 75), true);
            Assert.AreEqual(297 * side, walk.Goal.x, .01f);
            Assert.AreEqual(97 * side, walk.LimitedX(body, side > 0 ? 500 : -300, 0, 1000));
            Assert.AreEqual(373, walk.Goal.y, .01f);
            walk.Move(body, mouse + new Vector2(side * 30, 75), true);
            Assert.AreEqual(137 * side, walk.Goal.x, .01f);
            walk.Move(body, mouse, false);
            Assert.AreEqual(0, walk.Part);
            Assert.AreEqual(body.center.x, HandWalk.Stage(body).center.x);
            Assert.AreEqual(720f, HandWalk.Stage(body).height);
        }

        [Test]
        public void HandWalk_UsesMovingHandsAndKeepsBodyInsideWorkArea()
        {
            var front = new Vector2(200, 300);
            var back = new Vector2(-60, 400);
            Assert.AreEqual(-1, HandWalk.Hit(front, front, back, -1));
            Assert.AreEqual(1, HandWalk.Hit(back, front, back, -1));
            Assert.AreEqual(0, HandWalk.Hit(new Vector2(0, 300), front, back, -1));
            var body = new Rect(300, 10, 200, 720);
            Assert.AreEqual(20, HandWalk.Travel(238, .75f, body, 480, 0, 1000));
            Assert.AreEqual(-10, HandWalk.Travel(-238, .75f, body, -290, 0, 1000));
            Assert.AreEqual(-90, HandWalk.Travel(-120, .75f, body, 0, 0, 1000));
        }

        [TestCase(-1)]
        [TestCase(1)]
        public void HandDrag_FollowsOutsideCanvasAndReleases(int side)
        {
            var grab = new LiveBodyGrab();
            var rect = new Rect(50, 10, 208, 756);
            var point = rect.center + new Vector2(side * 75, -15);
            Assert.IsFalse(grab.Begin(rect, point, true, false));
            Assert.IsTrue(grab.Begin(rect, point, true, true));
            Assert.IsFalse(grab.Head);
            var outside = point + new Vector2(side * 500, 300);
            grab.Move(outside, true);
            for (int i = 0; i < 90; i++) grab.Tick(Dt);
            Assert.AreEqual(side, grab.Side);
            Assert.Greater(grab.Palm.x, 208f);
            Assert.Less(grab.Palm.y, 338f);
            Assert.LessOrEqual(Vector2.Distance(grab.Palm, new Vector2(106, 338)), 454.1f);
            Assert.IsFalse(float.IsNaN(grab.Elbow.x));
            grab.Move(outside, false);
            for (int i = 0; i < 90; i++) grab.Tick(Dt);
            Assert.AreEqual(0, grab.Side);
            Assert.IsFalse(grab.Held);
        }

        [Test]
        public void OnlyHeadAndHandsCaptureTheWindowDrag()
        {
            var grab = new LiveBodyGrab();
            var rect = new Rect(0, 0, 416, 1512);
            Assert.IsFalse(grab.Begin(rect, rect.center, true, true));
            Assert.IsFalse(grab.Begin(rect, new Vector2(200, 980), true, true));
            Assert.IsFalse(grab.Begin(rect, new Vector2(200, 1360), false, true));
            Assert.IsTrue(grab.Begin(rect, new Vector2(200, 1360), true, true));
            Assert.IsTrue(grab.Head);
            grab.Move(Vector2.zero, false);
            Assert.IsFalse(grab.Held);
        }

        [Test]
        public void Viseme_IsReadBackFromLipSyncWeights()
        {
            var tuning = LipSyncTuning.Default;
            Assert.AreEqual(MouthViseme.Rest, MouthMotion.VisemeFrom(default));
            Assert.AreEqual(MouthViseme.Rest, MouthMotion.VisemeFrom(new MouthWeights { A = float.NaN }));
            foreach (var viseme in new[] { MouthViseme.A, MouthViseme.U, MouthViseme.E, MouthViseme.O })
            {
                var weights = LipSyncMath.Shape(0.8f, viseme, tuning);
                Assert.AreEqual(viseme, MouthMotion.VisemeFrom(weights), viseme + " -> " + weights.A + "/" + weights.U + "/" + weights.E + "/" + weights.O);
            }

            Assert.AreEqual(MouthViseme.Rest, MouthMotion.VisemeFrom(LipSyncMath.Shape(0f, MouthViseme.O, tuning)));
        }

        [Test]
        public void Model_DrivesOnlyTheParametersTheRigHas()
        {
            var model = new LiveBodyRigModel(7, HeadTurnRig());
            Assert.AreEqual(8, model.BoundCount);
            Assert.IsFalse(model.Map.IsBound(RigParam.EyeBallX));
            Assert.IsFalse(model.Map.IsBound(RigParam.Breath));

            for (var i = 0; i < 300; i++)
                model.Tick(Still(), Dt);
            Assert.AreEqual(0f, model.Values[Index("ParamHairSwing")]);
            Assert.AreEqual(0.5f, model.Values[Index("ParamHairStyle")]);
        }

        [Test]
        public void PassivePointerMotion_DoesNotChangeThePose()
        {
            var rig = HeadTurnRig();
            var model = new LiveBodyRigModel(3, rig);
            var reference = new LiveBodyRigModel(3, rig);
            for (var i = 0; i < 90; i++)
            {
                model.Tick(Still(i % 2 == 0 ? 400f : -400f, i - 45f), Dt);
                reference.Tick(Still(), Dt);
                Assert.AreEqual(0f, model.Motion.HeadTarget.Yaw);
                Assert.AreEqual(0f, model.Motion.HeadTarget.Pitch);
                for (var p = 0; p < rig.Count; p++)
                {
                    Assert.AreEqual(reference.Values[p], model.Values[p], rig[p].Id);
                    Assert.That(model.Values[p], Is.InRange(rig[p].Min, rig[p].Max), rig[p].Id);
                }
            }
        }

        [Test]
        public void HeadDrag_TurnsTheHead_ReleaseEasesBack()
        {
            var model = new LiveBodyRigModel(11, HeadTurnRig());
            for (var i = 0; i < 60; i++)
                model.Tick(Still(), Dt);

            var x = Index("ParamAngleX");
            var rest = model.Values[x];
            model.BeginTurn(500f, 400f);
            Assert.IsTrue(model.Turning);
            var frame = Still();
            frame.LeftHeld = true;
            for (var i = 0; i < 60; i++)
            {
                frame.PointerX = 500f + Math.Min(i, 30) * 8f;
                model.Tick(frame, Dt);
            }

            Assert.IsTrue(model.Turning);
            Assert.Greater(model.Values[x], rest + 5f, "dragging right turns her to screen-right");

            frame.LeftHeld = false;
            model.Tick(frame, Dt);
            Assert.IsFalse(model.Turning);
            for (var i = 0; i < 120; i++)
                model.Tick(frame, Dt);
            Assert.Less(Math.Abs(model.Values[x] - rest), 3f, "after release she eases back to idle");
        }

        [Test]
        public void RigFile_UsesLegacyPortraitRigUntilTheDefaultVideoRigExists()
        {
            var portraitFolder = Path.Combine("Profile", "portraits");
            var videoFolder = Path.Combine("Profile", "video-avatar");
            var portraitRig = Path.Combine(portraitFolder, LiveBodyRigFile.FileName);
            var videoRig = Path.Combine(videoFolder, LiveBodyRigFile.FileName);
            var files = new HashSet<string> { portraitRig };

            Assert.AreEqual(portraitRig, LiveBodyRigFile.SelectPath(null, portraitFolder, files.Contains));
            Assert.AreEqual(portraitRig, LiveBodyRigFile.SelectPath(videoFolder, portraitFolder, files.Contains));
            // An explicit video folder suppresses the legacy lookup.
            Assert.AreEqual(videoRig, LiveBodyRigFile.SelectPath(videoFolder, null, files.Contains));
            files.Add(videoRig);
            Assert.AreEqual(videoRig, LiveBodyRigFile.SelectPath(videoFolder, portraitFolder, files.Contains));
        }

        [Test]
        public void RigFile_DetectsReplacementRemovalAndReturnAtTheSamePath()
        {
            var file = new LiveBodyRigFile();
            var path = Path.GetTempFileName();
            try
            {
                var time = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
                File.WriteAllBytes(path, new byte[] { 1 });
                File.SetLastWriteTimeUtc(path, time);
                Assert.IsTrue(file.Refresh(path));
                Assert.IsTrue(file.Exists);
                Assert.IsFalse(file.Refresh(path));

                File.WriteAllBytes(path, new byte[] { 2 });
                File.SetLastWriteTimeUtc(path, time.AddMinutes(1));
                Assert.IsTrue(file.Refresh(path), "new export with the same length");
                Assert.IsFalse(file.Refresh(path));
                File.WriteAllBytes(path, new byte[] { 3, 4 });
                File.SetLastWriteTimeUtc(path, time.AddMinutes(1));
                Assert.IsTrue(file.Refresh(path), "length changed with the same timestamp");

                File.Delete(path);
                Assert.IsTrue(file.Refresh(path));
                Assert.IsFalse(file.Exists);
                Assert.IsFalse(file.Refresh(path));
                File.WriteAllBytes(path, new byte[] { 5, 6 });
                File.SetLastWriteTimeUtc(path, time.AddMinutes(1));
                Assert.IsTrue(file.Refresh(path));
                Assert.IsTrue(file.Exists);
                Assert.IsTrue(file.Refresh(null));
                Assert.IsFalse(file.Exists);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void DragReleaseReturnsTheTargetToIdle()
        {
            var model = new LiveBodyRigModel(7, HeadTurnRig());
            var frame = Still(240f, 0f);
            model.Tick(frame, Dt);
            Assert.AreEqual(0f, model.Motion.HeadTarget.Yaw);

            model.BeginTurn(500f, 400f);
            frame.LeftHeld = true;
            model.Tick(frame, Dt);
            Assert.Less(model.Motion.HeadTarget.Yaw, -5f);
            frame.LeftHeld = false;
            model.Tick(frame, Dt);
            Assert.AreEqual(0f, model.Motion.HeadTarget.Yaw);
        }

        [Test]
        public void Mouth_OpensWithHerVoice_AndClosesInSilence()
        {
            var model = new LiveBodyRigModel(5, HeadTurnRig());
            var open = Index("ParamMouthOpenY");
            var frame = Still();
            frame.Talking = true;
            frame.Mouth = LipSyncMath.Shape(0.9f, MouthViseme.A, LipSyncTuning.Default);
            for (var i = 0; i < 20; i++)
                model.Tick(frame, Dt);
            Assert.Greater(model.Values[open], 0.5f);

            frame.Talking = false;
            frame.Mouth = default;
            for (var i = 0; i < 30; i++)
                model.Tick(frame, Dt);
            Assert.AreEqual(0f, model.Values[open], 0.001f);
        }

        [Test]
        public void FullUv_ShowsTheWholeCanvas()
        {
            Assert.AreEqual(new Rect(0f, 0f, 1f, 1f), LiveBodyRigModel.FullUv());
        }

        [Test]
        public void Excitement_FollowsHerMood_AndStaysInRange()
        {
            Assert.Greater(LiveBodyRigModel.Excitement(Emotion.Surprised, 1f, false), LiveBodyRigModel.Excitement(Emotion.Sad, 1f, false));
            Assert.Greater(LiveBodyRigModel.Excitement(Emotion.Happy, 1f, false), LiveBodyRigModel.Excitement(Emotion.Happy, 0f, false));
            Assert.Greater(LiveBodyRigModel.Excitement(Emotion.Neutral, 0.5f, true), LiveBodyRigModel.Excitement(Emotion.Neutral, 0.5f, false));
            foreach (Emotion emotion in Enum.GetValues(typeof(Emotion)))
            {
                foreach (var intensity in new[] { float.NaN, -3f, 0f, 0.5f, 1f, 9f })
                {
                    Assert.That(LiveBodyRigModel.Excitement(emotion, intensity, true), Is.InRange(0f, 1f));
                    Assert.That(LiveBodyRigModel.Excitement(emotion, intensity, false), Is.InRange(0f, 1f));
                }
            }
        }

        static LiveBodyRigModel _gcModel;
        static LiveBodyFrame _gcFrame;

        static void GcFrames(int frames)
        {
            for (var i = 0; i < frames; i++)
            {
                _gcFrame.PointerX = 500f + 300f * Mathf.Sin(i * 0.01f);
                _gcFrame.LeftHeld = (i / 200) % 2 == 0;
                _gcFrame.Talking = (i / 90) % 3 != 0;
                _gcFrame.Mouth = LipSyncMath.Shape((i % 17) / 17f, (MouthViseme)(i % 6), LipSyncTuning.Default);
                if (i % 400 == 0)
                    _gcModel.BeginTurn(_gcFrame.PointerX, _gcFrame.PointerY);
                _gcModel.Tick(_gcFrame, Dt);
                LiveBodyRigModel.FullUv();
                LiveBodyRigModel.Excitement((Emotion)(i % 9), 0.7f, _gcFrame.Talking);
            }
        }

        [Test]
        public void Tick_DoesNotAllocate()
        {
            _gcModel = new LiveBodyRigModel(19, HeadTurnRig());
            _gcFrame = Still();
            GcFrames(200);

            var before = GC.GetAllocatedBytesForCurrentThread();
            GcFrames(4000);
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0), "bytes allocated over 4000 frames");

            Assert.That(() => GcFrames(1000), UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not));
        }
    }
}
