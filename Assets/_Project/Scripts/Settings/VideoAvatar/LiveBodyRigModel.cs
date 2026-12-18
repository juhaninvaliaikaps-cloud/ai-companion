using System;
using System.Collections.Generic;
using AICompanion.Avatar;
using AICompanion.Core;
using AICompanion.RigMotion;
using UnityEngine;

namespace AICompanion.Settings
{
    /// <summary>One frame of what the full-body live rig reads. Screen pixels with y up.</summary>
    public struct LiveBodyFrame
    {
        public float PointerX;
        public float PointerY;
        public bool LeftHeld;

        public bool Talking;
        public MouthWeights Mouth;
        public float MaxJawOpen;
        public float Excitement;
    }

    /// <summary>
    /// JUH-320: the live 2D rig on the full-body screen, without Unity objects. Owns the
    /// motion system (<see cref="RigMotionSystem"/>), the rig's parameter map and an optional
    /// Ctrl+drag head turn. <see cref="LiveBodyRigView"/> feeds it one frame at a time and copies
    /// <see cref="Values"/> into the renderer. Nothing here allocates after construction.
    /// </summary>
    public sealed class LiveBodyRigModel
    {
        const float ReactionSeconds = 0.9f;
        internal static readonly string[] Reactions = { "happy", "concerned", "surprised" };

        readonly RigMotionSystem _motion;
        readonly RigParameterMap _map;
        readonly float[] _values;
        readonly int[] _bound;
        DragTurnGesture _turn;
        float _reactionPitch;
        float _reactionRemaining;

        public LiveBodyRigModel(int seed, IList<RigParameterInfo> rigParameters)
        {
            if (rigParameters == null)
                throw new ArgumentNullException(nameof(rigParameters));

            _motion = new RigMotionSystem(seed);
            _map = RigParameterMap.Build(rigParameters);
            _values = new float[rigParameters.Count];
            for (var i = 0; i < _values.Length; i++)
                _values[i] = rigParameters[i].Default;

            _bound = new int[_map.BoundCount];
            var next = 0;
            for (var p = 0; p < RigParams.Count; p++)
            {
                var index = _map.RigIndex((RigParam)p);
                if (index >= 0)
                    _bound[next++] = index;
            }
        }

        public RigMotionSystem Motion => _motion;
        public RigParameterMap Map => _map;

        /// <summary>Indexed like the rig's parameter list. Only the <see cref="BoundIndex"/> entries change.</summary>
        public float[] Values => _values;

        /// <summary>How many rig parameters the motion system drives.</summary>
        public int BoundCount => _bound.Length;

        /// <summary>The rig parameter index of the n-th driven parameter.</summary>
        public int BoundIndex(int n) => _bound[n];

        public bool Turning => _turn.IsTurning;
        public bool SupportsHeadReaction => _map.IsBound(RigParam.AngleY);

        public bool TryReact(string name)
        {
            if (!SupportsHeadReaction || _turn.IsTurning)
                return false;

            switch (AnimationCueParser.SanitizeGesture(name))
            {
                case "happy":
                case "pat_head":
                case "stroke_hair":
                    _reactionPitch = -9f;
                    break;
                case "concerned":
                case "touch_shoulder":
                    _reactionPitch = -5f;
                    break;
                case "surprised":
                case "cup_cheek":
                case "touch_face":
                    _reactionPitch = 9f;
                    break;
                default:
                    return false;
            }

            _reactionRemaining = ReactionSeconds;
            return true;
        }

        /// <summary>The button went down on her body with Ctrl held. A plain drag still moves the window.</summary>
        public void BeginTurn(float pointerX, float pointerY)
        {
            _turn = default;
            _turn.Update(true, true, pointerX, pointerY);
        }

        public void Tick(in LiveBodyFrame frame, float deltaTime)
        {
            if (_turn.IsTurning)
                _turn.Update(frame.LeftHeld, true, frame.PointerX, frame.PointerY);

            var input = new RigMotionInput
            {
                Talking = frame.Talking,
                Excitement = frame.Excitement
            };
            input.SetDrag(_turn);
            if (_reactionRemaining > 0f)
            {
                _reactionRemaining = Mathf.Max(0f, _reactionRemaining - deltaTime);
                if (!input.TurnDragActive && _reactionRemaining > 0f)
                {
                    // Send the gesture through the existing head spring and the rig's range map.
                    var weight = Mathf.Min(Mathf.Clamp01((ReactionSeconds - _reactionRemaining) / 0.15f),
                        Mathf.Clamp01(_reactionRemaining / 0.35f));
                    input.TurnDragActive = true;
                    input.TurnDragY = _reactionPitch * weight / RigMotionSystem.DragPitchPerPixel;
                }
            }
            input.SetMouth(frame.Mouth, frame.MaxJawOpen);
            _map.Apply(_motion.Update(input, deltaTime), _values);
        }

        /// <summary>The full-body screen shows the whole rig canvas.</summary>
        public static Rect FullUv()
        {
            return new Rect(0f, 0f, 1f, 1f);
        }

        /// <summary>
        /// 0 calm to 1 excited, from her current emotion and how strong it is. Talking lifts it a
        /// little. Only breath reads it in this version.
        /// </summary>
        public static float Excitement(Emotion emotion, float intensity, bool talking)
        {
            float base01;
            switch (emotion)
            {
                case Emotion.Surprised:
                case Emotion.Flustered:
                    base01 = 0.8f;
                    break;
                case Emotion.Happy:
                case Emotion.Embarrassed:
                    base01 = 0.55f;
                    break;
                case Emotion.Shy:
                case Emotion.Concerned:
                    base01 = 0.35f;
                    break;
                case Emotion.Sad:
                case Emotion.Thinking:
                    base01 = 0.1f;
                    break;
                default:
                    base01 = 0.2f;
                    break;
            }

            if (float.IsNaN(intensity))
                intensity = 0f;
            intensity = Mathf.Clamp01(intensity);
            var value = base01 * (0.5f + 0.5f * intensity) + (talking ? 0.15f : 0f);
            return Mathf.Clamp01(value);
        }
    }
}
