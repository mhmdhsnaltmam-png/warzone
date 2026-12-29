#ifndef WARZONE_ISLAND_AIR
#define WARZONE_ISLAND_AIR
// Same drifting field as the visible dome. Projected at vertices, never a full-screen pass.
TEXTURE2D(_WZCloudField); SAMPLER(sampler_WZCloudField);
half _WZCloudGain;

float2 WZCloudUV(float3 origin, float3 ray)
{
    return origin.xz*.00042 + ray.xz*(max(40.,690.-origin.y)*.00042/(max(0.,ray.y)+.12))
        + float2(.0008,.00028)*_Time.y;
}

half WZSunlight(float3 world)
{
    half sunlight = 1.0h;
    UNITY_BRANCH if (_WZCloudGain > .001h)
    {
        float2 uv=WZCloudUV(world,_MainLightPosition.xyz);
        float density=SAMPLE_TEXTURE2D_LOD(_WZCloudField,sampler_WZCloudField,uv,1.45).r;
        sunlight = 1.0h-half(smoothstep(.44,.65,density))*_WZCloudGain;
    }
    return sunlight;
}

// This scene sets exponential fog at runtime. It starts with fog off in Main.unity,
// so do not rely on fog variants inferred from serialized scene settings.
float4 _WZAir;
half WZAir(float clipZ,float y)
{
    float depth = UNITY_Z_0_FAR_FROM_CLIPSPACE(clipZ);
    float height=max(0.,y)*.7+max(0.,_WorldSpaceCameraPos.y)*.3;
    // Preserve nearby saturation. Distant valleys accumulate more haze than ridges.
    float layer=lerp(1.04,.65,smoothstep(4.,165.,height));
    float buildup=lerp(.48,1.,smoothstep(20.,430.,depth));
    return half(depth*_WZAir.w*layer*buildup);
}

// Gentle highlight shoulder before writing to the mobile LDR target. Scale the
// complete colour to preserve hue instead of clipping the three channels separately.
half3 WZDisplay(half3 lit)
{
    half peak = max(.001h, max(lit.r, max(lit.g, lit.b)));
    half above = max(0.0h,peak-.76h);
    half compressed = min(peak,.76h) + above/(1.0h + above*4.167h);
    return lit * (compressed/peak);
}

half3 WZHaze(half3 lit,half thickness)
{
    return half3(lerp(half3(_WZAir.xyz),lit,exp2(-max(0.0h,thickness))));
}
#endif
