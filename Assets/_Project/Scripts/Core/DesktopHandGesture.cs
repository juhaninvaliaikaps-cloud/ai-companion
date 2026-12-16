using System;
using UnityEngine;

namespace AICompanion.Core
{
    public enum DesktopHandPhase
    {
        Idle = 0,
        Pressed = 1,
        Dragging = 2,
    }

    public enum DesktopHandEnd
    {
        None = 0,
        Released = 1,
        Cancelled = 2,
    }

    public enum DesktopHandCancel
    {
        None = 0,
        CaptureLost = 1,
        Escape = 2,
        PersonaChanged = 3,
        LayoutChanged = 4,
        Disabled = 5,
    }

    public struct DesktopHandEvent
    {
        public bool HoldStarted;
        public bool DragStarted;
        public bool LetGo;
        public DesktopHandEnd End;
        public DesktopHandCancel Cancel;
        public DesktopHandPhase Phase;
    }

    /// <summary>
    /// JUH-265: one gesture on the offered desktop hand. Pressing emits Hold Hand once;
    /// movement beyond a DPI-scaled threshold starts the desktop drag once; release or
    /// cancellation ends the gesture once and restores the input state. Pure logic, no UI.
    /// </summary>
    public sealed class DesktopHandGesture
    {
        public const float DragThresholdAt96Dpi = 6f;

        Vector2 _press;
        bool _holdStarted;
        bool _dragStarted;

        public DesktopHandPhase Phase { get; private set; }
        public bool Active => Phase != DesktopHandPhase.Idle;
        public Vector2 PressPoint => _press;
        public bool IsDragging => Phase == DesktopHandPhase.Dragging;

        public DesktopHandEvent Press(Vector2 screenPoint)
        {
            var result = new DesktopHandEvent();
            if (Phase != DesktopHandPhase.Idle)
                return result;
            _press = screenPoint;
            _holdStarted = true;
            _dragStarted = false;
            Phase = DesktopHandPhase.Pressed;
            result.HoldStarted = true;
            result.Phase = Phase;
            return result;
        }

        public DesktopHandEvent Move(Vector2 screenPoint, float dpiScale)
        {
            var result = new DesktopHandEvent();
            result.Phase = Phase;
            if (Phase != DesktopHandPhase.Pressed)
                return result;

            var threshold = DragThresholdAt96Dpi * Mathf.Max(0.5f, dpiScale);
            if ((screenPoint - _press).sqrMagnitude <= threshold * threshold)
                return result;

            Phase = DesktopHandPhase.Dragging;
            _dragStarted = true;
            result.DragStarted = true;
            result.Phase = Phase;
            return result;
        }

        public DesktopHandEvent Release()
        {
            var result = End(DesktopHandEnd.Released);
            result.Phase = DesktopHandPhase.Idle;
            return result;
        }

        public DesktopHandEvent Cancel(DesktopHandCancel reason)
        {
            var result = End(DesktopHandEnd.Cancelled);
            result.Cancel = reason;
            result.Phase = DesktopHandPhase.Idle;
            return result;
        }

        DesktopHandEvent End(DesktopHandEnd end)
        {
            var result = new DesktopHandEvent();
            if (Phase == DesktopHandPhase.Idle)
                return result;
            result.End = end;
            result.LetGo = _holdStarted;
            result.Phase = DesktopHandPhase.Idle;
            _holdStarted = false;
            _dragStarted = false;
            Phase = DesktopHandPhase.Idle;
            return result;
        }

        /// <summary>Resets without emitting events, for teardown after the caller has cleaned up.</summary>
        public void Reset()
        {
            Phase = DesktopHandPhase.Idle;
            _holdStarted = false;
            _dragStarted = false;
        }

        public bool HasStartedDrag => _dragStarted;
    }

    /// <summary>The offered hand's screen rectangle, in Unity screen pixels from the bottom-left.</summary>
    public struct DesktopHandHitRegion
    {
        public Rect ScreenRect;

        public DesktopHandHitRegion(Rect screenRect)
        {
            ScreenRect = screenRect;
        }

        public static DesktopHandHitRegion Around(Vector2 center, Vector2 size, float dpiScale)
        {
            var scale = Mathf.Max(0.5f, dpiScale);
            var scaled = new Vector2(size.x * scale, size.y * scale);
            return new DesktopHandHitRegion(new Rect(center - scaled * 0.5f, scaled));
        }

        public bool Contains(Vector2 screenPoint)
        {
            return ScreenRect.Contains(screenPoint);
        }
    }
}
