using System;

namespace AICompanion.P2lGpu
{
    /// <summary>
    /// Premultiplied compositing from the drawing rules in p2l_runtime.h (PSD2Live runtime, MIT).
    /// The GPU shaders in Shaders/P2l use the same formulas.
    /// </summary>
    public static class P2lBlend
    {
        public const int Normal = 0;
        public const int CubismAdd = 1;
        public const int CubismMultiply = 2;
        public const int Add = 3;
        public const int AddGlow = 4;
        public const int Darken = 5;
        public const int Multiply = 6;
        public const int ColorBurn = 7;
        public const int LinearBurn = 8;
        public const int Lighten = 9;
        public const int Screen = 10;
        public const int ColorDodge = 11;
        public const int Overlay = 12;
        public const int SoftLight = 13;
        public const int HardLight = 14;
        public const int LinearLight = 15;
        public const int Hue = 16;
        public const int Color = 17;

        public const int AlphaOver = 0;
        public const int AlphaAtop = 1;
        public const int AlphaOut = 2;
        public const int AlphaConjointOver = 3;
        public const int AlphaDisjointOver = 4;

        public static void Composite(int mode, int alpha, float[] destination, int at, float sr, float sg, float sb, float sa)
        {
            var dr = destination[at];
            var dg = destination[at + 1];
            var db = destination[at + 2];
            var da = destination[at + 3];
            if (mode == CubismAdd)
            {
                destination[at] = Clamp01(sr + dr);
                destination[at + 1] = Clamp01(sg + dg);
                destination[at + 2] = Clamp01(sb + db);
                return;
            }
            if (mode == CubismMultiply)
            {
                destination[at] = Clamp01(sr * dr + dr * (1f - sa));
                destination[at + 1] = Clamp01(sg * dg + dg * (1f - sa));
                destination[at + 2] = Clamp01(sb * db + db * (1f - sa));
                return;
            }
            if (mode == Normal && alpha == AlphaOver)
            {
                destination[at] = Clamp01(sr + dr * (1f - sa));
                destination[at + 1] = Clamp01(sg + dg * (1f - sa));
                destination[at + 2] = Clamp01(sb + db * (1f - sa));
                destination[at + 3] = Clamp01(sa + da * (1f - sa));
                return;
            }

            Unpremultiply(sr, sg, sb, sa, out var csr, out var csg, out var csb);
            Unpremultiply(dr, dg, db, da, out var cbr, out var cbg, out var cbb);
            Mix(mode, csr, csg, csb, cbr, cbg, cbb, out var br, out var bg, out var bb);
            var overlap = alpha == AlphaConjointOver ? Math.Min(sa, da)
                : alpha == AlphaDisjointOver ? Math.Max(sa + da - 1f, 0f)
                : sa * da;
            var w = sa > 0f ? overlap / sa : 0f;
            float fa;
            float fb;
            if (alpha == AlphaAtop)
            {
                fa = da;
                fb = 1f - sa;
            }
            else if (alpha == AlphaOut)
            {
                fa = 0f;
                fb = 1f - sa;
            }
            else if (alpha == AlphaConjointOver)
            {
                fa = 1f;
                fb = da <= 0f || sa >= da ? 0f : 1f - sa / da;
            }
            else if (alpha == AlphaDisjointOver)
            {
                fa = 1f;
                fb = da <= 0f ? 0f : Math.Min(1f, (1f - sa) / da);
            }
            else
            {
                fa = 1f;
                fb = 1f - sa;
            }
            var s = sa * fa;
            var d = da * fb;
            destination[at] = Clamp01(s * ((1f - w) * csr + w * br) + d * cbr);
            destination[at + 1] = Clamp01(s * ((1f - w) * csg + w * bg) + d * cbg);
            destination[at + 2] = Clamp01(s * ((1f - w) * csb + w * bb) + d * cbb);
            destination[at + 3] = Clamp01(s + d);
        }

        public static void ToRgba8(float[] pixels, bool straight, byte[] rgba)
        {
            for (var i = 0; i < pixels.Length; i += 4)
            {
                var a = Clamp01(pixels[i + 3]);
                var o = i;
                if (a <= 0f)
                {
                    rgba[o] = 0;
                    rgba[o + 1] = 0;
                    rgba[o + 2] = 0;
                    rgba[o + 3] = 0;
                    continue;
                }
                rgba[o] = Channel(straight ? pixels[i] / a : pixels[i]);
                rgba[o + 1] = Channel(straight ? pixels[i + 1] / a : pixels[i + 1]);
                rgba[o + 2] = Channel(straight ? pixels[i + 2] / a : pixels[i + 2]);
                rgba[o + 3] = Channel(a);
            }
        }

        public static byte Channel(float value)
        {
            return (byte)(Clamp01(value) * 255f + 0.5f);
        }

