// خامة الأسلحة عالية الدقة: على نمط WarZone/Lit (الذي يظهر على الأجهزة) مع Normal ومعدن ولمعان وتوهج.
// Keep the runtime holo variant in player builds.
Shader "WarZone/Weapon"
{
    Properties
    {
        [MainColor] _BaseColor("Color", Color) = (1,1,1,1)
        [MainTexture] _BaseMap("Texture", 2D) = "white" {}
        _BumpMap("Normal", 2D) = "bump" {}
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
            #pragma multi_compile_local _ WZ_HOLO WZ_ICE_RAIL
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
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
                o.tangentWS = float4(TransformObjectToWorldDir(i.tangentOS.xyz), i.tangentOS.w * GetOddNegativeScale());
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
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
                half3 bitangent = i.tangentWS.w * cross(i.normalWS, i.tangentWS.xyz);
                half3 n = normalize(nts.x * i.tangentWS.xyz + nts.y * bitangent + nts.z * i.normalWS);
                half4 mask = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, i.uv);
                half metallic = mask.r;
                half smooth = mask.a;

                float4 sc = TransformWorldToShadowCoord(i.positionWS);
                Light l = GetMainLight(sc);
                half3 light = l.color * l.shadowAttenuation;
                half ndl = saturate(dot(n, l.direction));
                half3 v = normalize(GetWorldSpaceViewDir(i.positionWS));
                half3 h = normalize(l.direction + v);
                half power = exp2(1 + smooth * 8);
                half3 specColor = lerp(half3(0.04, 0.04, 0.04), albedo, metallic);
                half3 spec = specColor * pow(saturate(dot(n, h)), power) * (0.25 + smooth * 1.5);
                half3 ambient = SampleSH(n);

                half3 col = albedo * (light * ndl + ambient) * (1 - metallic * 0.4)
                          + spec * light * ndl
                          + specColor * ambient * 0.6;
                col += SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, i.uv).rgb * _EmissionColor.rgb;
                #if defined(WZ_HOLO)
                col = lerp(half3(.022, .026, .03), col, smoothstep(.0008, .0025, rim));
                #endif
                col = MixFog(col, i.fogFactor);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
