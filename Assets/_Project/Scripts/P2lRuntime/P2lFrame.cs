using System;
using System.Text;
using PSD2Live.Runtime;

namespace AICompanion.P2lRuntime
{
    /// <summary>One mesh after the last evaluation. Arrays are sized at load and reused.</summary>
    public sealed class P2lMeshView
    {
        public int VertexCount;
        public float[] Vertices;
        public float[] Uvs;
        public int IndexCount;
        public int[] Indices;
        public int Page;
        public int ColorBlend;
        public int AlphaBlend;
        public bool Culling;
        public bool InvertMask;
        public int MaskCount;
        public int[] Masks;
        public float Opacity;
        public float MultiplyR, MultiplyG, MultiplyB;
        public float ScreenR, ScreenG, ScreenB;
    }

    /// <summary>How an isolated part composites its layer, from the last evaluation.</summary>
    public sealed class P2lGroupView
    {
        public int ColorBlend;
        public int AlphaBlend;
        public bool InvertMask;
        public int MaskCount;
        public int[] Masks;
        public float Opacity = 1f;
        public float MultiplyR = 1f, MultiplyG = 1f, MultiplyB = 1f;
        public float ScreenR, ScreenG, ScreenB;
    }

    /// <summary>One texture page. <see cref="Rgba"/> is straight alpha, filled by the host when it decodes the PNG.</summary>
    public sealed class P2lPageView
    {
        public byte[] Png;
        public int Width;
        public int Height;
        public byte[] Rgba;
    }

    /// <summary>
    /// A rig's drawable state copied out of p2l_runtime. Load once, then Pull after every
    /// evaluation. Pull writes into the arrays Load allocated.
    /// </summary>
    public sealed class P2lFrame
    {
        public IntPtr Handle;
        public float CanvasWidth;
        public float CanvasHeight;
        public int MeshCount;
        public int PartCount;
        public int CommandCount;
        public int PageCount;
        public P2lMeshView[] Meshes = Array.Empty<P2lMeshView>();
        public P2lGroupView[] Groups = Array.Empty<P2lGroupView>();
        public P2lPageView[] Pages = Array.Empty<P2lPageView>();
        public int[] Commands = Array.Empty<int>();

        readonly float[] _color = new float[3];
        readonly float[] _screen = new float[3];
        readonly uint[] _ids = new uint[32];

        public static P2lFrame Load(byte[] bytes)
        {
            if (!P2l.Compatible())
                throw new InvalidOperationException("p2l_runtime is missing or older than ABI 1.4.");
            var error = new byte[512];
            var handle = P2lNative.p2l_rig_load(bytes, (UIntPtr)bytes.Length, error, (UIntPtr)error.Length);
            if (handle == IntPtr.Zero)
                throw new ArgumentException(Text(error));
            var frame = new P2lFrame { Handle = handle };
            frame.Allocate();
            P2lNative.p2l_evaluate(handle);
            frame.Pull();
            return frame;
        }

        public void Free()
        {
            if (Handle == IntPtr.Zero)
                return;
            P2lNative.p2l_rig_free(Handle);
            Handle = IntPtr.Zero;
        }

        public int ParameterIndex(string id)
        {
            return P2lNative.p2l_parameter_index(Handle, P2l.Text(id));
        }

        public void SetParameter(int index, float value)
        {
            P2lNative.p2l_set_parameter(Handle, (uint)index, value);
        }

        public void Evaluate()
        {
            P2lNative.p2l_evaluate(Handle);
        }

        public void Update(float seconds)
        {
            P2lNative.p2l_update(Handle, seconds);
        }

        /// <summary>Copies the last evaluation. Does not allocate when the rig's counts stay at their load size.</summary>
        public void Pull()
        {
            var commands = Commands;
            var written = P2lNative.p2l_render_commands(Handle, commands, (uint)commands.Length);
            CommandCount = Math.Min((int)written, commands.Length);
            for (var i = 0; i < MeshCount; i++)
            {
                var mesh = Meshes[i];
                CopyFloats(P2lNative.p2l_mesh_vertices(Handle, (uint)i), mesh.Vertices, mesh.VertexCount * 2);
                mesh.Opacity = P2lNative.p2l_mesh_opacity(Handle, (uint)i);
                P2lNative.p2l_mesh_colors(Handle, (uint)i, _color, _screen);
                mesh.MultiplyR = _color[0];
                mesh.MultiplyG = _color[1];
                mesh.MultiplyB = _color[2];
                mesh.ScreenR = _screen[0];
                mesh.ScreenG = _screen[1];
                mesh.ScreenB = _screen[2];
            }
            for (var i = 0; i < PartCount; i++)
            {
                var group = Groups[i];
                if (!P2lNative.p2l_part_composite(Handle, (uint)i, out var opacity, _color, _screen))
                    continue;
                group.Opacity = opacity;
                group.MultiplyR = _color[0];
                group.MultiplyG = _color[1];
                group.MultiplyB = _color[2];
                group.ScreenR = _screen[0];
                group.ScreenG = _screen[1];
                group.ScreenB = _screen[2];
            }
        }

