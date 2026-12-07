Shader "Happi/SaunaSweat"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _Intensity ("Intensity", Range(0, 1.5)) = 0.6
        _Speed ("Speed", Float) = 0.12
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
                float _Intensity;
                float _Speed;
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
                float2 localXY : TEXCOORD1;
                float4 color : COLOR;
            };

            float Hash(float2 id)
            {
                return frac(sin(dot(id, float2(127.1, 311.7))) * 43758.5453);
            }

            // Sized in object units so a drop stays a few pixels wide. Adding time slides it downward.
            float Droplets(float2 localXY, float time, float spacing, float threshold)
            {
                float2 guv = localXY / spacing;
                guv.y += time;
                float2 id = floor(guv);
                float2 f = frac(guv);
                float present = step(threshold, Hash(id));
                float2 center = float2(lerp(0.3, 0.7, Hash(id + 19.2)), 0.62);
                float2 delta = (f - center) * spacing;
                float drop = saturate(1.0 - length(delta / float2(0.045, 0.07)));
                drop = pow(drop, 1.6);
                float trail = saturate(1.0 - abs(delta.x) / 0.012);
                trail *= saturate(-delta.y) * saturate(delta.y + 0.16) * 0.65;
                return (drop + trail) * present;
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                output.localXY = input.positionOS.xy;
                output.color = input.color * _Color;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half4 sprite = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv) * input.color;
                float time = _Time.y * _Speed;
                float sweat = Droplets(input.localXY, time, 0.42, 0.72);
                sweat += Droplets(input.localXY + float2(0.19, 0.07), time * 0.7 + 3.0, 0.55, 0.84) * 0.7;
                float mask = smoothstep(0.2, 0.55, sprite.a);
                float glint = saturate(sweat) * mask * _Intensity;
                half3 color = sprite.rgb + glint * half3(1.0, 0.97, 0.94);
                return half4(color, sprite.a);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
