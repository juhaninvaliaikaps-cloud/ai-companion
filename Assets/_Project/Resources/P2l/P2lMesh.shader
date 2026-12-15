Shader "Happi/P2lMesh"
{
    Properties
    {
        _MainTex ("Page", 2D) = "white" {}
        _MaskTex ("Mask", 2D) = "white" {}
        _Backdrop ("Backdrop", 2D) = "black" {}
        _LayerTex ("Layer", 2D) = "black" {}
        _Multiply ("Multiply", Vector) = (1, 1, 1, 0)
        _Screen ("Screen", Vector) = (0, 0, 0, 0)
        _Opacity ("Opacity", Float) = 1
        _Invert ("Invert mask", Float) = 0
        _HasMask ("Has mask", Float) = 0
        _ColorBlend ("Color blend", Float) = 0
        _AlphaBlend ("Alpha blend", Float) = 0
        _GroupMultiply ("Group multiply", Vector) = (1, 1, 1, 0)
        _GroupScreen ("Group screen", Vector) = (0, 0, 0, 0)
        _GroupOpacity ("Group opacity", Float) = 1
        _P2lTargetSize ("Target size", Vector) = (1, 1, 0, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        // Back faces are removed in P2lWinding when the mesh asks for culling. Cull Back here
        // would invert under the Direct3D render-texture projection, so the pass stays double-sided.
        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            Name "Over"
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "P2lVert.hlsl"
            float4 Frag(Varyings input) : SV_Target { return P2lShade(P2lPage(input), _Multiply.rgb, _Screen.rgb, _Opacity, P2lCoverage(input), _Invert); }
            ENDHLSL
        }
        Pass
        {
            Name "Add"
            Blend One One, Zero One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "P2lVert.hlsl"
            float4 Frag(Varyings input) : SV_Target { return P2lShade(P2lPage(input), _Multiply.rgb, _Screen.rgb, _Opacity, P2lCoverage(input), _Invert); }
            ENDHLSL
        }
        Pass
        {
            Name "Multiply"
            Blend Zero SrcColor, Zero One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "P2lVert.hlsl"
            float4 Frag(Varyings input) : SV_Target
            {
                float4 s = P2lShade(P2lPage(input), _Multiply.rgb, _Screen.rgb, _Opacity, P2lCoverage(input), _Invert);
                return float4(s.rgb + (1.0 - s.a), 0.0);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Erase"
            Blend Zero OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "P2lVert.hlsl"
            float4 Frag(Varyings input) : SV_Target
            {
                float4 s = P2lShade(P2lPage(input), _Multiply.rgb, _Screen.rgb, _Opacity, P2lCoverage(input), _Invert);
                return float4(0.0, 0.0, 0.0, s.a);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Composite"
            Blend One Zero
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "P2lVert.hlsl"
            float4 Frag(Varyings input) : SV_Target
            {
                float4 s = P2lShade(P2lPage(input), _Multiply.rgb, _Screen.rgb, _Opacity, P2lCoverage(input), _Invert);
                float4 d = SAMPLE_TEXTURE2D(_Backdrop, sampler_Backdrop, P2lRtUv(input));
                return P2lComposite((int)_ColorBlend, (int)_AlphaBlend, d, s);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Mask"
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "P2lVert.hlsl"
            float4 Frag(Varyings input) : SV_Target
            {
                float a = P2lPage(input).a;
                return float4(a, a, a, a);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Layer"
            Blend One Zero
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "P2lVert.hlsl"
            float4 Frag(Varyings input) : SV_Target
            {
                float2 uv = P2lRtUv(input);
                float4 layer = SAMPLE_TEXTURE2D(_LayerTex, sampler_LayerTex, uv);
                if (layer.a <= 0.0)
                    discard;
                float4 s = P2lLayerSource(layer, _GroupMultiply.rgb, _GroupScreen.rgb, _GroupOpacity, P2lCoverage(input), _Invert);
                float4 d = SAMPLE_TEXTURE2D(_Backdrop, sampler_Backdrop, uv);
                return P2lComposite((int)_ColorBlend, (int)_AlphaBlend, d, s);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
