using System;
using AICompanion.Avatar;

namespace AICompanion.RigMotion
{
    /// <summary>
    /// Everything the motion system reads in one frame. A struct, filled by the host.
    /// </summary>
    public struct RigMotionInput
    {
        /// <summary>False when the cursor is off screen or cursor look is turned off.</summary>
        public bool HasCursor;

        /// <summary>Cursor minus her face, in screen pixels with y up (as CursorLookMath takes).</summary>
        public float CursorDeltaX;
        public float CursorDeltaY;

        /// <summary>A modifier-drag is turning her head (see <see cref="DragTurnGesture"/>).</summary>
        public bool TurnDragActive;

        /// <summary>Pointer travel since the drag started, in pixels with y up.</summary>
        public float TurnDragX;
        public float TurnDragY;

        public bool Talking;

        /// <summary>The lip-sync weights for this frame (<see cref="LipSyncFrame.Weights"/>).</summary>
        public MouthWeights Mouth;

        public MouthViseme Viseme;

        /// <summary>The lip-sync tuning's MaxJawOpen. 0 means the default.</summary>
        public float MaxJawOpen;

        /// <summary>0 calm to 1 excited.</summary>
        public float Excitement;

        public void SetLipSync(LipSyncFrame frame, LipSyncTuning tuning)
        {
            Mouth = frame.Weights;
            Viseme = frame.Viseme;
            MaxJawOpen = tuning.Sanitized().MaxJawOpen;
        }

        /// <summary>
        /// For hosts that only see the mouth weights (<see cref="IMouthDriver.Weights"/>), not the
        /// lip-sync frame: the viseme is read back from the weights (<see cref="MouthMotion.VisemeFrom"/>).
        /// </summary>
        public void SetMouth(MouthWeights weights, float maxJawOpen)
        {
            Mouth = weights;
            Viseme = MouthMotion.VisemeFrom(weights);
            MaxJawOpen = maxJawOpen;
        }

        public void SetDrag(in DragTurnGesture gesture)
        {
            TurnDragActive = gesture.IsTurning;
            TurnDragX = gesture.OffsetX;
            TurnDragY = gesture.OffsetY;
        }
    }

    /// <summary>Switches for tests and previews. The defaults are what ships.</summary>
    public struct RigMotionTuning
    {
        /// <summary>Scale of the idle head and body drift. 0 turns it off.</summary>
        public float IdleMotion;

        public bool Saccades;

        public static RigMotionTuning Default => new RigMotionTuning { IdleMotion = 1f, Saccades = true };
    }

    /// <summary>
    /// Turns Happi's state into live 2D rig parameters, once per frame. Plain C#: no
    /// MonoBehaviour, no scene objects and no allocation after construction. Each
    /// parameter has one owner: <see cref="RigBlinkScheduler"/> for the eyelids,
    /// <see cref="GazeHeadMotion"/> for head, body and eyeballs, <see cref="MouthMotion"/>
    /// for the mouth and <see cref="RigBreath"/> for breath. The same seed and inputs
    /// always give the same output. Feed the pose to a <see cref="RigParameterMap"/>.
    /// </summary>
    public sealed class RigMotionSystem
    {
        public const float DragYawPerPixel = 0.1f;
        public const float DragPitchPerPixel = 0.08f;
        public const float MaxDeltaTime = 0.25f;

        readonly RigMotionTuning _tuning;
        double _time;
        float _cursorStill;
        float _lastCursorX;
        float _lastCursorY;
        bool _hasCursorSample;

        public RigMotionSystem(int seed) : this(seed, RigMotionTuning.Default)
        {
        }

        public RigMotionSystem(int seed, RigMotionTuning tuning)
        {
            _tuning = tuning;
            Blink = new RigBlinkScheduler(seed);
            Gaze = new GazeHeadMotion(seed);
            Mouth = new MouthMotion();
            Breath = new RigBreath(seed);
            _cursorStill = CursorLookMath.IdleSeconds;
            Pose = Compose();
        }

