// A picture taken in the light it was lit with, brought down to what a screen can show. What's see-through in it stays so,
// which the camera's own grading doesn't manage.
Shader "HockeyGM/Tone"
{
    Properties { _MainTex ("Picture", 2D) = "black" {} _Exposure ("Exposure", Float) = 1 }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _Exposure;
            v2f_img Vert(appdata_img v) { return vert_img(v); }

            // Straight until a little over half, then a long shoulder: white cloth keeps its folds.
            float3 Curve(float3 x)
            {
                const float from = 0.52, room = 0.47;
                float3 over = max(x - from, 0);
                return min(x, from) + room * (over / (over + room * 1.15));
            }

            float4 Frag(v2f_img i) : SV_Target
            {
                float2 d = _MainTex_TexelSize.xy * 0.5;
                float4 sum = 0;
                float all = 0;
                // Brightest spots count for less, or the edge of a highlight crawls.
                for (int k = 0; k < 4; k++)
                {
                    float4 c = tex2D(_MainTex, i.uv + d * float2(k & 1 ? 1 : -1, k & 2 ? 1 : -1));
                    float w = 1 / (1 + max(c.r, max(c.g, c.b)));
                    sum += float4(c.rgb * w, 0);
                    sum.a += saturate(c.a) * 0.25;
                    all += w;
                }
                float3 c = max(sum.rgb / all, 0) * _Exposure;
                // Half by its brightness and half by each colour: strong light washes a colour out a little, as film does, and doesn't turn it.
                float l = max(dot(c, float3(0.2126, 0.7152, 0.0722)), 1e-4);
                float3 one = c * (Curve(l.xxx).x / l), each = Curve(c);
                return float4(saturate(lerp(one, each, 0.65)), sum.a);
            }
            ENDHLSL
        }
    }
}
