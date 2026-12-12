using UnityEngine;

namespace Happi.Sauna
{
    /// <summary>
    /// Gives the sauna steam a soft in-memory puff texture. The texture is not an image file.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(ParticleSystem))]
    public sealed class SaunaSteamLook : MonoBehaviour
    {
        static Material s_Material;

        void OnEnable()
        {
            Apply();
        }

        public void Apply()
        {
            var shader = Shader.Find("Sprites/Default");
            if (shader == null)
                return;

            if (s_Material == null)
            {
                s_Material = new Material(shader) { name = "SaunaSteam", mainTexture = SoftCircle() };
                s_Material.hideFlags = HideFlags.HideAndDontSave;
            }

            var renderer = GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = s_Material;
        }

        static Texture2D SoftCircle()
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "SaunaSteamPuff",
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var pixels = new Color32[size * size];
            var center = (size - 1) * 0.5f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var dx = (x - center) / center;
                    var dy = (y - center) / center;
                    var distance = Mathf.Sqrt(dx * dx + dy * dy);
                    var alpha = Mathf.Clamp01(1f - distance);
                    alpha = alpha * alpha;
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }
    }
}
