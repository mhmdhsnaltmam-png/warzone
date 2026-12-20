Shader "WarZone/ArsenalHD"
{
    Properties
    {
        [MainTexture] _BaseMap("Color", 2D) = "white" {}
        _DetailNormal("Tangent normal", 2D) = "bump" {}
        _RoughMetal("Roughness G Metallic B", 2D) = "white" {}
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
            TEXTURE2D(_DetailNormal); SAMPLER(sampler_DetailNormal);
            TEXTURE2D(_RoughMetal); SAMPLER(sampler_RoughMetal);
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
            };
            Varying Vert(Input v)
            {
                Varying o;
                o.world = TransformObjectToWorld(v.vertex.xyz);
                o.pos = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.tangent = half4(TransformObjectToWorldDir(v.tangent.xyz,false),v.tangent.w*GetOddNegativeScale());
                o.uv = v.uv;
                o.color = v.color;
                o.factors = v.factors;
                return o;
            }
            half4 Frag(Varying i, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
            {
                half3 n = normalize(i.normal);
                half3 albedo = i.color.rgb;
                half2 mr = i.factors.xy;
                if (i.factors.z > .5h)
                {
                    albedo *= SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb;
                    mr *= SAMPLE_TEXTURE2D(_RoughMetal,sampler_RoughMetal,i.uv).bg;
                    half3 t = SafeNormalize(i.tangent.xyz);
                    half3 b = cross(n,t)*i.tangent.w;
                    half3 detail = SAMPLE_TEXTURE2D(_DetailNormal,sampler_DetailNormal,i.uv).xyz*2-1;
                    n = normalize(n*max(.1h,detail.z) + (t*detail.x+b*detail.y)*i.factors.w);
                }
                n *= IS_FRONT_VFACE(facing,1.0h,-1.0h);
                half3 view = GetWorldSpaceNormalizeViewDir(i.world);
                Light sun = GetMainLight();
                BRDFData brdf;
                half alpha = 1;
                InitializeBRDFData(albedo,mr.x,half3(0,0,0),1-saturate(mr.y),alpha,brdf);
                half3 direct = LightingPhysicallyBased(brdf,sun,n,view);
                half3 indirect = max(SampleSH(n),half3(.15h,.16h,.18h))*brdf.diffuse;
                half3 reflection = GlossyEnvironmentReflection(reflect(-view,n),brdf.perceptualRoughness,1.0h);
                half fresnel = Pow4(1-saturate(dot(n,view)));
                return half4(direct + indirect + reflection*EnvironmentBRDFSpecular(brdf,fresnel),i.color.a);
            }
            ENDHLSL
        }
    }
}
