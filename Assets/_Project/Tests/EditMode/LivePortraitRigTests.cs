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
    // JUH-320: the live 2D rig in the ribbon chat portrait (LivePortraitRigModel).
    public sealed class LivePortraitRigTests
    {
        const float Dt = 1f / 60f;

        // The JUH-316 head-turn rig's parameters, in its own order and ranges.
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

        static LivePortraitFrame Still(float dx = 0f, float dy = 0f)
        {
            return new LivePortraitFrame
            {
                HasPointer = true,
                FaceX = 500f,
                FaceY = 400f,
                PointerX = 500f + dx,
                PointerY = 400f + dy,
                MaxJawOpen = LipSyncTuning.DefaultMaxJawOpen,
            };
        }

        [Test]
        public void Press_CtrlOnTheShowingRigTurnsTheHead_EverythingElseMovesThePortrait()
        {
            Assert.AreEqual(PortraitPress.TurnHead, LivePortraitRigModel.DecidePress(true, true));
            Assert.AreEqual(PortraitPress.MovePortrait, LivePortraitRigModel.DecidePress(false, true));
            Assert.AreEqual(PortraitPress.MovePortrait, LivePortraitRigModel.DecidePress(true, false));
            Assert.AreEqual(PortraitPress.MovePortrait, LivePortraitRigModel.DecidePress(false, false));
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
                Assert.AreEqual(viseme, MouthMotion.VisemeFrom(weights), viseme + " → " + weights.A + "/" + weights.U + "/" + weights.E + "/" + weights.O);
            }

            Assert.AreEqual(MouthViseme.Rest, MouthMotion.VisemeFrom(LipSyncMath.Shape(0f, MouthViseme.O, tuning)));
        }

        [Test]
        public void Model_DrivesOnlyTheParametersTheRigHas()
        {
            var model = new LivePortraitRigModel(7, HeadTurnRig());
            // AngleX/Y/Z, BodyAngleX, EyeL/R, MouthOpenY, MouthForm. No EyeBall, no Breath.
            Assert.AreEqual(8, model.BoundCount);
            Assert.IsFalse(model.Map.IsBound(RigParam.EyeBallX));
            Assert.IsFalse(model.Map.IsBound(RigParam.Breath));

            for (var i = 0; i < 300; i++)
                model.Tick(Still(), Dt);
            Assert.AreEqual(0f, model.Values[Index("ParamHairSwing")]);
            Assert.AreEqual(0.5f, model.Values[Index("ParamHairStyle")]);
        }

        [Test]
        public void Model_TurnsTowardTheCursor_AndStaysInTheRigsRanges()
        {
            var model = new LivePortraitRigModel(3, HeadTurnRig());
            var rig = HeadTurnRig();
            var maxX = 0f;
            for (var i = 0; i < 90; i++)
            {
                model.Tick(Still(400f, 0f), Dt);
                maxX = Mathf.Max(maxX, model.Values[Index("ParamAngleX")]);
                for (var p = 0; p < rig.Count; p++)
                    Assert.That(model.Values[p], Is.InRange(rig[p].Min, rig[p].Max), rig[p].Id);
            }

            Assert.Greater(maxX, 5f, "cursor to screen-right turns her to screen-right (+AngleX)");

            model = new LivePortraitRigModel(3, HeadTurnRig());
            var minX = 0f;
            for (var i = 0; i < 90; i++)
            {
                model.Tick(Still(-400f, 0f), Dt);
                minX = Mathf.Min(minX, model.Values[Index("ParamAngleX")]);
            }

            Assert.Less(minX, -5f);
        }

        [Test]
        public void CtrlDrag_TurnsTheHead_ReleaseEasesBack()
        {
            var model = new LivePortraitRigModel(11, HeadTurnRig());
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
                // Drag to the right while the cursor-follow target stays still at the face.
                frame.PointerX = 500f + Math.Min(i, 30) * 8f;
                frame.FaceX = frame.PointerX;
                model.Tick(frame, Dt);
            }

            Assert.IsTrue(model.Turning);
            Assert.Greater(model.Values[x], rest + 5f, "dragging right turns her to screen-right");

            frame.LeftHeld = false;
            model.Tick(frame, Dt);
            Assert.IsFalse(model.Turning);
            for (var i = 0; i < 120; i++)
                model.Tick(frame, Dt);
            Assert.Less(Math.Abs(model.Values[x] - rest), 3f, "after release she eases back to the cursor");
        }

        [Test]
        public void RigFile_DetectsReplacementRemovalAndReturnAtTheSamePath()
        {
            var file = new LivePortraitRigFile();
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
        public void CursorLookOff_IgnoresPassiveGazeButAllowsCtrlDrag()
        {
            var model = new LivePortraitRigModel(7, HeadTurnRig());
            var frame = Still(240f, 0f);
            frame.HasPointer = false;
            model.Tick(frame, Dt);
            Assert.AreEqual(0f, model.Motion.HeadTarget.Yaw);

            model.BeginTurn(500f, 400f);
            frame.LeftHeld = true;
            model.Tick(frame, Dt);
            Assert.Less(model.Motion.HeadTarget.Yaw, -5f);
            frame.LeftHeld = false;
            model.Tick(frame, Dt);
            Assert.AreEqual(0f, model.Motion.HeadTarget.Yaw);
            frame.HasPointer = true;
            model.Tick(frame, Dt);
            Assert.Less(model.Motion.HeadTarget.Yaw, -5f);
        }

        [Test]
        public void Mouth_OpensWithHerVoice_AndClosesInSilence()
        {
            var model = new LivePortraitRigModel(5, HeadTurnRig());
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
        public void CropUv_ShowsHeadAndShouldersFromTheTop()
        {
            // The head-turn rig canvas is 416 x 1512; the ribbon portrait is about 3:4.
            var uv = LivePortraitRigModel.CropUv(416f, 1512f, 0.75f);
            Assert.AreEqual(1f, uv.yMax, 1e-5f, "starts at the top of the canvas");
            Assert.AreEqual(0.5f, uv.center.x, 1e-5f, "centred");
            Assert.AreEqual(LivePortraitRigModel.CropWidthShare, uv.width, 1e-5f);
            Assert.AreEqual(0.75f, uv.width * 416f / (uv.height * 1512f), 1e-4f, "matches the frame aspect");

            // A very wide frame never reads past the canvas.
            var wide = LivePortraitRigModel.CropUv(416f, 1512f, 5f);
            Assert.That(wide.xMin, Is.GreaterThanOrEqualTo(0f));
            Assert.That(wide.xMax, Is.LessThanOrEqualTo(1f));
            Assert.That(wide.yMin, Is.GreaterThanOrEqualTo(0f));

            // A very tall frame is limited by the canvas height.
            var tall = LivePortraitRigModel.CropUv(416f, 1512f, 0.1f);
            Assert.That(tall.yMin, Is.GreaterThanOrEqualTo(-1e-5f));
            Assert.That(tall.height, Is.LessThanOrEqualTo(1f + 1e-5f));

            Assert.AreEqual(new Rect(0f, 0f, 1f, 1f), LivePortraitRigModel.CropUv(0f, 1512f, 0.75f));
            Assert.AreEqual(new Rect(0f, 0f, 1f, 1f), LivePortraitRigModel.CropUv(416f, 1512f, float.NaN));
        }

        [Test]
        public void FacePoint_IsTheUpperMiddleOfThePortrait_InScreenPixels()
        {
            var face = LivePortraitRigModel.FacePoint(new Rect(100f, 50f, 300f, 400f), 1080f);
            Assert.AreEqual(250f, face.x, 1e-4f);
            Assert.AreEqual(1080f - (50f + 400f * LivePortraitRigModel.FaceHeightShare), face.y, 1e-4f);
        }

        [Test]
        public void Excitement_FollowsHerMood_AndStaysInRange()
        {
            Assert.Greater(LivePortraitRigModel.Excitement(Emotion.Surprised, 1f, false), LivePortraitRigModel.Excitement(Emotion.Sad, 1f, false));
            Assert.Greater(LivePortraitRigModel.Excitement(Emotion.Happy, 1f, false), LivePortraitRigModel.Excitement(Emotion.Happy, 0f, false));
            Assert.Greater(LivePortraitRigModel.Excitement(Emotion.Neutral, 0.5f, true), LivePortraitRigModel.Excitement(Emotion.Neutral, 0.5f, false));
            foreach (Emotion emotion in Enum.GetValues(typeof(Emotion)))
            {
                foreach (var intensity in new[] { float.NaN, -3f, 0f, 0.5f, 1f, 9f })
                {
                    Assert.That(LivePortraitRigModel.Excitement(emotion, intensity, true), Is.InRange(0f, 1f));
                    Assert.That(LivePortraitRigModel.Excitement(emotion, intensity, false), Is.InRange(0f, 1f));
                }
            }
        }

        [Test]
        public void Settings_TheLiveRigIsOffByDefault_AndRoundTrips()
        {
            var settings = CompanionSettings.CreateDefault();
            Assert.IsFalse(settings.LivePortraitRig);

            settings.LivePortraitRig = true;
            var json = CompanionSettingsJson.Write(settings);
            StringAssert.Contains("\"livePortraitRig\": true", json);
            Assert.IsTrue(CompanionSettingsJson.Parse(json, SettingsLegacyPrefs.None).LivePortraitRig);

            var omitted = CompanionSettingsJson.Parse("{\"version\":1,\"providerId\":\"local\"}", SettingsLegacyPrefs.None);
            Assert.IsFalse(omitted.LivePortraitRig);
        }

        static LivePortraitRigModel _gcModel;
        static LivePortraitFrame _gcFrame;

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
                LivePortraitRigModel.CropUv(416f, 1512f, 0.75f);
                LivePortraitRigModel.Excitement((Emotion)(i % 9), 0.7f, _gcFrame.Talking);
            }
        }

        [Test]
        public void Tick_DoesNotAllocate()
        {
            _gcModel = new LivePortraitRigModel(19, HeadTurnRig());
            _gcFrame = Still();
            GcFrames(200);

            var before = GC.GetAllocatedBytesForCurrentThread();
            GcFrames(4000);
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0), "bytes allocated over 4000 frames");

            // Unity's own recorder too (static call: a using would make NUnit's Is ambiguous).
            Assert.That(() => GcFrames(1000), UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not));
        }
    }
}
