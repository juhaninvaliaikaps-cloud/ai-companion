using System;
using System.Collections.Generic;
using AICompanion.Avatar;
using AICompanion.RigMotion;
using NUnit.Framework;

namespace AICompanion.Tests.EditMode
{
    public class RigMotionTests
    {
        const float Dt = 1f / 60f;

        static RigMotionTuning Still => new RigMotionTuning { IdleMotion = 0f, Saccades = false };

        static RigMotionInput Cursor(float dx, float dy)
        {
            return new RigMotionInput { HasCursor = true, CursorDeltaX = dx, CursorDeltaY = dy };
        }

        static void Run(RigMotionSystem system, RigMotionInput input, float seconds)
        {
            var frames = (int)Math.Round(seconds / Dt);
            for (var i = 0; i < frames; i++)
                system.Update(input, Dt);
        }

        // ---------- Blink ----------

        [Test]
        public void BlinkIntervals_SpreadBetweenTwoAndSixSeconds()
        {
            var random = new MotionRandom(11);
            var sum = 0.0;
            var sumSq = 0.0;
            var shortOnes = 0;
            var longOnes = 0;
            const int n = 5000;
            for (var i = 0; i < n; i++)
            {
                var interval = RigBlinkScheduler.SampleInterval(ref random);
                Assert.That(interval, Is.InRange(2f, 6f));
                sum += interval;
                sumSq += interval * interval;
                if (interval < 3f)
                    shortOnes++;
                if (interval > 5f)
                    longOnes++;
            }

            var mean = sum / n;
            var std = Math.Sqrt(sumSq / n - mean * mean);
            Assert.That(mean, Is.InRange(3.8, 4.2));
            Assert.That(std, Is.GreaterThan(0.6), "intervals should vary, not tick like a clock");
            Assert.That(shortOnes, Is.GreaterThan(n / 20));
            Assert.That(longOnes, Is.GreaterThan(n / 20));
        }

        [Test]
        public void Blinks_WaitTwoToSixSecondsBetween_AndSometimesDouble_AndNeverOverlap()
        {
            var blink = new RigBlinkScheduler(3);
            var random = new MotionRandom(99);
            var lastEnd = 0.0;
            var time = 0.0;
            var previousPhase = blink.Phase;
            var singles = 0;
            for (var frame = 0; frame < 60 * 1200; frame++)
            {
                blink.Advance(Dt);
                time += Dt;

                // Poke the gaze trigger at random: it must never start a blink over another.
                var wasOpen = blink.Phase == BlinkPhase.Open;
                if (random.NextFloat() < 0.002f && blink.RequestGazeShiftBlink())
                    Assert.That(wasOpen && !blink.StartedDoubleThisFrame, Is.True);

                if (blink.StartedThisFrame)
                {
                    Assert.That(previousPhase, Is.EqualTo(BlinkPhase.Open), "a blink started before the last one opened");
                    var gap = time - lastEnd;
                    if (blink.StartedDoubleThisFrame)
                        Assert.That(gap, Is.InRange(RigBlinkScheduler.DoubleGapMinSeconds - Dt, RigBlinkScheduler.DoubleGapMaxSeconds + Dt));
                    else if (!blink.StartedFromGazeThisFrame)
                    {
                        Assert.That(gap, Is.InRange(2f - Dt, 6f + Dt));
                        singles++;
                    }
                    else
                        Assert.That(gap, Is.GreaterThanOrEqualTo(RigBlinkScheduler.GazeBlinkRefractorySeconds - Dt));
                }

                if (previousPhase == BlinkPhase.Opening && blink.Phase == BlinkPhase.Open)
                    lastEnd = time;
                previousPhase = blink.Phase;
                Assert.That(blink.Openness, Is.InRange(0f, 1f));
            }

            Assert.That(singles, Is.GreaterThan(150));
            var share = blink.DoubleBlinkCount / (float)blink.BlinkCount;
            Assert.That(share, Is.InRange(0.06f, 0.25f), "double blinks should be occasional");
        }

