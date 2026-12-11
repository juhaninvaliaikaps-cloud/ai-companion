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
        _VegetationWind ("Branch weights, phase, foliage type, and snow", 2D) = "black" {}
        _AnimateVegetation ("Animate stock yard foliage", Float) = 0
        _DayFoliage ("Daytime foliage detail source", 2D) = "white" {}
        _FoliageMask ("Night foliage detail coverage", 2D) = "black" {}
        _RecoverFoliage ("Recover day plate texture in night foliage", Float) = 0
        _SaunaPath ("Packed snow between the cabin and sauna", 2D) = "black" {}
        _DrawSaunaPath ("Draw the Lapland sauna path", Float) = 0
        _FootprintDepth ("Depth of boot impressions", 2D) = "black" {}
        _DrawFootprints ("Draw boot impressions", Float) = 0
        _RoofFlow ("Roof surfaces and eave wakes", 2D) = "black" {}
        _PowderDensity ("Windblown snow density", 2D) = "black" {}
        _DrawRoofPowder ("Draw the Lapland roof powder", Float) = 0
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

            sampler2D _MainTex, _NextTex, _MotionMask, _VegetationWind;
            sampler2D _DayFoliage, _FoliageMask;
            sampler2D _SaunaPath, _FootprintDepth;
            float4 _TileOrigin, _YardState, _ClipRect, _PlatePixel;
            float _AnimateMask, _AnimateVegetation, _YardTime, _Detail, _RecoverFoliage;
            float4 _FootprintDepth_TexelSize;
            float _DrawSaunaPath, _DrawFootprints;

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
            #include "HerRoomYardRoofFlow.cginc"

            half4 Plate(float2 uv)
            {
                half4 before = tex2D(_MainTex, uv);
                if (_YardState.x <= 0.0)
                    return before;
                return lerp(before, tex2D(_NextTex, uv), _YardState.x);
            }

            float2 FoliageSample(float2 uv, float footprint, float coverage)
            {
                // Bias bilinear interpolation toward the closest painted texel
                // without snapping during motion. Fade the bias when zoomed out.
                float2 subpixel = frac(uv / _PlatePixel.xy - 0.5);
                float factor = 0.45 * coverage * (1.0 - smoothstep(1.38, 2.50, footprint));
                return uv + (_PlatePixel.xy * (smoothstep(0.0, 1.0, subpixel) - subpixel)) * factor;
            }

            half4 PaintedDetail(float2 uv, float2 detailRadius, float edge, float nightDetail, float foliage)
            {
                half4 center = Plate(uv);
                if (_Detail <= 0.0)
                    return center;

                float2 horizontal = float2(detailRadius.x, 0.0);
                float2 vertical = float2(0.0, detailRadius.y);
                half3 neighborhood = (Plate(uv - horizontal).rgb + Plate(uv + horizontal).rgb
                    + Plate(uv - vertical).rgb + Plate(uv + vertical).rgb) * 0.25;
                half3 highPass = center.rgb - neighborhood;
                half daylight = clamp(dot(highPass, half3(0.2126, 0.7152, 0.0722)) * 0.78, -0.035, 0.035);
                // At night most of the fine branch detail is carried by blue. A luminance-only
                // filter barely restores that channel. Recover local contrast per channel,
                // with a small limit proportional to the paint so dark edges stay dark.
                half3 nightLimit = min(0.035, 0.004 + center.rgb * 0.26);
                half3 night = clamp(highPass * 1.28, -nightLimit, nightLimit);
                half3 correction = lerp(daylight.xxx, night, nightDetail);
                UNITY_BRANCH
                if (foliage > 0.02)
                {
                    float2 wide = detailRadius * 2.25;
                    half3 broad = (Plate(uv - float2(wide.x, wide.y)).rgb + Plate(uv + float2(wide.x, wide.y)).rgb
                        + Plate(uv - float2(wide.x, -wide.y)).rgb + Plate(uv + float2(wide.x, -wide.y)).rgb) * 0.25;
                    // The plates carry a softer midrange in some foliage.
                    // Restore that relief on the current plate with a separate
                    // small clamp so twig outlines keep their painted color.
                    half3 relief = highPass * lerp(0.67, 0.51, nightDetail) + (neighborhood - broad) * 0.94;
                    half3 limit = min(0.052, 0.009 + center.rgb * 0.19);
                    correction += clamp(relief, -limit, limit) * foliage;
                }
                center.rgb = saturate(center.rgb + correction * edge * _Detail);
                return center;
            }

            half DayFoliageGray(float2 uv)
            {
                return dot(tex2D(_DayFoliage, uv).rgb, half3(0.23, 0.63, 0.14));
            }

            half3 RestoreFoliageTexture(half3 paint, float2 uv, float2 radius, float coverage)
            {
                float2 horizontal = float2(radius.x, 0.0);
                float2 vertical = float2(0.0, radius.y);
                half around = (DayFoliageGray(uv - horizontal) + DayFoliageGray(uv + horizontal)
                    + DayFoliageGray(uv - vertical) + DayFoliageGray(uv + vertical)) * 0.25;
                // The daytime plate is registered to the night plate. Take only the
                // relative leaf and needle texture, and keep the night paint as the light.
                half textureDetail = (DayFoliageGray(uv) - around) / max(0.15, around);
                half brush = 1.0 - 0.53 * smoothstep(0.18, 0.52, abs(textureDetail));
                half contrast = clamp(textureDetail * 1.17, -0.24, 0.29) * brush;
                return paint * (1.0 + contrast * coverage);
            }

            half3 BootImpression(half3 paint, float2 map, half coverage)
            {
                // SetPixelData writes the top-down world rows into the texture in that
                // order. The first map row is already at v=0, unlike the PNG masks.
                half depth = tex2D(_FootprintDepth, map).r;
                if (depth < 0.005)
                    return paint;

                float2 offset = _FootprintDepth_TexelSize.xy * 0.68;
                half slope = tex2D(_FootprintDepth, map - offset).r - tex2D(_FootprintDepth, map + offset).r;
                // Shade a shallow depression in the snow already lit by the yard.
                // The imprint follows the same plate blend, clipping and powder as its ground.
                return paint * (1.0 - coverage * depth * (0.25 + 0.08 * slope));
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float2 map = _TileOrigin.xy + float2(uv.x, 1.0 - uv.y) * 0.5;
                float2 mapUv = float2(map.x, 1.0 - map.y);
                float2 mapPixel = map * float2(1152.0, 864.0);
                half4 materialMask = tex2D(_MotionMask, mapUv);
                half4 mask = materialMask * _AnimateMask;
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
                float bend = 0.55 + sin(time * 1.3 + map.x * 17.0) * 0.31
                    + sin(time * 2.2 + map.y * 11.0) * 0.14;
                // Only very strong wind moves the crown as a whole. In a normal
                // breeze the branch weights move the painted tips individually.
                float crownGust = smoothstep(0.88, 0.995, gust);
                float bendPixels = 9.2 * crownGust * bend;
                float2 crown = YardDownwind * bendPixels * mask.a;
                float2 branches = 0.0;
                float exposure = YardWindExposure(mapPixel);
                UNITY_BRANCH
                if (_AnimateVegetation > 0.5)
                {
                    half4 branch = tex2D(_VegetationWind, mapUv);
                    UNITY_BRANCH
                    if (branch.r > 0.006)
                        branches = VegetationBend(branch, mapPixel, time, gust, exposure);
                }
                float day = _YardState.y;
                float nightDetail = 1.0 - smoothstep(0.0, 0.61, day);
                float2 pixelFootprint = fwidth(uv);
                float2 detailRadius = clamp(pixelFootprint * lerp(0.72, 0.87, nightDetail),
                    _PlatePixel.xy, _PlatePixel.xy * 3.0);
                float foliage = 0.0;
                UNITY_BRANCH
                if (_RecoverFoliage > 0.5 && _Detail > 0.0)
                    foliage = tex2D(_FoliageMask, mapUv).r;
                // Inverse sampling moves the painted tip downwind on screen. Map y points
                // down, while the tile's texture v coordinate points up.
                float2 treeMotion = crown + branches;
                uv += edge * (refraction - float2(treeMotion.x, -treeMotion.y) * _PlatePixel.xy);

                float2 coveragePx = pixelFootprint / _PlatePixel.xy;
                float2 sampleUv = FoliageSample(uv, max(coveragePx.x, coveragePx.y), foliage * edge);
                half4 art = PaintedDetail(sampleUv, detailRadius, edge, nightDetail, foliage);
                half3 color = art.rgb;
                float nightFoliage = foliage * nightDetail * edge;
                UNITY_BRANCH
                if (nightFoliage > 0.02)
                    color = RestoreFoliageTexture(color, sampleUv, detailRadius * 1.34, nightFoliage);
                UNITY_BRANCH
                if (_DrawSnowBanks > 0.5)
                    color = SnowBankArt(mapPixel, color, materialMask.b);
                UNITY_BRANCH
                if (_DrawSaunaPath > 0.5)
                {
                    half packed = tex2D(_SaunaPath, mapUv).r * materialMask.b;
                    color *= 1.0 - 0.106 * packed;
                }
                UNITY_BRANCH
                if (_DrawFootprints > 0.5 && materialMask.b > 0.01)
                    color = BootImpression(color, map, materialMask.b);
                float glint = mask.r * (wave * 0.015 + smoothstep(0.27, 0.90, wave * 0.67 + chop * 0.33) * 0.075);
                color += glint * lerp(0.32, 1.0, day) * half3(0.61, 0.81, 1.0);
                UNITY_BRANCH
                if (_AnimateMask > 0.5)
                {
                    float travel = _YardState.w;
                    float2 wind = PowderWindCoordinates(mapPixel);
                    // The plates already paint the shadows. Direct sun lights the
                    // powder on bright snow, while the shadowed areas get ambient light.
                    float sun = smoothstep(0.52, 0.93, day);
                    half3 painted = art.rgb;
                    float blueCast = painted.b - painted.r;
                    float groundSun = smoothstep(0.60, 0.84, painted.r)
                        * (1.0 - smoothstep(0.13, 0.26, blueCast));
                    float iceSun = smoothstep(0.55, 0.80, painted.r)
                        * (1.0 - smoothstep(0.23, 0.42, blueCast));
                    UNITY_BRANCH
                    if (mask.g > 0.004)
                        color = IcePowder(color, wind, mask.g, travel, gust, sun * iceSun, day);
                    UNITY_BRANCH
                    if (mask.b > 0.004)
                        color = GroundPowder(color, wind, mask.b, exposure, travel, gust, sun * groundSun, day);

                    const half3 sunCrystal = half3(1.0, 0.992, 0.978);
                    float surfaceLight = sun * saturate(groundSun * (mask.b + mask.a * 0.19) + iceSun * mask.g * 0.33);
                    float crystal = SunlitSnowGlint(mapPixel, time, travel) * surfaceLight * (0.56 + 0.40 * gust);
                    color = lerp(color, sunCrystal, crystal);

                    UNITY_BRANCH
                    if (gust > 0.16)
                    {
                        half3 ambientCrystal = lerp(half3(0.30, 0.42, 0.62), half3(0.95, 0.97, 1.0), day);
                        UNITY_BRANCH
                        if (_DrawSnowBanks > 0.5 && mask.b > 0.004)
                        {
                            float plume = SnowBankPowder(mapPixel, wind, gust, travel) * mask.b;
                            color = lerp(color, ambientCrystal, plume * (0.06 + 0.55 * sun * groundSun));
                        }
                        UNITY_BRANCH
                        if (_AnimateVegetation > 0.5)
                        {
                            float2 airborne = VegetationPowder(mapPixel, wind, time, gust, travel, exposure);
                            half3 moonlitPowder = half3(0.50, 0.64, 0.86);
                            half3 foliageCrystal = lerp(moonlitPowder, half3(0.97, 0.985, 1.0), day);
                            float amount = airborne.x * (0.19 + 0.19 * sun) + airborne.y * (0.33 + 0.43 * sun);
                            color = lerp(color, foliageCrystal, saturate(amount));
                        }
                    }

                    UNITY_BRANCH
                    if (_DrawRoofPowder > 0.5)
                        color = WindblownRoof(color, mapUv, mapPixel, travel, gust, sun, day);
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
