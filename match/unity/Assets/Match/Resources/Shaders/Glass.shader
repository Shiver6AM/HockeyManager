// The rink's glass, and a visor: nearly nothing looking straight through it, a mirror along it, with smudges and puck marks.
Shader "HockeyGM/Glass"
{
    Properties
    {
        [MainColor] _BaseColor("Tint and thickness", Color) = (0.8,0.9,1,0.04)
        [NoScaleOffset] _Marks("Marks", 2D) = "black" {}
        _MarksSize("Marks repeat every (m)", Float) = 3
        _Shine("Shine", Range(0,2)) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include_with_pragmas "Lights.hlsl"
            #include "Surface.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            float _MarksSize;
            half _Shine;
            CBUFFER_END
            TEXTURE2D(_Marks); SAMPLER(sampler_Marks);
            // Knocks to it lately (RinkView.Shake): where, when, how hard.
            float4 _GlassHits[4];
            float _GlassHard[4];
            /// How far the pane is out of place there, along its normal, metres.
            float Shiver(float3 at)
            {
                float d = 0;
                for (int k = 0; k < 4; k++)
                {
                    float t = _Time.y - _GlassHits[k].w;
                    if (_GlassHard[k] <= 0 || t < 0 || t > 1.6) continue;
                    float r = distance(at.xz, _GlassHits[k].xz);
                    d += _GlassHard[k] * exp(-t * 3.6) * exp(-r * r / 14) * sin(t * 62 - r * 1.5);
                }
                return d * 0.045 * saturate((at.y - 1) / 1.5); // held at the bottom
            }
            struct Attributes { float4 at : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 clip : SV_POSITION; float3 at : TEXCOORD0; float3 normal : TEXCOORD1; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.at = TransformObjectToWorld(v.at.xyz);
                o.at += TransformObjectToWorldNormal(v.normal) * Shiver(o.at);
                o.clip = TransformWorldToHClip(o.at);
                o.normal = TransformObjectToWorldNormal(v.normal);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float3 v = GetWorldSpaceNormalizeViewDir(i.at), n = normalize(i.normal);
                if (dot(n, v) < 0) n = -n;
                n = normalize(n + float3(0, Shiver(i.at) * 4 + (Shiver(i.at + float3(0.2, 0, 0.2)) - Shiver(i.at)) * 6, 0)); // what it mirrors swims
                float f = min(0.018 + 0.98 * pow(1 - saturate(dot(n, v)), 5), 0.4);
                float3 env = GlossyEnvironmentReflection(reflect(-v, n), i.at, 0.05, 1, GetNormalizedScreenSpaceUV(i.clip));
                float2 at = float2(i.at.x + i.at.z, i.at.y) / _MarksSize;
                float mark = SAMPLE_TEXTURE2D(_Marks, sampler_Marks, at).r;
                float3 light = SampleSH(n) + GetMainLight().color * 0.25;
                float body = _BaseColor.a;
                float3 c = _BaseColor.rgb * light * body + env * f * _Shine + mark * 0.05 * light;
                float3 h = SafeNormalize(GetMainLight().direction + v);
                c += _Shine * pow(saturate(dot(n, h)), 400) * 2 * GetMainLight().color;
                return half4(c, saturate(body + f * 0.5 * _Shine + mark * 0.06));
            }
            ENDHLSL
        }
    }
}
