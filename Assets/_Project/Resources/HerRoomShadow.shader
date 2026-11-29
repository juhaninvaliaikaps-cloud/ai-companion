// JUH-259: her soft shadow on the floor in the lit look: her current frame's silhouette,
// blurred (a 13-tap disc), dark, laid flat away from the main light by the view.
Shader "Happi/UI/HerRoomShadow"
{
    Properties
    {
        [PerRendererData] _MainTex ("Frame", 2D) = "white" {}
        _Blur ("Blur radius (uv)", Float) = 0.018
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _Blur;

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR0;
            };

            Varyings vert(appdata_full input)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(input.vertex);
                output.uv = input.texcoord.xy;
                output.color = input.color;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                static const float2 taps[12] =
                {
                    float2(1, 0), float2(0.5, 0.866), float2(-0.5, 0.866), float2(-1, 0), float2(-0.5, -0.866), float2(0.5, -0.866),
                    float2(0.5, 0), float2(0.25, 0.433), float2(-0.25, 0.433), float2(-0.5, 0), float2(-0.25, -0.433), float2(0.25, -0.433),
                };
                half a = tex2D(_MainTex, input.uv).a;
                [unroll] for (int i = 0; i < 12; i++)
                    a += tex2D(_MainTex, input.uv + taps[i] * _Blur).a;
                a = a / 13 * input.color.a;
                return half4(input.color.rgb * a, a);
            }
            ENDCG
        }
    }
}
