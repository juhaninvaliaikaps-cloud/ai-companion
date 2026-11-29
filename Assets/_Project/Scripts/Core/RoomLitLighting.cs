using System;
using System.Collections.Generic;
using UnityEngine;

namespace AICompanion.Core
{
    /// <summary>
    /// JUH-259: how Her Room is lit. <see cref="Lit"/> is the default since Jussi approved it
    /// (2026-11-29); <see cref="Layers"/> is the JUH-229 look, kept as the fallback.
    /// </summary>
    public enum RoomLightingMode
    {
        /// <summary>Picture layers over the art: tint, sunbeam patch, night shade with the lamp pool, lamp glow.</summary>
        Layers,

        /// <summary>The experiment: a lit UI shader with normal maps made on the GPU from the art, and real point lights.</summary>
        Lit,
    }

    /// <summary>
    /// JUH-259: picking the lighting. The launch flag wins (<c>--room-lighting=lit</c> or
    /// <c>--room-lighting=layers</c>), then the saved switch, then the lit look (approved by
    /// Jussi). A GPU that can't run the shaders falls back to the layers in the view.
    /// </summary>
    public static class RoomLightingChoice
    {
        public const string Flag = "--room-lighting";
        public const string PrefKey = "HerRoom.Lighting";
        public const string LitShader = "Happi/UI/HerRoomLit";
        public const string LitShaderResource = "HerRoomLit";
        public const string NormalsShaderResource = "HerRoomNormals";
        public const string ShadowShaderResource = "HerRoomShadow";

        public const RoomLightingMode Default = RoomLightingMode.Lit;

        public static RoomLightingMode Choose(string[] args, string saved)
        {
            RoomLightingMode mode;
            if (TryFlag(args, out mode))
                return mode;
            return TryParse(saved, out mode) ? mode : Default;
        }

