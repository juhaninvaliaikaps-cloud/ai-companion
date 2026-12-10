Shader "Happi/UI/HerRoomYardWeather"
{
    Properties
    {
        [PerRendererData] _MainTex ("Current art", 2D) = "white" {}
        _NextTex ("Next art", 2D) = "white" {}
        _MotionMask ("Water, ice, ground, trees", 2D) = "black" {}
        _TileOrigin ("Tile origin", Vector) = (0, 0, 0, 0)
        _YardState ("Art blend, daylight, gust, wind travel", Vector) = (0, 1, 0, 0)
        _AnimateMask ("Use the stock yard motion mask", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "CanUseSpriteAtlas"="False" }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            sampler2D _MainTex, _NextTex, _MotionMask;
            float4 _TileOrigin, _YardState, _ClipRect;
            float _AnimateMask;

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 local : TEXCOORD1;
                half4 color : COLOR0;
            };

            Varyings vert(appdata_full input)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(input.vertex);
                output.uv = input.texcoord.xy;
                output.local = input.vertex.xy;
                output.color = input.color;
                return output;
            }

            float Hash(float2 cell)
            {
                float3 seed = frac(float3(cell.xyx) * 0.1031);
                seed += dot(seed, seed.yzx + 33.33);
                return frac((seed.x + seed.y) * seed.z);
            }

            float DriftingSnow(float2 map, float travel, float gust)
            {
                // Both bands travel left to right with a slight rise on screen. Different
                // heights and speeds keep them from reading as a single repeated streak.
                float2 wind = float2(map.x, map.y + 0.16 * map.x);
                float2 fine = wind * float2(26.0, 230.0) - float2(travel * 1.10, 0.0);
                float2 wisps = wind * float2(9.0, 66.0) - float2(travel * 0.38, 0.0);
                float2 a = frac(fine) - 0.5;
                float2 b = frac(wisps) - 0.5;
                float flecks = max(0.0, 1.0 - length(a * float2(2.2, 4.1)));
                float cloud = max(0.0, 1.0 - length(b * float2(2.1, 4.4)));
                float sparse = flecks * flecks * smoothstep(0.82 - 0.24 * gust, 0.99, Hash(floor(fine)));
                float sheets = cloud * cloud * smoothstep(0.47, 0.98, Hash(floor(wisps)));
                return sparse * 0.22 + sheets * gust * 0.15;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float2 map = _TileOrigin.xy + float2(uv.x, 1.0 - uv.y) * 0.5;
                half4 mask = tex2D(_MotionMask, float2(map.x, 1.0 - map.y)) * _AnimateMask;
                float time = _Time.y;
                float gust = _YardState.z;

                float wave = sin(dot(map, float2(88.0, 410.0)) - time * 1.25 - _YardState.w * 0.28);
                float chop = sin(dot(map, float2(-131.0, 555.0)) - time * 1.72);
                float2 edgeDistance = min(uv, 1.0 - uv);
                // Across a tile edge the water glint is continuous in map space. Only the
                // sample offset fades, since each tile has a separate clamped source texture.
                float edge = smoothstep(0.0, 0.011, min(edgeDistance.x, edgeDistance.y));
                float2 refraction = float2(wave, 0.7 * chop) * (0.0007 + gust * 0.0014) * mask.r;
                float bend = sin(time * 1.3 + map.x * 17.0) * 0.70
                    + sin(time * 2.2 + map.y * 11.0) * 0.30;
                float2 sway = float2(bend * 0.0050 * gust, 0.0) * mask.a;
                uv += edge * (refraction + sway);

                half4 color = lerp(tex2D(_MainTex, uv), tex2D(_NextTex, uv), _YardState.x) * input.color;
                float day = _YardState.y;
                float glint = mask.r * (wave * 0.003 + smoothstep(0.45, 1.0, wave * 0.72 + chop * 0.28) * 0.021);
                color.rgb += glint * lerp(0.28, 1.0, day) * half3(0.57, 0.78, 0.97);
                float snow = DriftingSnow(map, _YardState.w, gust) * saturate(mask.b * 0.8 + mask.g) * gust;
                half3 snowLight = lerp(half3(0.20, 0.29, 0.47), half3(0.88, 0.94, 1.0), day);
                color.rgb = lerp(color.rgb, snowLight, snow);

                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(input.local, _ClipRect);
                #endif
                return half4(color.rgb * color.a, color.a);
            }
            ENDCG
        }
    }
}
