using AICompanion.Avatar;

namespace AICompanion.RigMotion
{
    /// <summary>
    /// Owns head, body and eyeball parameters. The target is a head pose in
    /// <see cref="CursorLookMath"/> degrees (positive yaw toward screen-left, positive
    /// pitch up), already clamped. Critically damped springs move the eyes first, then
    /// the head, then a little of the body. Value noise adds small idle drift, and tiny
    /// saccades jitter the eyes. Every output stays inside the CursorLookMath clamps.
    /// </summary>
    public sealed class GazeHeadMotion
    {
        public const float EyeSmoothSeconds = 0.05f;
        public const float HeadSmoothSeconds = 0.16f;
        public const float BodySmoothSeconds = 0.32f;
        public const float SaccadeSmoothSeconds = 0.012f;
        public const float BodyFollow = 0.3f;
        public const float MaxBodyYaw = 10f;
        public const float MaxHeadRoll = 8f;
        public const float RollPerYaw = 0.12f;
        public const float IdleYawDegrees = 1.6f;
        public const float IdlePitchDegrees = 0.9f;
        public const float IdleRollDegrees = 1.1f;
        public const float IdleBodyDegrees = 0.6f;
        public const float IdleHz = 0.21f;
        public const float SaccadeYawDegrees = 1.3f;
        public const float SaccadePitchDegrees = 0.8f;
        public const float SaccadeMinSeconds = 0.45f;
        public const float SaccadeMaxSeconds = 2.2f;
        public const float BigShiftYawDegrees = 14f;
        public const float BigShiftPitchDegrees = 9f;

        readonly MotionNoise _yawNoise;
        readonly MotionNoise _pitchNoise;
        readonly MotionNoise _rollNoise;
        readonly MotionNoise _bodyNoise;
        MotionRandom _random;

        CriticalSpring _headYaw;
        CriticalSpring _headPitch;
        CriticalSpring _headRoll;
        CriticalSpring _bodyYaw;
        CriticalSpring _eyeYaw;
        CriticalSpring _eyePitch;
        CriticalSpring _saccadeYaw;
        CriticalSpring _saccadePitch;
        float _saccadeTargetYaw;
        float _saccadeTargetPitch;
        float _saccadeWait;

        public GazeHeadMotion(int seed)
        {
            var s = unchecked((uint)seed);
            _yawNoise = new MotionNoise(s * 4u + 1u);
            _pitchNoise = new MotionNoise(s * 4u + 2u);
            _rollNoise = new MotionNoise(s * 4u + 3u);
            _bodyNoise = new MotionNoise(s * 4u + 4u);
            _random = new MotionRandom(seed ^ 0x5ACCAD);
            _saccadeWait = _random.Range(SaccadeMinSeconds, SaccadeMaxSeconds);
        }

        /// <summary>Head yaw in CursorLookMath degrees (positive toward screen-left).</summary>
        public float HeadYaw { get; private set; }
        public float HeadPitch { get; private set; }
        /// <summary>Head roll in degrees, positive counterclockwise on screen.</summary>
        public float HeadRoll { get; private set; }
        public float BodyYaw { get; private set; }

        /// <summary>Eye direction in the world, in CursorLookMath degrees.</summary>
        public float EyeYaw { get; private set; }
        public float EyePitch { get; private set; }

        /// <summary>Eyeball inside the head, -1 to 1, positive toward screen-right / up.</summary>
        public float EyeBallX { get; private set; }
        public float EyeBallY { get; private set; }

        /// <summary>True on a frame where the eye target is far from where the eyes are.</summary>
        public bool BigShift { get; private set; }

