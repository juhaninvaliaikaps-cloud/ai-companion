using System;

namespace AICompanion.RigMotion
{
    /// <summary>
    /// The standard parameters the motion system writes. A rig may call them something
    /// else: <see cref="RigParameterMap"/> renames them and clamps to the rig's range.
    /// </summary>
    public enum RigParam
    {
        AngleX = 0,
        AngleY,
        AngleZ,
        BodyAngleX,
        EyeLOpen,
        EyeROpen,
        EyeBallX,
        EyeBallY,
        MouthOpenY,
        MouthForm,
        Breath
    }

    public static class RigParams
    {
        public const int Count = 11;

        static readonly string[] StandardNames =
        {
            "ParamAngleX",
            "ParamAngleY",
            "ParamAngleZ",
            "ParamBodyAngleX",
            "ParamEyeLOpen",
            "ParamEyeROpen",
            "ParamEyeBallX",
            "ParamEyeBallY",
            "ParamMouthOpenY",
            "ParamMouthForm",
            "ParamBreath"
        };

        public static string StandardName(RigParam param)
        {
            var index = (int)param;
            if (index < 0 || index >= Count)
                throw new ArgumentOutOfRangeException(nameof(param));
            return StandardNames[index];
        }

        public static bool TryParse(string name, out RigParam param)
        {
            for (var i = 0; i < Count; i++)
            {
                if (string.Equals(StandardNames[i], name, StringComparison.Ordinal))
                {
                    param = (RigParam)i;
                    return true;
                }
            }

            param = default;
            return false;
        }
    }

    /// <summary>
    /// One frame of motion in standard units, before any rig map:
    /// angles in degrees (positive X turns toward screen-right, positive Y looks up),
    /// eye open 0 (shut) to 1 (open), eyeballs -1 to 1, mouth open 0 to 1,
    /// mouth form -1 (round, pursed) to 1 (wide), breath 0 (out) to 1 (in).
    /// </summary>
    public struct RigMotionPose
    {
        public float AngleX;
        public float AngleY;
        public float AngleZ;
        public float BodyAngleX;
        public float EyeLOpen;
        public float EyeROpen;
        public float EyeBallX;
        public float EyeBallY;
        public float MouthOpenY;
        public float MouthForm;
        public float Breath;

        public float this[RigParam param]
        {
            get
            {
                switch (param)
                {
                    case RigParam.AngleX: return AngleX;
                    case RigParam.AngleY: return AngleY;
                    case RigParam.AngleZ: return AngleZ;
                    case RigParam.BodyAngleX: return BodyAngleX;
                    case RigParam.EyeLOpen: return EyeLOpen;
                    case RigParam.EyeROpen: return EyeROpen;
                    case RigParam.EyeBallX: return EyeBallX;
                    case RigParam.EyeBallY: return EyeBallY;
                    case RigParam.MouthOpenY: return MouthOpenY;
                    case RigParam.MouthForm: return MouthForm;
                    case RigParam.Breath: return Breath;
                    default: return 0f;
                }
            }
        }
    }
}
