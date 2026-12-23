// The people in the seats, all in a few meshes: who each one is comes in his corners' second set of coordinates, and he gets up,
// throws his arms in the air, claps or just shifts about in the vertex shader. Lit by what spills off the ice.
Shader "HockeyGM/Crowd"
{
    Properties
    {
        _Dim("Light in the stands", Range(0,2)) = 0.5
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        HLSLINCLUDE
        #include "Surface.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float _Dim;
        CBUFFER_END
        float4 _CrowdColours[8];
        float4 _CrowdMood;   // x: how far up the home fans are (0 to 1), y: seconds, z: the visitors' fans, w: how much light there is
        struct Attributes
        {
            float4 at : POSITION;
            float3 normal : NORMAL;
            float4 who : TEXCOORD0;   // which colour (0 to 7, or 8 and up: his own, in the vertex colour), his moment, arm (0 to 1), 1 a visitors' fan
            half4 own : COLOR;
        };
        struct Varyings { float4 clip : SV_POSITION; half3 colour : TEXCOORD0; float3 normal : TEXCOORD1; float3 at : TEXCOORD2; };

        float3 Moved(Attributes v)
        {
            float3 p = v.at.xyz;
            float t = _CrowdMood.y, own = v.who.y;
            float up = v.who.w > 0.5 ? _CrowdMood.z : _CrowdMood.x;
            // Not everybody gets up, and nobody at the same moment.
            up = saturate(up * 1.7 - frac(own * 7.31) * 0.7);
            float hop = abs(sin(t * (5.6 + 1.9 * frac(own * 3.7)) + own * 40));
            p.y += up * (0.16 + 0.16 * hop) * (v.own.a > 0.5 ? 1 : 0);
            p.y += v.who.z * up * (0.95 + 0.14 * hop); // hands in the air
            // Sitting: leaning, talking, reaching for a drink.
            float sway = sin(t * (0.5 + frac(own * 5.1)) + own * 60) * 0.018 * (v.own.a > 0.5 ? 1 : 0);
            p.xz += sway;
            return p;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.at = TransformObjectToWorld(Moved(v));
                o.clip = TransformWorldToHClip(o.at);
                o.normal = TransformObjectToWorldNormal(v.normal);
                int k = (int)(v.who.x + 0.5);
                o.colour = k < 8 ? _CrowdColours[k].rgb * (0.7 + 0.6 * frac(v.who.y * 11.3)) : v.own.rgb;
                if (v.own.a > 0.5) o.colour *= v.own.a * v.own.a;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                // The ice is the lamp: people near it are lit from below and in front, and it falls off up the stands.
                float3 n = normalize(i.normal);
                float3 ice = float3(clamp(i.at.x, -26, 26), 2, clamp(i.at.z, -11, 11)) - i.at;
                float far = length(ice);
                float glow = saturate(dot(n, ice / far) * 0.6 + 0.4) * 15 / (15 + far);
                float top = saturate(n.y * 0.5 + 0.5) * 0.30;
                float3 light = glow * float3(0.94, 0.98, 1.06) + top * float3(0.75, 0.85, 1.1);
                return half4(i.colour * light * _Dim * _CrowdMood.w, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Vert(Attributes v) : SV_POSITION { return TransformObjectToHClip(Moved(v)); }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            struct Seen { float4 clip : SV_POSITION; float3 normal : TEXCOORD0; };
            Seen Vert(Attributes v) { Seen o; o.clip = TransformObjectToHClip(Moved(v)); o.normal = TransformObjectToWorldNormal(v.normal); return o; }
            half4 Frag(Seen i) : SV_Target { return half4(normalize(i.normal), 0); }
            ENDHLSL
        }
    }
}
