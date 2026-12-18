// JUH-320: UI shader for the live rig on the full-body screen. The p2l render texture is premultiplied alpha,
// so it blends with One / OneMinusSrcAlpha. Otherwise the same as UI/Default: stencil for the
// portrait's rounded Mask, RectMask2D clipping, vertex colour tint.
Shader "Happi/UI Premultiplied"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_CLIP_RECT)] _UseUIClipRect ("Use Clip Rect", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT

            struct appdata
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
            };

            sampler2D _MainTex;
            fixed4 _Color;
            float4 _ClipRect;

            v2f vert(appdata v)
            {
                v2f o;
                o.worldPosition = v.vertex;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.texcoord = v.texcoord;
                o.color = v.color * _Color;
                return o;
            }

            sampler2D _ArmSheet;
            float4 _ArmState; // side, grip, sheet available
            float4 _ArmPose;  // elbow and palm in mirrored canvas pixels

            float4 overLayer(float4 top, float4 bottom)
            {
                return top + bottom * (1 - top.a);
            }

            float4 sprite(float2 uv, float4 crop)
            {
                float2 pixel = crop.xy + saturate(uv) * crop.zw;
                float4 c = tex2D(_ArmSheet, float2(pixel.x / 1024, 1 - pixel.y / 1536));
                c.rgb *= c.a;
                return all(uv >= 0) && all(uv <= 1) ? c : 0;
            }

            float2 localPoint(float2 delta, float2 segment)
            {
                float2 axis = segment / max(.001, length(segment));
                return float2(dot(delta, float2(axis.y, -axis.x)), dot(delta, axis));
            }

            float4 reach(float2 uv, float4 body)
            {
                float side = _ArmState.x;
                float2 p = float2((uv.x - .5) * 416 * side, (1 - uv.y) * 1512);
                float2 shoulder = float2(106, 338);
                float2 elbow = _ArmPose.xy;
                float2 palm = _ArmPose.zw;
                float2 a = localPoint(p - shoulder, elbow - shoulder);
                float2 b = localPoint(p - elbow, palm - elbow);
                float up = max(1, length(elbow - shoulder));
                float down = max(1, length(palm - elbow));
                float wrist = max(1, down - min(48, down * .4));
                // Remove only the hanging arm. Keep the shoulder seam and the hip contour.
                float edge = 82 - 5 * smoothstep(464, 528, p.y);
                edge += 25 * saturate((p.y - 540) / 80);
                edge += 29 * saturate((p.y - 620) / 90);
                edge -= 3 * smoothstep(734, 762, p.y) + 15 * smoothstep(769, 845, p.y);
                float cut = smoothstep(342, 397, p.y) * (1 - step(852, p.y)) * smoothstep(edge-1, edge+1, p.x);
                float4 arm;
                if (_ArmState.z > .5)
                {
                    float2 cap = float2((a.x + 41.6) / 86.4, (a.y + 40) / (up + 45));
                    arm = sprite(cap, float4(65,84,235,566));
                    float2 fore = float2((b.x + 39 + 10 * b.y / wrist) / 88, (b.y + 8) / (wrist + 10));
                    float4 lower = sprite(fore, float4(81,616,227,556));
                    float2 hand = float2((b.x + 50 - .14 * (b.y - wrist)) / 80, (b.y - wrist + 2) / 99);
                    float4 grip = sprite(hand, float4(718,1167,202,341));
                    float4 joint = float4(.69,.36,.25,1) * (1 - smoothstep(18,21,length(p-elbow)));
                    arm = overLayer(grip, overLayer(lower, overLayer(arm, joint)));
                }
                else
                {
                    // Older local profiles only have the painted arm in the rig texture.
                    float t = saturate(b.y / down);
                    float2 src = float2(106 + a.x + 5 * a.y / up, 338 + a.y * 205 / up);
                    float2 fore = float2(111 + b.x + 40 * t + 5 * sin(t * 3.14159), 543 + b.y * 243 / down);
                    float4 upper = tex2D(_MainTex, float2(.5 + side * src.x / 416, 1 - src.y / 1512));
                    float4 lower = tex2D(_MainTex, float2(.5 + side * fore.x / 416, 1 - fore.y / 1512));
                    arm = abs(a.x) < 24 && a.y > -18 && a.y < up + 12 ? upper : 0;
                    if (abs(b.x) < 26 && b.y > -10 && fore.y < 850 && fore.x > 86 + 42 * t)
                        arm = overLayer(lower, arm);
                }
                return lerp(body, overLayer(arm, body * (1 - cut)), smoothstep(0,.22,_ArmState.y));
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 c = tex2D(_MainTex, i.texcoord);
                if (_ArmState.x != 0)
                    c = reach(i.texcoord, i.texcoord.x < 0 || i.texcoord.x > 1 ? 0 : c);
                // Premultiplied: a tint scales colour and alpha together.
                c *= i.color.a;
                c.rgb *= i.color.rgb;
                #ifdef UNITY_UI_CLIP_RECT
                c *= UnityGet2DClipping(i.worldPosition.xy, _ClipRect);
                #endif
                return c;
            }
            ENDCG
        }
    }
}
