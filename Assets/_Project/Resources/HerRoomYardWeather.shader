Shader "Happi/UI/HerRoomYardWeather"
{
    Properties
    {
        [PerRendererData] _MainTex ("Current art", 2D) = "white" {}
        _NextTex ("Next art", 2D) = "white" {}
        _MotionMask ("Water, ice, ground, trees", 2D) = "black" {}
        _TileOrigin ("Tile origin", Vector) = (0, 0, 0, 0)
        _YardState ("Art blend, daylight, gust, wind travel", Vector) = (0, 1, 0, 0)
        _YardTime ("Unscaled animation time", Float) = 0
        _Detail ("Detail recovery", Float) = 1
        _PlatePixel ("One source pixel in tile UV", Vector) = (0.000868, 0.001157, 0, 0)
        _SnowBanks ("Three snowbank sprites", 2D) = "black" {}
        _DrawSnowBanks ("Draw Lapland yard snowbanks", Float) = 0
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
            float4 _TileOrigin, _YardState, _ClipRect, _PlatePixel;
            float _AnimateMask, _YardTime, _Detail;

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

            #include "HerRoomYardPowder.cginc"

            float DriftingSnow(float2 map, float travel, float gust)
            {
                // Both bands travel left to right with a slight rise on screen. Different
                // heights and speeds keep them from reading as a single repeated streak.
                float2 wind = float2(map.x, map.y + 0.16 * map.x);
                float2 fine = wind * float2(34.0, 132.0) - float2(travel * 2.7, 0.0);
                float2 wisps = wind * float2(10.0, 48.0) - float2(travel * 0.70, 0.0);
                float2 fineCell = floor(fine);
                float2 wispCell = floor(wisps);
                float2 a = frac(fine) - float2(0.50, 0.29 + 0.42 * Hash(fineCell + 81.7));
                float2 b = frac(wisps) - float2(0.50, 0.38 + 0.24 * Hash(wispCell + 27.1));
                float flecks = saturate(1.0 - length(a * float2(2.2, 4.7)));
                float cloud = saturate(1.0 - length(b * float2(2.05, 3.6)));
                float sparse = flecks * smoothstep(0.61 - 0.25 * gust, 0.96, Hash(fineCell));
                float sheets = cloud * cloud * smoothstep(0.43, 0.93, Hash(wispCell));
                return sparse * 0.59 + sheets * (0.18 + gust * 0.23);
            }

            half4 Plate(float2 uv)
            {
                half4 before = tex2D(_MainTex, uv);
                if (_YardState.x <= 0.0)
                    return before;
                return lerp(before, tex2D(_NextTex, uv), _YardState.x);
            }

            half4 PaintedDetail(float2 uv, float2 detailRadius, float edge)
            {
                half4 center = Plate(uv);
                if (_Detail <= 0.0)
                    return center;

                float2 horizontal = float2(detailRadius.x, 0.0);
                float2 vertical = float2(0.0, detailRadius.y);
                half3 neighborhood = (Plate(uv - horizontal).rgb + Plate(uv + horizontal).rgb
                    + Plate(uv - vertical).rgb + Plate(uv + vertical).rgb) * 0.25;
                // Restore local contrast lost in the enlarged art and final bilinear sample.
                // One bounded luminance adjustment preserves the colors of the approved plates.
                half detail = dot(center.rgb - neighborhood, half3(0.2126, 0.7152, 0.0722));
                center.rgb = saturate(center.rgb + clamp(detail * 0.78, -0.035, 0.035) * edge * _Detail);
                return center;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float2 map = _TileOrigin.xy + float2(uv.x, 1.0 - uv.y) * 0.5;
                half4 mask = tex2D(_MotionMask, float2(map.x, 1.0 - map.y)) * _AnimateMask;
                float time = _YardTime;
                float gust = _YardState.z;

                float wave = sin(dot(map, float2(92.0, 430.0)) - time * 2.1 - _YardState.w * 0.54
                    + sin(map.x * 64.0 + time * 0.77) * 1.5);
                float chop = sin(dot(map, float2(-167.0, 592.0)) - time * 2.8);
                float2 edgeDistance = min(uv, 1.0 - uv);
                // Across a tile edge the water glint is continuous in map space. Only the
                // sample offset fades, since each tile has a separate clamped source texture.
                float edge = smoothstep(0.0, 0.011, min(edgeDistance.x, edgeDistance.y));
                float2 refraction = float2(wave, 0.6 * chop) * (0.0016 + gust * 0.0017) * mask.r;
                float bend = sin(time * 1.3 + map.x * 17.0) * 0.70
                    + sin(time * 2.2 + map.y * 11.0) * 0.30;
                float bendPixels = (3.3 + 10.1 * gust) * bend;
                float2 sway = float2(bendPixels, 0.11 * abs(bendPixels)) * _PlatePixel.xy * mask.a;
                float2 detailRadius = clamp(fwidth(uv) * 0.72, _PlatePixel.xy, _PlatePixel.xy * 3.0);
                uv += edge * (refraction + sway);

                half4 art = PaintedDetail(uv, detailRadius, edge);
                half3 color = art.rgb;
                float2 mapPixel = map * float2(1152.0, 864.0);
                UNITY_BRANCH
                if (_DrawSnowBanks > 0.5)
                    color = SnowBankArt(mapPixel, color);
                float day = _YardState.y;
                float glint = mask.r * (wave * 0.015 + smoothstep(0.27, 0.90, wave * 0.67 + chop * 0.33) * 0.075);
                color += glint * lerp(0.32, 1.0, day) * half3(0.61, 0.81, 1.0);
                float snow = DriftingSnow(map, _YardState.w, gust) * saturate(mask.b * 0.85 + mask.g) * (0.37 + gust * 0.55);
                half3 snowLight = lerp(half3(0.38, 0.50, 0.69), half3(0.90, 0.97, 1.0), day);
                // Give a drifting grain a little contrast even against clean white snow.
                color = lerp(color, lerp(snowLight, snowLight * 0.78, saturate((color.r - 0.60) * 2.5)), snow);
                UNITY_BRANCH
                if (_AnimateMask > 0.5 && gust > 0.18)
                {
                    float airborne = YardLiftedPowder(mapPixel, gust, _YardState.w);
                    half3 powder = lerp(half3(0.34, 0.46, 0.67), half3(0.97, 0.985, 1.0), day);
                    half3 overSnow = powder * half3(0.73, 0.82, 0.95);
                    color = lerp(color, lerp(powder, overSnow, smoothstep(0.65, 0.92, color.r)), airborne);
                }

                half alpha = art.a * input.color.a;
                #ifdef UNITY_UI_CLIP_RECT
                alpha *= UnityGet2DClipping(input.local, _ClipRect);
                #endif
                return half4(saturate(color) * input.color.rgb * alpha, alpha);
            }
            ENDCG
        }
    }
}
