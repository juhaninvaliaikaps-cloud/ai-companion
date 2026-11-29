// JUH-259: Her Room's lit look, for the room's RawImages (shell, furniture, her and the player).
// It stays a UI shader on the room's own canvas: no 2D renderer, no engine lights, nothing on
// the desktop overlay. The picture's normal map (made on the GPU from the art, HerRoomNormals)
// is lit by up to two point lights set from code (the lamp and the sun at the window), over an
// ambient colour that comes in as the vertex colour (the clock's tint, deepened at night).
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

            // Set by HerRoomLitShading (globals, so every room picture shares them).
            float4x4 _HerRoomWorldToRoom;
            float4 _HerRoomLight0Pos;   // xyz = room position (x right, y down, z up from the picture), w = radius
            float4 _HerRoomLight0Color; // rgb = colour times intensity
            float4 _HerRoomLight1Pos;
            float4 _HerRoomLight1Color;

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
                return output;
            }

            half3 PointLight(float4 light, float4 color, float2 room, half3 normal)
            {
                // Into the picture's tangent space: room y goes down, texture y goes up.
                float3 toLight = float3(light.x - room.x, room.y - light.y, light.z);
                float flat = length(toLight.xy);
                float t = saturate(1 - (flat / light.w) * (flat / light.w));
                float falloff = t * t;
                half ndl = saturate((dot(normal, normalize(toLight)) + _Wrap) / (1 + _Wrap));
                return color.rgb * falloff * ndl;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half4 albedo = tex2D(_MainTex, input.uv);
                half3 n = tex2D(_NormalTex, input.uv).xyz * 2 - 1;
                n.xy *= _Relief;
                n = normalize(n);

                half3 light = input.color.rgb
                    + PointLight(_HerRoomLight0Pos, _HerRoomLight0Color, input.room, n)
                    + PointLight(_HerRoomLight1Pos, _HerRoomLight1Color, input.room, n);
                half alpha = albedo.a * input.color.a;
                return half4(albedo.rgb * light * alpha, alpha);
            }
            ENDCG
        }
    }
}
