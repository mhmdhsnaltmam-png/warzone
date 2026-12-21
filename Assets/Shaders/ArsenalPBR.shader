Shader "WarZone/ArsenalPBR"
{
    Properties
    {
        [MainTexture] _BaseMap("Color", 2D) = "white" {}
        _Finish("Machined metal", 2D) = "gray" {}
        _DetailNormal("Tangent normal", 2D) = "bump" {}
        _RoughMetal("Roughness G Metallic B", 2D) = "white" {}
        [HideInInspector] _Lens("Glass", Float) = 0
        [HideInInspector] _Src("Source", Float) = 1
        [HideInInspector] _Dst("Destination", Float) = 0
        [HideInInspector] _ZWrite("Depth", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            Blend [_Src] [_Dst]
            ZWrite [_ZWrite]
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_Finish); SAMPLER(sampler_Finish);
            TEXTURE2D(_DetailNormal); SAMPLER(sampler_DetailNormal);
            TEXTURE2D(_RoughMetal); SAMPLER(sampler_RoughMetal);
            half _Lens;
            struct Input
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                float2 uv : TEXCOORD0;
                half4 factors : TEXCOORD1;
                half4 color : COLOR;
            };
            struct Varying
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half4 tangent : TEXCOORD2;
                float2 uv : TEXCOORD3;
                half4 factors : TEXCOORD4;
                half4 color : COLOR;
                float3 finish : TEXCOORD5;
            };
            Varying Vert(Input v)
            {
                Varying o;
                o.world = TransformObjectToWorld(v.vertex.xyz);
                o.pos = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.tangent = half4(TransformObjectToWorldDir(v.tangent.xyz,false),v.tangent.w*GetOddNegativeScale());
                o.uv = v.uv;
                // Object-space grain stays fixed as the gun rotates in the light.
                o.finish = float3((v.vertex.zy + v.vertex.xx * float2(.76,-.59)) * 8, abs(v.normal.x));
                o.color = v.color;
                o.factors = v.factors;
                return o;
            }
            half4 Frag(Varying i, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
            {
                half3 n = normalize(i.normal);
                half3 albedo = i.color.rgb;
                half2 mr = i.factors.xy;
                half3 emission = 0;
                if (i.factors.z > .5h)
                {
                    albedo *= SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb;
                    half3 mask = SAMPLE_TEXTURE2D(_RoughMetal,sampler_RoughMetal,i.uv).rgb;
                    mr *= mask.bg;
                    // The source UVs project a side view. Avoid dragging painted details over the ends.
                    half side = smoothstep(.10h,.62h,i.finish.z);
                    emission = albedo * (mask.r * side * .22h);
                    half luma = dot(albedo,half3(.2126h,.7152h,.0722h));
                    half3 steel = half3(.045h,.052h,.061h) + .15h*luma;
                    albedo = lerp(steel,albedo,side);
                    mr = lerp(half2(.72h,.39h),mr,side);
                    half3 t = SafeNormalize(i.tangent.xyz);
                    half3 b = cross(n,t)*i.tangent.w;
                    half3 detail = SAMPLE_TEXTURE2D(_DetailNormal,sampler_DetailNormal,i.uv).xyz*2-1;
                    n = normalize(n*max(.1h,detail.z) + (t*detail.x+b*detail.y)*i.factors.w*side);
                }
                half grain = SAMPLE_TEXTURE2D(_Finish,sampler_Finish,i.finish.xy).r - .5h;
                albedo *= 1 + grain * .31h;
                mr.y = clamp(mr.y + grain * .24h, .14h, .92h);
                if (_Lens > .5h)
                {
                    mr = half2(0, .08h);
                    albedo = half3(.045h,.094h,.12h);
                    emission = 0;
                }
                n *= IS_FRONT_VFACE(facing,1.0h,-1.0h);
                half3 view = GetWorldSpaceNormalizeViewDir(i.world);
                Light sun = GetMainLight();
                BRDFData brdf;
                half alpha = 1;
                InitializeBRDFData(albedo,mr.x,half3(0,0,0),1-saturate(mr.y),alpha,brdf);
                half3 direct = LightingPhysicallyBased(brdf,sun,n,view);
                half3 ambient = max(SampleSH(n),half3(.15h,.16h,.18h));
                half3 indirect = ambient*brdf.diffuse;
                half3 reflected = reflect(-view,n);
                half3 reflection = GlossyEnvironmentReflection(reflected,brdf.perceptualRoughness,1.0h);
                // The island can have no baked probe. Use its ambient light as a reflection floor.
                half sky = smoothstep(-.25h,.45h,reflected.y);
                reflection = max(reflection, ambient * lerp(.37h,1.05h,sky));
                half fresnel = Pow4(1-saturate(dot(n,view)));
                // Multi-surface lenses need low on-axis opacity to keep the target readable.
                if (_Lens > .5h)
                    return half4(reflection + direct * .25h + albedo, lerp(.025h,.32h,fresnel));
                return half4(direct + indirect + emission + reflection*EnvironmentBRDFSpecular(brdf,fresnel),1.0h);
            }
            ENDHLSL
        }
    }
}
