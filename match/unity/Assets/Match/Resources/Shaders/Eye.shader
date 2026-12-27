// An eyeball: the white with its veins, the iris in fibres with a dark rim, the pupil, all under a wet clear skin.
Shader "HockeyGM/Eye"
{
    Properties
    {
        [MainColor] _BaseColor("His eyes", Color) = (0.25, 0.42, 0.55, 1)
        _Gaze("Looking", Vector) = (0, 0, 0, 0)
        _Pupil("Pupil", Range(0.1, 0.4)) = 0.19
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        HLSLINCLUDE
        #include "Lamps.hlsl"
        CBUFFER_START(UnityPerMaterial)
        half4 _BaseColor;
        float4 _Gaze;
        half _Pupil;
        CBUFFER_END
        ENDHLSL
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include_with_pragmas "Lights.hlsl"
            struct Attributes { float4 at : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 clip : SV_POSITION; float2 uv : TEXCOORD0; float3 at : TEXCOORD1; float3 normal : TEXCOORD2; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.at = TransformObjectToWorld(v.at.xyz);
                o.clip = TransformWorldToHClip(o.at);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.uv = v.uv;
                return o;
            }
            struct Seen { float3 n, view, albedo; float iris, ndv, open; };
            void Lit(Light l, inout float3 sum, Seen s)
            {
                float3 lamp = l.color * l.distanceAttenuation * lerp(l.shadowAttenuation, 1, 0.12);
                float b = dot(s.n, l.direction);
                sum += s.albedo * lerp(saturate((b + 0.25) / 1.25), saturate(b * 0.6 + 0.4), s.iris) * lamp * s.open;
                float3 h = SafeNormalize(l.direction + s.view);
                float ndl = saturate(b);
                if (ndl > 0) sum += min(6, PI * (0.03 + 0.97 * pow(1 - saturate(dot(l.direction, h)), 5)) * Ggx(saturate(dot(s.n, h)), 0.14) * SmithOver4(ndl, s.ndv, 0.14)) * ndl * lamp * sqrt(s.open);
            }
            float Hash(float x) { return frac(sin(x * 127.1) * 43758.5453); }
            float Fibre(float a, float n)
            {
                a = a / (2 * PI) + 0.5;
                float x = a * n, i = floor(x), f = frac(x);
                return lerp(Hash(fmod(i, n)), Hash(fmod(i + 1, n)), f * f * (3 - 2 * f));
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = (i.uv - 0.5) * 2 - _Gaze.xy;
                half3 own = lerp(dot(_BaseColor.rgb, half3(0.3, 0.59, 0.11)).xxx, _BaseColor.rgb, 0.68) * 0.8;
                float r = length(p), a = atan2(p.y, p.x), edge = fwidth(r) + 0.012;
                const float IRIS = 0.485;
                float k = r / IRIS;
                float fibres = 0.55 * Fibre(a + 0.10 * sin(k * 9), 46) + 0.45 * Fibre(a + 3, 97);
                float3 iris = own * (0.45 + 0.95 * fibres * smoothstep(0.35, 0.7, k));
                iris = lerp(iris, iris * float3(1.5, 1.15, 0.65), smoothstep(0.72, 0.42, k) * 0.7);
                iris *= 1 - 0.80 * smoothstep(0.80, 1.0, k);
                iris *= smoothstep(_Pupil / IRIS - 0.02, _Pupil / IRIS + 0.05, k);
                float3 white = lerp(float3(0.33, 0.295, 0.27), float3(0.29, 0.16, 0.135), saturate(pow(abs(i.uv.x - 0.5) * 2, 3) * 0.8));
                white *= 0.94 + 0.06 * Fibre(a * 3, 60);
                Seen s;
                s.iris = 1 - smoothstep(IRIS - edge, IRIS + edge, r);
                s.albedo = lerp(white, iris, s.iris);
                float3 n = normalize(i.normal);
                InputData d = LitBy(i.at, n, i.clip);
                s.n = n;
                s.view = d.viewDirectionWS;
                s.ndv = saturate(dot(n, s.view)) + 1e-3;
                // His lids and lashes shade the ball, the upper most.
                float y = (i.uv.y - 0.5) * 2;
                s.open = (1 - 0.80 * smoothstep(-0.02, 0.42, y)) * (1 - 0.35 * smoothstep(-0.18, -0.42, y)) * (1 - 0.35 * smoothstep(0.6, 1.0, abs(i.uv.x - 0.5) * 2));
                float3 sum = 0;
                LAMPS(d, s, sum)
                sum += 0.70 * s.albedo * SampleSH(n) * s.open; // in the shade of the brow
                float f = 0.03 + 0.5 * pow(1 - s.ndv, 5);
                sum += f * 1.2 * GlossyEnvironmentReflection(reflect(-s.view, n), i.at, 0.08, 1, d.normalizedScreenSpaceUV) * s.open;
                return half4(sum, 1);
            }
            ENDHLSL
        }
        UsePass "HockeyGM/Gear/ShadowCaster"
        UsePass "HockeyGM/Gear/DepthOnly"
        UsePass "HockeyGM/Gear/DepthNormals"
    }
}
