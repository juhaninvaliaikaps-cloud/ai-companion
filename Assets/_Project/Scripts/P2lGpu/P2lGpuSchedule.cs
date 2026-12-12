using System.Collections.Generic;
using AICompanion.P2lRuntime;

namespace AICompanion.P2lGpu
{
    /// <summary>
    /// Turns the runtime's render commands into draw ops. Hardware blends that the overlay
    /// framebuffer can do directly stay on the GPU blend unit. Every other mode samples a
    /// copy of the picture so far. The lists passed in are cleared and reused.
    /// </summary>
    public sealed class P2lGpuSchedule
    {
        public const int Draw = 0;
        public const int CopyBackdrop = 1;
        public const int BeginGroup = 2;
        public const int EndGroup = 3;
        public const int DrawMask = 4;

        public const int PassOver = 0;
        public const int PassAdd = 1;
        public const int PassMultiply = 2;
        public const int PassErase = 3;
        public const int PassShader = 4;

        /// <summary>
        /// How deep isolated groups may nest: one offscreen layer per level. P2lGpuAvatar refuses
        /// a rig that nests deeper at load (<see cref="MaxDepth"/>).
        /// </summary>
        public const int MaxGroupDepth = 7;

        public struct Op
        {
            public int Kind;
            public int Index;
            public int Pass;
            public int ClearMask;
        }

        readonly int[] _open = new int[MaxGroupDepth + 1];
        readonly int[] _lastMasks = new int[32];
        int _depth;
        int _skipped;
        int _lastMaskCount = -1;

        public static int ChoosePass(int colorBlend, int alphaBlend)
        {
            if (alphaBlend == P2lBlend.AlphaOut)
                return PassErase;
            if (colorBlend == P2lBlend.CubismAdd)
                return PassAdd;
            if (colorBlend == P2lBlend.CubismMultiply)
                return PassMultiply;
            if (colorBlend == P2lBlend.Normal && alphaBlend == P2lBlend.AlphaOver)
                return PassOver;
            return PassShader;
        }

        public void Build(P2lFrame frame, List<Op> ops)
        {
            ops.Clear();
            _depth = 0;
            _skipped = 0;
            _lastMaskCount = -1;
            for (var i = 0; i < frame.CommandCount; i++)
            {
                var command = frame.Commands[i];
                if (command <= -2)
                {
                    if (_depth + 1 >= _open.Length)
                    {
                        // Too deep: draw its contents into the current layer, and let its End
                        // close nothing (it used to close the parent group early).
                        _skipped++;
                        continue;
                    }
                    _depth++;
                    _open[_depth] = -2 - command;
                    ops.Add(new Op { Kind = BeginGroup, Index = _open[_depth] });
                    continue;
                }
                if (command == -1)
                {
                    if (_skipped > 0)
                    {
                        _skipped--;
                        continue;
                    }

                    if (_depth <= 0)
                        continue;
                    var group = _open[_depth];
                    ops.Add(new Op { Kind = EndGroup, Index = group });
                    // Compositing a masked group overwrites the shared mask texture.
                    if (group >= 0 && group < frame.PartCount && frame.Groups[group].MaskCount > 0)
                        _lastMaskCount = -1;
                    _depth--;
                    continue;
                }
                if (command < 0 || command >= frame.MeshCount)
                    continue;
                var mesh = frame.Meshes[command];
                if (mesh.Opacity <= 0f)
                    continue;
                if (mesh.MaskCount > 0 && !SameMasks(mesh))
                {
                    Remember(mesh);
                    for (var m = 0; m < mesh.MaskCount; m++)
                    {
                        ops.Add(new Op
                        {
                            Kind = DrawMask,
                            Index = mesh.Masks[m],
                            ClearMask = m == 0 ? 1 : 0
                        });
                    }
                }
                else if (mesh.MaskCount == 0)
                {
                    _lastMaskCount = 0;
                }
                var pass = ChoosePass(mesh.ColorBlend, mesh.AlphaBlend);
                if (pass == PassShader)
                    ops.Add(new Op { Kind = CopyBackdrop, Index = command });
                ops.Add(new Op { Kind = Draw, Index = command, Pass = pass });
            }
        }

        /// <summary>The deepest group nesting in a command list (begin = -2 - part, end = -1).</summary>
        public static int MaxDepth(int[] commands, int count)
        {
            if (commands == null)
                return 0;
            if (count > commands.Length)
                count = commands.Length;
            var depth = 0;
            var max = 0;
            for (var i = 0; i < count; i++)
            {
                var command = commands[i];
                if (command <= -2)
                {
                    depth++;
                    if (depth > max)
                        max = depth;
                }
                else if (command == -1 && depth > 0)
                {
                    depth--;
                }
            }

            return max;
        }

        bool SameMasks(P2lMeshView mesh)
        {
            if (mesh.MaskCount != _lastMaskCount || mesh.MaskCount > _lastMasks.Length)
                return false;
            for (var i = 0; i < mesh.MaskCount; i++)
            {
                if (_lastMasks[i] != mesh.Masks[i])
                    return false;
            }
            return true;
        }

        void Remember(P2lMeshView mesh)
        {
            var count = mesh.MaskCount;
            if (count > _lastMasks.Length)
            {
                _lastMaskCount = -1;
                return;
            }
            for (var i = 0; i < count; i++)
                _lastMasks[i] = mesh.Masks[i];
            _lastMaskCount = count;
        }
    }
}
