Shader "Happi/YardSnowTracks"
{
    Properties
    {
        _MainTex ("Track map", 2D) = "white" {}
        _Strength ("Strength", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            sampler2D _MainTex;
            float _Strength;

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // The map is stored with image y growing downward; UI UV grows upward.
                fixed ink = tex2D(_MainTex, float2(i.uv.x, 1.0 - i.uv.y)).a * _Strength * i.color.a;
                // A cold, shallow depression in the snow; the RawImage colour carries the room tint.
                fixed3 shade = lerp(fixed3(0.58, 0.66, 0.78), fixed3(0.86, 0.91, 0.98), 1.0 - ink);
                return fixed4(shade * i.color.rgb, ink);
            }
            ENDCG
        }
    }
}
