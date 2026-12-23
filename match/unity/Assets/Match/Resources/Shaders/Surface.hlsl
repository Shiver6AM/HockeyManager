#ifndef HOCKEY_SURFACE
#define HOCKEY_SURFACE
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

// Bend a normal by the slope of a height (metres) across the screen: no tangents needed, so it works on any mesh.
float3 Bump(float3 n, float3 at, float dhdx, float dhdy)
{
    float3 dx = ddx(at), dy = ddy(at);
    float3 r1 = cross(dy, n), r2 = cross(n, dx);
    float det = dot(dx, r1);
    float3 slope = sign(det) * (dhdx * r1 + dhdy * r2);
    return normalize(abs(det) * n - slope);
}

InputData LitBy(float3 at, float3 n, float4 clip)
{
    InputData i = (InputData)0;
    i.positionWS = at;
    i.positionCS = clip;
    i.normalWS = n;
    i.viewDirectionWS = GetWorldSpaceNormalizeViewDir(at);
    i.shadowCoord = TransformWorldToShadowCoord(at);
    i.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(clip);
    i.bakedGI = SampleSH(n);
    i.shadowMask = half4(1, 1, 1, 1);
    return i;
}
#endif
