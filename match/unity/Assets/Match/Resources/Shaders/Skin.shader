// A face. Light goes into skin and comes out a little way off, redder: shadows' edges glow, thin parts (ears, the wings of the nose)
// more than thick ones. It shines twice over, broadly from the skin and tightly from the oil on it.
Shader "HockeyGM/Skin"
{
    Properties
    {
        [MainTexture] [NoScaleOffset] _BaseMap("Colour of an ordinary skin", 2D) = "white" {}
        [NoScaleOffset] _Mask("Beard, brows, lips, scalp", 2D) = "black" {}
        [Normal] [NoScaleOffset] _Bump("Pores and creases", 2D) = "bump" {}
        [MainColor] _BaseColor("His skin", Color) = (0.77, 0.60, 0.51, 1)
        _Even("How evenly dark skin is coloured", Range(0,1)) = 1
        _HairColour("His hair", Color) = (0.1, 0.07, 0.05, 1)
        _BeardColour("His beard", Color) = (0.1, 0.07, 0.05, 1)
        _Stubble("Shadow of a beard", Range(0,3)) = 0.3
        _Scalp("Hair under his hair", Range(0,1)) = 0.8
        _Brows("Brows", Range(0,1)) = 0.8
        _Deep("Bump", Range(0,2)) = 1
        _Sweat("Sweat", Range(0,1)) = 0.35
        _Flush("Flushed", Range(0,1)) = 0.3
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        HLSLINCLUDE
        #include "Lamps.hlsl"
        CBUFFER_START(UnityPerMaterial)
        half4 _BaseColor, _HairColour, _BeardColour, _BrowColour;
        half _Even, _Stubble, _Scalp, _Brows, _Deep, _Sweat, _Flush;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_Mask); SAMPLER(sampler_Mask);
        TEXTURE2D(_Bump); SAMPLER(sampler_Bump);
        struct Attributes
        {
            float4 at : POSITION;
            float3 normal : NORMAL;
            float4 tangent : TANGENT;
            float4 colour : COLOR;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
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

            struct Varyings
            {
                float4 clip : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 at : TEXCOORD1;
                float3 normal : TEXCOORD2;
                float3 tangent : TEXCOORD3;
                float open : TEXCOORD4;
            };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.at = TransformObjectToWorld(v.at.xyz);
                o.clip = TransformWorldToHClip(o.at);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.tangent = TransformObjectToWorldDir(v.tangent.xyz);
                o.uv = v.uv;
                o.open = v.colour.r;
                return o;
            }

            struct Seen
            {
                float3 n, round, view, albedo;
                float ndv, thin, shine, rough, open;
            };

            void Lit(Light l, inout float3 sum, Seen s)
            {
                float3 lamp = l.color * l.distanceAttenuation;
                float a = dot(s.round, l.direction), b = dot(s.n, l.direction);
                // Red goes furthest through it, then green, then blue: each fades past the edge of the light by that much.
                float3 wrap = float3(0.34, 0.15, 0.09) * (0.55 + 0.75 * s.thin);
                float3 soft = saturate((lerp(b, a, float3(0.75, 0.45, 0.30)) + wrap) / (1 + wrap));
                soft *= soft * (1 - 0.35 * wrap) + 0.35 * wrap;
                float3 hard = saturate(float3(b, b, b));
                float3 dark = l.shadowAttenuation;
                dark = lerp(dark, sqrt(dark), float3(0.55, 0.12, 0.05));
                sum += s.albedo * lerp(hard, soft, 0.72) * lamp * dark;
                // from behind, through ears
                sum += s.albedo * float3(0.75, 0.16, 0.07) * s.thin * s.thin * 0.45 * saturate(-a * 0.8 + 0.1) * lamp * lerp(l.shadowAttenuation, 1, 0.4);
                float ndl = saturate(b);
                if (ndl <= 0) return;
                float3 h = SafeNormalize(l.direction + s.view);
                float ndh = saturate(dot(s.n, h)), f = 0.028 + 0.972 * pow(1 - saturate(dot(l.direction, h)), 5);
                float broad = Ggx(ndh, s.rough) * SmithOver4(ndl, s.ndv, s.rough), tight = Ggx(ndh, s.rough * 0.55) * SmithOver4(ndl, s.ndv, s.rough * 0.55);
                sum += PI * f * lerp(broad, tight, 0.12 + 0.25 * _Sweat) * s.shine * ndl * lamp * l.shadowAttenuation;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 vn = normalize(i.normal);
                float3 t = normalize(i.tangent - vn * dot(i.tangent, vn));
                float3 up = cross(vn, t);
                float3 fine = UnpackNormalScale(SAMPLE_TEXTURE2D(_Bump, sampler_Bump, i.uv), _Deep);
                float3 n = normalize(t * fine.x + up * fine.y + vn * fine.z);
                half4 mask = SAMPLE_TEXTURE2D(_Mask, sampler_Mask, i.uv);
                float3 skin = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;
                // His own colour, with the reds and marks of the picture on it: they show less on dark skin.
                float3 off = skin / float3(0.560, 0.325, 0.225);
                skin = _BaseColor.rgb * pow(max(off, 0.02), _Even);
                float centre = saturate(1 - abs(i.uv.x - 0.5) * 7);
                skin = lerp(skin, skin * float3(1.12, 0.82, 0.80), _Flush * saturate(1 - abs(i.uv.y - 0.55) * 8) * centre);
                // Hair under the skin is seen through it, bluish on fair skin.
                // Short hairs darken the skin more than they colour it: painted in the hair's own colour, a fair man's stubble looks like mud.
                // Under a real beard (above 2) it is all his hair's colour, so no skin shows between the hairs.
                float under = step(2, _Stubble), grown = step(0.7, _Stubble) * (1 - under);
                float beard = saturate(mask.r * _Stubble);
                beard = lerp(beard, smoothstep(0.18, 0.95, beard) * 0.74, grown);
                float3 shaved = skin * float3(0.42, 0.46, 0.52);
                skin = lerp(skin, lerp(_BeardColour.rgb * 0.9, shaved, 0.45 * (1 - under) + 0.20 * grown), beard * lerp(0.80, 1, max(under, grown)));
                skin = lerp(skin, _BrowColour.rgb * 0.9, saturate(mask.g * _Brows));
                skin = lerp(skin, _HairColour.rgb * 0.8, saturate(mask.a * 1.25) * _Scalp);
                float hair = saturate(beard + mask.g * _Brows + mask.a * _Scalp);

                Seen s;
                InputData d = LitBy(i.at, n, i.clip);
                s.n = n;
                s.round = vn;
                s.view = d.viewDirectionWS;
                s.albedo = skin;
                s.ndv = saturate(dot(n, s.view)) + 1e-3;
                float ear = smoothstep(0.30, 0.36, abs(i.uv.x - 0.5)) * smoothstep(0.42, 0.36, abs(i.uv.x - 0.5)) * smoothstep(0.44, 0.50, i.uv.y) * smoothstep(0.70, 0.66, i.uv.y);
                s.thin = saturate(0.25 + ear);
                float tzone = centre * smoothstep(0.42, 0.5, i.uv.y);
                s.rough = lerp(0.66, 0.40, saturate(0.35 * tzone + 0.75 * _Sweat));
                s.rough = lerp(lerp(s.rough, 0.50, mask.b), 0.85, hair * 0.7);
                s.shine = (0.55 + 0.1 * mask.b + 0.9 * _Sweat) * i.open * (1 - 0.95 * hair);
                s.open = i.open;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                s.open *= GetScreenSpaceAmbientOcclusion(d.normalizedScreenSpaceUV).indirectAmbientOcclusion;
                #endif
                float3 sum = 0;
                LAMPS(d, s, sum)
                sum *= lerp(1, i.open, 0.6);
                // From all round: corners go red-brown, not grey.
                float3 shut = pow(max(s.open, 0.02), float3(0.75, 1.15, 1.30));
                sum += 1.30 * s.albedo * lerp(SampleSH(n), SampleSH(vn), float3(0.8, 0.5, 0.4)) * shut; // (the ice throws a lot of it back up)
                float f = 0.028 + 0.35 * pow(1 - s.ndv, 5);
                sum += f * s.shine * s.open * GlossyEnvironmentReflection(reflect(-s.view, n), i.at, s.rough, 1, d.normalizedScreenSpaceUV);
                return half4(sum, 1);
            }
            ENDHLSL
        }
        UsePass "HockeyGM/Gear/ShadowCaster"
        UsePass "HockeyGM/Gear/DepthOnly"
        UsePass "HockeyGM/Gear/DepthNormals"
    }
}