        [Test]
        public void Blink_ClosesFast_HoldsShut_OpensSlower()
        {
            var blink = new RigBlinkScheduler(5);
            const float step = 0.001f;
            while (!blink.StartedThisFrame)
                blink.Advance(step);

            var closeTime = 0f;
            while (blink.Openness > 0f)
            {
                blink.Advance(step);
                closeTime += step;
            }

            var shutTime = 0f;
            while (blink.Openness <= 0f)
            {
                blink.Advance(step);
                shutTime += step;
            }

            var openTime = 0f;
            while (blink.Openness < 1f)
            {
                blink.Advance(step);
                openTime += step;
            }

            Assert.That(closeTime, Is.EqualTo(RigBlinkScheduler.CloseSeconds).Within(0.003f));
            Assert.That(shutTime, Is.EqualTo(RigBlinkScheduler.HoldSeconds).Within(0.003f));
            Assert.That(openTime, Is.EqualTo(RigBlinkScheduler.OpenSeconds).Within(0.003f));
            Assert.That(openTime, Is.GreaterThan(closeTime * 1.5f));
            Assert.That(blink.Phase, Is.EqualTo(BlinkPhase.Open));
        }

        [Test]
        public void BigGazeShift_Blinks()
        {
            var system = new RigMotionSystem(1, Still);
            Run(system, Cursor(0f, 0f), 1f);
            Assert.That(system.Blink.BlinkCount, Is.EqualTo(0), "no random blink comes before 2 s");

            system.Update(Cursor(-350f, 0f), Dt);
            Assert.That(system.Blink.GazeBlinkCount, Is.EqualTo(1));
            Assert.That(system.Blink.Phase, Is.Not.EqualTo(BlinkPhase.Open));

            // A small shift right after does not blink again.
            Run(system, Cursor(-330f, 10f), 1f);
            Assert.That(system.Blink.GazeBlinkCount, Is.EqualTo(1));
        }

        [Test]
        public void BothEyesShareTheBlink()
        {
            var system = new RigMotionSystem(2);
            for (var i = 0; i < 600; i++)
            {
                var pose = system.Update(Cursor(50f, 0f), Dt);
                Assert.That(pose.EyeLOpen, Is.EqualTo(pose.EyeROpen));
            }
        }

        // ---------- Gaze and head ----------

        [Test]
        public void Gaze_SettlesOnTarget_WithoutOvershoot()
        {
            var system = new RigMotionSystem(4, Still);
            var target = CursorLookMath.Desired(CursorLookMath.FromPixels(-125f, 60f));
            var maxYaw = 0f;
            var maxPitch = 0f;
            // 1.5 s: well before a still cursor sends her back to neutral (CursorLookMath.IdleSeconds).
            for (var i = 0; i < 90; i++)
            {
                system.Update(Cursor(-125f, 60f), Dt);
                maxYaw = Math.Max(maxYaw, system.Gaze.HeadYaw);
                maxPitch = Math.Max(maxPitch, system.Gaze.HeadPitch);
            }

            Assert.That(system.Gaze.HeadYaw, Is.EqualTo(target.Yaw).Within(0.02f));
            Assert.That(system.Gaze.HeadPitch, Is.EqualTo(target.Pitch).Within(0.02f));
            Assert.That(maxYaw, Is.LessThanOrEqualTo(target.Yaw + 0.001f), "head overshot the target");
            Assert.That(maxPitch, Is.LessThanOrEqualTo(target.Pitch + 0.001f));
            var eyes = CursorLookMath.Eyes(target);
            Assert.That(system.Gaze.EyeYaw, Is.EqualTo(eyes.Yaw).Within(0.02f));
            Assert.That(system.Gaze.BodyYaw, Is.EqualTo(GazeHeadMotion.BodyFollow * target.Yaw).Within(0.05f));
        }

        [Test]
        public void Gaze_AtTheClamp_NeverPassesIt()
        {
            var system = new RigMotionSystem(4, Still);
            // -400 px asks for 32 degrees: still inside the far threshold, so it clamps to 20.
            for (var i = 0; i < 90; i++)
            {
                system.Update(Cursor(-400f, 400f), Dt);
                Assert.That(system.Gaze.HeadYaw, Is.LessThanOrEqualTo(CursorLookMath.MaxHeadYaw));
                Assert.That(system.Gaze.HeadPitch, Is.LessThanOrEqualTo(CursorLookMath.MaxHeadPitch));
                Assert.That(system.Gaze.EyeYaw, Is.LessThanOrEqualTo(CursorLookMath.MaxEyeYaw));
                Assert.That(system.Gaze.EyePitch, Is.LessThanOrEqualTo(CursorLookMath.MaxEyePitch));
            }

            Assert.That(system.Gaze.HeadYaw, Is.EqualTo(CursorLookMath.MaxHeadYaw).Within(0.02f));
            Assert.That(system.Pose.AngleX, Is.EqualTo(-CursorLookMath.MaxHeadYaw).Within(0.02f), "rig X is positive toward screen-right");
        }

