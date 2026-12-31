// خامة الأسلحة عالية الدقة: على نمط WarZone/Lit (الذي يظهر على الأجهزة) مع Normal ومعدن ولمعان وتوهج.
// Keep the runtime holo variant in player builds.
Shader "WarZone/Weapon"
{
    Properties
    {
        [MainColor] _BaseColor("Color", Color) = (1,1,1,1)
        [MainTexture] _BaseMap("Texture", 2D) = "white" {}
        _BumpMap("Normal", 2D) = "bump" {}
        [NoScaleOffset] _BagWeave("Pack weave (RG slope, B height)", 2D) = "gray" {}
        _MaskMap("Metallic (RGB) Smoothness (A)", 2D) = "black" {}
        _EmissionMap("Emission", 2D) = "black" {}
        _EmissionColor("Emission Color", Color) = (1.1,1.1,1.1,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma multi_compile_local _ WZ_HOLO WZ_ICE_RAIL WZ_BAG_WEAVE
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "IslandAir.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            #include "WarZoneSurface.hlsl"

            half _WZDetail;
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            #if defined(WZ_BAG_WEAVE)
            TEXTURE2D(_BagWeave); SAMPLER(sampler_BagWeave);
            #endif
            TEXTURE2D(_MaskMap); SAMPLER(sampler_MaskMap);
            TEXTURE2D(_EmissionMap); SAMPLER(sampler_EmissionMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _EmissionColor;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                half fogFactor : TEXCOORD3;
                float4 tangentWS : TEXCOORD4;
                #if defined(WZ_HOLO)
                float2 opticXY : TEXCOORD5;
                #endif
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                #if defined(WZ_ICE_RAIL)
                // Lower the integrated front post only while looking through the ice optic.
                float3 eyeOS = TransformWorldToObject(GetCameraPositionWS());
                float offset = length(eyeOS.xy - float2(0, .1545));
                float ads = (1 - smoothstep(.003, .025, offset)) * step(.12, eyeOS.z) * (1 - step(.65, eyeOS.z));
                float post = 1 - smoothstep(.014, .035, abs(i.positionOS.z + .261));
                i.positionOS.y -= ads * post * max(0, i.positionOS.y - .110) * .90;
                #endif
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.tangentWS = float4(TransformObjectToWorldDir(i.tangentOS.xyz,false), i.tangentOS.w * GetOddNegativeScale());
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                o.fogFactor = WZAir(p.positionCS.z,p.positionWS.y);
                #if defined(WZ_HOLO)
                o.opticXY = i.positionOS.xy;
                #endif
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                #if defined(WZ_HOLO)
                // Both original sight meshes use the same local aperture (metres).
                float2 q = abs(i.opticXY - float2(0, .0475)) - float2(.012, .009);
                float rim = length(max(q, 0)) + min(max(q.x, q.y), 0) - .0045;
                clip(rim);
                #endif
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                half3 nts = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv));
                half4 mask = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, i.uv);
                #if defined(WZ_BAG_WEAVE)
                // 16 repeats of a 256px textile tile. Fade before yarn becomes subpixel.
                float2 uvDetail = i.uv * 16.0;
                float2 dx = ddx(uvDetail) * 256.0;
                float2 dy = ddy(uvDetail) * 256.0;
                half fabric = (1.0h - saturate(mask.r)) * (1.0h - smoothstep(.4h,.8h,mask.a));
                float footprint = max(dot(dx,dx),dot(dy,dy));
                half amount = fabric * (1.0 - smoothstep(4.0,16.0,footprint));
                half3 yarn = SAMPLE_TEXTURE2D(_BagWeave,sampler_BagWeave,uvDetail).rgb - .5h;
                // Preserve the original gloss hierarchy, including very smooth ice.
                // Fade the added polish as the artwork becomes subpixel.
                half nearWeight = 1.0 - smoothstep(16.0, 144.0, footprint);
                half trim = smoothstep(.12h, .50h, max(mask.r, mask.a));
                half polish = lerp(.20h, .66h, trim) * nearWeight;
                mask.a += min(max(0.0h, .85h - mask.a), (1.0h - mask.a) * polish);
                nts.xy *= 1.0h + .12h * nearWeight;
                nts.xy += yarn.rg * (.55h * amount);
                albedo *= 1.0h + yarn.b * (.20h * amount);
                mask.a = saturate(mask.a - yarn.b * (.16h * amount));
                #endif
                half3 n = WZNormal(normalize(i.normalWS),i.tangentWS,nts,1.0h);
                half3 col = WZShade(albedo,mask.r,mask.a,1.0h,n,i.positionWS,_WZDetail>=2,1.0h);
                col += SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, i.uv).rgb * _EmissionColor.rgb;
                #if defined(WZ_HOLO)
                col = lerp(half3(.022, .026, .03), col, smoothstep(.0008, .0025, rim));
                #endif
                col = WZHaze(WZDisplay(col), i.fogFactor);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
