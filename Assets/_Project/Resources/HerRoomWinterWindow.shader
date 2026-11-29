Shader "Happi/UI/HerRoomWinterWindow"
{
    Properties
    {
        [PerRendererData] _MainTex ("Winter painting", 2D) = "white" {}
        _MotionTime ("Motion time", Float) = 0
        _Darkness ("Sky darkness", Range(0, 1)) = 0
        _Aurora ("Aurora visibility", Range(0, 1)) = 0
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
            float _UIVertexColorAlwaysGammaSpace;
            float _MotionTime;
            half _Darkness;
            half _Aurora;
            static const float2 PaintingSize = float2(283, 157);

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
                if (_UIVertexColorAlwaysGammaSpace > 0.5 && !IsGammaSpace())
                    output.color.rgb = GammaToLinearSpace(output.color.rgb);
                return output;
            }

            float BranchSway(float2 p, float x, float width, float root, float crown, float phase)
            {
                float lateral = 1 - smoothstep(width * 0.45, width, abs(p.x - x));
                float height = smoothstep(root, crown, p.y) * (1 - smoothstep(crown + 2, crown + 13, p.y));
                float gust = 0.64 * sin(_MotionTime * 0.91 + phase)
                    + 0.36 * sin(_MotionTime * 1.6 + phase * 1.5);
                return lateral * height * gust;
            }

            float Cloud(float2 p, float speed, float height, float offset)
            {
                // Both ends of the repeat sit outside the room's opening.
                float centre = fmod(_MotionTime * speed + offset, 371) - 44;
                float2 q = p - float2(centre, height);
                float bank = exp2(-dot(q / float2(24, 3.6), q / float2(24, 3.6)));
                q -= float2(13, 2.8);
                float lobe = exp2(-dot(q / float2(11, 4), q / float2(11, 4)));
                return saturate(bank * 0.75 + lobe * 0.46);
            }

            float Curtain(float2 p, float phase, float height, float strength)
            {
                float x = p.x / PaintingSize.x;
                float wave = sin(x * 12 + phase) * 7 + sin(x * 25 - phase * 0.57) * 2.5;
                float bottom = height + wave + (x - 0.5) * 16;
                float distance = p.y - bottom;
                float folds = 0.57 + 0.25 * sin(x * 97 + phase * 1.4)
                    + 0.16 * sin(x * 183 - phase * 0.74);
                float vertical = smoothstep(-3, 1, distance) * exp2(-max(distance, 0) / 8);
                float endFade = smoothstep(0.08, 0.29, x) * (1 - smoothstep(0.74, 0.94, x));
                return vertical * folds * endFade * strength;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 p = input.uv * PaintingSize;
                // Weight the upper branches. The painted cabin, roots and ridgeline stay fixed.
                float wind = 2.0 * BranchSway(p, 234, 20, 50, 101, 0.8)
                    + 1.5 * BranchSway(p, 163, 16, 51, 99, 1.7);
                half4 art = tex2D(_MainTex, input.uv - float2(wind / PaintingSize.x, 0));

                // The painted blue sky keys out snow, trees and opaque clouds. The frame also
                // physically occludes this image because the window is rendered before the shell.
                half sky = smoothstep(0.19, 0.43, art.b - art.r) * smoothstep(88, 97, p.y);
                half clouds = Cloud(p, 2.1, 120, 143) * 0.24 + Cloud(p, 0.9, 132, 233) * 0.16;
                half3 outdoor = lerp(art.rgb, half3(0.83, 0.90, 0.96), saturate(sky * clouds) * lerp(1, 0.22, _Darkness));
                half3 colour = outdoor * input.color.rgb;

                float phase = _MotionTime * 0.62;
                half main = Curtain(p, phase, 106, 0.38);
                half veil = Curtain(p, phase * 0.72 + 1.8, 115, 0.22);
                // Emission is added after the clock's sky tint. The room and its lamp keep their
                // existing shading and shadows. The aurora contributes only to the outdoor image.
                const half3 green = half3(0.11, 0.83, 0.40);
                const half3 turquoise = half3(0.13, 0.52, 0.68);
                colour += _Aurora * sky * (main * green + veil * turquoise);

                half alpha = art.a * input.color.a;
                return half4(colour * alpha, alpha);
            }
            ENDCG
        }
    }
}
