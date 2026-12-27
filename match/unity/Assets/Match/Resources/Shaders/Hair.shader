// Hair and beards: ribbons with locks of hairs painted on them. Each hair shines along a band across it, twice: once white off its
// surface, once in its own colour from inside. Colour R: this lock's own shade; G: how far from the root; B: how near the outside; A: its length, 1 for 400 mm.
Shader "HockeyGM/Hair"
{
    Properties
    {
        [MainTexture] [NoScaleOffset] _BaseMap("Locks", 2D) = "white" {}
        [MainColor] _BaseColor("At the root", Color) = (0.1, 0.07, 0.05, 1)
        _Tip("At the tip", Color) = (0.16, 0.11, 0.08, 1)
        _Grey("Grey hairs", Range(0,1)) = 0
        _Cut("Cut", Range(0,1)) = 0.42
        _Shine("Shine", Range(0,2)) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest" }
        Cull Off
        HLSLINCLUDE
        #include "Lamps.hlsl"
        CBUFFER_START(UnityPerMaterial)
        half4 _BaseColor, _Tip;
        half _Grey, _Cut, _Shine;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        float4 _BaseMap_TexelSize;
        struct Attributes
        {
            float4 at : POSITION;
            float3 normal : NORMAL;
            float4 tangent : TANGENT;
            float4 colour : COLOR;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        // Seen small, thin hairs would vanish: they count for more the further off they are.
        float Mip(float2 uv)
        {
            float2 dx = ddx(uv) * _BaseMap_TexelSize.zw, dy = ddy(uv) * _BaseMap_TexelSize.zw;
            return max(0, 0.5 * log2(max(dot(dx, dx), dot(dy, dy))));
        }
        float Cover(float2 uv)
        {
            float a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a;
            return a * (1 + Mip(uv) * 0.16);
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            AlphaToMask On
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
                float3 along : TEXCOORD3;
                half4 colour : TEXCOORD4;
            };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.at = TransformObjectToWorld(v.at.xyz);
                o.clip = TransformWorldToHClip(o.at);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.along = TransformObjectToWorldDir(v.tangent.xyz);
                o.uv = v.uv;
                o.colour = v.colour;
                return o;
            }
            struct Seen { float3 n, along, view, albedo; float shift, open, fine; };
            float Band(float3 t, float3 h, float power)
            {
                float d = dot(t, h);
                return pow(sqrt(saturate(1 - d * d)), power) * smoothstep(-1, 0, d);
            }
            void Lit(Light l, inout float3 sum, Seen s)
            {
                // Light gets in among hairs: a lock's shadow on the ones below is soft and full of light, or fair hair looks blotched with black.
                float3 lamp = l.color * l.distanceAttenuation * lerp(0.45, 1, l.shadowAttenuation);
                float b = dot(s.n, l.direction);
                float lit = saturate((b + 0.35) / 1.35);
                sum += s.albedo * lit * lamp * s.open;
                // light coming through from behind
                sum += s.albedo * 0.55 * pow(saturate(dot(-l.direction, s.view)), 4) * saturate(0.6 - b) * lamp * s.open;
                float3 h = SafeNormalize(l.direction + s.view);
                float white = Band(normalize(s.along + s.n * (s.shift + 0.10)), h, 95), own = Band(normalize(s.along + s.n * (s.shift - 0.12)), h, 22);
                sum += _Shine * (0.050 * white * s.fine + own * 0.55 * s.albedo) * saturate(b + 0.25) * lamp * s.open;
            }
            half4 Frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                half4 lock = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                float a = Cover(i.uv), mip = Mip(i.uv);
                // The last of a lock thins out.
                a *= saturate((1 - i.colour.g) * 4 + 0.15);
                // Its hairs don't all start on one line.
                a *= smoothstep(0, 1, (i.colour.g * i.colour.a * 400 - min(3.5, i.colour.a * 40) * lock.r) / min(1.5, i.colour.a * 30)); // (mm from the root)
                float sharp = saturate((a - _Cut) / max(fwidth(a), 0.08) + 0.5);
                // Once its hairs are finer than a pixel a lock is partly seen through, each in its own grain, not a solid leaf.
                float grain = frac(52.9829189 * frac(dot(i.clip.xy + 37 * i.colour.r, float2(0.06711056, 0.00583715))));
                a = lerp(sharp, saturate(a * 1.5 + (grain - 0.5) * 0.45), saturate((mip - 0.4) * 0.8));
                clip(a - 0.12);
                Seen s;
                InputData d = LitBy(i.at, normalize(i.normal), i.clip);
                s.n = d.normalWS;
                s.along = normalize(i.along);
                s.view = d.viewDirectionWS;
                float own = lock.r * 0.6 + i.colour.r * 0.4;
                float3 c = lerp(_BaseColor.rgb, _Tip.rgb, saturate(i.colour.g * 0.9 + (own - 0.5) * 0.5)) * (0.55 + 0.8 * own);
                float grey = step(1 - _Grey, frac(i.colour.r * 7.31 + floor(lock.r * 9) * 0.37));
                c = lerp(c, c * 0.5 + float3(0.135, 0.128, 0.12) * (0.6 + 0.6 * own), grey * 0.62);
                s.albedo = c;
                s.fine = lock.r;
                s.shift = (lock.r - 0.5) * 0.30;
                s.open = i.colour.b * (0.55 + 0.45 * lock.g);
                float3 sum = 0;
                LAMPS(d, s, sum)
                sum += c * SampleSH(s.n) * s.open * 0.9;
                return half4(sum, a);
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
            struct V { float4 clip : SV_POSITION; float2 uv : TEXCOORD0; };
            V Vert(Attributes v)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 at = TransformObjectToWorld(v.at.xyz), n = TransformObjectToWorldNormal(v.normal);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 l = normalize(_LightPosition - at);
                #else
                float3 l = _LightDirection;
                #endif
                // Pulled in a little, so that hair doesn't black out the hair beside it.
                o.clip = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(at - l * 0.006, n, l)));
                o.uv = v.uv;
                return o;
            }
            half4 Frag(V i) : SV_Target { clip(Cover(i.uv) - _Cut); return 0; }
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
            struct V { float4 clip : SV_POSITION; float2 uv : TEXCOORD0; };
            V Vert(Attributes v) { V o; UNITY_SETUP_INSTANCE_ID(v); o.clip = TransformObjectToHClip(v.at.xyz); o.uv = v.uv; return o; }
            half4 Frag(V i) : SV_Target { clip(Cover(i.uv) - _Cut); return 0; }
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
            struct V { float4 clip : SV_POSITION; float2 uv : TEXCOORD0; float3 normal : TEXCOORD1; };
            V Vert(Attributes v) { V o; UNITY_SETUP_INSTANCE_ID(v); o.clip = TransformObjectToHClip(v.at.xyz); o.uv = v.uv; o.normal = TransformObjectToWorldNormal(v.normal); return o; }
            half4 Frag(V i) : SV_Target { clip(Cover(i.uv) - _Cut); return half4(NormalizeNormalPerPixel(i.normal), 0); }
            ENDHLSL
        }
    }
}