        public static bool TryFlag(string[] args, out RoomLightingMode mode)
        {
            mode = Default;
            if (args == null)
                return false;
            for (var i = 0; i < args.Length; i++)
            {
                var arg = args[i];
                if (string.IsNullOrEmpty(arg) || !arg.StartsWith(Flag, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (arg.Length > Flag.Length && arg[Flag.Length] == '=')
                    return TryParse(arg.Substring(Flag.Length + 1), out mode);
                if (arg.Length == Flag.Length && i + 1 < args.Length)
                    return TryParse(args[i + 1], out mode);
            }

            return false;
        }

        public static bool TryParse(string text, out RoomLightingMode mode)
        {
            mode = Default;
            if (string.IsNullOrEmpty(text))
                return false;
            text = text.Trim();
            if (string.Equals(text, "lit", StringComparison.OrdinalIgnoreCase) || string.Equals(text, "new", StringComparison.OrdinalIgnoreCase))
            {
                mode = RoomLightingMode.Lit;
                return true;
            }

            if (string.Equals(text, "layers", StringComparison.OrdinalIgnoreCase) || string.Equals(text, "old", StringComparison.OrdinalIgnoreCase))
            {
                mode = RoomLightingMode.Layers;
                return true;
            }

            return false;
        }

        public static string Save(RoomLightingMode mode)
        {
            return mode == RoomLightingMode.Lit ? "lit" : "layers";
        }

        public static RoomLightingMode Toggle(RoomLightingMode mode)
        {
            return mode == RoomLightingMode.Lit ? RoomLightingMode.Layers : RoomLightingMode.Lit;
        }

        /// <summary>The shader the room's pictures use: null keeps Unity's default UI shader (the layers look).</summary>
        public static string ShaderFor(RoomLightingMode mode)
        {
            return mode == RoomLightingMode.Lit ? LitShader : null;
        }

        /// <summary>The night shade pictures (navy cover and pool mask) show only with the layers; the lit look darkens through its ambient instead.</summary>
        public static bool UsesShadeLayers(RoomLightingMode mode)
        {
            return mode == RoomLightingMode.Layers;
        }

        /// <summary>The label of the room window's switch.</summary>
        public static string Label(RoomLightingMode mode)
        {
            return mode == RoomLightingMode.Lit ? "New light" : "Old light";
        }
    }

    /// <summary>JUH-259: one point light for the lit shader. Position in room fractions (y down), z is its height over the picture.</summary>
    public struct RoomPointLight
    {
        public Vector3 Position;
        public Color Color;
        public float Radius;
        public float Intensity;

        /// <summary>How long her shadow is from this light, as the flattened silhouette's height (1 = as tall as her).</summary>
        public float Shadow;

        /// <summary>Packed for the shader: xyz = position, w = radius.</summary>
        public Vector4 PositionRadius => new Vector4(Position.x, Position.y, Position.z, Radius);

        /// <summary>Packed for the shader: rgb = colour times intensity.</summary>
        public Vector4 ColorIntensity => new Vector4(Color.r * Intensity, Color.g * Intensity, Color.b * Intensity, 1f);

        public bool On => Intensity > 0.001f;
    }

    /// <summary>
    /// JUH-259: the lights of the lit look, from the same clock as the layers (<see cref="RoomClock"/>):
    /// an ambient colour (the clock's tint, deepened toward the night shade's navy), the lamp
    /// (a warm point light at the shade that falls off with distance) and the low sun.
    /// By day the lit look matches the layers (Jussi: daytime keeps the old warmth and colour);
    /// only a low sun, in the morning and the evening, shows as a warm patch from the window
    /// reaching across the floor, with her shadow long and pointing away from the window.
    /// </summary>
    public static class RoomLitLights
    {
        /// <summary>The night shade's navy, shared with the layers' shade picture.</summary>
        public static readonly Color NightShade = new Color(0.03f, 0.04f, 0.12f, 1f);
        static readonly Color LampColor = new Color(1f, 0.74f, 0.45f, 1f);
        static readonly Color MorningSun = new Color(1f, 0.86f, 0.62f, 1f);
        static readonly Color EveningSun = new Color(1f, 0.68f, 0.40f, 1f);

        /// <summary>The lamp sits just in front of the wall, a little above the picture.</summary>
        public const float LampHeight = 0.12f;
        public const float LampRadius = 0.62f;
        public const float LampIntensity = 1.35f;
        public const float LampShadow = 0.32f;

        /// <summary>The low sun comes in through the window at a grazing angle.</summary>
        public const float SunHeight = 0.3f;
        public const float SunRadius = 1.6f;
        public const float SunIntensity = 0.85f;

        /// <summary>The warm patch on the floor: as long as the old beam at noon, reaching across the floor when the sun is low.</summary>
        public const float PatchShort = RoomLighting.BeamLength;
        public const float PatchLong = 0.74f;

        /// <summary>Her shadow: short at noon, long under a low sun.</summary>
        public const float ShadowShort = 0.3f;
        public const float ShadowLong = 0.95f;

        /// <summary>
        /// How much deeper than the layers' night shade the ambient goes while the lamp is on (the
        /// layers use up to 0.35 alpha of navy; the lamp lights the room back up). With the lamp off,
        /// the ambient takes exactly the layers' shade, so the day looks the same.
        /// </summary>
        public const float NightDepth = 1.35f;

        /// <summary>The sun is in the sky: up from 6:30 to 7:30, down from 18:15 to 19:00.</summary>
        public static float SunUp(float hour)
        {
            return Smooth((hour - 6.5f) / 1f) * Smooth((19f - hour) / 0.75f);
        }

        /// <summary>How low the sun is: 0 around midday (11:00–14:00), 1 in the early morning and the evening.</summary>
        public static float LowSun(float hour)
        {
            return Smooth((Mathf.Abs(hour - 12.5f) - 1.5f) / 3.5f);
        }

        /// <summary>The low sun's strength: none at midday (the day matches the layers), full at about 8:00 and 18:00.</summary>
        public static float SunStrength(float hour)
        {
            return SunUp(hour) * LowSun(hour);
        }

        /// <summary>
        /// The ambient light: the clock's tint under the night shade, as the layers draw it (the
        /// tint, then navy over it at <see cref="RoomLighting.Shade"/>), so by day the lit look
        /// keeps the old warmth and colour. While the lamp is on the shade goes deeper, since the
        /// lamp now lights the room back up.
        /// </summary>
        public static Color Ambient(RoomLight clock, float hour)
        {
            var depth = Mathf.Lerp(1f, NightDepth, Mathf.Clamp01(clock.Lamp));
            var shade = Mathf.Clamp01(RoomLighting.Shade(clock.Tint) * depth);
            var ambient = Color.Lerp(clock.Tint, NightShade, shade);
            ambient.a = 1f;
            return ambient;
        }

        public static RoomPointLight Lamp(RoomLight clock) => Lamp(clock, RoomLighting.LampShade);

        public static RoomPointLight Lamp(RoomLight clock, Vector2 shade)
        {
            return new RoomPointLight
            {
                Position = new Vector3(shade.x, shade.y, LampHeight),
                Color = LampColor,
                Radius = LampRadius,
                Intensity = Mathf.Clamp01(clock.Lamp) * LampIntensity,
                Shadow = LampShadow,
            };
        }

        /// <summary>
        /// The warm patch the low sun throws through the window: from the floor under the window
        /// (<paramref name="near"/>) toward its far end (<paramref name="far"/>), leaning as the old
        /// beam does (right in the morning, left in the evening) and longer the lower the sun.
        /// Half-widths at both ends. Room fractions, y down.
        /// </summary>
        public static void SunPatch(float hour, out Vector2 near, out Vector2 far, out float nearHalfWidth, out float farHalfWidth)
        {
            var low = LowSun(hour);
            var length = Mathf.Lerp(PatchShort, PatchLong, low);
            var centre = (RoomLighting.WindowLeft + RoomLighting.WindowRight) * 0.5f;
            near = new Vector2(centre, RoomLighting.FloorTop);
            far = new Vector2(centre + RoomLighting.Lean(hour) * length, RoomLighting.FloorTop + length);
            nearHalfWidth = (RoomLighting.WindowRight - RoomLighting.WindowLeft) * 0.5f;
            farHalfWidth = nearHalfWidth + RoomLighting.BeamSpread + 0.05f * low;
        }

        /// <summary>
        /// The low sun as a light: its colour and strength, and where it shines from (behind the
        /// window, opposite the patch's far end), for the shading direction and her shadow.
        /// </summary>
        public static RoomPointLight Sun(float hour)
        {
            return SunAtArtHour(hour, SunStrength(hour));
        }

        /// <summary>Fades with the same solar interval as the layered beam. The patch's
        /// morning and evening poses follow that interval even when it crosses midnight.</summary>
        public static RoomPointLight Sun(RoomSun solar, float hour, out float artHour)
        {
            if (solar.PolarDay)
            {
                artHour = hour;
                return Sun(hour);
            }

            var daylight = RoomLighting.Sun(solar, hour, out var progress);
            // Fit the approved patch, colour and shadow keys to sunrise, solar noon and sunset.
            artHour = Mathf.Lerp(7f, 18f, progress);
            return SunAtArtHour(artHour, daylight * LowSun(artHour));
        }

        static RoomPointLight SunAtArtHour(float artHour, float strength)
        {
            Vector2 near, far;
            float w0, w1;
            SunPatch(artHour, out near, out far, out w0, out w1);
            var from = near - (far - near).normalized * 0.25f;
            return new RoomPointLight
            {
                Position = new Vector3(from.x, from.y, SunHeight),
                Color = Color.Lerp(MorningSun, EveningSun, Smooth((artHour - 11f) / 3f)),
                Radius = SunRadius,
                Intensity = strength * SunIntensity,
                Shadow = Mathf.Lerp(ShadowShort, ShadowLong, LowSun(artHour)),
            };
        }

        static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        /// <summary>The light that throws her shadow: the stronger of the two, or false when both are off.</summary>
        public static bool Main(RoomPointLight lamp, RoomPointLight sun, out RoomPointLight main)
        {
            main = lamp.Intensity >= sun.Intensity ? lamp : sun;
            return main.On;
        }

        /// <summary>
        /// JUH-266: with the fireplace too. The fire throws her shadow when it lights her feet more
        /// than the lamp does there (both fall off with distance) and more than the sun; otherwise
        /// it's the lamp or the sun as before. <paramref name="aspect"/> is the room's width over its
        /// height, so distances are measured as the shader measures them.
        /// </summary>
        public static bool Main(RoomPointLight lamp, RoomPointLight sun, RoomPointLight fire, Vector2 feet, float aspect,
            out RoomPointLight main)
        {
            var on = Main(lamp, sun, out main);
            if (!fire.On)
                return on;
            var atFeet = AtFeet(fire, feet, aspect);
            if (atFeet > AtFeet(lamp, feet, aspect) && atFeet > sun.Intensity)
            {
                main = fire;
                return true;
            }

            return on;
        }

        /// <summary>How strongly a point light lights her feet: its intensity times the shader's falloff.</summary>
        public static float AtFeet(RoomPointLight light, Vector2 feet, float aspect)
        {
            if (!light.On)
                return 0f;
            return light.Intensity * Falloff(Distance(feet, new Vector2(light.Position.x, light.Position.y), aspect), light.Radius);
        }

        /// <summary>JUH-266: a distance in room heights (x times the room's aspect), as the lit shader measures it.</summary>
        public static float Distance(Vector2 a, Vector2 b, float aspect)
        {
            var dx = (a.x - b.x) * (aspect > 0f ? aspect : 1f);
            var dy = a.y - b.y;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>JUH-266: the fire's colour (warm orange), height over the hearth, reach, and her shadow's length by it.</summary>
        static readonly Color HearthColor = new Color(0.9f, 0.35f, 0.11f, 1f);
        public const float HearthHeight = 0.12f;
        public const float HearthRadius = 0.24f;
        public const float HearthShadow = 0.4f;

        /// <summary>
        /// JUH-266: the fireplace as a light at <paramref name="hearth"/> (room fraction, y down), at
        /// this strength (its flicker; 0 when the fire is out).
        /// </summary>
        public static RoomPointLight Hearth(Vector2 hearth, float intensity)
        {
            return new RoomPointLight
            {
                Position = new Vector3(hearth.x, hearth.y, HearthHeight),
                Color = HearthColor,
                Radius = HearthRadius,
                Intensity = Mathf.Max(0f, intensity),
                Shadow = HearthShadow,
            };
        }

        /// <summary>
        /// The falloff the shader uses: 1 at the light, 0 at its radius, smooth (squared both ways).
        /// <paramref name="distance"/> is in room fractions on the picture plane.
        /// </summary>
        public static float Falloff(float distance, float radius)
        {
            if (radius <= 0f)
                return 0f;
            var t = Mathf.Clamp01(1f - (distance / radius) * (distance / radius));
            return t * t;
        }

        /// <summary>
        /// Her soft shadow's turn in degrees (UI z rotation, counter-clockwise) for a silhouette
        /// flipped down from her feet, so it points away from the light. 0 = straight toward you.
        /// Points are room fractions, y down.
        /// </summary>
        public static float ShadowAngle(Vector2 feet, Vector2 light)
        {
            var away = feet - light;
            if (away.sqrMagnitude < 1e-8f)
                return 0f;
            return Mathf.Atan2(away.x, away.y) * Mathf.Rad2Deg;
        }

        /// <summary>The shadow's darkness from the main light's strength, and fainter the further she is from it.</summary>
        public static float ShadowAlpha(RoomPointLight main, Vector2 feet)
        {
            if (!main.On)
                return 0f;
            var d = Vector2.Distance(feet, new Vector2(main.Position.x, main.Position.y));
            var near = Mathf.Lerp(1f, 0.45f, Mathf.Clamp01(d / Mathf.Max(0.01f, main.Radius)));
            return Mathf.Clamp01(main.Intensity) * 0.42f * near;
        }
    }

    /// <summary>
    /// JUH-259: the normal maps, made on the GPU from the painted art when the lit look starts
    /// (Resources/HerRoomNormals.shader, one blit per picture), not stored as files. This is the
    /// same kernel on the CPU, so the tests can check what the shader does: a height from the
    /// picture (its luminance, plus a bulge from its blurred alpha so a silhouette rounds off at
    /// its edge), then a Sobel slope into a tangent-space normal (x right, y up, z out).
    /// </summary>
    public static class RoomNormalMap
    {
        /// <summary>How strongly the painted shading becomes relief, and how much a silhouette's edge rounds.</summary>
        public const float LumaStrength = 2.2f;
        public const float EdgeStrength = 1.6f;

        /// <summary>The alpha bulge is sampled this many texels apart, so the rim is a few pixels wide rather than one.</summary>
        public const int EdgeStep = 3;

        /// <summary>Normal maps are never bigger than this (the shell is 1024 px; characters 256 px).</summary>
        public const int MaxSize = 1024;

        /// <summary>
        /// The render texture for one picture's normals: its own size (capped at <see cref="MaxSize"/>,
        /// keeping its aspect), 8-bit RGBA, linear (sRGB off, it holds vectors, not colours), with mipmaps
        /// because the room is drawn smaller than the art.
        /// </summary>
        public static RenderTextureDescriptor Descriptor(int width, int height)
        {
            var size = Size(width, height);
            var descriptor = new RenderTextureDescriptor(size.x, size.y, RenderTextureFormat.ARGB32, 0)
            {
                sRGB = false,
                useMipMap = true,
                autoGenerateMips = true,
                msaaSamples = 1,
            };
            return descriptor;
        }

        public static Vector2Int Size(int width, int height)
        {
            width = Mathf.Max(1, width);
            height = Mathf.Max(1, height);
            var longest = Mathf.Max(width, height);
            if (longest <= MaxSize)
                return new Vector2Int(width, height);
            var scale = (float)MaxSize / longest;
            return new Vector2Int(Mathf.Max(1, Mathf.RoundToInt(width * scale)), Mathf.Max(1, Mathf.RoundToInt(height * scale)));
        }

        /// <summary>The luminance part of the height (the shader works on linear colour, as here).</summary>
        public static float Luma(Color c)
        {
            return 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;
        }

        /// <summary>
        /// The normal at (x, y) of a picture given row by row from the bottom (texture order).
        /// Edges clamp. Returns a unit vector (x right, y up, z out of the picture).
        /// </summary>
        public static Vector3 NormalAt(Color[] pixels, int width, int height, int x, int y)
        {
            float lx, ly, ax, ay;
            Sobel(pixels, width, height, x, y, 1, false, out lx, out ly);
            Sobel(pixels, width, height, x, y, EdgeStep, true, out ax, out ay);
            var a = At(pixels, width, height, x, y).a;
            // The painted shading counts only where the picture is; the alpha bulge rounds its edge.
            var gx = lx * LumaStrength * a + ax * EdgeStrength;
            var gy = ly * LumaStrength * a + ay * EdgeStrength;
            return new Vector3(-gx, -gy, 1f).normalized;
        }

        /// <summary>A normal stored in a texture: each axis from -1..1 to 0..1.</summary>
        public static Color Encode(Vector3 normal, float alpha)
        {
            return new Color(normal.x * 0.5f + 0.5f, normal.y * 0.5f + 0.5f, normal.z * 0.5f + 0.5f, alpha);
        }

        static void Sobel(Color[] pixels, int width, int height, int x, int y, int step, bool alpha, out float gx, out float gy)
        {
            float H(int dx, int dy)
            {
                var c = At(pixels, width, height, x + dx * step, y + dy * step);
                return alpha ? c.a : Luma(c);
            }

            var tl = H(-1, 1);
            var t = H(0, 1);
            var tr = H(1, 1);
            var l = H(-1, 0);
            var r = H(1, 0);
            var bl = H(-1, -1);
            var b = H(0, -1);
            var br = H(1, -1);
            // Per texel step, so the strength doesn't depend on the sample spacing.
            gx = ((tr + 2f * r + br) - (tl + 2f * l + bl)) / (8f * step);
            gy = ((tl + 2f * t + tr) - (bl + 2f * b + br)) / (8f * step);
        }

        static Color At(Color[] pixels, int width, int height, int x, int y)
        {
            x = Mathf.Clamp(x, 0, width - 1);
            y = Mathf.Clamp(y, 0, height - 1);
            return pixels[y * width + x];
        }
    }

    /// <summary>
    /// JUH-259: one normal map per picture, made the first time it's asked for and then reused,
    /// so a frame never regenerates one and reopening the room doesn't either. Counts what it
    /// made: <see cref="Made"/> for this cache, <see cref="TotalMade"/> for the whole run (the
    /// only cache is Her Room's, so the desktop overlay's count stays 0).
    /// </summary>
    public sealed class RoomNormalCache<TMap> where TMap : class
    {
        readonly Dictionary<object, TMap> _maps = new Dictionary<object, TMap>();
        readonly Func<object, TMap> _make;

        public RoomNormalCache(Func<object, TMap> make)
        {
            _make = make;
        }

        /// <summary>Normal maps made by every cache of this kind since the app started.</summary>
        public static int TotalMade { get; private set; }

        /// <summary>Normal maps this cache made (one per distinct picture).</summary>
        public int Made { get; private set; }

        public int Count => _maps.Count;

        /// <summary>The map for a picture: made once, then the same one every time. Null for no picture.</summary>
        public TMap Get(object source)
        {
            if (source == null)
                return null;
            TMap map;
            if (_maps.TryGetValue(source, out map))
                return map;
            map = _make(source);
            if (map == null)
                return null;
            Made++;
            TotalMade++;
            _maps[source] = map;
            return map;
        }

        /// <summary>Releases every map (the room was torn down).</summary>
        public void Clear(Action<TMap> release)
        {
            if (release != null)
            {
                foreach (var map in _maps.Values)
                    release(map);
            }

            _maps.Clear();
        }
    }
}