        void Allocate()
        {
            P2lNative.p2l_canvas(Handle, out CanvasWidth, out CanvasHeight);
            MeshCount = (int)P2lNative.p2l_mesh_count(Handle);
            PartCount = (int)P2lNative.p2l_part_count(Handle);
            PageCount = (int)P2lNative.p2l_texture_count(Handle);
            Meshes = new P2lMeshView[MeshCount];
            for (var i = 0; i < MeshCount; i++)
            {
                var mesh = new P2lMeshView();
                mesh.VertexCount = (int)P2lNative.p2l_mesh_vertex_count(Handle, (uint)i);
                mesh.Vertices = new float[Math.Max(1, mesh.VertexCount * 2)];
                mesh.Uvs = new float[mesh.Vertices.Length];
                CopyFloats(P2lNative.p2l_mesh_uvs(Handle, (uint)i), mesh.Uvs, mesh.VertexCount * 2);
                var indices = P2lNative.p2l_mesh_indices(Handle, (uint)i, out var indexCount);
                mesh.IndexCount = (int)indexCount;
                mesh.Indices = new int[Math.Max(1, mesh.IndexCount)];
                CopyInts(indices, mesh.Indices, mesh.IndexCount);
                mesh.Page = P2lNative.p2l_mesh_texture(Handle, (uint)i);
                mesh.ColorBlend = P2lNative.p2l_mesh_blend(Handle, (uint)i, out var culling);
                mesh.Culling = culling;
                mesh.AlphaBlend = P2lNative.p2l_mesh_alpha_blend(Handle, (uint)i);
                var masks = P2lNative.p2l_mesh_masks(Handle, (uint)i, _ids, (uint)_ids.Length, out var inverted);
                mesh.InvertMask = inverted;
                mesh.MaskCount = Math.Min((int)masks, _ids.Length);
                mesh.Masks = new int[Math.Max(1, mesh.MaskCount)];
                for (var m = 0; m < mesh.MaskCount; m++)
                    mesh.Masks[m] = (int)_ids[m];
                Meshes[i] = mesh;
            }
            Groups = new P2lGroupView[PartCount];
            for (var i = 0; i < PartCount; i++)
            {
                var group = new P2lGroupView();
                P2lNative.p2l_part_group(Handle, (uint)i, out group.ColorBlend, out group.AlphaBlend, out var invert);
                group.InvertMask = invert;
                var masks = P2lNative.p2l_part_masks(Handle, (uint)i, _ids, (uint)_ids.Length);
                group.MaskCount = Math.Min((int)masks, _ids.Length);
                group.Masks = new int[Math.Max(1, group.MaskCount)];
                for (var m = 0; m < group.MaskCount; m++)
                    group.Masks[m] = (int)_ids[m];
                Groups[i] = group;
            }
            Pages = new P2lPageView[PageCount];
            for (var i = 0; i < PageCount; i++)
            {
                var png = P2lNative.p2l_texture_png(Handle, (uint)i, out var length, out var width, out var height);
                var page = new P2lPageView { Width = (int)width, Height = (int)height };
                var bytes = (int)length;
                if (png != IntPtr.Zero && bytes > 0)
                {
                    page.Png = new byte[bytes];
                    System.Runtime.InteropServices.Marshal.Copy(png, page.Png, 0, bytes);
                }
                Pages[i] = page;
            }
            var commandCapacity = Math.Max(8, MeshCount + PartCount * 2 + 4);
            Commands = new int[commandCapacity];
        }

        static unsafe void CopyFloats(IntPtr source, float[] destination, int count)
        {
            if (source == IntPtr.Zero || count <= 0)
                return;
            var values = (float*)source;
            for (var i = 0; i < count; i++)
                destination[i] = values[i];
        }

        static unsafe void CopyInts(IntPtr source, int[] destination, int count)
        {
            if (source == IntPtr.Zero || count <= 0)
                return;
            var values = (uint*)source;
            for (var i = 0; i < count; i++)
                destination[i] = (int)values[i];
        }

        static string Text(byte[] error)
        {
            var end = Array.IndexOf(error, (byte)0);
            return Encoding.UTF8.GetString(error, 0, end < 0 ? error.Length : end);
        }
    }
}