        [Test]
        public void Gaze_WithIdleMotionAndSaccades_StaysInsideClamps()
        {
            var system = new RigMotionSystem(8);
            var random = new MotionRandom(8);
            var input = Cursor(0f, 0f);
            for (var i = 0; i < 60 * 120; i++)
            {
                if (i % 40 == 0)
                    input = Cursor(random.Range(-700f, 700f), random.Range(-500f, 500f));
                var pose = system.Update(input, Dt);
                Assert.That(Math.Abs(pose.AngleX), Is.LessThanOrEqualTo(CursorLookMath.MaxHeadYaw));
                Assert.That(Math.Abs(pose.AngleY), Is.LessThanOrEqualTo(CursorLookMath.MaxHeadPitch));
                Assert.That(Math.Abs(pose.AngleZ), Is.LessThanOrEqualTo(GazeHeadMotion.MaxHeadRoll));
                Assert.That(Math.Abs(pose.BodyAngleX), Is.LessThanOrEqualTo(GazeHeadMotion.MaxBodyYaw));
                Assert.That(Math.Abs(pose.EyeBallX), Is.LessThanOrEqualTo(1f));
                Assert.That(Math.Abs(pose.EyeBallY), Is.LessThanOrEqualTo(1f));
                Assert.That(Math.Abs(system.Gaze.EyeYaw), Is.LessThanOrEqualTo(CursorLookMath.MaxEyeYaw));
                Assert.That(Math.Abs(system.Gaze.EyePitch), Is.LessThanOrEqualTo(CursorLookMath.MaxEyePitch));
            }
        }

        [Test]
        public void Gaze_IdleMotionMovesTheHeadAtRest()
        {
            var system = new RigMotionSystem(12);
            var min = float.MaxValue;
            var max = float.MinValue;
            for (var i = 0; i < 60 * 20; i++)
            {
                var pose = system.Update(new RigMotionInput(), Dt);
                min = Math.Min(min, pose.AngleX);
                max = Math.Max(max, pose.AngleX);
            }

            Assert.That(max - min, Is.InRange(0.5f, 2f * 2f * GazeHeadMotion.IdleYawDegrees), "small, but alive");
        }

        [Test]
        public void Eyes_LeadAndHeadFollows()
        {
            var system = new RigMotionSystem(4, Still);
            Run(system, Cursor(0f, 0f), 0.5f);
            Run(system, Cursor(-125f, 0f), 0.1f);
            var target = CursorLookMath.Desired(CursorLookMath.FromPixels(-125f, 0f));
            var eyeShare = system.Gaze.EyeYaw / CursorLookMath.Eyes(target).Yaw;
            var headShare = system.Gaze.HeadYaw / target.Yaw;
            var bodyShare = system.Gaze.BodyYaw / (GazeHeadMotion.BodyFollow * target.Yaw);
            Assert.That(eyeShare, Is.GreaterThan(0.8f));
            Assert.That(headShare, Is.LessThan(eyeShare));
            Assert.That(bodyShare, Is.LessThan(headShare));
            // The cursor is to her screen-left, so the eyeballs sit toward screen-left (negative X).
            Assert.That(system.Pose.EyeBallX, Is.LessThan(-0.1f), "eyes look ahead of the head");
        }

        [Test]
        public void Head_TiltsToTheSideItTurns()
        {
            var system = new RigMotionSystem(4, Still);
            Run(system, Cursor(250f, 0f), 1f);
            Assert.That(system.Pose.AngleX, Is.GreaterThan(5f), "turned toward screen-right");
            Assert.That(system.Pose.AngleZ, Is.LessThan(-0.5f), "tilts clockwise on screen, toward the turn");

            Run(system, Cursor(-250f, 0f), 1f);
            Assert.That(system.Pose.AngleX, Is.LessThan(-5f));
            Assert.That(system.Pose.AngleZ, Is.GreaterThan(0.5f), "counterclockwise when she turns to screen-left");
        }

