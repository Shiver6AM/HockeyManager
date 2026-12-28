// Light you can see in the air: a lamp's beam in the haze, or a picture thrown on the ice. It only ever adds.
Shader "HockeyGM/Beam"
{
    Properties
    {
        [MainColor] _BaseColor("Colour", Color) = (1,1,1,1)
        [NoScaleOffset] _BaseMap("Picture", 2D) = "white" {}
        [Toggle] _Picture("A picture on the ice, not a beam", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+20" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off
            Offset -1, -1
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half _Picture;
            CBUFFER_END
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            struct Attributes { float4 at : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 clip : SV_POSITION; float3 at : TEXCOORD0; float3 normal : TEXCOORD1; float2 uv : TEXCOORD2; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.at = TransformObjectToWorld(v.at.xyz);
                o.clip = TransformWorldToHClip(o.at);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.uv = v.uv;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                if (_Picture > 0.5)
                {
                    half4 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                    return half4(c.rgb * c.a * _BaseColor.rgb, 1);
                }
                // Thin at its edges and thick through the middle; bright at the lamp, gone before it lands.
                float3 v = GetWorldSpaceNormalizeViewDir(i.at);
                half edge = abs(dot(normalize(i.normal), v));
                half along = saturate(i.uv.y);
                half haze = 0.8 + 0.2 * sin(i.at.x * 1.3 + i.at.y * 0.9 + _Time.y * 0.7) * sin(i.at.z * 1.1 - _Time.y * 0.5);
                return half4(_BaseColor.rgb * (edge * edge * haze * pow(1 - along, 1.6)), 1);
            }
            ENDHLSL
        }
    }
}
