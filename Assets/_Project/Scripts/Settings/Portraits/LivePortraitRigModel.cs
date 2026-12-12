using System;
using System.Collections.Generic;
using AICompanion.Avatar;
using AICompanion.Core;
using AICompanion.RigMotion;
using UnityEngine;

namespace AICompanion.Settings
{
    /// <summary>What a press on the ribbon chat portrait does.</summary>
    public enum PortraitPress
    {
        /// <summary>The existing drag: move and dock the portrait.</summary>
        MovePortrait = 0,

        /// <summary>JUH-320: Ctrl on the live rig turns her head instead.</summary>
        TurnHead
    }

    /// <summary>One frame of what the live portrait reads. Screen pixels with y up.</summary>
    public struct LivePortraitFrame
    {
        public bool HasPointer;
        public float PointerX;
        public float PointerY;
        public bool LeftHeld;

        /// <summary>Her face on screen: the point the cursor offset is measured from.</summary>
        public float FaceX;
        public float FaceY;

        public bool Talking;
        public MouthWeights Mouth;
        public float MaxJawOpen;
        public float Excitement;
    }

    /// <summary>
    /// JUH-320: the live 2D rig in the ribbon chat portrait, without Unity objects. Owns the
    /// motion system (<see cref="RigMotionSystem"/>), the rig's parameter map and the Ctrl+drag
    /// head turn. <see cref="LivePortraitRigView"/> feeds it one frame at a time and copies
    /// <see cref="Values"/> into the renderer. Nothing here allocates after construction.
    /// </summary>
    public sealed class LivePortraitRigModel
    {
        /// <summary>Her face sits this far down the portrait, as a share of its height.</summary>
        public const float FaceHeightShare = 0.3f;

        /// <summary>The portrait shows this share of the rig canvas width, from the top: head and shoulders.</summary>
        public const float CropWidthShare = 0.8f;

        readonly RigMotionSystem _motion;
        readonly RigParameterMap _map;
        readonly float[] _values;
        readonly int[] _bound;
        DragTurnGesture _turn;

        public LivePortraitRigModel(int seed, IList<RigParameterInfo> rigParameters)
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

        /// <summary>
        /// Ctrl on a showing live rig turns her head. Everything else keeps the drag it has today,
        /// which moves and docks the portrait. A plain drag on her body still moves the window.
        /// </summary>
        public static PortraitPress DecidePress(bool controlHeld, bool liveRigShowing)
        {
            return controlHeld && liveRigShowing ? PortraitPress.TurnHead : PortraitPress.MovePortrait;
        }

        /// <summary>The button went down on the portrait with Ctrl held.</summary>
        public void BeginTurn(float pointerX, float pointerY)
        {
            _turn = default;
            _turn.Update(true, true, pointerX, pointerY);
        }

        public void Tick(in LivePortraitFrame frame, float deltaTime)
        {
            // The turn lasts while the button is held; the modifier only mattered at the press.
            if (_turn.IsTurning)
                _turn.Update(frame.LeftHeld, true, frame.PointerX, frame.PointerY);

            var input = new RigMotionInput
            {
                HasCursor = frame.HasPointer,
                CursorDeltaX = frame.PointerX - frame.FaceX,
                CursorDeltaY = frame.PointerY - frame.FaceY,
                Talking = frame.Talking,
                Excitement = frame.Excitement
            };
            input.SetDrag(_turn);
            input.SetMouth(frame.Mouth, frame.MaxJawOpen);
            _map.Apply(_motion.Update(input, deltaTime), _values);
        }

        /// <summary>
        /// Her face on screen, from the portrait rect (window pixels from the top-left, as
        /// ExpressionPortraitPanel.ShownRect) to screen pixels with y up.
        /// </summary>
        public static Vector2 FacePoint(Rect shownTopLeft, float screenHeight)
        {
            return new Vector2(
                shownTopLeft.x + shownTopLeft.width * 0.5f,
                screenHeight - (shownTopLeft.y + shownTopLeft.height * FaceHeightShare));
        }

        /// <summary>
        /// The part of the rig picture the portrait shows, as a RawImage uvRect (origin bottom-left,
        /// v = 1 at the top of the canvas). Head and shoulders: centred, from the top, matching
        /// the frame's aspect, never past the canvas.
        /// </summary>
        public static Rect CropUv(float canvasWidth, float canvasHeight, float frameAspect)
        {
            if (!(canvasWidth > 0f) || !(canvasHeight > 0f) || !(frameAspect > 0f))
                return new Rect(0f, 0f, 1f, 1f);

            var width = canvasWidth * CropWidthShare;
            var height = width / frameAspect;
            if (height > canvasHeight)
            {
                height = canvasHeight;
                width = height * frameAspect;
            }

            if (width > canvasWidth)
            {
                width = canvasWidth;
                height = width / frameAspect;
            }

            var u = width / canvasWidth;
            var v = height / canvasHeight;
            return new Rect((1f - u) * 0.5f, 1f - v, u, v);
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