        static float Clamp01(float value)
        {
            if (value < 0f) return 0f;
            if (value > 1f) return 1f;
            return value;
        }

        static void Unpremultiply(float r, float g, float b, float a, out float or, out float og, out float ob)
        {
            if (a > 0f)
            {
                or = Clamp01(r / a);
                og = Clamp01(g / a);
                ob = Clamp01(b / a);
            }
            else
            {
                or = 0f;
                og = 0f;
                ob = 0f;
            }
        }

        static void Mix(int mode, float sr, float sg, float sb, float dr, float dg, float db, out float r, out float g, out float b)
        {
            if (mode == Hue)
            {
                SetSat(sr, sg, sb, Sat(dr, dg, db), out r, out g, out b);
                SetLum(r, g, b, Lum(dr, dg, db), out r, out g, out b);
                return;
            }
            if (mode == Color)
            {
                SetLum(sr, sg, sb, Lum(dr, dg, db), out r, out g, out b);
                return;
            }
            r = Separable(mode, sr, dr);
            g = Separable(mode, sg, dg);
            b = Separable(mode, sb, db);
        }

        static float Separable(int mode, float s, float d)
        {
            switch (mode)
            {
                case CubismAdd:
                case Add:
                case AddGlow:
                    return Math.Min(1f, s + d);
                case CubismMultiply:
                case Multiply:
                    return s * d;
                case Screen:
                    return s + d - s * d;
                case Darken:
                    return Math.Min(s, d);
                case Lighten:
                    return Math.Max(s, d);
                case Overlay:
                    return HardLightChannel(d, s);
                case HardLight:
                    return HardLightChannel(s, d);
                case ColorDodge:
                    if (d == 0f) return 0f;
                    if (s >= 1f) return 1f;
                    return Math.Min(1f, d / (1f - s));
                case ColorBurn:
                    if (d >= 1f) return 1f;
                    if (s <= 0f) return 0f;
                    return 1f - Math.Min(1f, (1f - d) / s);
                case LinearBurn:
                    return Math.Max(0f, s + d - 1f);
                case LinearLight:
                    return Clamp01(d + 2f * s - 1f);
                case SoftLight:
                    if (s <= 0.5f)
                        return d - (1f - 2f * s) * d * (1f - d);
                    var dd = d <= 0.25f ? ((16f * d - 12f) * d + 4f) * d : (float)Math.Sqrt(d);
                    return d + (2f * s - 1f) * (dd - d);
                default:
                    return s;
            }
        }

        static float HardLightChannel(float s, float d)
        {
            if (s <= 0.5f)
                return d * 2f * s;
            var t = 2f * s - 1f;
            return d + t - d * t;
        }

        static float Lum(float r, float g, float b)
        {
            return 0.3f * r + 0.59f * g + 0.11f * b;
        }

        static float Sat(float r, float g, float b)
        {
            return Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
        }

        static void SetLum(float r, float g, float b, float l, out float or, out float og, out float ob)
        {
            var d = l - Lum(r, g, b);
            Clip(r + d, g + d, b + d, out or, out og, out ob);
        }

        static void Clip(float r, float g, float b, out float or, out float og, out float ob)
        {
            var l = Lum(r, g, b);
            var n = Math.Min(r, Math.Min(g, b));
            var x = Math.Max(r, Math.Max(g, b));
            if (n < 0f)
            {
                var scale = l / (l - n);
                r = l + (r - l) * scale;
                g = l + (g - l) * scale;
                b = l + (b - l) * scale;
            }
            if (x > 1f)
            {
                var scale = (1f - l) / (x - l);
                r = l + (r - l) * scale;
                g = l + (g - l) * scale;
                b = l + (b - l) * scale;
            }
            or = r;
            og = g;
            ob = b;
        }

        static void SetSat(float r, float g, float b, float s, out float or, out float og, out float ob)
        {
            var channels = new[] { r, g, b };
            var order = new[] { 0, 1, 2 };
            // Stable order, matching the runtime's sort_by on the three channels.
            if (channels[order[0]] > channels[order[1]]) Swap(order, 0, 1);
            if (channels[order[1]] > channels[order[2]]) Swap(order, 1, 2);
            if (channels[order[0]] > channels[order[1]]) Swap(order, 0, 1);
            var lo = order[0];
            var mid = order[1];
            var hi = order[2];
            var result = new float[3];
            if (channels[hi] > channels[lo])
            {
                result[mid] = (channels[mid] - channels[lo]) * s / (channels[hi] - channels[lo]);
                result[hi] = s;
            }
            or = result[0];
            og = result[1];
            ob = result[2];
        }

        static void Swap(int[] order, int a, int b)
        {
            var tmp = order[a];
            order[a] = order[b];
            order[b] = tmp;
        }
    }
}
