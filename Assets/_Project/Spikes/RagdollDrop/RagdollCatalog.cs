namespace AICompanion.RagdollDrop
{
    /// <summary>
    /// Cut of happi_idle_0.png. Numbers are source pixels. Joint bounds are y-up
    /// from each pivot. Hair locks are not solid, so they cannot shove the body.
    /// </summary>
    public static class RagdollCatalog
    {
        public const string ArtSource = "Assets/_Project/Resources/HerRoom/characters/happi_idle_0.png";
        public const float PixelsPerUnit = 40f;
        public const float GrabRadius = 0.42f;
        public const float DropClearance = 1.6f;
        public const int TorsoPivotX = 128;
        public const int TorsoPivotY = 184;

        public static RagdollPiece[] Create()
        {
            return new[]
            {
                new RagdollPiece("hand_l", "forearm_l", 114, 192, 0.65f, 0.6071f, -6f, -8f, 3f, 5f, 0.2425f, 0.9701f, 5, -5f, -7f, 0f, 0f, -40f, 40f, 0.06f, 0.35f, 9, false, true),
                new RagdollPiece("hand_r", "forearm_r", 145, 192, 0.5f, 0.6071f, -4f, -8f, 4f, 5f, -0.3511f, 0.9363f, 5, -1f, -7f, 3f, -1f, -40f, 40f, 0.06f, 0.35f, 9, true, true),
                new RagdollPiece("forearm_l", "upper_arm_l", 116, 184, 0.45f, 0.5417f, -4f, -6f, 5f, 5f, 0.1961f, 0.9806f, 5, -3f, -5f, 1f, -1f, -140f, 20f, 0.1f, 0.35f, 7, false, true),
                new RagdollPiece("forearm_r", "upper_arm_r", 142, 184, 0.4375f, 0.5417f, -3f, -6f, 4f, 5f, -0.1961f, 0.9806f, 5, -1f, -5f, 3f, -1f, -20f, 140f, 0.1f, 0.35f, 7, false, true),
                new RagdollPiece("upper_arm_l", "torso", 118, 174, 0.7f, 0.3929f, -17f, -5f, 7f, 8f, 0.7071f, -0.7071f, 6, -16f, -4f, 6f, 7f, -25f, 165f, 0.16f, 0.35f, 6, false, true),
                new RagdollPiece("upper_arm_r", "torso", 140, 174, 0.7727f, 0.3929f, -8f, -5f, 2f, 8f, -0.7682f, -0.6402f, 5, -6f, -2f, 1f, 7f, -165f, 25f, 0.16f, 0.35f, 6, false, true),
                new RagdollPiece("foot_l", "shin_l", 123, 232, 0.3438f, 0.5667f, -5f, -8f, 10f, 6f, 0.0f, 1.0f, 6, -4f, -7f, 9f, -1f, -30f, 30f, 0.08f, 0.35f, 4, false, true),
                new RagdollPiece("foot_r", "shin_r", 134, 232, 0.1f, 0.5667f, 0f, -8f, 4f, 6f, 0.0f, 1.0f, 6, 1f, -7f, 3f, -1f, -30f, 30f, 0.08f, 0.35f, 4, false, true),
                new RagdollPiece("shin_l", "thigh_l", 123, 218, 0.3929f, 0.5357f, -5f, -7f, 8f, 6f, -0.0624f, 0.9981f, 6, -4f, -6f, 7f, 0f, -20f, 45f, 0.16f, 0.35f, 3, false, true),
                new RagdollPiece("shin_r", "thigh_r", 134, 218, 0.3125f, 0.5357f, -2f, -7f, 5f, 6f, 0.0624f, 0.9981f, 6, -1f, -6f, 4f, -1f, -45f, 20f, 0.16f, 0.35f, 3, false, true),
                new RagdollPiece("thigh_l", "torso", 122, 202, 0.5952f, 0.5278f, -12f, -9f, 8f, 8f, 0.3162f, 0.9487f, 5, -11f, -8f, 7f, 2f, -20f, 60f, 0.28f, 0.35f, 2, false, true),
                new RagdollPiece("thigh_r", "torso", 135, 202, 0.2647f, 0.5278f, -4f, -9f, 12f, 8f, -0.3624f, 0.932f, 5, -3f, -8f, 11f, 2f, -60f, 20f, 0.28f, 0.35f, 2, false, true),
                new RagdollPiece("torso", null, 128, 184, 0.5f, 0.3372f, -12f, -14f, 12f, 28f, 0.0f, 0.0f, 0, -11f, -13f, 11f, 27f, 0f, 0f, 1.2f, 0.15f, 5, false, true),
                new RagdollPiece("hair_l", "head", 112, 160, 0.6591f, 0.6413f, -14f, -29f, 7f, 16f, 0.9363f, -0.3511f, 4, -13f, -26f, 5f, 15f, -50f, 50f, 0.08f, 0.85f, 0, false, false),
                new RagdollPiece("hair_r", "head", 144, 160, 0.3571f, 0.6413f, -7f, -29f, 13f, 16f, -0.9363f, -0.3511f, 3, -5f, -24f, 12f, 15f, -50f, 50f, 0.08f, 0.85f, 0, false, false),
                new RagdollPiece("head", "torso", 128, 166, 0.5189f, 0.1083f, -27f, -6f, 25f, 53f, 0.0f, -1.0f, 5, -26f, 1f, 24f, 52f, -28f, 28f, 0.45f, 0.4f, 8, false, true),
            };
        }
    }
}
