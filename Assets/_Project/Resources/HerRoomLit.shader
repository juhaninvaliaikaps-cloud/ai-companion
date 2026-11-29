// JUH-259: Her Room's lit look, for the room's RawImages (shell, furniture, her and the player).
// It stays a UI shader on the room's own canvas: no 2D renderer, no engine lights, nothing on
// the desktop overlay. The picture's normal map (made on the GPU from the art, HerRoomNormals)
// is lit by the lamp (a point light) and the low sun (a warm patch from the window across the
// floor), set from code, over an ambient colour that comes in as the vertex colour (the clock's
// tint, deepened at night). At midday both are off, so the day matches the layers.
// Room positions come from a matrix the view sets each frame (world -> room fractions, y down).
Shader "Happi/UI/HerRoomLit"
{
    Properties
    {
        [PerRendererData] _MainTex ("Picture", 2D) = "white" {}
        _NormalTex ("Normals (made on the GPU)", 2D) = "bump" {}
        _Wrap ("Soft wrap of the light", Range(0, 1)) = 0.45
        _Relief ("Relief strength", Range(0, 2)) = 1
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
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
            sampler2D _NormalTex;
            half _Wrap;
            half _Relief;

            // Like UI/Default: the canvas can ask for vertex colours to be read as gamma, so the
            // ambient tint means the same here as on the layers' default UI shader.
            float _UIVertexColorAlwaysGammaSpace;

            // Set by HerRoomLitShading (globals, so every room picture shares them).
            float4x4 _HerRoomWorldToRoom;
            float4 _HerRoomLight0Pos;   // the lamp: xyz = room position (x right, y down, z up from the picture), w = radius
            float4 _HerRoomLight0Color; // rgb = colour times intensity
            float4 _HerRoomLight1Pos;   // the low sun: xyz = where it shines from (for the shading direction)
            float4 _HerRoomLight1Color;
            float4 _HerRoomHearthPos;
            float4 _HerRoomHearthColor;
            float _HerRoomAspect;       // JUH-266: the room's width over its height (v2: 1494 / 1052), so point lights fall off round
            float4 _HerRoomSunPatch;    // its patch on the floor: xy = near end (under the window), zw = far end
            float4 _HerRoomSunWidth;    // x = half-width at the near end, y = at the far end

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 room : TEXCOORD1;
                half4 color : COLOR0;
            };

            Varyings vert(appdata_full input)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(input.vertex);
                output.uv = input.texcoord.xy;
                float4 world = mul(unity_ObjectToWorld, input.vertex);
                output.room = mul(_HerRoomWorldToRoom, world).xy;
                output.color = input.color;
                if (_UIVertexColorAlwaysGammaSpace > 0.5 && !IsGammaSpace())
                    output.color.rgb = GammaToLinearSpace(output.color.rgb);
                return output;
            }

            half Wrapped(half3 normal, float3 toLight)
            {
                return saturate((dot(normal, normalize(toLight)) + _Wrap) / (1 + _Wrap));
            }

            // The low sun's warm patch: brightest along the line from the window to the far end,
            // soft at its sides, fading in at the window and out toward the far end.
            half3 SunPatch(float2 room, half3 normal)
            {
                float2 a = _HerRoomSunPatch.xy;
                float2 ab = _HerRoomSunPatch.zw - a;
                float t = dot(room - a, ab) / max(dot(ab, ab), 1e-5);
                float tc = saturate(t);
                float width = lerp(_HerRoomSunWidth.x, _HerRoomSunWidth.y, tc);
                float d = length(room - (a + ab * tc)) / max(width, 1e-4);
                float across = saturate(1 - d * d);
                across *= across;
                float along = smoothstep(-0.04, 0.1, t) * (1 - smoothstep(0.7, 1.0, t)) * lerp(1, 0.6, tc);
                float3 toLight = float3(_HerRoomLight1Pos.x - room.x, room.y - _HerRoomLight1Pos.y, _HerRoomLight1Pos.z);
                return _HerRoomLight1Color.rgb * across * along * Wrapped(normal, toLight);
            }

            half3 PointLight(float4 light, float4 color, float2 room, half3 normal)
            {
                // A light that was never set (radius 0) adds nothing.
                if (light.w <= 0)
                    return 0;
                // Into the picture's tangent space: room y goes down, texture y goes up. JUH-266: x is
                // measured in heights (times the room's aspect), so the lamp and the fire fall off round
                // in the wide room instead of 1.42 times wider than tall. Unset (0) counts as square.
                float aspect = _HerRoomAspect > 0 ? _HerRoomAspect : 1;
                float3 toLight = float3((light.x - room.x) * aspect, room.y - light.y, light.z);
                float flat = length(toLight.xy);
                float t = saturate(1 - (flat / light.w) * (flat / light.w));
                float falloff = t * t;
                return color.rgb * falloff * Wrapped(normal, toLight);
            }

            half4 frag(Varyings input) : SV_Target
            {
                half4 albedo = tex2D(_MainTex, input.uv);
                half3 n = tex2D(_NormalTex, input.uv).xyz * 2 - 1;
                n.xy *= _Relief;
                n = normalize(n);

                half3 light = input.color.rgb
                    + PointLight(_HerRoomLight0Pos, _HerRoomLight0Color, input.room, n)
                    + SunPatch(input.room, n)
                    + PointLight(_HerRoomHearthPos, _HerRoomHearthColor, input.room, n);
                half alpha = albedo.a * input.color.a;
                return half4(albedo.rgb * light * alpha, alpha);
            }
            ENDCG
        }
    }
}
