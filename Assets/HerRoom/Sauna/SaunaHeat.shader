Shader "Happi/SaunaHeat"
{
    Properties
    {
        _Amplitude ("Amplitude", Float) = 0.0016
        _Speed ("Speed", Float) = 0.12
        _Frequency ("Frequency", Float) = 16
        _Phase ("Phase", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Heat"
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Amplitude;
                float _Speed;
                float _Frequency;
                float _Phase;
            CBUFFER_END

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                float t = _Time.y * _Speed + _Phase;
                float wave = sin(uv.y * _Frequency + t * 6.283) * sin(uv.x * (_Frequency * 0.65) - t * 4.2);
                float wave2 = sin(uv.x * (_Frequency * 1.2) + uv.y * 7.0 + t * 3.4);
                float air = lerp(0.35, 1.0, smoothstep(0.15, 0.85, uv.y));
                float2 offset = float2(wave, wave2 * 0.55) * _Amplitude * air;
                return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + offset);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