        [Test]
        public void StillCursor_EasesBackToNeutral()
        {
            var system = new RigMotionSystem(4, Still);
            Run(system, Cursor(-125f, 0f), 1f);
            Assert.That(system.Gaze.HeadYaw, Is.GreaterThan(5f));
            Run(system, Cursor(-125f, 0f), CursorLookMath.IdleSeconds + 1.5f);
            Assert.That(system.Gaze.HeadYaw, Is.EqualTo(0f).Within(0.05f));
        }

        // ---------- Drag turn ----------

        [Test]
        public void ModifierDrag_TurnsTheHead_AndReleaseReturnsToTheCursor()
        {
            var system = new RigMotionSystem(6, Still);
            var cursor = Cursor(150f, 0f);
            Run(system, cursor, 1.5f);
            var cursorYaw = CursorLookMath.Desired(CursorLookMath.FromPixels(150f, 0f)).Yaw;
            Assert.That(system.Gaze.HeadYaw, Is.EqualTo(cursorYaw).Within(0.05f));

            var gesture = new DragTurnGesture();
            for (var i = 0; i <= 90; i++)
            {
                gesture.Update(true, true, 800f - 5f * Math.Min(i, 60), 300f);
                var input = cursor;
                input.SetDrag(gesture);
                system.Update(input, Dt);
            }

            Assert.That(gesture.Mode, Is.EqualTo(DragMode.TurnHead));
            Assert.That(gesture.MovesWindow, Is.False);
            Assert.That(system.Gaze.HeadYaw, Is.EqualTo(CursorLookMath.MaxHeadYaw).Within(0.1f), "300 px left turns her fully toward screen-left");

            gesture.Update(false, true, 500f, 300f);
            Assert.That(gesture.Mode, Is.EqualTo(DragMode.None));
            var released = cursor;
            released.SetDrag(gesture);
            Assert.That(released.TurnDragActive, Is.False);
            var previous = system.Gaze.HeadYaw;
            for (var i = 0; i < 90; i++)
            {
                system.Update(released, Dt);
                Assert.That(system.Gaze.HeadYaw, Is.LessThanOrEqualTo(previous + 0.001f), "eases back without bouncing");
                previous = system.Gaze.HeadYaw;
            }

            Assert.That(system.Gaze.HeadYaw, Is.EqualTo(cursorYaw).Within(0.1f));
        }

        [Test]
        public void PlainDrag_MovesTheWindow_AndDoesNotTurnTheHead()
        {
            var system = new RigMotionSystem(6, Still);
            var cursor = Cursor(150f, 0f);
            Run(system, cursor, 1.5f);
            var before = system.Gaze.HeadYaw;

            var gesture = new DragTurnGesture();
            for (var i = 0; i < 60; i++)
            {
                gesture.Update(true, false, 800f - 5f * i, 300f);
                // Halfway through, the modifier goes down: the drag still moves the window.
                if (i == 30)
                    gesture.Update(true, true, 800f - 5f * i, 300f);
                var input = cursor;
                input.SetDrag(gesture);
                system.Update(input, Dt);
                Assert.That(gesture.MovesWindow, Is.True);
                Assert.That(input.TurnDragActive, Is.False);
            }

            Assert.That(system.Gaze.HeadYaw, Is.EqualTo(before).Within(0.05f));
        }

        // ---------- Mouth ----------

        [Test]
        public void Mouth_IsShutInSilence()
        {
            var system = new RigMotionSystem(9);
            var loud = LipSyncMath.Shape(1f, MouthViseme.A, LipSyncTuning.Default);
            for (var i = 0; i < 120; i++)
            {
                var input = new RigMotionInput { Talking = false, Mouth = loud, Viseme = MouthViseme.A };
                var pose = system.Update(input, Dt);
                Assert.That(pose.MouthOpenY, Is.EqualTo(0f));
                Assert.That(pose.MouthForm, Is.EqualTo(0f));
            }
        }

