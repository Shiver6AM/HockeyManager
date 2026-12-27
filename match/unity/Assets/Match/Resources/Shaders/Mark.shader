// A mark drawn over everything, in the line's own colours: where your shot is aimed (AimMark.cs).
Shader "HockeyGM/Mark"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Overlay" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 at : POSITION; half4 colour : COLOR; };
            struct Varyings { float4 clip : SV_POSITION; half4 colour : COLOR; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.clip = TransformObjectToHClip(v.at.xyz);
                o.colour = v.colour;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target { return i.colour; }
            ENDHLSL
        }
    }
}
