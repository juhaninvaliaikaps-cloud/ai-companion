namespace AICompanion.RigMotion
{
    public enum DragMode
    {
        None = 0,
        MoveWindow,
        TurnHead
    }

    /// <summary>
    /// Decides what a left drag does. The modifier key is read once, when the button goes
    /// down: held, the drag turns her head; not held, it moves the overlay window as it
    /// always has. Letting go ends either. The host passes pointer positions in screen
    /// pixels with y up, and moves the window only while <see cref="Mode"/> is MoveWindow.
    /// </summary>
    public struct DragTurnGesture
    {
        float _startX;
        float _startY;

        public DragMode Mode { get; private set; }

        /// <summary>Pointer travel since the button went down, in pixels.</summary>
        public float OffsetX { get; private set; }
        public float OffsetY { get; private set; }

        public bool IsTurning => Mode == DragMode.TurnHead;
        public bool MovesWindow => Mode == DragMode.MoveWindow;

        public DragMode Update(bool leftButtonDown, bool modifierHeld, float pointerX, float pointerY)
        {
            if (!leftButtonDown)
            {
                Mode = DragMode.None;
                OffsetX = 0f;
                OffsetY = 0f;
                return Mode;
            }

            if (Mode == DragMode.None)
            {
                Mode = modifierHeld ? DragMode.TurnHead : DragMode.MoveWindow;
                _startX = pointerX;
                _startY = pointerY;
            }

            OffsetX = float.IsNaN(pointerX) ? 0f : pointerX - _startX;
            OffsetY = float.IsNaN(pointerY) ? 0f : pointerY - _startY;
            return Mode;
        }
    }
}
