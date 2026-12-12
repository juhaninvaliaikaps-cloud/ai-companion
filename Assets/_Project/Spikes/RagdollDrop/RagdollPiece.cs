namespace AICompanion.RagdollDrop
{
    /// <summary>
    /// One cutout in the throwaway doll. Positions are pixels of the source picture.
    /// Sprite bounds and the collider are y-up and relative to this piece's joint.
    /// </summary>
    public sealed class RagdollPiece
    {
        public readonly string Id;
        public readonly string ParentId;
        public readonly int PivotX;
        public readonly int PivotY;
        public readonly float PivotNx;
        public readonly float PivotNy;
        public readonly float MinX;
        public readonly float MinY;
        public readonly float MaxX;
        public readonly float MaxY;
        public readonly float TowardX;
        public readonly float TowardY;
        public readonly int OverlapPixels;
        public readonly float ColMinX;
        public readonly float ColMinY;
        public readonly float ColMaxX;
        public readonly float ColMaxY;
        public readonly float MinDegrees;
        public readonly float MaxDegrees;
        public readonly float Mass;
        public readonly float AngularDamping;
        public readonly int SortingOrder;
        public readonly bool Grabbable;
        public readonly bool Solid;

        public RagdollPiece(
            string id,
            string parentId,
            int pivotX,
            int pivotY,
            float pivotNx,
            float pivotNy,
            float minX,
            float minY,
            float maxX,
            float maxY,
            float towardX,
            float towardY,
            int overlapPixels,
            float colMinX,
            float colMinY,
            float colMaxX,
            float colMaxY,
            float minDegrees,
            float maxDegrees,
            float mass,
            float angularDamping,
            int sortingOrder,
            bool grabbable,
            bool solid)
        {
            Id = id;
            ParentId = parentId;
            PivotX = pivotX;
            PivotY = pivotY;
            PivotNx = pivotNx;
            PivotNy = pivotNy;
            MinX = minX;
            MinY = minY;
            MaxX = maxX;
            MaxY = maxY;
            TowardX = towardX;
            TowardY = towardY;
            OverlapPixels = overlapPixels;
            ColMinX = colMinX;
            ColMinY = colMinY;
            ColMaxX = colMaxX;
            ColMaxY = colMaxY;
            MinDegrees = minDegrees;
            MaxDegrees = maxDegrees;
            Mass = mass;
            AngularDamping = angularDamping;
            SortingOrder = sortingOrder;
            Grabbable = grabbable;
            Solid = solid;
        }

        public bool IsRoot
        {
            get { return ParentId == null; }
        }

        /// <summary>
        /// How far the sprite bounds reach from the joint toward the parent, in pixels.
        /// A small positive value is the overlap that hides a slight bend.
        /// </summary>
        public float BoundsReachTowardParent()
        {
            if (IsRoot)
                return 0f;

            float a = TowardX * MinX + TowardY * MinY;
            float b = TowardX * MinX + TowardY * MaxY;
            float c = TowardX * MaxX + TowardY * MinY;
            float d = TowardX * MaxX + TowardY * MaxY;
            float best = a;
            if (b > best) best = b;
            if (c > best) best = c;
            if (d > best) best = d;
            return best;
        }

        public float ColliderCenterTowardParent()
        {
            float cx = (ColMinX + ColMaxX) * 0.5f;
            float cy = (ColMinY + ColMaxY) * 0.5f;
            return cx * TowardX + cy * TowardY;
        }
    }
}
