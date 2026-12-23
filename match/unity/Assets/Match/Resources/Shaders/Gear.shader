// Everything a player wears, and anything else with a texture you could feel: a picture or a colour, then what it's made of.
// The weave, grain and folds are laid on in the shape's own rest pose (mesh channels 2 and 3, put there by Editor/PlayerModels.cs),
// so they stay put as he moves and need no unwrapping.
Shader "HockeyGM/Gear"
{
    Properties
    {
        [MainTexture] _BaseMap("Picture", 2D) = "white" {}
        [MainColor] _BaseColor("Colour", Color) = (1,1,1,1)
        _Smoothness("Smoothness", Range(0,1)) = 0.2
        _Metallic("Metal", Range(0,1)) = 0
        [NoScaleOffset] _Micro("Weave: slope xy, height z", 2D) = "black" {}
        _MicroSize("Weave repeats every (m)", Float) = 0.03
        _MicroDeep("Weave depth (m)", Float) = 0
        _MicroShade("Weave darkens its hollows", Range(0,1)) = 0.4
        [NoScaleOffset] _Folds("Folds: slope xy, height z", 2D) = "black" {}
        _FoldSize("Folds repeat every (m)", Float) = 0.6
        _FoldDeep("Fold depth (m)", Float) = 0
        _Sewn("Raised by its picture (m)", Float) = 0
        _Fuzz("Fuzz at the edges", Range(0,1)) = 0
        _Coat("Lacquer", Range(0,1)) = 0
        _Through("Light through skin", Range(0,1)) = 0
        _Snow("Snow kicked up this high (m)", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Cull [_Cull]

        HLSLINCLUDE
        #include "Surface.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST, _BaseMap_TexelSize;
        half4 _BaseColor;
        half _Smoothness, _Metallic, _MicroShade, _Fuzz, _Coat, _Through;
        float _MicroSize, _MicroDeep, _FoldSize, _FoldDeep, _Sewn, _Snow, _Cull;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_Micro); SAMPLER(sampler_Micro);
        TEXTURE2D(_Folds); SAMPLER(sampler_Folds);

        struct Attributes
        {
            float4 at : POSITION;
            float3 normal : NORMAL;
            float2 uv : TEXCOORD0;
            float3 rest : TEXCOORD2;
            float3 restNormal : TEXCOORD3;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        struct Varyings
        {
            float4 clip : SV_POSITION;
            float2 uv : TEXCOORD0;
            float3 at : TEXCOORD1;
            float3 normal : TEXCOORD2;
            float3 rest : TEXCOORD3;
            float3 restNormal : TEXCOORD4;
        };

        // A picture of slopes and heights, laid on from three sides. xyz: the slope in rest space per metre; w: the height, -1 to 1.
        float4 Laid(TEXTURE2D_PARAM(map, samp), float3 p, float3 n, float size)
        {
            float3 w = pow(abs(n), 4);
            w /= max(1e-4, w.x + w.y + w.z);
            p /= size;
            float3 a = SAMPLE_TEXTURE2D(map, samp, p.zy).xyz;
            float3 b = SAMPLE_TEXTURE2D(map, samp, p.xz).xyz;
            float3 c = SAMPLE_TEXTURE2D(map, samp, p.xy).xyz;
            float3 slope = float3(0, a.y, a.x) * w.x + float3(b.x, 0, b.y) * w.y + float3(c.xy, 0) * w.z;
            return float4(slope, a.z * w.x + b.z * w.y + c.z * w.z);
        }

        // The slope pictures hold heights per repeat.
        #define SLOPE 1.0

        float3 Textured(Varyings i, out float hollow)
        {
            float3 n = normalize(i.normal);
            float3 rn = normalize(i.restNormal + 1e-5);
            float3 rx = ddx(i.rest), ry = ddy(i.rest);
            float3 slope = 0;
            hollow = 0;
            if (_FoldDeep > 0)
            {
                float4 f = Laid(TEXTURE2D_ARGS(_Folds, sampler_Folds), i.rest, rn, _FoldSize);
                slope += f.xyz * SLOPE * _FoldDeep / _FoldSize;
                hollow += saturate(-f.w) * saturate(_FoldDeep * 60);
            }
            if (_MicroDeep > 0)
            {
                // Too small to see, it goes rather than shimmer.
                float per = max(length(rx), length(ry)) / _MicroSize;
                float seen = saturate(1.4 - per * 2.2);
                float4 m = Laid(TEXTURE2D_ARGS(_Micro, sampler_Micro), i.rest, rn, _MicroSize);
                slope += m.xyz * SLOPE * _MicroDeep / _MicroSize * seen;
                hollow += saturate(-m.w) * _MicroShade * seen;
            }
            float dx = dot(slope, rx), dy = dot(slope, ry);
            if (_Sewn > 0)
            {
                // Numbers, letters and stripes are sewn on: their edges stand up a little.
                float3 grey = float3(0.3, 0.59, 0.11);
                float2 t = _BaseMap_TexelSize.xy * 1.5;
                float x = dot(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv + float2(t.x, 0)).rgb - SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv - float2(t.x, 0)).rgb, grey);
                float y = dot(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv + float2(0, t.y)).rgb - SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv - float2(0, t.y)).rgb, grey);
                float2 g = float2(x, y) / (2 * t) * _Sewn;
                dx += dot(g, ddx(i.uv));
                dy += dot(g, ddy(i.uv));
            }
            return Bump(n, i.at, dx, dy);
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
            #include_with_pragmas "Lights.hlsl"

            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.at = TransformObjectToWorld(v.at.xyz);
                o.clip = TransformWorldToHClip(o.at);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.rest = v.rest;
                o.restNormal = v.restNormal;
                return o;
            }

            half4 Frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                if (!front) i.normal = -i.normal;
                float hollow;
                float3 n = Textured(i, hollow);
                SurfaceData s = (SurfaceData)0;
                s.albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                s.metallic = _Metallic;
                s.smoothness = _Smoothness;
                s.occlusion = saturate(1 - 0.75 * hollow);
                if (!front)
                {
                    s.albedo *= 0.4; // the inside of it: little light gets in
                    s.occlusion *= 0.5;
                }
                s.albedo *= saturate(1 - 0.30 * hollow);
                s.alpha = 1;
                s.clearCoatMask = 0;
                InputData d = LitBy(i.at, n, i.clip);
                // Snow off his own skates sticks to what's near the ice.
                if (_Snow > 0)
                {
                    float speck = Laid(TEXTURE2D_ARGS(_Folds, sampler_Folds), i.rest, normalize(i.restNormal + 1e-5), 0.09).w;
                    float snow = saturate((_Snow - i.rest.y) / _Snow) * smoothstep(0.05, 0.45, speck);
                    s.albedo = lerp(s.albedo, 0.86, snow * 0.8);
                    s.smoothness = lerp(s.smoothness, 0.15, snow);
                }
                half4 c = UniversalFragmentPBR(d, s);
                float ndv = saturate(dot(n, d.viewDirectionWS));
                Light sun = GetMainLight(d.shadowCoord);
                float3 round_ = SampleSH(n);
                if (_Fuzz > 0)
                {
                    // Cloth has a nap: it catches light along the edges of him instead of shining.
                    float3 lit = round_ + sun.color * sun.shadowAttenuation * saturate(dot(n, sun.direction) * 0.5 + 0.5);
                    c.rgb += _Fuzz * pow(1 - ndv, 3.5) * lit * lerp(s.albedo, 1, 0.12) * s.occlusion;
                }
                if (_Through > 0)
                {
                    float3 red = float3(0.55, 0.16, 0.09);
                    float wrap = saturate(dot(n, sun.direction) * 0.6 + 0.4) - saturate(dot(n, sun.direction));
                    c.rgb += _Through * red * s.albedo * (wrap * sun.color + 0.25 * round_);
                }
                if (_Coat > 0)
                {
                    // A second, glossy skin over the paint.
                    float3 g = normalize(i.normal);
                    float f = 0.04 + 0.96 * pow(1 - saturate(dot(g, d.viewDirectionWS)), 5);
                    float3 r = reflect(-d.viewDirectionWS, g);
                    c.rgb = c.rgb * (1 - f * _Coat) + f * _Coat * GlossyEnvironmentReflection(r, i.at, 0.12, 1, d.normalizedScreenSpaceUV);
                    float3 h = SafeNormalize(sun.direction + d.viewDirectionWS);
                    c.rgb += _Coat * f * 14 * pow(saturate(dot(g, h)), 260) * sun.color * sun.shadowAttenuation;
                }
                return half4(c.rgb, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection, _LightPosition;
            float4 Vert(Attributes v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 at = TransformObjectToWorld(v.at.xyz), n = TransformObjectToWorldNormal(v.normal);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 l = normalize(_LightPosition - at);
                #else
                float3 l = _LightDirection;
                #endif
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(at, n, l)));
            }
            half4 Frag() : SV_Target { return 0; }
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
            float4 Vert(Attributes v) : SV_POSITION { UNITY_SETUP_INSTANCE_ID(v); return TransformObjectToHClip(v.at.xyz); }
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
            Seen Vert(Attributes v)
            {
                Seen o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.clip = TransformObjectToHClip(v.at.xyz);
                o.normal = TransformObjectToWorldNormal(v.normal);
                return o;
            }
            half4 Frag(Seen i, bool front : SV_IsFrontFace) : SV_Target { return half4(NormalizeNormalPerPixel(front ? i.normal : -i.normal), 0); }
            ENDHLSL
        }
    }
}
