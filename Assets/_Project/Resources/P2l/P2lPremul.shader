Shader "Happi/P2lPremul"
{
    Properties
    {
        _MainTex ("Rig", 2D) = "black" {}
        _Flip ("Flip vertically", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off
        ZWrite Off
        ZTest LEqual
        Blend One OneMinusSrcAlpha

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "P2lDisplay.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            float _Flip;

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = float2(input.uv.x, lerp(input.uv.y, 1.0 - input.uv.y, _Flip));
                return output;
            }

            // Pages and the offscreen composite stay linear textures of gamma-premultiplied
            // texels, so filtering does not fringe. The camera then encodes sRGB.
            float4 Frag(Varyings input) : SV_Target
            {
                return P2lToLinearPremul(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv));
            }
            ENDHLSL
        }

        // Same conversion into Output. LightMode is not one URP draws, so the world quad
        // does not run this pass; P2lGpuAvatar draws it by pass index. _Flip matches the quad.
        Pass
        {
            Name "ToLinear"
            Tags { "LightMode" = "P2lToLinear" }
            Blend One Zero
            ZWrite Off
            ZTest Always
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "P2lDisplay.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            float _Flip;

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = float2(input.uv.x, lerp(input.uv.y, 1.0 - input.uv.y, _Flip));
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                return P2lToLinearPremul(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv));
            }
            ENDHLSL
        }
    }
    FallBack Off
}
