#ifndef P2L_DISPLAY_INCLUDED
#define P2L_DISPLAY_INCLUDED

// Gamma-premultiplied texel (linear render target, runtime gamma) to linear premultiplied.
// Same curve as AICompanion.P2lGpu.P2lDisplay.SrgbToLinear. Un-premultiply before the decode
// so a soft edge is not darkened. Alpha is coverage and is not encoded.
float P2lSrgbToLinear(float c)
{
    if (c <= 0.04045)
        return c / 12.92;
    return pow((c + 0.055) / 1.055, 2.4);
}

float4 P2lToLinearPremul(float4 gamma)
{
    float a = gamma.a;
    if (a <= 0.0)
        return 0.0;
    float3 straight = saturate(gamma.rgb / a);
    return float4(P2lSrgbToLinear(straight.r), P2lSrgbToLinear(straight.g), P2lSrgbToLinear(straight.b), 1.0) * a;
}

#endif
