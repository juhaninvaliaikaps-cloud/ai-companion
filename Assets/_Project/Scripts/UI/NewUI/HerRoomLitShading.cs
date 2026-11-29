using System.Collections.Generic;
using AICompanion.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AICompanion.NewUI
{
    /// <summary>
    /// JUH-259: the lit look for Her Room's pictures. Each picture gets a normal map made on the
    /// GPU from its own art (one blit through Resources/HerRoomNormals.shader, cached per texture),
    /// and each lit RawImage its own material of Resources/HerRoomLit.shader with that map. The
    /// lights and the room's position matrix are shader globals. Off, every picture goes back to
    /// Unity's default UI material, so the JUH-229 layers look is untouched.
    /// </summary>
    sealed class HerRoomLitShading
    {
        static readonly int NormalTexId = Shader.PropertyToID("_NormalTex");
        static readonly int WorldToRoomId = Shader.PropertyToID("_HerRoomWorldToRoom");
        static readonly int Light0PosId = Shader.PropertyToID("_HerRoomLight0Pos");
        static readonly int Light0ColorId = Shader.PropertyToID("_HerRoomLight0Color");
        static readonly int Light1PosId = Shader.PropertyToID("_HerRoomLight1Pos");
        static readonly int Light1ColorId = Shader.PropertyToID("_HerRoomLight1Color");
        static readonly int HearthPosId = Shader.PropertyToID("_HerRoomHearthPos");
        static readonly int HearthColorId = Shader.PropertyToID("_HerRoomHearthColor");
        static readonly int AspectId = Shader.PropertyToID("_HerRoomAspect");
        static readonly int SunPatchId = Shader.PropertyToID("_HerRoomSunPatch");
        static readonly int SunWidthId = Shader.PropertyToID("_HerRoomSunWidth");
        static readonly int LumaStrengthId = Shader.PropertyToID("_LumaStrength");
        static readonly int EdgeStrengthId = Shader.PropertyToID("_EdgeStrength");
        static readonly int EdgeStepId = Shader.PropertyToID("_EdgeStep");

        sealed class Entry
        {
            public RawImage Image;
            public Material Material;
            public Texture Shown;
        }

        readonly Shader _lit;
        readonly Material _normalsMaterial;
        readonly RoomNormalCache<RenderTexture> _normals;
        readonly List<Entry> _entries = new List<Entry>();
        bool _on;

        public HerRoomLitShading()
        {
            _normals = new RoomNormalCache<RenderTexture>(source => Make(source as Texture));
            _lit = Resources.Load<Shader>(RoomLightingChoice.LitShaderResource);
            var normals = Resources.Load<Shader>(RoomLightingChoice.NormalsShaderResource);
            if (normals != null && normals.isSupported)
            {
                _normalsMaterial = new Material(normals) { name = "HerRoomNormals", hideFlags = HideFlags.DontSave };
                _normalsMaterial.SetFloat(LumaStrengthId, RoomNormalMap.LumaStrength);
                _normalsMaterial.SetFloat(EdgeStrengthId, RoomNormalMap.EdgeStrength);
                _normalsMaterial.SetFloat(EdgeStepId, RoomNormalMap.EdgeStep);
            }
        }

        /// <summary>False when the shaders are missing or the GPU can't run them; the view then keeps the layers.</summary>
        public bool Supported => _lit != null && _lit.isSupported && _normalsMaterial != null;

        public bool On => _on;

        /// <summary>How many normal maps this room made (one per distinct picture; for the log).</summary>
        public int NormalCount => _normals.Made;

        /// <summary>How many normal maps the whole app has made since it started (0 until Her Room's lit look runs).</summary>
        public static int TotalMade => RoomNormalCache<RenderTexture>.TotalMade;

        /// <summary>A picture to light. Its texture can change later (her frames, the open wardrobe); <see cref="Sync"/> follows it.</summary>
        public void Add(RawImage image)
        {
            if (image == null || !Supported)
                return;
            var material = new Material(_lit) { name = "HerRoomLit " + image.name, hideFlags = HideFlags.DontSave };
            _entries.Add(new Entry { Image = image, Material = material });
        }

        /// <summary>Makes the normal maps ahead of time, so switching frames never blits in the middle of a walk.</summary>
        public void Prepare(List<Texture> textures)
        {
            if (!Supported)
                return;
            for (var i = 0; i < textures.Count; i++)
                _normals.Get(textures[i]);
        }

        public void Set(bool on)
        {
            on = on && Supported;
            _on = on;
            for (var i = 0; i < _entries.Count; i++)
            {
                var entry = _entries[i];
                if (entry.Image == null)
                    continue;
                entry.Shown = null;
                entry.Image.material = on ? entry.Material : null;
            }

            if (on)
                Sync();
        }

        /// <summary>Points each lit picture's material at the normals of the texture it shows now. No allocation unless a new texture turns up.</summary>
        public void Sync()
        {
            if (!_on)
                return;
            for (var i = 0; i < _entries.Count; i++)
            {
                var entry = _entries[i];
                if (entry.Image == null)
                    continue;
                var texture = entry.Image.texture;
                if (texture == entry.Shown)
                    continue;
                entry.Shown = texture;
                entry.Material.SetTexture(NormalTexId, _normals.Get(texture));
            }
        }

        /// <summary>The lights for this moment (room fractions, y down): the lamp, and the low sun with its patch on the floor.</summary>
        public static void SetLights(RoomPointLight lamp, RoomPointLight sun, float hour, Vector2 offset, float widthScale)
        {
            Shader.SetGlobalVector(Light0PosId, lamp.PositionRadius);
            Shader.SetGlobalVector(Light0ColorId, lamp.ColorIntensity);
            Shader.SetGlobalVector(Light1PosId, sun.PositionRadius);
            Shader.SetGlobalVector(Light1ColorId, sun.ColorIntensity);
            Vector2 near, far;
            float nearHalfWidth, farHalfWidth;
            RoomLitLights.SunPatch(hour, out near, out far, out nearHalfWidth, out farHalfWidth);
            near += offset;
            far += offset;
            Shader.SetGlobalVector(SunPatchId, new Vector4(near.x, near.y, far.x, far.y));
            Shader.SetGlobalVector(SunWidthId, new Vector4(nearHalfWidth * widthScale, farHalfWidth * widthScale, 0f, 0f));
        }

        /// <summary>JUH-266: the fireplace, the third light (<see cref="RoomLitLights.Hearth"/>; intensity 0 when it's out).</summary>
        public static void SetHearth(RoomPointLight hearth)
        {
            Shader.SetGlobalVector(HearthPosId, hearth.PositionRadius);
            Shader.SetGlobalVector(HearthColorId, hearth.ColorIntensity);
        }

        /// <summary>
        /// The matrix from world space to room fractions (x right, y down from the top left) for the
        /// room's content rect. Set every frame, since the window moves, grows with the door and resizes.
        /// JUH-266: also the room's width over its height (<paramref name="aspect"/>), so the lamp
        /// and the fire fall off round in the wide room.
        /// </summary>
        public static void SetRoom(RectTransform content, float aspect)
        {
            Shader.SetGlobalFloat(AspectId, aspect > 0f ? aspect : 1f);
            var r = content.rect;
            var w = Mathf.Max(1e-4f, r.width);
            var h = Mathf.Max(1e-4f, r.height);
            // local -> fraction: fx = (x - xMin) / w, fy = (yMax - y) / h.
            var toFraction = Matrix4x4.identity;
            toFraction.m00 = 1f / w;
            toFraction.m03 = -r.xMin / w;
            toFraction.m11 = -1f / h;
            toFraction.m13 = r.yMax / h;
            Shader.SetGlobalMatrix(WorldToRoomId, toFraction * content.worldToLocalMatrix);
        }

        /// <summary>One GPU blit: the picture's normal map. Only the cache calls this, once per picture.</summary>
        RenderTexture Make(Texture source)
        {
            if (source == null)
                return null;
            var normals = new RenderTexture(RoomNormalMap.Descriptor(source.width, source.height))
            {
                name = "HerRoomNormals " + source.name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
            };
            normals.Create();
            Graphics.Blit(source, normals, _normalsMaterial);
            return normals;
        }

        public void Dispose()
        {
            for (var i = 0; i < _entries.Count; i++)
            {
                var entry = _entries[i];
                if (entry.Image != null && entry.Image.material == entry.Material)
                    entry.Image.material = null;
                Object.Destroy(entry.Material);
            }

            _entries.Clear();
            _normals.Clear(map =>
            {
                if (map != null)
                {
                    map.Release();
                    Object.Destroy(map);
                }
            });
            if (_normalsMaterial != null)
                Object.Destroy(_normalsMaterial);
            _on = false;
        }
    }
}
