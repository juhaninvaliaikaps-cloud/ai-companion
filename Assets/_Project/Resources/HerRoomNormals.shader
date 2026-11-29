// JUH-259: makes a normal map from a Her Room picture on the GPU (one Graphics.Blit per picture).
// Same kernel as RoomNormalMap.NormalAt in Core: a height from the luminance (where the picture
// is), plus a bulge from its alpha sampled a few texels apart so a silhouette rounds off at its
// edge, then Sobel slopes into a tangent-space normal (x right, y up, z out), stored as 0..1.
Shader "Hidden/Happi/HerRoomNormals"
{
    Properties
    {
        _MainTex ("Picture", 2D) = "white" {}
        _LumaStrength ("Luminance relief", Float) = 2.2
        _EdgeStrength ("Edge rounding", Float) = 1.6
        _EdgeStep ("Edge sample step (texels)", Float) = 3
    }

    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _LumaStrength;
            float _EdgeStrength;
            float _EdgeStep;

            float Luma(float3 c)
            {
                return dot(c, float3(0.299, 0.587, 0.114));
            }

            float4 Tap(float2 uv, float2 offset)
            {
                return tex2Dlod(_MainTex, float4(saturate(uv + offset * _MainTex_TexelSize.xy), 0, 0));
            }

            void Sobel(float2 uv, float step, bool alpha, out float gx, out float gy)
            {
                float h[9];
                int k = 0;
                [unroll] for (int dy = -1; dy <= 1; dy++)
                {
                    [unroll] for (int dx = -1; dx <= 1; dx++)
                    {
                        float4 c = Tap(uv, float2(dx, dy) * step);
                        h[k++] = alpha ? c.a : Luma(c.rgb);
                    }
                }

                // h: 0 = bottom left, 2 = bottom right, 6 = top left, 8 = top right (texture rows go up).
                gx = ((h[8] + 2 * h[5] + h[2]) - (h[6] + 2 * h[3] + h[0])) / (8 * step);
                gy = ((h[6] + 2 * h[7] + h[8]) - (h[0] + 2 * h[1] + h[2])) / (8 * step);
            }

            float4 frag(v2f_img input) : SV_Target
            {
                float lx, ly, ax, ay;
                Sobel(input.uv, 1, false, lx, ly);
                Sobel(input.uv, _EdgeStep, true, ax, ay);
                float a = Tap(input.uv, 0).a;
                float gx = lx * _LumaStrength * a + ax * _EdgeStrength;
                float gy = ly * _LumaStrength * a + ay * _EdgeStrength;
                float3 n = normalize(float3(-gx, -gy, 1));
                return float4(n * 0.5 + 0.5, a);
            }
            ENDCG
        }
    }
}
