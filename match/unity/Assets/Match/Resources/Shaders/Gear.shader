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
        _Sewn("As high as sewing goes (m)", Float) = 0
        [NoScaleOffset] _Front("Crest, close up", 2D) = "black" {}
        [NoScaleOffset] _Letters("Back and sleeve, close up", 2D) = "black" {}
        _Close("Has: crest, letters; crest from (cm)", Vector) = (0,0,0,0)
        [NoScaleOffset] _Twill("Twill: slope xy, height z", 2D) = "black" {}
        _TwillSize("Twill repeats every (m)", Float) = 0.007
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
        float4 _Close;
        half _Smoothness, _Metallic, _MicroShade, _Fuzz, _Coat, _Through;
        float _MicroSize, _MicroDeep, _FoldSize, _FoldDeep, _Sewn, _TwillSize, _Snow, _Cull;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_Micro); SAMPLER(sampler_Micro);
        TEXTURE2D(_Folds); SAMPLER(sampler_Folds);
        TEXTURE2D(_Front); SAMPLER(sampler_Front);
        TEXTURE2D(_Letters);
        TEXTURE2D(_Twill);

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

        // A sweater's picture: its colour, and in alpha what it's made of there and how high (match/core/Design/Needle.cs). Where there's a
        // sharper picture of that part of him (TeamKit), that one. The body is 138 x 80 cm in the lower 60% of the sheet, a sleeve 60 x 62 in the top 38%.
        half4 Sweater(float2 uv, float2 dx, float2 dy)
        {
            if (_Close.x > 0)
            {
                bool body = uv.y < 0.6;
                float2 per = body ? float2(138, -80 / 0.6) : float2(120, -62 / 0.38);
                float2 cm = body ? float2(frac(uv.x) * 138, (0.6 - uv.y) * 80 / 0.6) : float2(frac(uv.x * 2) * 60, (1 - uv.y) * 62 / 0.38);
                float4 from = body ? cm.x > 69 ? float4(79.5, _Close.z, 48, 0) : float4(10.5, 14, 48, 0) : float4(20, 10.5, 20, 0);
                float2 at = float2((cm.x - from.x) / from.z, (cm.y - from.y) / 48);
                if (all(at > 0.004) && all(at < 0.996) && (body && cm.x > 69 || _Close.y > 0))
                {
                    float2 k = per / float2(from.z, 48);
                    if (body && cm.x > 69) return SAMPLE_TEXTURE2D_GRAD(_Front, sampler_Front, float2(at.x, 1 - at.y), dx * k * float2(1, -1), dy * k * float2(1, -1));
                    float2 strip = body ? float2(0, 924.0 / 1344) : float2(932.0 / 1344, 412.0 / 1344);
                    k *= float2(strip.y, -1);
                    return SAMPLE_TEXTURE2D_GRAD(_Letters, sampler_Front, float2(strip.x + at.x * strip.y, 1 - at.y), dx * k, dy * k);
                }
            }
            return SAMPLE_TEXTURE2D_GRAD(_BaseMap, sampler_BaseMap, uv, dx, dy);
        }

        // The slope pictures hold heights per repeat.
        #define SLOPE 1.0

        float3 Textured(Varyings i, half made, out float hollow)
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
                // Twill where something's cut out and sewn on, and only the thread itself where it's stitched.
                float knit = 1 - smoothstep(0.17, 0.27, made);
                if (knit > 0)
                {
                    float4 m = Laid(TEXTURE2D_ARGS(_Micro, sampler_Micro), i.rest, rn, _MicroSize) * knit;
                    slope += m.xyz * SLOPE * _MicroDeep / _MicroSize * seen;
                    hollow += saturate(-m.w) * _MicroShade * seen;
                }
                if (knit < 1)
                {
                    per = max(length(rx), length(ry)) / _TwillSize;
                    seen = saturate(1.6 - per * 2.6) * (1 - knit) * (1 - smoothstep(0.60, 0.70, made));
                    float4 m = Laid(TEXTURE2D_ARGS(_Twill, sampler_Micro), i.rest, rn, _TwillSize);
                    slope += m.xyz * SLOPE * 0.00012 / _TwillSize * seen;
                    hollow += saturate(-m.w) * 0.22 * seen;
                }
            }
            float dx = dot(slope, rx), dy = dot(slope, ry);
            if (_Sewn > 0)
            {
                // Numbers, letters and stripes are sewn on: their edges stand up a little, and so does every stitch.
                float2 ux = ddx(i.uv), uy = ddy(i.uv);
                float2 t = max(0.35 / float2(1024 * 138 / 46, 1024 * 80 / 28.8), 0.5 * (abs(ux) + abs(uy)));
                float x = Sweater(i.uv + float2(t.x, 0), ux, uy).a - Sweater(i.uv - float2(t.x, 0), ux, uy).a;
                float y = Sweater(i.uv + float2(0, t.y), ux, uy).a - Sweater(i.uv - float2(0, t.y), ux, uy).a;
                float2 g = float2(x, y) / (2 * t) * _Sewn;
                dx += dot(g, ux);
                dy += dot(g, uy);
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
                half4 cloth = _Sewn > 0 ? Sweater(i.uv, ddx(i.uv), ddy(i.uv)) : half4(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb, 0);
                float3 n = Textured(i, cloth.a, hollow);
                SurfaceData s = (SurfaceData)0;
                s.albedo = cloth.rgb * _BaseColor.rgb;
                s.metallic = _Metallic;
                // Twill has a sheen and thread more of one; the knit has none.
                s.smoothness = _Smoothness + 0.20 * smoothstep(0.17, 0.27, cloth.a) + 0.14 * smoothstep(0.60, 0.70, cloth.a);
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
                    float speck = Laid(TEXTURE2D_ARGS(_Folds, sampler_Folds), i.rest, normalize(i.restNormal + 1e-5), 0.016).w;
                    float low = saturate((_Snow - i.rest.y) / _Snow);
                    float snow = low * low * smoothstep(0.15, 0.6, speck + 0.35 * low);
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
                    c.rgb += _Fuzz * (1 - 0.7 * smoothstep(0.17, 0.27, cloth.a)) * pow(1 - ndv, 3.5) * lit * lerp(s.albedo, 1, 0.12) * s.occlusion;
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
