// People holding their phones up in the dark: a small light each, that sways a little, and not everybody has one up.
Shader "HockeyGM/Phones"
{
    Properties
    {
        _On("How many are up", Range(0,1)) = 1
        [MainColor] _BaseColor("Colour", Color) = (1.9,2.1,2.4,1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+10" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half _On;
            CBUFFER_END
            // uv: which corner; own: his number, 0 to 1
            struct Attributes { float4 at : POSITION; float2 uv : TEXCOORD0; float2 own : TEXCOORD1; };
            struct Varyings { float4 clip : SV_POSITION; float2 uv : TEXCOORD0; half bright : TEXCOORD1; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                float own = v.own.x, t = _Time.y;
                float3 at = TransformObjectToWorld(v.at.xyz);
                at.x += 0.10 * sin(t * (1.1 + own) + own * 40);
                at.y += 0.05 * sin(t * (1.7 + own) + own * 90);
                o.clip = TransformWorldToHClip(at);
                // As big as it is, but never smaller than can be seen.
                float2 px = 2 / _ScaledScreenParams.xy;
                float size = max(0.10 * abs(UNITY_MATRIX_P._m11) / o.clip.w, 2.6 * px.y);
                o.clip.xy += (v.uv * 2 - 1) * size * float2(_ScaledScreenParams.y / _ScaledScreenParams.x, _ProjectionParams.x < 0 ? -1 : 1) * o.clip.w;
                o.uv = v.uv * 2 - 1;
                o.bright = smoothstep(0, 0.05, _On - v.own.y) * (0.75 + 0.25 * sin(t * (2 + 3 * own) + own * 70));
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half r = saturate(1 - dot(i.uv, i.uv));
                return half4(_BaseColor.rgb * (r * r * i.bright), 1);
            }
            ENDHLSL
        }
    }
}
