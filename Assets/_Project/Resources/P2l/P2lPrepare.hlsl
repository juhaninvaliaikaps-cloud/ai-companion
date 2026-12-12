#ifndef P2L_PREPARE_INCLUDED
#define P2L_PREPARE_INCLUDED

// Same formulas as AICompanion.P2lGpu.P2lBlend, from the drawing rules in p2l_runtime.h.

float P2lClamp01(float v)
{
    return saturate(v);
}

float3 P2lUnpremultiply(float3 rgb, float a)
{
    return a > 0.0 ? saturate(rgb / a) : 0.0;
}

float P2lHardLight(float s, float d)
{
    if (s <= 0.5)
        return d * 2.0 * s;
    float t = 2.0 * s - 1.0;
    return d + t - d * t;
}

float P2lSeparable(int mode, float s, float d)
{
    if (mode == 1 || mode == 3 || mode == 4)
        return min(1.0, s + d);
    if (mode == 2 || mode == 6)
        return s * d;
    if (mode == 10)
        return s + d - s * d;
    if (mode == 5)
        return min(s, d);
    if (mode == 9)
        return max(s, d);
    if (mode == 12)
        return P2lHardLight(d, s);
    if (mode == 14)
        return P2lHardLight(s, d);
    if (mode == 11)
    {
        if (d == 0.0) return 0.0;
        if (s >= 1.0) return 1.0;
        return min(1.0, d / (1.0 - s));
    }
    if (mode == 7)
    {
        if (d >= 1.0) return 1.0;
        if (s <= 0.0) return 0.0;
        return 1.0 - min(1.0, (1.0 - d) / s);
    }
    if (mode == 8)
        return max(0.0, s + d - 1.0);
    if (mode == 15)
        return saturate(d + 2.0 * s - 1.0);
    if (mode == 13)
    {
        if (s <= 0.5)
            return d - (1.0 - 2.0 * s) * d * (1.0 - d);
        float dd = d <= 0.25 ? ((16.0 * d - 12.0) * d + 4.0) * d : sqrt(d);
        return d + (2.0 * s - 1.0) * (dd - d);
    }
    return s;
}

float P2lLum(float3 c)
{
    return dot(c, float3(0.3, 0.59, 0.11));
}

float3 P2lClip(float3 c)
{
    float l = P2lLum(c);
    float n = min(c.r, min(c.g, c.b));
    float x = max(c.r, max(c.g, c.b));
    if (n < 0.0)
        c = l + (c - l) * (l / (l - n));
    if (x > 1.0)
        c = l + (c - l) * ((1.0 - l) / (x - l));
    return c;
}

float3 P2lSetLum(float3 c, float l)
{
    return P2lClip(c + (l - P2lLum(c)));
}

float3 P2lPutSat(float r, float g, float b, int lo, int mid, int hi, float s)
{
    float channels[3] = { r, g, b };
    float result[3] = { 0, 0, 0 };
    if (channels[hi] > channels[lo])
    {
        result[mid] = (channels[mid] - channels[lo]) * s / (channels[hi] - channels[lo]);
        result[hi] = s;
    }
    return float3(result[0], result[1], result[2]);
}

float3 P2lSetSat(float3 c, float s)
{
    float r = c.r;
    float g = c.g;
    float b = c.b;
    // Stable: a tie keeps the earlier channel (r, then g, then b) in the lower rank.
    if (r <= g && g <= b) return P2lPutSat(r, g, b, 0, 1, 2, s);
    if (r <= b && b < g) return P2lPutSat(r, g, b, 0, 2, 1, s);
    if (g < r && r <= b) return P2lPutSat(r, g, b, 1, 0, 2, s);
    if (g <= b && b < r) return P2lPutSat(r, g, b, 1, 2, 0, s);
    if (b < r && r <= g) return P2lPutSat(r, g, b, 2, 0, 1, s);
    return P2lPutSat(r, g, b, 2, 1, 0, s);
}

float3 P2lMix(int mode, float3 s, float3 d)
{
    if (mode == 16)
        return P2lSetLum(P2lSetSat(s, max(d.r, max(d.g, d.b)) - min(d.r, min(d.g, d.b))), P2lLum(d));
    if (mode == 17)
        return P2lSetLum(s, P2lLum(d));
    return float3(P2lSeparable(mode, s.r, d.r), P2lSeparable(mode, s.g, d.g), P2lSeparable(mode, s.b, d.b));
}

// Page texel (premultiplied at load, P2lPages.Premultiply) to the premultiplied source the header describes.
float4 P2lShade(float4 premultiplied, float3 multiply, float3 screen, float opacity, float coverage, float invert)
{
    float a = premultiplied.a;
    float3 c = premultiplied.rgb * multiply;
    c += screen * a - c * screen;
    float k = opacity * lerp(coverage, 1.0 - coverage, saturate(invert));
    return float4(c * k, a * k);
}

float4 P2lComposite(int mode, int alphaMode, float4 d, float4 s)
{
    if (mode == 1)
        return float4(saturate(s.rgb + d.rgb), d.a);
    if (mode == 2)
        return float4(saturate(s.rgb * d.rgb + d.rgb * (1.0 - s.a)), d.a);
    if (mode == 0 && alphaMode == 0)
        return saturate(s + d * (1.0 - s.a));

    float3 cs = P2lUnpremultiply(s.rgb, s.a);
    float3 cb = P2lUnpremultiply(d.rgb, d.a);
    float3 blended = P2lMix(mode, cs, cb);
    float overlap = alphaMode == 3 ? min(s.a, d.a) : alphaMode == 4 ? max(s.a + d.a - 1.0, 0.0) : s.a * d.a;
    float w = s.a > 0.0 ? overlap / s.a : 0.0;
    float fa = 1.0;
    float fb = 1.0 - s.a;
    if (alphaMode == 1) { fa = d.a; fb = 1.0 - s.a; }
    else if (alphaMode == 2) { fa = 0.0; fb = 1.0 - s.a; }
    else if (alphaMode == 3) { fa = 1.0; fb = d.a <= 0.0 || s.a >= d.a ? 0.0 : 1.0 - s.a / d.a; }
    else if (alphaMode == 4) { fa = 1.0; fb = d.a <= 0.0 ? 0.0 : min(1.0, (1.0 - s.a) / d.a); }
    float ss = s.a * fa;
    float dd = d.a * fb;
    float3 rgb = ss * ((1.0 - w) * cs + w * blended) + dd * cb;
    return saturate(float4(rgb, ss + dd));
}

float4 P2lLayerSource(float4 layer, float3 multiply, float3 screen, float opacity, float coverage, float invert)
{
    float la = layer.a;
    if (la <= 0.0)
        return 0.0;
    float k = opacity * lerp(coverage, 1.0 - coverage, saturate(invert));
    float a = la * k;
    float3 c = saturate(layer.rgb / la) * multiply;
    c += screen - c * screen;
    return float4(c * a, a);
}

#endif