        public RigBlinkScheduler Blink { get; }
        public GazeHeadMotion Gaze { get; }
        public MouthMotion Mouth { get; }
        public RigBreath Breath { get; }
        public RigMotionPose Pose { get; private set; }

        /// <summary>Where the head is heading this frame, in CursorLookMath degrees.</summary>
        public LookAngles HeadTarget { get; private set; }

        public double Time => _time;

        public RigMotionPose Update(in RigMotionInput input, float deltaTime)
        {
            if (float.IsNaN(deltaTime) || deltaTime < 0f)
                deltaTime = 0f;
            else if (deltaTime > MaxDeltaTime)
                deltaTime = MaxDeltaTime;
            _time += deltaTime;

            HeadTarget = Target(input, deltaTime);
            Gaze.Advance(HeadTarget, _time, deltaTime, _tuning.IdleMotion, _tuning.Saccades);

            Blink.Advance(deltaTime);
            if (Gaze.BigShift)
                Blink.RequestGazeShiftBlink();

            Mouth.Advance(input.Talking, input.Mouth, input.Viseme, input.MaxJawOpen, deltaTime);
            Breath.Advance(input.Excitement, deltaTime);

            Pose = Compose();
            return Pose;
        }

        /// <summary>A modifier-drag wins; otherwise the cursor, as CursorLookModel reads it.</summary>
        LookAngles Target(in RigMotionInput input, float deltaTime)
        {
            if (input.TurnDragActive)
            {
                var yaw = -input.TurnDragX * DragYawPerPixel;
                var pitch = input.TurnDragY * DragPitchPerPixel;
                if (float.IsNaN(yaw))
                    yaw = 0f;
                if (float.IsNaN(pitch))
                    pitch = 0f;
                // Treat the end of a drag as a fresh cursor position, so she looks back at it.
                _cursorStill = 0f;
                _hasCursorSample = false;
                return new LookAngles
                {
                    Yaw = MotionMath.Clamp(yaw, -CursorLookMath.MaxHeadYaw, CursorLookMath.MaxHeadYaw),
                    Pitch = MotionMath.Clamp(pitch, -CursorLookMath.MaxHeadPitch, CursorLookMath.MaxHeadPitch)
                };
            }

            if (!input.HasCursor || float.IsNaN(input.CursorDeltaX) || float.IsNaN(input.CursorDeltaY))
            {
                _cursorStill = CursorLookMath.IdleSeconds;
                return default;
            }

            var moved = !_hasCursorSample
                || Math.Abs(input.CursorDeltaX - _lastCursorX) > CursorLookMath.MoveEpsilon
                || Math.Abs(input.CursorDeltaY - _lastCursorY) > CursorLookMath.MoveEpsilon;
            _lastCursorX = input.CursorDeltaX;
            _lastCursorY = input.CursorDeltaY;
            _hasCursorSample = true;
            if (moved)
                _cursorStill = 0f;
            else
                _cursorStill += deltaTime;

            if (_cursorStill >= CursorLookMath.IdleSeconds)
                return default;
            return CursorLookMath.Desired(CursorLookMath.FromPixels(input.CursorDeltaX, input.CursorDeltaY));
        }

        RigMotionPose Compose()
        {
            var eyeOpen = Blink.Openness;
            return new RigMotionPose
            {
                // CursorLookMath yaw is positive toward screen-left; rig X is positive toward screen-right.
                AngleX = -Gaze.HeadYaw,
                AngleY = Gaze.HeadPitch,
                AngleZ = Gaze.HeadRoll,
                BodyAngleX = -Gaze.BodyYaw,
                EyeLOpen = eyeOpen,
                EyeROpen = eyeOpen,
                EyeBallX = Gaze.EyeBallX,
                EyeBallY = Gaze.EyeBallY,
                MouthOpenY = Mouth.Open,
                MouthForm = Mouth.Form,
                Breath = Breath.Value
            };
        }
    }
}
