// A face. Light goes into skin and comes out a little way off, redder: shadows' edges glow, thin parts (ears, the wings of the nose)
// more than thick ones. It shines twice over, broadly from the skin and tightly from the oil on it.
Shader "HockeyGM/Skin"
{
    Properties
    {
        [MainTexture] [NoScaleOffset] _BaseMap("A young man's, as many times an ordinary skin's colour (a third is once)", 2D) = "gray" {}
        [NoScaleOffset] _OldMap("An older man's", 2D) = "gray" {}
        [NoScaleOffset] _Mask("Beard, brows, lips, and how far his hairline must go back before it's bare", 2D) = "black" {}
        [NoScaleOffset] _Lines("Lines and folds: the young man's, the older one's", 2D) = "gray" {}
        [NoScaleOffset] _Pores("Pores all over: slopes, hairs cut short, shine", 2D) = "gray" {}
        _Age("Weathered", Range(0,1)) = 0.3
        _Recede("How far his hairline has gone back", Range(0,1)) = 0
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
        half _Even, _Stubble, _Scalp, _Brows, _Deep, _Sweat, _Flush, _Age, _Recede;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_Mask); SAMPLER(sampler_Mask);
        TEXTURE2D(_OldMap);
        TEXTURE2D(_Lines);
        TEXTURE2D(_Pores); SAMPLER(sampler_Pores);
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
                float4 tangent : TEXCOORD3;
                float4 zone : TEXCOORD4; // how open to the light, how thin, the middle of his face, where he flushes
            };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.at = TransformObjectToWorld(v.at.xyz);
                o.clip = TransformWorldToHClip(o.at);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.tangent = float4(TransformObjectToWorldDir(v.tangent.xyz), v.tangent.w);
                o.uv = v.uv;
                o.zone = v.colour;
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
                float3 t = normalize(i.tangent.xyz - vn * dot(i.tangent.xyz, vn));
                float3 up = cross(vn, t) * i.tangent.w;
                half4 lines = SAMPLE_TEXTURE2D(_Lines, sampler_BaseMap, i.uv) * 2 - 1;
                half4 pores = SAMPLE_TEXTURE2D(_Pores, sampler_Pores, i.uv * float2(6, 4) * (i.uv.x > 0.6667 ? 2 : 1)); // (the sheet's half as wide again as it's high, and the back of his head half as fine)
                half4 mask = SAMPLE_TEXTURE2D(_Mask, sampler_Mask, i.uv);
                float2 fine = lerp(lines.xy, lines.zw, _Age) * (0.75 + 0.9 * _Age) + (pores.xy * 2 - 1) * (0.16 + 0.10 * _Age) * (1 - 0.7 * mask.b);
                float3 n = normalize(vn + (t * fine.x + up * fine.y) * _Deep);
                float3 skin = lerp(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb, SAMPLE_TEXTURE2D(_OldMap, sampler_BaseMap, i.uv).rgb, _Age);
                // His own colour, with the reds and marks of the picture on it: they show less on dark skin. The weather brings them out.
                skin = _BaseColor.rgb * pow(max(skin * 3, 0.02), _Even * (0.9 + 0.35 * _Age));
                float centre = i.zone.b;
                skin = lerp(skin, skin * float3(1.12, 0.82, 0.80), saturate(_Flush * (0.8 + 0.7 * _Age)) * i.zone.a);
                // Hair under the skin is seen through it, bluish on fair skin.
                // Short hairs darken the skin more than they colour it: painted in the hair's own colour, a fair man's stubble looks like mud.
                // Under a real beard (above 2) it is all his hair's colour, so no skin shows between the hairs.
                float under = step(2, _Stubble), grown = step(0.7, _Stubble) * (1 - under);
                float cut = pores.b; // each hair he's cut short
                float beard = saturate(mask.r * _Stubble * lerp(0.62 + 1.3 * cut, 1, under));
                beard = lerp(beard, smoothstep(0.10, 1.0, beard) * 0.70, grown);
                beard = lerp(beard, smoothstep(0.25, 0.95, mask.r) * 0.9, under);
                float3 shaved = skin * float3(0.42, 0.46, 0.52);
                skin = lerp(skin, lerp(_BeardColour.rgb * 0.9, shaved, 0.45 * (1 - under) + 0.20 * grown), beard * lerp(0.80, 1, max(under, grown)));
                skin = lerp(skin, _BrowColour.rgb * 0.9, saturate(mask.g * _Brows));
                float back = 0.5 * _Recede;
                float scalp = smoothstep(back + 0.04, back + 0.42, mask.a) * _Scalp;
                scalp *= lerp(0.72 + 0.9 * cut, 1, saturate(_Scalp * 4 - 3));
                skin = lerp(skin, _HairColour.rgb * 0.8, saturate(scalp));
                float hair = saturate(beard + mask.g * _Brows + scalp);

                Seen s;
                InputData d = LitBy(i.at, n, i.clip);
                s.n = n;
                s.round = vn;
                s.view = d.viewDirectionWS;
                s.albedo = skin;
                s.ndv = saturate(dot(n, s.view)) + 1e-3;
                s.thin = saturate(0.25 + i.zone.g) * smoothstep(0.30, 0.75, i.zone.r); // (not up his nose)
                float tzone = centre;
                s.rough = lerp(0.66, 0.40, saturate(0.35 * tzone + 0.75 * _Sweat));
                s.rough = lerp(lerp(s.rough, 0.50, mask.b), 0.85, hair * 0.7);
                s.shine = (0.55 + 0.1 * mask.b + 0.9 * _Sweat) * (0.55 + 0.6 * pores.a) * i.zone.r * (1 - 0.95 * hair);
                s.open = i.zone.r;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                s.open *= GetScreenSpaceAmbientOcclusion(d.normalizedScreenSpaceUV).indirectAmbientOcclusion;
                #endif
                float3 sum = 0;
                LAMPS(d, s, sum)
                sum *= lerp(1, i.zone.r, 0.6) * smoothstep(0.12, 0.55, i.zone.r);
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
