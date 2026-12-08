Shader "Happi/SaunaSweat"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _Speed ("Speed", Float) = 0.09
        _DripPixels ("Drip Pixels", Float) = 28
        _TexelSize ("Texel Size", Vector) = (0, 0, 0, 0)
        _UvRect ("Sprite UV Rect", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "CanUseSpriteAtlas" = "True"
        }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Color;
                float _Speed;
                float _DripPixels;
                float4 _TexelSize;
                float4 _UvRect;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            float Luma(float3 color)
            {
                return dot(color, float3(0.2126, 0.7152, 0.0722));
            }

            // 1 when uv is inside the body sprite, inset so a neighbor tap cannot read another atlas island.
            float Inside(float2 uv)
            {
                float ready = step(_UvRect.x + 0.00001, _UvRect.z) * step(0.0000001, _TexelSize.y);
                float2 inset = _TexelSize.xy * 4.0;
                float2 lo = _UvRect.xy + inset;
                float2 hi = _UvRect.zw - inset;
                float inb = step(lo.x, uv.x) * step(uv.x, hi.x) * step(lo.y, uv.y) * step(uv.y, hi.y);
                return ready * inb;
            }

            // Narrow bright bead already painted on lit skin. Both sides must be skin, so rims and hair edges stay put.
            float Spike(float2 uv, out float3 color, out float3 excess)
            {
                float4 sampleColor = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                float4 left = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2(_TexelSize.x * 3.0, 0));
                float4 right = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv - float2(_TexelSize.x * 3.0, 0));
                color = sampleColor.rgb;
                float3 skin = (left.rgb + right.rgb) * 0.5;
                excess = max(sampleColor.rgb - skin, 0);
                float luma = Luma(sampleColor.rgb);
                float lumaLeft = Luma(left.rgb);
                float lumaRight = Luma(right.rgb);
                float sideMin = min(lumaLeft, lumaRight);
                float sideMax = max(lumaLeft, lumaRight);
                float white = step(0.01, excess.r) * step(0.01, excess.g) * step(0.008, excess.b);
                float onSkin = step(0.55, sampleColor.a) * step(0.5, left.a) * step(0.5, right.a);
                return step(sideMax + 0.04, luma)
                    * step(0.11, sideMin)
                    * step(sideMax - sideMin, 0.14)
                    * step(0.18, luma)
                    * white
                    * onSkin;
            }

            float Drop(float2 uv, out float3 color, out float3 excess)
            {
                float spike = Spike(uv, color, excess);
                float3 unusedColor;
                float3 unusedExcess;
                float support = Spike(uv + float2(0, _TexelSize.y), unusedColor, unusedExcess);
                support = max(support, Spike(uv - float2(0, _TexelSize.y), unusedColor, unusedExcess));
                support = max(support, Spike(uv + float2(0, _TexelSize.y * 2.0), unusedColor, unusedExcess));
                support = max(support, Spike(uv - float2(0, _TexelSize.y * 2.0), unusedColor, unusedExcess));
                spike *= support;
                excess *= spike;
                return spike;
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                output.color = input.color * _Color;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float4 sprite = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                if (Inside(input.uv) < 0.5)
                    return half4(sprite.rgb * input.color.rgb, sprite.a * input.color.a);

                // One slow pass downward, then the painted bead eases back on so nothing new is added.
                float cycle = frac(_Time.y * _Speed);
                float travel = cycle * _DripPixels;
                float weight = 1.0 - smoothstep(0.82, 0.98, cycle);
                float2 above = input.uv + float2(0, travel * _TexelSize.y);

                float3 colorHere;
                float3 excessHere;
                Drop(input.uv, colorHere, excessHere);

                float3 colorAbove;
                float3 excessAbove;
                float3 incoming = 0;
                if (Inside(above) > 0.5)
                {
                    Drop(above, colorAbove, excessAbove);
                    incoming = excessAbove;
                }

                float3 rgb = max(colorHere - excessHere * weight + incoming * weight, 0);
                return half4(rgb * input.color.rgb, sprite.a * input.color.a);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
