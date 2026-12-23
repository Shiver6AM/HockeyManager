// The ice, and the paint under it. _Mirror is the rink seen from below by IceMirror's camera, which is what the ice gives back;
// the scratches break it up and the further something stands above the ice, the softer it is.
Shader "HockeyGM/Ice"
{
    Properties
    {
        [MainTexture] _BaseMap("Paint", 2D) = "white" {}
        [MainColor] _BaseColor("Colour", Color) = (1,1,1,1)
        [NoScaleOffset] _Cuts("Skate marks: slope xy, depth z", 2D) = "gray" {}
        _CutsSize("Skate marks repeat every (m)", Float) = 15
        _Gloss("Reflects", Range(0,1)) = 1
        _Smoothness("Smoothness", Range(0,1)) = 0.8
        [Enum(UnityEngine.Rendering.BlendMode)] _Src("Src", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _Dst("Dst", Float) = 0
        _ZWrite("Z", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Cull Off

        HLSLINCLUDE
        #include "Surface.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST;
        half4 _BaseColor;
        float _CutsSize;
        half _Gloss, _Smoothness;
        float _Src, _Dst, _ZWrite;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_Cuts); SAMPLER(sampler_Cuts);
        TEXTURE2D(_Mirror); SAMPLER(sampler_Mirror);
        float _MirrorOn;
        struct Attributes { float4 at : POSITION; float2 uv : TEXCOORD0; };
        struct Varyings { float4 clip : SV_POSITION; float2 uv : TEXCOORD0; float3 at : TEXCOORD1; };
        Varyings Vert(Attributes v)
        {
            Varyings o;
            o.at = TransformObjectToWorld(v.at.xyz);
            o.clip = TransformWorldToHClip(o.at);
            o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_Src] [_Dst]
            ZWrite [_ZWrite]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include_with_pragmas "Lights.hlsl"

            half4 Frag(Varyings i) : SV_Target
            {
                half4 paint = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                float3 cut = SAMPLE_TEXTURE2D(_Cuts, sampler_Cuts, i.at.xz / _CutsSize).xyz * 2 - 1;
                float3 fine = SAMPLE_TEXTURE2D(_Cuts, sampler_Cuts, i.at.zx / (_CutsSize * 0.31) + 0.37).xyz * 2 - 1;
                float3 slope = float3(cut.x + 0.5 * fine.x, 0, cut.y + 0.5 * fine.y);
                float3 n = normalize(float3(-slope.x * 0.10, 1, -slope.z * 0.10));
                float scraped = saturate(cut.z * 1.2) + 0.5 * saturate(fine.z * 1.2);

                // The cuts are full of shaved ice: grey on clean ice, pale over the paint.
                SurfaceData s = (SurfaceData)0;
                s.albedo = lerp(paint.rgb, float3(0.72, 0.77, 0.83), saturate(scraped * 0.42));
                s.smoothness = lerp(_Smoothness, 0.35, saturate(scraped));
                s.occlusion = 1;
                s.alpha = 1;
                InputData d = LitBy(i.at, n, i.clip);
                BRDFData b;
                half alpha = 1;
                InitializeBRDFData(s.albedo, 0, 0, s.smoothness, alpha, b);
                AmbientOcclusionFactor ao = CreateAmbientOcclusionFactor(d.normalizedScreenSpaceUV, 1);
                Light sun = GetMainLight(d.shadowCoord, d.positionWS, d.shadowMask);
                // Light gets into the ice and comes back out, so a shadow on it is never black.
                float3 shade = lerp(float3(0.36, 0.44, 0.56), 1, sun.shadowAttenuation);
                float3 c = s.albedo * (d.bakedGI * ao.indirectAmbientOcclusion + sun.color * shade * saturate(sun.direction.y));
                // (No glint from it: it stands for all the lamps, and those are in the reflection, where they really hang.)
                #if defined(_ADDITIONAL_LIGHTS)
                InputData inputData = d; // (the light loop's macros look for this name)
                uint count = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(count)
                    Light l = GetAdditionalLight(lightIndex, i.at, d.shadowMask);
                    c += LightingPhysicallyBased(b, l, n, d.viewDirectionWS);
                LIGHT_LOOP_END
                #endif

                if (_Gloss > 0)
                {
                    float2 uv = d.normalizedScreenSpaceUV;
                    uv.x = 1 - uv.x;
                    float ndv = saturate(d.viewDirectionWS.y);
                    float f = 0.035 + 0.965 * pow(1 - ndv, 5);
                    f = saturate(f * 1.15 + 0.012);
                    float3 r = 0;
                    if (_MirrorOn > 0)
                    {
                        // Rough ice smears what it reflects up and down more than across.
                        float2 off = -slope.xz * 0.012;
                        float lod = lerp(1.2, 3.4, ndv * ndv) + 1.6 * saturate(scraped); // seen from above, what it shows is the far-off roof
                        [unroll] for (int k = -2; k <= 2; k++)
                            r += SAMPLE_TEXTURE2D_LOD(_Mirror, sampler_Mirror, uv + off + float2(0, k * 0.0045), lod + abs(k) * 0.35).rgb * (k == 0 ? 0.3 : abs(k) == 1 ? 0.22 : 0.13);
                    }
                    else r = GlossyEnvironmentReflection(reflect(-d.viewDirectionWS, n), i.at, 1 - s.smoothness, 1, d.normalizedScreenSpaceUV);
                    r = r / (1 + max(r.r, max(r.g, r.b)) * 0.35); // the lamps don't burn holes in it
                    c = c * (1 - f * _Gloss) + r * f * _Gloss * (1 - 0.6 * saturate(scraped));
                }
                return half4(c, paint.a);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            ZWrite [_ZWrite]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite [_ZWrite]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target { return half4(0, 1, 0, 0); }
            ENDHLSL
        }
    }
}