        public void Advance(LookAngles headTarget, double time, float deltaTime, float idleScale, bool saccades)
        {
            if (float.IsNaN(headTarget.Yaw))
                headTarget.Yaw = 0f;
            if (float.IsNaN(headTarget.Pitch))
                headTarget.Pitch = 0f;
            headTarget.Yaw = MotionMath.Clamp(headTarget.Yaw, -CursorLookMath.MaxHeadYaw, CursorLookMath.MaxHeadYaw);
            headTarget.Pitch = MotionMath.Clamp(headTarget.Pitch, -CursorLookMath.MaxHeadPitch, CursorLookMath.MaxHeadPitch);
            idleScale = MotionMath.Clamp(idleScale, 0f, 2f);

            // Eyes: aim further than the head, as CursorLookMath does, plus a saccade.
            var eyeTarget = CursorLookMath.Eyes(headTarget);
            var shiftYaw = eyeTarget.Yaw - _eyeYaw.Value;
            var shiftPitch = eyeTarget.Pitch - _eyePitch.Value;
            BigShift = (shiftYaw < 0f ? -shiftYaw : shiftYaw) > BigShiftYawDegrees
                || (shiftPitch < 0f ? -shiftPitch : shiftPitch) > BigShiftPitchDegrees;

            AdvanceSaccade(deltaTime, saccades, BigShift);
            _eyeYaw.Step(eyeTarget.Yaw, EyeSmoothSeconds, deltaTime);
            _eyePitch.Step(eyeTarget.Pitch, EyeSmoothSeconds, deltaTime);

            // Head: follows the target with idle drift on top.
            var t = time * IdleHz;
            var yaw = headTarget.Yaw + IdleYawDegrees * idleScale * _yawNoise.Fractal(t);
            var pitch = headTarget.Pitch + IdlePitchDegrees * idleScale * _pitchNoise.Fractal(t + 101.3);
            // The neck tilts to the side it turns to (cervical coupling): a turn toward screen-left
            // (her right) tips her right ear down, a counterclockwise roll on screen (positive).
            var roll = RollPerYaw * headTarget.Yaw + IdleRollDegrees * idleScale * _rollNoise.Fractal(t + 211.7);
            _headYaw.Step(MotionMath.Clamp(yaw, -CursorLookMath.MaxHeadYaw, CursorLookMath.MaxHeadYaw), HeadSmoothSeconds, deltaTime);
            _headPitch.Step(MotionMath.Clamp(pitch, -CursorLookMath.MaxHeadPitch, CursorLookMath.MaxHeadPitch), HeadSmoothSeconds, deltaTime);
            _headRoll.Step(MotionMath.Clamp(roll, -MaxHeadRoll, MaxHeadRoll), HeadSmoothSeconds, deltaTime);

            // Body: a part of the head turn, later and slower.
            var body = BodyFollow * _headYaw.Value + IdleBodyDegrees * idleScale * _bodyNoise.Fractal(t * 0.7 + 307.9);
            _bodyYaw.Step(MotionMath.Clamp(body, -MaxBodyYaw, MaxBodyYaw), BodySmoothSeconds, deltaTime);

            HeadYaw = MotionMath.Clamp(_headYaw.Value, -CursorLookMath.MaxHeadYaw, CursorLookMath.MaxHeadYaw);
            HeadPitch = MotionMath.Clamp(_headPitch.Value, -CursorLookMath.MaxHeadPitch, CursorLookMath.MaxHeadPitch);
            HeadRoll = MotionMath.Clamp(_headRoll.Value, -MaxHeadRoll, MaxHeadRoll);
            BodyYaw = MotionMath.Clamp(_bodyYaw.Value, -MaxBodyYaw, MaxBodyYaw);
            EyeYaw = MotionMath.Clamp(_eyeYaw.Value + _saccadeYaw.Value, -CursorLookMath.MaxEyeYaw, CursorLookMath.MaxEyeYaw);
            EyePitch = MotionMath.Clamp(_eyePitch.Value + _saccadePitch.Value, -CursorLookMath.MaxEyePitch, CursorLookMath.MaxEyePitch);

            // Eyeballs are relative to the face: where the eyes look minus where the head points.
            EyeBallX = MotionMath.Clamp(-(EyeYaw - HeadYaw) / CursorLookMath.MaxEyeYaw, -1f, 1f);
            EyeBallY = MotionMath.Clamp((EyePitch - HeadPitch) / CursorLookMath.MaxEyePitch, -1f, 1f);
        }

        void AdvanceSaccade(float deltaTime, bool enabled, bool bigShift)
        {
            if (!enabled || bigShift)
            {
                _saccadeTargetYaw = 0f;
                _saccadeTargetPitch = 0f;
            }

            if (enabled)
            {
                _saccadeWait -= deltaTime;
                if (_saccadeWait <= 0f)
                {
                    _saccadeWait = _random.Range(SaccadeMinSeconds, SaccadeMaxSeconds);
                    // Mostly small hops, sometimes back to center.
                    if (_random.NextFloat() < 0.3f)
                    {
                        _saccadeTargetYaw = 0f;
                        _saccadeTargetPitch = 0f;
                    }
                    else
                    {
                        _saccadeTargetYaw = _random.Range(-SaccadeYawDegrees, SaccadeYawDegrees);
                        _saccadeTargetPitch = _random.Range(-SaccadePitchDegrees, SaccadePitchDegrees);
                    }
                }
            }

            _saccadeYaw.Step(_saccadeTargetYaw, SaccadeSmoothSeconds, deltaTime);
            _saccadePitch.Step(_saccadeTargetPitch, SaccadeSmoothSeconds, deltaTime);
        }
    }
}
