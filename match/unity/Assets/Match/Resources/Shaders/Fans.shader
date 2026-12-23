// The people in the seats (Fans.cs). Each one is read from a list: where he sits, which figure he is, what he wears. He's bent
// here: he shifts about in his seat, watches the puck, and when the home team scores he claps or jumps up with his arms in the air.
Shader "HockeyGM/Fans"
{
    Properties
    {
        _Zones("What he's made of", 2D) = "black" {}
        _Shape("Which way it faces, and the dark in the folds", 2D) = "bump" {}
        _Dim("Light in the stands", Range(0,2)) = 0.5
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        HLSLINCLUDE
        #include "Surface.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _Zones_ST, _Shape_ST;
        float _Dim;
        CBUFFER_END
        TEXTURE2D(_Zones); SAMPLER(sampler_Zones);
        TEXTURE2D(_Shape); SAMPLER(sampler_Shape);
        float4 _CrowdColours[8];
        float4 _CrowdMood;   // x: how far up the home fans are (0 to 1), y: seconds, z: the visitors' fans, w: how much light there is
        float4 _CrowdWatch;  // where the puck is
        struct Fan { float3 at; float turned, size, own; uint figure, visitor; uint shirt, trim, skin, hair; uint trousers, a, b, c; };
        StructuredBuffer<Fan> _Fans;
        StructuredBuffer<uint> _Order;
        StructuredBuffer<float4> _Frames;
        uint _First, _Poses;

        struct Attributes { float3 at : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; float3 bones : TEXCOORD1; uint id : SV_InstanceID; };

        float Dice(float a, float b) { return frac(sin(a * 91.7 + b * 47.31) * 4375.85); }

        float3x4 Bone(uint figure, uint pose, float3 b)
        {
            uint at = (figure * _Poses + pose) * 33;
            uint i = at + (uint)(b.x + 0.5) * 3, j = at + (uint)(b.y + 0.5) * 3;
            float3x4 m = float3x4(_Frames[i], _Frames[i + 1], _Frames[i + 2]);
            if (b.z > 0.001) m = lerp(m, float3x4(_Frames[j], _Frames[j + 1], _Frames[j + 2]), b.z);
            return m;
        }

        // Ways to sit: mostly hands in the lap; the rest lean, fold their arms, talk.
        uint Sitting(float r)
        {
            return r < 0.30 ? 0 : r < 0.46 ? 1 : r < 0.62 ? 2 : r < 0.72 ? 3 : r < 0.80 ? 4 : r < 0.88 ? 5 : 6;
        }

        // Where a corner of him is now, and how to turn what hangs there.
        void Bent(Attributes v, Fan f, out float3 at, out float3x3 turn)
        {
            float t = _CrowdMood.y, own = f.own;
            float up = f.visitor ? _CrowdMood.z : _CrowdMood.x;
            // Not everybody gets up, and nobody at the same moment. The rest clap in their seats.
            float rise = smoothstep(0, 1, saturate((up * 1.7 - frac(own * 7.31) * 0.95) * 2.2));
            float clap = saturate(up * 3 - frac(own * 5.7)) * (1 - rise);
            float every = 9 + 11 * frac(own * 3.3), when = t / every + own * 57, slot = floor(when);
            float k = smoothstep(0, 1, saturate(frac(when) * every / 0.9));
            float3x4 m = lerp(Bone(f.figure, Sitting(Dice(own, slot - 1)), v.bones), Bone(f.figure, Sitting(Dice(own, slot)), v.bones), k);
            float beat = 0.5 + 0.5 * sin(t * (15 + 5 * frac(own * 13.7)) + own * 90);
            if (clap > 0.001) m = lerp(m, lerp(Bone(f.figure, 7, v.bones), Bone(f.figure, 8, v.bones), beat), clap);
            float hop = 0;
            if (rise > 0.001)
            {
                float kind = frac(own * 17.3);
                uint a = kind < 0.42 ? 9 : kind < 0.72 ? 11 : kind < 0.93 ? 13 : 15, b = kind < 0.42 ? 10 : kind < 0.72 ? 12 : kind < 0.93 ? 14 : 15;
                float pump = kind >= 0.42 && kind < 0.72 ? beat : 0.5 + 0.5 * sin(t * (6 + 3 * frac(own * 3.7)) + own * 40);
                m = lerp(m, lerp(Bone(f.figure, a, v.bones), Bone(f.figure, b, v.bones), pump), rise);
                hop = kind < 0.42 ? rise * 0.13 * abs(sin(t * (3 + 1.4 * frac(own * 3.7)) + own * 40)) : 0;
            }
            float3 p = mul(m, float4(v.at, 1));
            turn = (float3x3)m;
            float s, c;
            // His head follows the play.
            float3 to = _CrowdWatch.xyz - f.at;
            float look = atan2(to.x, to.z) - f.turned;
            look = clamp(atan2(sin(look), cos(look)), -1.0, 1.0) * (0.55 + 0.35 * frac(own * 23.1));
            if ((uint)(v.bones.y + 0.5) == 2)
            {
                float a = look * v.bones.z;
                sincos(a, s, c);
                float3 neck = mul(m, float4(0, 0.588, -0.008, 1)); // where chest and head meet: the same for both
                float3x3 r = float3x3(c, 0, s, 0, 1, 0, -s, 0, c);
                p = mul(r, p - neck) + neck;
                turn = mul(r, turn);
            }
            // Breathing, shifting his weight.
            p.x += sin(t * (0.5 + frac(own * 5.1)) + own * 60) * 0.012 * saturate(p.y - 0.5);
            sincos(f.turned, s, c);
            float3x3 way = float3x3(c, 0, s, 0, 1, 0, -s, 0, c);
            at = f.at + mul(way, p * f.size) + float3(0, hop, 0);
            turn = mul(way, turn);
        }
        ENDHLSL
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            struct Varyings
            {
                float4 clip : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 at : TEXCOORD1;
                float3 x : TEXCOORD2;
                float3 y : TEXCOORD3;
                float3 z : TEXCOORD4;
                nointerpolation uint who : TEXCOORD5;
            };
            half3 Colour(uint c)
            {
                if (c >> 24) return _CrowdColours[c & 7].rgb;
                return SRGBToLinear(half3(c & 255, (c >> 8) & 255, (c >> 16) & 255) / 255.0);
            }
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.who = _Order[_First + v.id];
                float3x3 turn;
                Bent(v, _Fans[o.who], o.at, turn);
                o.clip = TransformWorldToHClip(o.at);
                o.uv = v.uv;
                o.x = float3(turn._m00, turn._m10, turn._m20);
                o.y = float3(turn._m01, turn._m11, turn._m21);
                o.z = float3(turn._m02, turn._m12, turn._m22);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                Fan f = _Fans[i.who];
                half4 what = SAMPLE_TEXTURE2D(_Zones, sampler_Zones, i.uv);
                half4 shape = SAMPLE_TEXTURE2D(_Shape, sampler_Shape, i.uv);
                float3 q = shape.xyz * 2 - 1; // right, ahead, up
                float3 n = normalize(i.x * q.x + i.z * q.y + i.y * q.z);
                half shirt = saturate(1 - what.r - what.g - what.b - what.a);
                half3 c = Colour(f.shirt) * shirt + Colour(f.trim) * what.r + Colour(f.skin) * what.g + Colour(f.hair) * what.b + Colour(f.trousers) * what.a;
                half dark = shape.a * 2;
                c *= dark;
                // The ice is the lamp: people near it are lit from below and in front, and it falls off up the stands.
                float3 ice = float3(clamp(i.at.x, -26, 26), 2, clamp(i.at.z, -11, 11)) - i.at;
                float far = length(ice);
                float3 to = ice / far;
                half soft = what.g * 0.22; // light gets round a cheek
                float glow = saturate((dot(n, to) * 0.62 + 0.38 + soft) / (1 + soft)) * 15 / (15 + far);
                float top = saturate(n.y * 0.5 + 0.5);
                float3 light = glow * float3(0.94, 0.98, 1.06) + top * top * 0.42 * float3(0.80, 0.88, 1.08);
                // Down between the seats it's dark.
                light *= lerp(0.30, 1, saturate((i.at.y - f.at.y - 0.20) / 0.55));
                float3 view = GetWorldSpaceNormalizeViewDir(i.at);
                half shine = pow(saturate(dot(n, normalize(to + view))), 24) * (what.g * 0.10 + what.b * 0.10 + 0.012) * 15 / (15 + far);
                half rim = pow(1 - saturate(dot(n, view)), 4) * 0.10 * saturate(n.y + 0.3);
                return half4((c * light + (shine + rim * c) * dark) * _Dim * _CrowdMood.w, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Vert(Attributes v) : SV_POSITION
            {
                float3 at;
                float3x3 turn;
                Bent(v, _Fans[_Order[_First + v.id]], at, turn);
                return TransformWorldToHClip(at);
            }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            struct Seen { float4 clip : SV_POSITION; float3 normal : TEXCOORD0; };
            Seen Vert(Attributes v)
            {
                Seen o;
                float3 at;
                float3x3 turn;
                Bent(v, _Fans[_Order[_First + v.id]], at, turn);
                o.clip = TransformWorldToHClip(at);
                o.normal = mul(turn, v.normal);
                return o;
            }
            half4 Frag(Seen i) : SV_Target { return half4(normalize(i.normal), 0); }
            ENDHLSL
        }
    }
}
