#ifndef WARZONE_SURFACE_INCLUDED
#define WARZONE_SURFACE_INCLUDED

float4 _WZFlashArea;
half4 _WZFlashTint;

// URP's mobile GGX model, shared by the runtime model loader and the HD kit.
// No screen texture, depth pre-pass or additional-light loop is required.
half3 WZShade(half3 albedo, half metallic, half smoothness, half ao,
              half3 normalWS, float3 positionWS, bool useProbe, half cloudLight)
{
    half3 view = SafeNormalize(GetWorldSpaceViewDir(positionWS));
    Light sun = GetMainLight(TransformWorldToShadowCoord(positionWS), positionWS, half4(1,1,1,1));
    sun.color *= cloudLight;
    BRDFData brdf;
    half alpha = 1;
    // Limit sub-pixel highlights on glossy normal maps at grazing angles.
    half3 dx = ddx(normalWS);
    half3 dy = ddy(normalWS);
    half variance = min(.075h, .15h * (dot(dx,dx) + dot(dy,dy)));
    half roughness = 1.0h - saturate(smoothness);
    smoothness = 1.0h - sqrt(saturate(roughness * roughness + variance));
    InitializeBRDFData(albedo, saturate(metallic), half3(0,0,0), smoothness, alpha, brdf);

    half3 diffuse = SampleSH(normalWS);
    half3 reflection = reflect(-view, normalWS);
    // The island uses a mesh dome. Keep a sky/ground gradient where no probe is baked.
    half3 irradiance = diffuse * lerp(.52h, 1.12h, saturate(.5h + .5h * reflection.y));
    if (useProbe)
        irradiance = max(irradiance * .5h, GlossyEnvironmentReflection(reflection, brdf.perceptualRoughness, 1.0h));
    half grazing = Pow4(1.0h - saturate(dot(normalWS, view)));
    half3 indirect = EnvironmentBRDF(brdf, diffuse, irradiance, grazing);
    half3 result = LightingPhysicallyBased(brdf, sun, normalWS, view) + indirect * ao;
    UNITY_BRANCH if (_WZFlashTint.w > 0)
    {
        float3 delta = _WZFlashArea.xyz - positionWS;
        float d2 = max(dot(delta,delta),.001);
        half attenuation = saturate(1.0 - d2 * _WZFlashArea.w);
        half facing = saturate(dot(normalWS,delta*rsqrt(d2)));
        result += (brdf.diffuse+.22h*brdf.specular)*_WZFlashTint.rgb*(facing*attenuation*attenuation);
    }
    return result;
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

half3 WZNormal(half3 n, half4 t, half3 mapped, half strength)
{
    half3 tangent = t.xyz - n * dot(n,t.xyz);
    if (dot(tangent,tangent) < .0001h || abs(t.w) < .5h) return n;
    tangent = normalize(tangent);
    half3 b = cross(n,tangent) * t.w;
    return normalize(max(mapped.z,.05h)*n + strength*(mapped.x*tangent + mapped.y*b));
}
#endif
