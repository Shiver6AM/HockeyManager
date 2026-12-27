#ifndef HOCKEY_LAMPS
#define HOCKEY_LAMPS
#include "Surface.hlsl"

// Every light that reaches a spot, for shaders that light things their own way. Define
//   void Lit(Light l, inout float3 sum, <SEEN> s)   before using LAMPS(d, s, sum).
#define LAMPS(d, s, sum) \
    { \
        Light main_ = GetMainLight(d.shadowCoord, d.positionWS, d.shadowMask); \
        Lit(main_, sum, s); \
        LAMPS_MORE(d, s, sum) \
    }

#if defined(_ADDITIONAL_LIGHTS)
    #if USE_CLUSTER_LIGHT_LOOP
        #define LAMPS_FAR(d, s, sum) \
            UNITY_LOOP for (uint far_ = 0; far_ < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); far_++) \
            { \
                Light more_ = GetAdditionalLight(far_, d.positionWS, d.shadowMask); \
                Lit(more_, sum, s); \
            }
    #else
        #define LAMPS_FAR(d, s, sum)
    #endif
    #define LAMPS_MORE(d, s, sum) \
        LAMPS_FAR(d, s, sum) \
        InputData inputData = d; \
        uint pixelLightCount = GetAdditionalLightsCount(); \
        LIGHT_LOOP_BEGIN(pixelLightCount) \
            Light near_ = GetAdditionalLight(lightIndex, d.positionWS, d.shadowMask); \
            Lit(near_, sum, s); \
        LIGHT_LOOP_END
#else
    #define LAMPS_MORE(d, s, sum)
#endif

float Ggx(float ndh, float rough)
{
    float a = rough * rough;
    a *= a;
    float k = ndh * ndh * (a - 1) + 1;
    return a / (PI * k * k);
}

float SmithOver4(float ndl, float ndv, float rough)
{
    float a = rough * rough;
    return 0.5 / max(1e-4, lerp(2 * ndl * ndv, ndl + ndv, a));
}
#endif
