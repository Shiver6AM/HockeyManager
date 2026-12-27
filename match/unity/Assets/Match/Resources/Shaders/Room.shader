// The dressing room for a club: match/art/build_room.py's picture of it with the club's things black, and what each of those
// things adds, times the club's colour for it. Then Blender's film. Drawn once, over a whole picture (Gm/Room.cs).
Shader "HockeyGM/Room"
{
    Properties
    {
        [NoScaleOffset] _Base("The room", 2D) = "black" {}
        [NoScaleOffset] _Shelf("What the shelves add", 2D) = "black" {}
        [NoScaleOffset] _Carpet("What the carpet adds", 2D) = "black" {}
        [NoScaleOffset] _Shirt("What the sweaters add", 2D) = "black" {}
        [NoScaleOffset] _Gear("What helmets, gloves and skates add; where the sweaters are", 2D) = "black" {}
        [NoScaleOffset] _Sheet("Which part of the sheet of sweaters", 2D) = "black" {}
        [NoScaleOffset] _Look("Film", 2D) = "white" {}
        [NoScaleOffset] _Cloth("The sheet of sweaters", 2D) = "gray" {}
        [NoScaleOffset] _Crest("The crest on the carpet", 2D) = "black" {}
        [NoScaleOffset] _Screen("The screen", 2D) = "black" {}
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment Frag
            #include "UnityCG.cginc"
            sampler2D _Base, _Shelf, _Carpet, _Shirt, _Gear, _Sheet, _Look, _Cloth, _Crest, _Screen;
            float4 _Sheet_TexelSize, _Cloth_TexelSize;
            float3 _Wall, _Helmets, _Gloves, _Skates, _ShirtMean; // linear
            float4 _CrestAt[3], _ScreenAt[3];

            // Where a point of the picture is on something flat in the room.
            float2 On(float4 at[3], float2 uv)
            {
                float3 p = float3(uv, 1);
                return float2(dot(at[0].xyz, p), dot(at[1].xyz, p)) / dot(at[2].xyz, p);
            }

            // How much of the picture's point is on it, with a soft edge.
            float Inside(float2 at)
            {
                float2 soft = max(fwidth(at), 1e-5), in2 = saturate((0.5 - abs(at - 0.5)) / soft + 0.5);
                return in2.x * in2.y;
            }

            float3 Film(float3 light)
            {
                const float n = 48;
                float3 t = saturate((log2(max(light, 0) + exp2(-9)) + 9) / 14) * (n - 1);
                float slice = min(floor(t.b), n - 2);
                float2 at = float2((t.r + 0.5) / (n * n), (t.g + 0.5) / n);
                float3 a = tex2Dlod(_Look, float4(at.x + slice / n, at.y, 0, 0)).rgb, b = tex2Dlod(_Look, float4(at.x + (slice + 1) / n, at.y, 0, 0)).rgb;
                return GammaToLinearSpace(lerp(a, b, t.b - slice));
            }

            float4 Frag(v2f_img i) : SV_Target
            {
                float2 uv = i.uv, px = _Sheet_TexelSize.xy;
                float4 gear = tex2D(_Gear, uv);
                // A sweater's picture is drawn much smaller here: how much is told by the points next to this one, unless they're on another.
                float2 s = tex2Dlod(_Sheet, float4(uv, 0, 0)).rg;
                #define NEXT(x, y) length((tex2Dlod(_Sheet, float4(uv + px * float2(x, y), 0, 0)).rg - s) * _Cloth_TexelSize.zw)
                float across = min(NEXT(1, 0), NEXT(-1, 0)), up = min(NEXT(0, 1), NEXT(0, -1));
                float3 cloth = tex2Dlod(_Cloth, float4(s, 0, log2(max(max(across, up), 1)) - 0.4)).rgb;
                float2 c = On(_CrestAt, uv), v = On(_ScreenAt, uv);
                float4 crest = tex2D(_Crest, c);
                crest.a *= Inside(c);
                float3 light = tex2D(_Base, uv).rgb
                    + tex2D(_Shelf, uv).rgb * _Wall * 0.75
                    + tex2D(_Carpet, uv).rgb * lerp(_Wall, crest.rgb, crest.a)
                    + tex2D(_Shirt, uv).rgb * lerp(_ShirtMean, cloth, gear.a);
                float3 more = gear.rgb * gear.rgb * 4;
                light += more.r * _Helmets + more.g * _Gloves + more.b * _Skates;
                light += tex2D(_Screen, v).rgb * Inside(v) * 0.95;
                return float4(Film(light), 1);
            }
            ENDHLSL
        }
    }
}