        [Test]
        public void Mouth_OpensWithSpeech_AndShutsFullyAfter()
        {
            var system = new RigMotionSystem(9);
            var tuning = LipSyncTuning.Default;
            var lip = default(LipSyncFrame);
            var input = new RigMotionInput { Talking = true };
            var maxOpen = 0f;
            for (var i = 0; i < 30; i++)
            {
                lip = LipSyncMath.Advance(lip, 0.15f, MouthViseme.A, Dt, tuning);
                input.SetLipSync(lip, tuning);
                maxOpen = Math.Max(maxOpen, system.Update(input, Dt).MouthOpenY);
            }

            Assert.That(maxOpen, Is.GreaterThan(0.3f));
            Assert.That(system.Pose.MouthOpenY, Is.LessThanOrEqualTo(1f));

            for (var i = 0; i < 30; i++)
            {
                lip = LipSyncMath.Advance(lip, 0f, MouthViseme.Rest, Dt, tuning);
                input.SetLipSync(lip, tuning);
                input.Talking = i < 5;
                system.Update(input, Dt);
            }

            Assert.That(system.Pose.MouthOpenY, Is.EqualTo(0f), "fully shut, not almost");
            Assert.That(system.Pose.MouthForm, Is.EqualTo(0f));
        }

        [Test]
        public void Mouth_FormFollowsTheViseme()
        {
            Assert.That(FormAfterSpeaking(MouthViseme.O), Is.LessThan(-0.1f));
            Assert.That(FormAfterSpeaking(MouthViseme.U), Is.LessThan(-0.1f));
            Assert.That(FormAfterSpeaking(MouthViseme.I), Is.GreaterThan(0.1f));
            Assert.That(FormAfterSpeaking(MouthViseme.E), Is.GreaterThan(0.1f));
        }

        static float FormAfterSpeaking(MouthViseme viseme)
        {
            var system = new RigMotionSystem(9);
            var tuning = LipSyncTuning.Default;
            var lip = default(LipSyncFrame);
            var input = new RigMotionInput { Talking = true };
            for (var i = 0; i < 30; i++)
            {
                lip = LipSyncMath.Advance(lip, 0.15f, viseme, Dt, tuning);
                input.SetLipSync(lip, tuning);
                system.Update(input, Dt);
            }

            return system.Pose.MouthForm;
        }

        // ---------- Breath ----------

        [Test]
        public void Breath_SpeedsUpWithExcitement()
        {
            var calm = new RigMotionSystem(10);
            var excited = new RigMotionSystem(10);
            var calmInput = new RigMotionInput { Excitement = 0f };
            var excitedInput = new RigMotionInput { Excitement = 1f };
            for (var i = 0; i < 60 * 60; i++)
            {
                Assert.That(calm.Update(calmInput, Dt).Breath, Is.InRange(0f, 1f));
                Assert.That(excited.Update(excitedInput, Dt).Breath, Is.InRange(0f, 1f));
            }

            Assert.That(calm.Breath.Cycles, Is.InRange(12, 14));
            Assert.That(excited.Breath.Cycles, Is.InRange(24, 28));
        }

        [Test]
        public void Breath_RateChangeNeverJumps()
        {
            var breath = new RigBreath(3);
            var previous = breath.Value;
            for (var i = 0; i < 60 * 30; i++)
            {
                breath.Advance(i % 300 < 150 ? 0f : 1f, Dt);
                Assert.That(Math.Abs(breath.Value - previous), Is.LessThan(0.05f));
                previous = breath.Value;
            }
        }

        // ---------- Rig map ----------

