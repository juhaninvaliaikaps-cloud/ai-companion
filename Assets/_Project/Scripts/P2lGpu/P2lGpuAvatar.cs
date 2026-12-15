using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using AICompanion.P2lRuntime;
using PSD2Live.Runtime;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace AICompanion.P2lGpu
{
    /// <summary>
    /// Draws one .p2lrt rig into a render texture with premultiplied alpha, then shows that
    /// texture on a quad after decoding gamma to linear. The quad uses Blend One OneMinusSrcAlpha,
    /// which is what Happi's transparent overlay camera (cleared to black with alpha 0) composites.
    /// This is not wired into avatar modes, FacePose, or lip sync.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class P2lGpuAvatar : MonoBehaviour
    {
        const int LayerPass = 6;
        const int MaskPass = 5;

        [Tooltip("The .p2lrt renamed to .bytes. Empty loads Resources/P2l/example.")]
        public TextAsset rigAsset;

        [Tooltip("Width of the offscreen picture. Height follows the rig canvas.")]
        public int pixelWidth = 1024;

        [Tooltip("Turn the displayed texture upside down if the Windows player has it flipped.")]
        public bool flipDisplay;

        public float LastSubmitMilliseconds { get; private set; }

        /// <summary>
        /// JUH-320: rig bytes read from disk by the host. When set before the component is enabled,
        /// they are used instead of <see cref="rigAsset"/>.
        /// </summary>
        [NonSerialized] public byte[] rigBytes;

        /// <summary>
        /// JUH-320: false switches off the runtime's own blink, breath, look and lip sync, so a host
        /// that drives those parameters is their only owner.
        /// </summary>
        [NonSerialized] public bool runtimeBehaviors = true;

        /// <summary>
        /// JUH-320: false keeps the world-space quad hidden, for a host that shows <see cref="Output"/>
        /// somewhere else (a uGUI RawImage). Set before the component is enabled.
        /// </summary>
        [NonSerialized] public bool displayQuad = true;

        /// <summary>
        /// JUH-320: the picture as linear premultiplied colour, for a host RawImage in this linear
        /// project. Null until the rig has started. The composite targets stay gamma-premultiplied.
        /// </summary>
        public Texture Output => _ready ? _output : null;

        public bool IsReady => _ready;

        public float CanvasWidth => _frame != null ? _frame.CanvasWidth : 0f;
        public float CanvasHeight => _frame != null ? _frame.CanvasHeight : 0f;

        /// <summary>JUH-320: how many parameters the loaded rig declares.</summary>
        public int ParameterCount => _frame != null && _frame.Handle != IntPtr.Zero ? (int)P2lNative.p2l_parameter_count(_frame.Handle) : 0;

        /// <summary>JUH-320: one parameter's id and its range, as the rig file declares them. Allocates the id string.</summary>
        public bool TryGetParameter(int index, out string id, out float min, out float max, out float defaultValue)
        {
            id = null;
            min = max = defaultValue = 0f;
            if (_frame == null || _frame.Handle == IntPtr.Zero || index < 0 || index >= ParameterCount)
                return false;
            id = P2l.Utf8(P2lNative.p2l_parameter_id(_frame.Handle, (uint)index));
            return P2lNative.p2l_parameter_range(_frame.Handle, (uint)index, out min, out max, out defaultValue);
        }

        static readonly ProfilerMarker DrawMarker = new ProfilerMarker("P2lGpu.Draw");

        P2lFrame _frame;
        P2lGpuSchedule _schedule;
        List<P2lGpuSchedule.Op> _ops;
        MaterialPropertyBlock[] _blocks;
        int _blockCount;
        Mesh[] _meshes;
        P2lGpuVertex[][] _vertices;
        int[][] _culledIndices;
        Texture2D[] _pages;
        RenderTexture _color;
        RenderTexture _output;
        RenderTexture _backdrop;
        RenderTexture _mask;
        RenderTexture _unbind;
        RenderTexture[] _layers;
        int _depth;
        Mesh _quad;
        Mesh _display;
        Material _drawMaterial;
        Material _displayMaterial;
        CommandBuffer _commands;
        Matrix4x4 _projection;
        int _width;
        int _height;
        Vector4 _targetSize;
        float _scale;
        bool _ready;
        bool _blocksRanOut;
        readonly Stopwatch _clock = new Stopwatch();

        [StructLayout(LayoutKind.Sequential)]
        struct P2lGpuVertex
        {
            public float X, Y, Z, U, V;
        }

        void OnEnable()
        {
            if (!Application.isPlaying)
                return;
            try
            {
                StartRig();
            }
            catch (Exception error)
            {
                UnityEngine.Debug.LogError("P2lGpuAvatar: " + error.Message, this);
                ReleaseRig();
            }
        }

        void OnDisable()
        {
            ReleaseRig();
        }

        void LateUpdate()
        {
            if (!_ready)
                return;
            _clock.Restart();
            DrawMarker.Begin();
            _displayMaterial.SetFloat("_Flip", flipDisplay ? 1f : 0f);
            var steps = P2lUpdateSteps.Plan(Time.deltaTime, out var step);
            for (var i = 0; i < steps; i++)
                _frame.Update(step);
            _frame.Pull();
            UploadVertices();
            _schedule.Build(_frame, _ops);
            Execute();
            DrawMarker.End();
            _clock.Stop();
            LastSubmitMilliseconds = (float)_clock.Elapsed.TotalMilliseconds;
        }

        /// <summary>Sets one host parameter by index. Safe to call every frame.</summary>
        public void SetParameter(int index, float value)
        {
            if (_frame == null || _frame.Handle == IntPtr.Zero)
                return;
            _frame.SetParameter(index, value);
        }

        public int ParameterIndex(string id)
        {
            if (_frame == null)
                return -1;
            return _frame.ParameterIndex(id);
        }

        void StartRig()
        {
            var asset = rigBytes != null || rigAsset != null ? rigAsset : Resources.Load<TextAsset>("P2l/example");
            if (rigBytes == null && asset == null)
                throw new InvalidOperationException("No rig assigned and Resources/P2l/example is missing.");
            var shader = Resources.Load<Shader>("P2l/P2lMesh");
            var display = Resources.Load<Shader>("P2l/P2lPremul");
            if (shader == null || display == null || !shader.isSupported)
                throw new InvalidOperationException("P2l shaders did not load.");

            _frame = P2lFrame.Load(rigBytes ?? asset.bytes);
            if (!runtimeBehaviors)
                P2lNative.p2l_behaviors(_frame.Handle, 0u);
            // Load evaluated the rig once, so the command list shows how deep its groups nest.
            var depth = P2lGpuSchedule.MaxDepth(_frame.Commands, _frame.CommandCount);
            if (depth > P2lGpuSchedule.MaxGroupDepth)
                throw new InvalidOperationException("the rig nests groups " + depth + " deep; the renderer has layers for " + P2lGpuSchedule.MaxGroupDepth + ".");
            _width = Mathf.Max(1, pixelWidth);
            _height = Mathf.Max(1, Mathf.RoundToInt(_width * _frame.CanvasHeight / _frame.CanvasWidth));
            _targetSize = P2lTargetSize.For(_width, _height);
            _scale = Mathf.Min(_width / _frame.CanvasWidth, _height / _frame.CanvasHeight);
            _projection = GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(0f, _width, 0f, _height, -1f, 1f), true);
            Shader.SetGlobalFloat("_P2lFlipV", 1f);

            _pages = new Texture2D[_frame.PageCount];
            for (var i = 0; i < _frame.PageCount; i++)
            {
                var page = _frame.Pages[i];
                if (page.Png == null)
                    continue;
                _pages[i] = LoadPage(page.Png, "P2l page " + i);
            }

            var layout = new[]
            {
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2)
            };
            _meshes = new Mesh[_frame.MeshCount];
            _vertices = new P2lGpuVertex[_frame.MeshCount][];
            _culledIndices = new int[_frame.MeshCount][];
            for (var i = 0; i < _frame.MeshCount; i++)
            {
                var source = _frame.Meshes[i];
                var mesh = new Mesh { name = "P2l mesh " + i };
                mesh.SetVertexBufferParams(Mathf.Max(1, source.VertexCount), layout);
                if (source.IndexCount > 0)
                {
                    mesh.SetIndexBufferParams(source.IndexCount, IndexFormat.UInt32);
                    mesh.SetIndexBufferData(source.Indices, 0, 0, source.IndexCount, MeshUpdateFlags.DontRecalculateBounds);
                }
                mesh.subMeshCount = 1;
                if (source.IndexCount > 0)
                    mesh.SetSubMesh(0, new SubMeshDescriptor(0, source.IndexCount), MeshUpdateFlags.DontRecalculateBounds);
                mesh.bounds = new Bounds(new Vector3(_width * 0.5f, _height * 0.5f, 0f), new Vector3(_width, _height, 1f));
                _meshes[i] = mesh;
                _vertices[i] = new P2lGpuVertex[Mathf.Max(1, source.VertexCount)];
                if (source.Culling && source.IndexCount > 0)
                    _culledIndices[i] = new int[source.IndexCount];
            }

            _color = NewTarget("P2l color");
            _output = NewTarget("P2l output");
            _backdrop = NewTarget("P2l backdrop");
            _mask = NewTarget("P2l mask");
            _unbind = new RenderTexture(1, 1, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { name = "P2l unbind" };
            _unbind.Create();
            _layers = new RenderTexture[P2lGpuSchedule.MaxGroupDepth + 1];
            for (var i = 0; i < _layers.Length; i++)
                _layers[i] = NewTarget("P2l layer " + i);

            _drawMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            _drawMaterial.SetVector(P2lTargetSize.Property, _targetSize);
            _displayMaterial = new Material(display) { hideFlags = HideFlags.HideAndDontSave };
            _displayMaterial.SetTexture("_MainTex", _color);

            var capacity = Mathf.Max(32, _frame.MeshCount * 8 + _frame.PartCount * 4);
            _ops = new List<P2lGpuSchedule.Op>(capacity);
            _blocks = new MaterialPropertyBlock[capacity];
            for (var i = 0; i < _blocks.Length; i++)
                _blocks[i] = new MaterialPropertyBlock();
            _schedule = new P2lGpuSchedule();
            _commands = new CommandBuffer { name = "P2lGpu" };
            _quad = FullQuad(_width, _height);
            _display = DisplayQuad();
            var filter = GetComponent<MeshFilter>();
            if (filter == null)
                filter = gameObject.AddComponent<MeshFilter>();
            filter.sharedMesh = _display;
            var renderer = GetComponent<MeshRenderer>();
            if (renderer == null)
                renderer = gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _displayMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.enabled = displayQuad;
            _ready = true;
        }

        RenderTexture NewTarget(string targetName)
        {
            var texture = new RenderTexture(_width, _height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
            {
                name = targetName,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                useMipMap = false,
                autoGenerateMips = false
            };
            texture.Create();
            return texture;
        }

        void UploadVertices()
        {
            for (var i = 0; i < _frame.MeshCount; i++)
            {
                var source = _frame.Meshes[i];
                var buffer = _vertices[i];
                var count = source.VertexCount;
                for (var v = 0; v < count; v++)
                {
                    buffer[v].X = _scale * source.Vertices[v * 2];
                    buffer[v].Y = _height - _scale * source.Vertices[v * 2 + 1];
                    buffer[v].Z = 0f;
                    buffer[v].U = source.Uvs[v * 2];
                    buffer[v].V = source.Uvs[v * 2 + 1];
                }
                _meshes[i].SetVertexBufferData(buffer, 0, 0, Mathf.Max(1, count), 0,
                    MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
                if (source.Culling)
                    UploadCulledIndices(i, source);
            }
        }

        void UploadCulledIndices(int meshIndex, P2lMeshView source)
        {
            var dst = _culledIndices[meshIndex];
            if (dst == null || source.IndexCount <= 0)
                return;
            var src = source.Indices;
            var verts = source.Vertices;
            var written = 0;
            for (var t = 0; t + 2 < source.IndexCount; t += 3)
            {
                var ia = src[t];
                var ib = src[t + 1];
                var ic = src[t + 2];
                if (ia < 0 || ib < 0 || ic < 0 || ia * 2 + 1 >= verts.Length || ib * 2 + 1 >= verts.Length || ic * 2 + 1 >= verts.Length)
                    continue;
                if (!P2lWinding.Draw(verts[ia * 2], verts[ia * 2 + 1], verts[ib * 2], verts[ib * 2 + 1], verts[ic * 2], verts[ic * 2 + 1], true))
                    continue;
                dst[written++] = ia;
                dst[written++] = ib;
                dst[written++] = ic;
            }

            var pad = written > 0 ? dst[0] : 0;
            for (var i = written; i < source.IndexCount; i++)
                dst[i] = pad;
            _meshes[meshIndex].SetIndexBufferData(dst, 0, 0, source.IndexCount, MeshUpdateFlags.DontRecalculateBounds);
        }

        void Execute()
        {
            _depth = 0;
            _blockCount = 0;
            var commands = _commands;
            commands.Clear();
            Target(commands, _color, true);
            for (var i = 0; i < _ops.Count; i++)
            {
                var op = _ops[i];
                if (op.Kind == P2lGpuSchedule.BeginGroup)
                {
                    if (_depth + 1 < _layers.Length)
                    {
                        _depth++;
                        Target(commands, _layers[_depth], true);
                    }
                }
                else if (op.Kind == P2lGpuSchedule.EndGroup)
                {
                    if (_depth <= 0 || op.Index < 0 || op.Index >= _frame.PartCount)
                        continue;
                    var layer = _layers[_depth];
                    _depth--;
                    var group = _frame.Groups[op.Index];
                    if (group.MaskCount > 0)
                        DrawMasks(commands, group.Masks, group.MaskCount);
                    CopyBackdropFrom(commands, Current());
                    Target(commands, Current(), false);
                    var block = NextBlock();
                    if (block == null)
                        continue;
                    block.SetTexture("_LayerTex", layer);
                    block.SetTexture("_Backdrop", _backdrop);
                    block.SetTexture("_MaskTex", _mask);
                    block.SetFloat("_HasMask", group.MaskCount > 0 ? 1f : 0f);
                    block.SetFloat("_Invert", group.InvertMask ? 1f : 0f);
                    block.SetVector("_GroupMultiply", new Vector4(group.MultiplyR, group.MultiplyG, group.MultiplyB, 0f));
                    block.SetVector("_GroupScreen", new Vector4(group.ScreenR, group.ScreenG, group.ScreenB, 0f));
                    block.SetFloat("_GroupOpacity", group.Opacity);
                    block.SetFloat("_ColorBlend", group.ColorBlend);
                    block.SetFloat("_AlphaBlend", group.AlphaBlend);
                    commands.DrawMesh(_quad, Matrix4x4.identity, _drawMaterial, 0, LayerPass, block);
                }
                else if (op.Kind == P2lGpuSchedule.DrawMask)
                {
                    if (op.ClearMask != 0)
                        Target(commands, _mask, true);
                    DrawOne(commands, op.Index, MaskPass, false);
                }
                else if (op.Kind == P2lGpuSchedule.CopyBackdrop)
                {
                    CopyBackdropFrom(commands, Current());
                }
                else if (op.Kind == P2lGpuSchedule.Draw)
                {
                    commands.SetRenderTarget(Current());
                    DrawOne(commands, op.Index, op.Pass, true);
                }
            }
            // _color stays gamma-premultiplied for the blend math. Unbind it first: D3D11 will not
            // sample a target that is still bound. The store pass writes the linear copy hosts
            // sample as Output. Its LightMode is not one the camera draws, and _Flip is already
            // set from flipDisplay.
            commands.SetRenderTarget(_unbind);
            commands.SetRenderTarget(_output);
            commands.SetViewProjectionMatrices(Matrix4x4.identity, _projection);
            commands.ClearRenderTarget(false, true, Color.clear);
            commands.DrawMesh(_quad, Matrix4x4.identity, _displayMaterial, 0, P2lDisplayPass.Store);
            Graphics.ExecuteCommandBuffer(commands);
        }

        void CopyBackdropFrom(CommandBuffer commands, RenderTexture source)
        {
            // Name the picture being composited onto. D3D11 will not copy a render target that
            // is still bound, and it must not be the mask target left bound by the previous draw.
            commands.SetRenderTarget(_unbind);
            commands.CopyTexture(source, _backdrop);
        }

        void Target(CommandBuffer commands, RenderTexture texture, bool clear)
        {
            commands.SetRenderTarget(texture);
            commands.SetViewProjectionMatrices(Matrix4x4.identity, _projection);
            if (clear)
                commands.ClearRenderTarget(false, true, Color.clear);
        }

        void DrawMasks(CommandBuffer commands, int[] masks, int count)
        {
            Target(commands, _mask, true);
            for (var i = 0; i < count; i++)
                DrawOne(commands, masks[i], MaskPass, false);
        }

        void DrawOne(CommandBuffer commands, int mesh, int pass, bool color)
        {
            if (mesh < 0 || mesh >= _frame.MeshCount || _frame.Meshes[mesh].IndexCount <= 0)
                return;
            var source = _frame.Meshes[mesh];
            var block = NextBlock();
            if (block == null)
                return;
            var page = source.Page;
            if (page >= 0 && page < _pages.Length && _pages[page] != null)
                block.SetTexture("_MainTex", _pages[page]);
            block.SetVector("_Multiply", new Vector4(source.MultiplyR, source.MultiplyG, source.MultiplyB, 0f));
            block.SetVector("_Screen", new Vector4(source.ScreenR, source.ScreenG, source.ScreenB, 0f));
            block.SetFloat("_Opacity", source.Opacity);
            block.SetFloat("_HasMask", color && source.MaskCount > 0 ? 1f : 0f);
            block.SetFloat("_Invert", source.InvertMask ? 1f : 0f);
            block.SetFloat("_ColorBlend", source.ColorBlend);
            block.SetFloat("_AlphaBlend", source.AlphaBlend);
            if (color)
            {
                block.SetTexture("_Backdrop", _backdrop);
                block.SetTexture("_MaskTex", _mask);
            }
            Target(commands, pass == MaskPass ? _mask : Current(), false);
            commands.DrawMesh(_meshes[mesh], Matrix4x4.identity, _drawMaterial, 0, pass, block);
        }

        RenderTexture Current()
        {
            return _depth <= 0 ? _color : _layers[_depth];
        }

        MaterialPropertyBlock NextBlock()
        {
            if (_blockCount >= _blocks.Length)
            {
                if (!_blocksRanOut)
                {
                    _blocksRanOut = true;
                    UnityEngine.Debug.LogWarning("P2lGpuAvatar: the rig needs more than " + _blocks.Length + " draws in a frame; the rest are dropped. Logged once.", this);
                }

                return null;
            }

            var block = _blocks[_blockCount++];
            block.SetVector(P2lTargetSize.Property, _targetSize);
            return block;
        }

        /// <summary>
        /// Decodes one page, premultiplies it (no dark fringes from filtering) and builds its
        /// mipmaps (no shimmer when the rig is drawn smaller than the page).
        /// </summary>
        static Texture2D LoadPage(byte[] png, string pageName)
        {
            var decoded = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            try
            {
                if (!decoded.LoadImage(png, false))
                    throw new InvalidOperationException(pageName + " is not a readable PNG.");
                var pixels = decoded.GetPixels32();
                P2lPages.Premultiply(pixels);
                var texture = new Texture2D(decoded.width, decoded.height, TextureFormat.RGBA32, true, true)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Trilinear,
                    name = pageName
                };
                texture.SetPixels32(pixels);
                texture.Apply(true, true);
                return texture;
            }
            finally
            {
                Destroy(decoded);
            }
        }

        static Mesh FullQuad(int width, int height)
        {
            var mesh = new Mesh { name = "P2l layer quad" };
            mesh.vertices = new[]
            {
                new Vector3(0f, 0f, 0f),
                new Vector3(width, 0f, 0f),
                new Vector3(width, height, 0f),
                new Vector3(0f, height, 0f)
            };
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            return mesh;
        }

        Mesh DisplayQuad()
        {
            var mesh = new Mesh { name = "P2l display" };
            var w = _frame.CanvasWidth / 100f;
            var h = _frame.CanvasHeight / 100f;
            mesh.vertices = new[]
            {
                new Vector3(-w * 0.5f, -h * 0.5f, 0f),
                new Vector3(w * 0.5f, -h * 0.5f, 0f),
                new Vector3(w * 0.5f, h * 0.5f, 0f),
                new Vector3(-w * 0.5f, h * 0.5f, 0f)
            };
            mesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            return mesh;
        }

        void ReleaseRig()
        {
            _ready = false;
            if (_frame != null)
            {
                _frame.Free();
                _frame = null;
            }
            DestroyObject(_commands);
            _commands = null;
            DestroyMaterial(_drawMaterial);
            DestroyMaterial(_displayMaterial);
            _drawMaterial = null;
            _displayMaterial = null;
            DestroyMesh(_quad);
            DestroyMesh(_display);
            _quad = null;
            _display = null;
            var filter = GetComponent<MeshFilter>();
            if (filter != null)
                filter.sharedMesh = null;
            if (_meshes != null)
            {
                for (var i = 0; i < _meshes.Length; i++)
                    DestroyMesh(_meshes[i]);
                _meshes = null;
            }
            if (_pages != null)
            {
                for (var i = 0; i < _pages.Length; i++)
                    DestroyTexture(_pages[i]);
                _pages = null;
            }
            ReleaseTarget(_color);
            ReleaseTarget(_output);
            ReleaseTarget(_backdrop);
            ReleaseTarget(_mask);
            ReleaseTarget(_unbind);
            _color = null;
            _output = null;
            _backdrop = null;
            _mask = null;
            _unbind = null;
            if (_layers != null)
            {
                for (var i = 0; i < _layers.Length; i++)
                    ReleaseTarget(_layers[i]);
                _layers = null;
            }
        }

        static void DestroyObject(CommandBuffer buffer)
        {
            if (buffer != null)
                buffer.Release();
        }

        static void DestroyMaterial(Material material)
        {
            if (material != null)
                Destroy(material);
        }

        static void DestroyMesh(Mesh mesh)
        {
            if (mesh != null)
                Destroy(mesh);
        }

        static void DestroyTexture(Texture2D texture)
        {
            if (texture != null)
                Destroy(texture);
        }

        static void ReleaseTarget(RenderTexture texture)
        {
            if (texture == null)
                return;
            texture.Release();
            Destroy(texture);
        }
    }
}
