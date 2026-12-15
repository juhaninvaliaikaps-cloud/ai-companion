#ifndef P2L_VERT_INCLUDED
#define P2L_VERT_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "P2lPrepare.hlsl"

TEXTURE2D(_MainTex);
SAMPLER(sampler_MainTex);
TEXTURE2D(_MaskTex);
SAMPLER(sampler_MaskTex);
TEXTURE2D(_Backdrop);
SAMPLER(sampler_Backdrop);
TEXTURE2D(_LayerTex);
SAMPLER(sampler_LayerTex);

float4 _Multiply;
float4 _Screen;
float _Opacity;
float _Invert;
float _HasMask;
float _ColorBlend;
float _AlphaBlend;
float4 _GroupMultiply;
float4 _GroupScreen;
float _GroupOpacity;
// Set on the draw's property block. A global would let a second avatar replace this one's size.
float4 _P2lTargetSize;
float _P2lFlipV;

struct Attributes
{
    float3 positionOS : POSITION;
    float2 uv : TEXCOORD0;
};

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    float2 pixel : TEXCOORD1;
};

Varyings Vert(Attributes input)
{
    Varyings output;
    output.positionCS = TransformObjectToHClip(input.positionOS);
    output.uv = input.uv;
    output.pixel = input.positionOS.xy;
    return output;
}

float2 P2lRtUv(Varyings input)
{
    return input.pixel / max(_P2lTargetSize.xy, float2(1.0, 1.0));
}

float4 P2lPage(Varyings input)
{
    float2 uv = float2(input.uv.x, lerp(input.uv.y, 1.0 - input.uv.y, _P2lFlipV));
    return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
}

float P2lCoverage(Varyings input)
{
    if (_HasMask < 0.5)
        return 1.0;
    return SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, P2lRtUv(input)).r;
}

#endif
