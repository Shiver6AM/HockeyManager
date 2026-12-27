// The stands themselves, seats and stairs and walls, in a few meshes with their colours in their corners. Lit by what spills off the
// ice. (The people are Fans.shader's.)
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
        float4 _CrowdMood;   // w: how much light there is
        struct Attributes
        {
            float4 at : POSITION;
            float3 normal : NORMAL;
            half4 own : COLOR;
        };
        struct Varyings { float4 clip : SV_POSITION; half3 colour : TEXCOORD0; float3 normal : TEXCOORD1; float3 at : TEXCOORD2; };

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
                o.at = TransformObjectToWorld(v.at.xyz);
                o.clip = TransformWorldToHClip(o.at);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.colour = v.own.rgb;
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
            float4 Vert(Attributes v) : SV_POSITION { return TransformObjectToHClip(v.at.xyz); }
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
            Seen Vert(Attributes v) { Seen o; o.clip = TransformObjectToHClip(v.at.xyz); o.normal = TransformObjectToWorldNormal(v.normal); return o; }
            half4 Frag(Seen i) : SV_Target { return half4(normalize(i.normal), 0); }
            ENDHLSL
        }
    }
}
