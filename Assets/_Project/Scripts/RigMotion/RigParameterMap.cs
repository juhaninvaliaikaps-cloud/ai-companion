using System;
using System.Collections.Generic;

namespace AICompanion.RigMotion
{
    /// <summary>One parameter as the rig file declares it.</summary>
    public readonly struct RigParameterInfo
    {
        public readonly string Id;
        public readonly float Min;
        public readonly float Default;
        public readonly float Max;

        public RigParameterInfo(string id, float min, float defaultValue, float max)
        {
            Id = id;
            Min = min;
            Default = defaultValue;
            Max = max;
        }
    }

    /// <summary>
    /// Points a standard parameter at a different rig parameter. An empty RigId leaves
    /// the parameter out. Invert flips the sign for a rig whose axis runs the other way.
    /// </summary>
    public readonly struct RigParameterBinding
    {
        public readonly RigParam Param;
        public readonly string RigId;
        public readonly bool Invert;

        public RigParameterBinding(RigParam param, string rigId, bool invert = false)
        {
            Param = param;
            RigId = rigId;
            Invert = invert;
        }
    }

    /// <summary>
    /// Per-rig map from the standard parameters to the rig's own. Built once when the rig
    /// loads, from the parameter list the rig declares, so every range comes from the rig.
    /// <see cref="Apply"/> renames and clamps each value into the rig's min and max. A
    /// standard parameter the rig does not have is skipped.
    /// </summary>
    public sealed class RigParameterMap
    {
        readonly int[] _index = new int[RigParams.Count];
        readonly string[] _rigId = new string[RigParams.Count];
        readonly float[] _min = new float[RigParams.Count];
        readonly float[] _max = new float[RigParams.Count];
        readonly float[] _default = new float[RigParams.Count];
        readonly bool[] _invert = new bool[RigParams.Count];

        RigParameterMap()
        {
            for (var i = 0; i < RigParams.Count; i++)
                _index[i] = -1;
        }

        public int BoundCount { get; private set; }

        public static RigParameterMap Build(IList<RigParameterInfo> rigParameters, IList<RigParameterBinding> bindings = null)
        {
            if (rigParameters == null)
                throw new ArgumentNullException(nameof(rigParameters));

            var map = new RigParameterMap();
            for (var p = 0; p < RigParams.Count; p++)
            {
                var param = (RigParam)p;
                var name = RigParams.StandardName(param);
                var invert = false;
                if (bindings != null)
                {
                    for (var b = 0; b < bindings.Count; b++)
                    {
                        if (bindings[b].Param != param)
                            continue;
                        name = bindings[b].RigId;
                        invert = bindings[b].Invert;
                    }
                }

                if (string.IsNullOrEmpty(name))
                    continue;

                for (var r = 0; r < rigParameters.Count; r++)
                {
                    var info = rigParameters[r];
                    if (!string.Equals(info.Id, name, StringComparison.Ordinal))
                        continue;

                    var min = info.Min;
                    var max = info.Max;
                    if (float.IsNaN(min) || float.IsNaN(max))
                        break;
                    if (min > max)
                    {
                        var swap = min;
                        min = max;
                        max = swap;
                    }

                    map._index[p] = r;
                    map._rigId[p] = info.Id;
                    map._min[p] = min;
                    map._max[p] = max;
                    map._default[p] = float.IsNaN(info.Default) ? Clamp(0f, min, max) : Clamp(info.Default, min, max);
                    map._invert[p] = invert;
                    map.BoundCount++;
                    break;
                }
            }

            return map;
        }

        public bool IsBound(RigParam param)
        {
            return _index[(int)param] >= 0;
        }

        /// <summary>Index in the rig's parameter list, or -1.</summary>
        public int RigIndex(RigParam param)
        {
            return _index[(int)param];
        }

        public string RigId(RigParam param)
        {
            return _rigId[(int)param];
        }

        public float Min(RigParam param)
        {
            return _min[(int)param];
        }

        public float Max(RigParam param)
        {
            return _max[(int)param];
        }

        /// <summary>The value the rig receives for a standard value.</summary>
        public float Map(RigParam param, float value)
        {
            var p = (int)param;
            if (_index[p] < 0)
                return value;
            if (float.IsNaN(value) || float.IsInfinity(value))
                return _default[p];
            if (_invert[p])
                value = -value;
            return Clamp(value, _min[p], _max[p]);
        }

        /// <summary>
        /// Writes every bound parameter into <paramref name="rigValues"/>, which is indexed
        /// like the rig's parameter list. Unbound rig parameters are left alone.
        /// </summary>
        public void Apply(in RigMotionPose pose, float[] rigValues)
        {
            if (rigValues == null)
                return;

            for (var p = 0; p < RigParams.Count; p++)
            {
                var index = _index[p];
                if (index < 0 || index >= rigValues.Length)
                    continue;
                rigValues[index] = Map((RigParam)p, pose[(RigParam)p]);
            }
        }

        static float Clamp(float value, float min, float max)
        {
            if (value < min)
                return min;
            if (value > max)
                return max;
            return value;
        }
    }
}