        [Test]
        public void RigMap_RenamesAndClampsToTheRigsOwnRange()
        {
            var rig = new List<RigParameterInfo>
            {
                new RigParameterInfo("PARAM_ANGLE_X", -10f, 0f, 10f),
                new RigParameterInfo("ParamEyeLOpen", 0f, 1f, 1f),
                new RigParameterInfo("ParamMouthOpenY", 0f, 0f, 0.5f),
                new RigParameterInfo("ParamAngleY", 15f, 0f, -15f),
                new RigParameterInfo("ParamEyeBallX", -1f, 0f, 1f),
                new RigParameterInfo("ParamHairSway", -1f, 0.25f, 1f)
            };
            var bindings = new[]
            {
                new RigParameterBinding(RigParam.AngleX, "PARAM_ANGLE_X"),
                new RigParameterBinding(RigParam.EyeBallX, "ParamEyeBallX", invert: true)
            };
            var map = RigParameterMap.Build(rig, bindings);

            Assert.That(map.RigIndex(RigParam.AngleX), Is.EqualTo(0));
            Assert.That(map.RigId(RigParam.AngleX), Is.EqualTo("PARAM_ANGLE_X"));
            Assert.That(map.IsBound(RigParam.Breath), Is.False);
            Assert.That(map.Min(RigParam.AngleY), Is.EqualTo(-15f), "a reversed range is read the right way round");
            Assert.That(map.BoundCount, Is.EqualTo(5));

            var values = new float[rig.Count];
            values[5] = 0.25f;
            map.Apply(new RigMotionPose { AngleX = 25f, AngleY = -40f, EyeLOpen = 0.4f, MouthOpenY = 0.8f, EyeBallX = 0.3f }, values);
            Assert.That(values[0], Is.EqualTo(10f));
            Assert.That(values[1], Is.EqualTo(0.4f));
            Assert.That(values[2], Is.EqualTo(0.5f));
            Assert.That(values[3], Is.EqualTo(-15f));
            Assert.That(values[4], Is.EqualTo(-0.3f).Within(1e-6f));
            Assert.That(values[5], Is.EqualTo(0.25f), "parameters the system does not own are left alone");

            map.Apply(new RigMotionPose { AngleX = float.NaN, EyeLOpen = -3f }, values);
            Assert.That(values[0], Is.EqualTo(0f), "NaN falls back to the rig's default");
            Assert.That(values[1], Is.EqualTo(0f));
        }

        [Test]
        public void RigMap_EmptyBindingLeavesAParameterOut()
        {
            var rig = new List<RigParameterInfo> { new RigParameterInfo("ParamBreath", 0f, 0f, 1f) };
            var map = RigParameterMap.Build(rig, new[] { new RigParameterBinding(RigParam.Breath, "") });
            Assert.That(map.IsBound(RigParam.Breath), Is.False);
            var values = new float[] { 0.7f };
            map.Apply(new RigMotionPose { Breath = 0.1f }, values);
            Assert.That(values[0], Is.EqualTo(0.7f));
        }

        [Test]
        public void EveryMappedOutput_StaysInsideTheRigsRange()
        {
            var rig = new List<RigParameterInfo>();
            for (var p = 0; p < RigParams.Count; p++)
                rig.Add(new RigParameterInfo(RigParams.StandardName((RigParam)p), -0.2f, 0f, 0.3f));
            var map = RigParameterMap.Build(rig);
            var values = new float[rig.Count];
            var system = new RigMotionSystem(13);
            var random = new MotionRandom(13);
            var tuning = LipSyncTuning.Default;
            var lip = default(LipSyncFrame);
            var input = Cursor(0f, 0f);
            for (var i = 0; i < 60 * 60; i++)
            {
                if (i % 30 == 0)
                {
                    input = Cursor(random.Range(-600f, 600f), random.Range(-400f, 400f));
                    input.Excitement = random.NextFloat();
                    input.Talking = random.NextFloat() < 0.5f;
                }

                lip = LipSyncMath.Advance(lip, input.Talking ? random.Range(0f, 0.4f) : 0f, (MouthViseme)(1 + i / 30 % 5), Dt, tuning);
                input.SetLipSync(lip, tuning);
                map.Apply(system.Update(input, Dt), values);
                for (var v = 0; v < values.Length; v++)
                    Assert.That(values[v], Is.InRange(-0.2f, 0.3f));
            }
        }

        // ---------- Whole system ----------

