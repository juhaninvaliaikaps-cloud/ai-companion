namespace AICompanion.RagdollDrop
{
    /// <summary>
    /// Pointer grab of one hand. Press near the hand to hold it, release to let go.
    /// There is no stand-up and no second grab while the button stays down.
    /// </summary>
    public sealed class RagdollGrab
    {
        public bool Holding { get; private set; }

        public bool TryBegin(bool pressedDown, float pointerX, float pointerY, float handX, float handY, float radius)
        {
            if (!pressedDown || Holding)
                return false;

            float dx = pointerX - handX;
            float dy = pointerY - handY;
            if (dx * dx + dy * dy > radius * radius)
                return false;

            Holding = true;
            return true;
        }

        public bool End(bool released)
        {
            if (!released || !Holding)
                return false;

            Holding = false;
            return true;
        }
    }
}
