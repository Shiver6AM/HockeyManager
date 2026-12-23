// A lit room behind a pane of glass or a doorway, worked out per pixel: walls, ceiling lights, a screen on the far wall and people
// standing about, all where they'd be if the room were there. One flat face per room, its picture coordinates 0 to 1 across it.
Shader "HockeyGM/Rooms"
{
    Properties
    {
        _Light("How bright", Range(0,3)) = 0.6
        _Deep("Metres deep", Range(1,12)) = 4
        _Bar("A ledge and people at the front", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Surface.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _Light, _Deep, _Bar;
            CBUFFER_END
            struct Attributes { float4 at : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 clip : SV_POSITION; float3 at : TEXCOORD0; float2 uv : TEXCOORD1; float3 normal : TEXCOORD2; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.at = TransformObjectToWorld(v.at.xyz);
                o.clip = TransformWorldToHClip(o.at);
                o.uv = v.uv;
                o.normal = TransformObjectToWorldNormal(v.normal);
                return o;
            }
            float Dice(float2 p) { return frac(sin(dot(p, float2(91.7, 47.31))) * 4375.85); }
            float Box(float2 p, float2 c, float2 r, float soft) { float2 d = abs(p - c) - r; return saturate(0.5 - max(d.x, d.y) / soft); }

            // Somebody seen through the glass: head and shoulders, turned a little.
            float Somebody(float2 p, float tall, float soft)
            {
                float head = length((p - float2(0, tall - 0.13)) / float2(0.085, 0.12)) - 1;
                float neck = max(abs(p.x) - 0.055, abs(p.y - (tall - 0.26)) - 0.08) / 0.1;
                float2 b = p - float2(0, tall - 0.75);
                float trunk = length(max(abs(b) - float2(0.10, 0.32), 0)) / 0.14 - 1;
                return saturate(0.5 - min(min(head, neck), trunk) * 0.1 / soft);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                // The room's own axes and its size, from how the face lies.
                float3 p1 = ddx(i.at), p2 = ddy(i.at);
                float2 u1 = ddx(i.uv), u2 = ddy(i.uv);
                float det = u1.x * u2.y - u2.x * u1.y;
                det = abs(det) < 1e-12 ? 1e-12 : det;
                float3 across = (p1 * u2.y - p2 * u1.y) / det, up = (p2 * u1.x - p1 * u2.x) / det;
                float w = length(across), h = length(up);
                across /= w;
                up /= h;
                float3 n = normalize(i.normal);
                float3 look = normalize(i.at - GetCameraPositionWS());
                float3 d = float3(dot(look, across), dot(look, up), max(1e-3, -dot(look, n)));
                float3 p = float3(i.uv.x * w, i.uv.y * h, 0);
                float room = Dice(round((i.at - across * p.x - up * p.y).xz * 2));
                float soft = max(0.012, 1.2 * length(fwidth(i.at)));
                float3 far = float3(d.x > 0 ? (w - p.x) / d.x : -p.x / min(d.x, -1e-5), d.y > 0 ? (h - p.y) / d.y : -p.y / min(d.y, -1e-5), _Deep / d.z);
                float t = min(far.x, min(far.y, far.z));
                float3 q = p + d * t;
                half3 wall = lerp(half3(0.42, 0.33, 0.24), half3(0.30, 0.31, 0.34), step(0.6, frac(room * 7.7)));
                half3 c;
                float lamps = 0;
                if (t == far.z)
                {
                    c = wall * (0.55 + 0.45 * q.y / h);
                    c *= 1 - 0.5 * Box(q.xy, float2(w * 0.5, h * 0.18), float2(w * 0.5, h * 0.18), 0.03) * (1 - _Bar * 0.4); // panelling
                    float tv = Box(q.xy, float2(w * (0.3 + 0.4 * frac(room * 3.1)), h * 0.66), float2(0.55, 0.31), soft);
                    c = lerp(c, half3(0.35, 0.62, 0.95) * (0.7 + 0.5 * frac(room * 13)), tv * 0.9);
                    float door = Box(q.xy, float2(w * 0.86, h * 0.36), float2(0.42, h * 0.36), soft);
                    c = lerp(c, half3(0.10, 0.075, 0.055), door * 0.8);
                }
                else if (t == far.y)
                {
                    if (d.y > 0)
                    {
                        float2 s = frac(q.xz / float2(1.3, 1.1)) - 0.5;
                        lamps = saturate((0.17 - length(s * float2(1.3, 1.1))) / 0.05 + 0.5);
                        c = half3(0.36, 0.33, 0.29);
                    }
                    else c = half3(0.13, 0.10, 0.09);
                }
                else c = wall * (0.45 + 0.35 * q.y / h) * (1 - 0.35 * q.z / _Deep);
                c = c * (1.15 - 0.45 * q.z / _Deep) + lamps * half3(2.6, 2.2, 1.6);
                // People, between here and the far wall.
                for (int k = 0; k < 5; k++)
                {
                    float r = frac(room * (17.1 + 9.7 * k)), z = lerp(0.35, min(_Deep * 0.75, 3.0), frac(r * 31.7));
                    if (r > 0.80) continue;
                    float3 s = p + d * (z / d.z) + float3(0, 0.55 * _Bar, 0); // (a window starts above the floor)
                    if (z / d.z > t) continue;
                    float x = w * (0.10 + 0.80 * frac(r * 5.3 + k * 0.23));
                    float on = Somebody(float2(s.x - x, s.y), 1.42 + 0.22 * frac(r * 11.9), soft);
                    half3 who = lerp(half3(0.10, 0.10, 0.13), half3(0.34, 0.30, 0.28), frac(r * 43.7)) * (0.6 + 0.4 * s.y / h);
                    who = s.y > 1.42 + 0.22 * frac(r * 11.9) - 0.24 ? half3(0.42, 0.28, 0.21) * (0.4 + 0.5 * frac(r * 71.0)) : who;
                    c = lerp(c, who, on);
                }
                // The ledge along the front, with the ice's light on it.
                c = lerp(c, half3(0.055, 0.06, 0.075), Box(p.xy, float2(w * 0.5, 0), float2(w, 0.10), soft) * _Bar);
                // The glass gives back a little of the bright ice.
                float edge = pow(1 - saturate(d.z), 3);
                c = c * _Light * (0.55 + 0.6 * frac(room * 5.9)) + half3(0.05, 0.06, 0.075) * (0.25 + edge) * _Bar;
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