        [Test]
        public void SameSeed_SameMotion()
        {
            var a = new RigMotionSystem(21);
            var b = new RigMotionSystem(21);
            var c = new RigMotionSystem(22);
            var differs = false;
            for (var i = 0; i < 60 * 30; i++)
            {
                var input = Cursor((i / 90 % 3 - 1) * 200f, (i / 150 % 2) * 80f);
                var pa = a.Update(input, Dt);
                var pb = b.Update(input, Dt);
                var pc = c.Update(input, Dt);
                for (var p = 0; p < RigParams.Count; p++)
                {
                    Assert.That(pb[(RigParam)p], Is.EqualTo(pa[(RigParam)p]));
                    if (pc[(RigParam)p] != pa[(RigParam)p])
                        differs = true;
                }
            }

            Assert.That(differs, Is.True, "another seed should move differently");
        }

        [Test]
        public void BadFrameTimes_GiveFiniteValues()
        {
            var system = new RigMotionSystem(5);
            var times = new[] { 0f, -1f, float.NaN, 5f, 1e-6f, Dt };
            foreach (var dt in times)
            {
                var pose = system.Update(Cursor(float.NaN, 10f), dt);
                for (var p = 0; p < RigParams.Count; p++)
                    Assert.That(float.IsNaN(pose[(RigParam)p]) || float.IsInfinity(pose[(RigParam)p]), Is.False);
            }
        }

        [Test]
        public void StandardNames_RoundTrip()
        {
            for (var p = 0; p < RigParams.Count; p++)
            {
                Assert.That(RigParams.TryParse(RigParams.StandardName((RigParam)p), out var parsed), Is.True);
                Assert.That(parsed, Is.EqualTo((RigParam)p));
            }

            Assert.That(RigParams.StandardName(RigParam.MouthOpenY), Is.EqualTo("ParamMouthOpenY"));
            Assert.That(RigParams.TryParse("ParamNope", out _), Is.False);
        }

        // ---------- Allocation ----------

        static RigMotionSystem _gcSystem;
        static RigParameterMap _gcMap;
        static float[] _gcValues;
        static byte[] _sink;

        static void GcSetup()
        {
            var rig = new List<RigParameterInfo>();
            for (var p = 0; p < RigParams.Count; p++)
                rig.Add(new RigParameterInfo(RigParams.StandardName((RigParam)p), -30f, 0f, 30f));
            _gcMap = RigParameterMap.Build(rig);
            _gcValues = new float[rig.Count];
            _gcSystem = new RigMotionSystem(17);
            GcFrames(120);
        }

        static void GcFrames(int frames)
        {
            var tuning = LipSyncTuning.Default;
            var lip = default(LipSyncFrame);
            var gesture = default(DragTurnGesture);
            for (var i = 0; i < frames; i++)
            {
                gesture.Update(i % 400 > 300, true, i, i * 0.5f);
                lip = LipSyncMath.Advance(lip, i % 200 < 100 ? 0.2f : 0f, (MouthViseme)(i / 20 % 6), Dt, tuning);
                var input = new RigMotionInput
                {
                    HasCursor = i % 500 < 450,
                    CursorDeltaX = (i % 300) - 150f,
                    CursorDeltaY = (i % 170) - 85f,
                    Talking = i % 200 < 120,
                    Excitement = (i % 100) / 100f
                };
                input.SetDrag(gesture);
                input.SetLipSync(lip, tuning);
                _gcMap.Apply(_gcSystem.Update(input, Dt), _gcValues);
                if (i % 333 == 0)
                    _gcSystem.Blink.RequestGazeShiftBlink();
            }
        }

        [Test]
        public void Update_AllocatesNothing()
        {
            GcSetup();

            var probe = GC.GetAllocatedBytesForCurrentThread();
            _sink = new byte[4096];
            var counterWorks = GC.GetAllocatedBytesForCurrentThread() - probe >= 4096;

            var before = GC.GetAllocatedBytesForCurrentThread();
            GcFrames(6000);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.EqualTo(0), "bytes allocated over 6000 frames");

#if UNITY_5_3_OR_NEWER
            // Unity's own recorder, in case the Mono counter above reads zero for everything.
            // Called as a static method: a using for UnityEngine.TestTools.Constraints would make NUnit's Is ambiguous.
            Assert.That(() => GcFrames(2000), UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not));
#else
            Assert.That(counterWorks, Is.True, "the allocation counter must see a known allocation");
#endif
            if (!counterWorks)
                TestContext.WriteLine("GC.GetAllocatedBytesForCurrentThread did not see a 4 KB allocation; relying on Unity's recorder.");
        }
    }
}
