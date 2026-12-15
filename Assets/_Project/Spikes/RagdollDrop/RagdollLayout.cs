namespace AICompanion.RagdollDrop
{
    /// <summary>
    /// Rest-pose measurements shared by the scene and the tests.
    /// Y is up. The origin is the torso joint.
    /// </summary>
    public static class RagdollLayout
    {
        public static float LowestPointY(RagdollPiece[] pieces, int torsoPivotX, int torsoPivotY)
        {
            float lowest = float.PositiveInfinity;
            for (int i = 0; i < pieces.Length; i++)
            {
                RagdollPiece piece = pieces[i];
                float relY = (torsoPivotY - piece.PivotY) + piece.MinY;
                if (relY < lowest)
                    lowest = relY;
            }

            return lowest;
        }

        public static RagdollPiece Find(RagdollPiece[] pieces, string id)
        {
            for (int i = 0; i < pieces.Length; i++)
            {
                if (pieces[i].Id == id)
                    return pieces[i];
            }

            return null;
        }
    }
}
