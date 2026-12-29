Shader "WarZone/Lit"
{
    Properties
    {
        [MainColor] _BaseColor("Color", Color) = (1,1,1,1)
        _Metallic("Metallic",Range(0,1))=0
        _Smoothness("Smoothness",Range(0,1))=.25
        [Normal] _BumpMap("Normal",2D)="bump" {}
        _BumpScale("Normal scale",Float)=1
        _MetallicGlossMap("Metal and gloss",2D)="white" {}
        _RawGLTF("glTF maps",Float)=0
        _PackedARM("Packed AO, roughness and metal", Float)=0
        [HideInInspector] _ForestSoil("Forest soil", Float)=0
        _OcclusionStrength("Ambient occlusion",Range(0,1))=0
        _OcclusionMap("Unity occlusion",2D)="white" {}
        [HDR] _EmissionColor("Emission", Color)=(0,0,0,0)
        _EmissionMap("Emission map",2D)="white" {}
        [HideInInspector] _Cull("Cull",Float)=2
        [HideInInspector] _Cutoff("Alpha cutoff",Float)=0
        [HideInInspector] _SrcBlend("Source",Float)=1
        [HideInInspector] _DstBlend("Destination",Float)=0
        [HideInInspector] _ZWrite("Write depth",Float)=1
        [MainTexture] _BaseMap("Texture", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        Cull [_Cull]
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
        TEXTURE2D(_MetallicGlossMap); SAMPLER(sampler_MetallicGlossMap);
        TEXTURE2D(_OcclusionMap); SAMPLER(sampler_OcclusionMap);
        TEXTURE2D(_EmissionMap); SAMPLER(sampler_EmissionMap);
        CBUFFER_START(UnityPerMaterial)
            half _Metallic, _Smoothness, _BumpScale, _RawGLTF;
            half _PackedARM, _OcclusionStrength, _Cutoff, _ZWrite;
            half _ForestSoil;
            half4 _EmissionColor;
            float4 _BaseMap_ST;
            half4 _BaseColor;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ _NORMALMAP
            #pragma multi_compile_local _ _METALLICGLOSSMAP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            #include "WarZoneSurface.hlsl"

            half _WZDetail, _WZStorm;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0;
                float4 tangentOS : TANGENT;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                half3 atmosphere : TEXCOORD3;
                #if defined(_NORMALMAP)
                half4 tangentWS : TEXCOORD4;
                #endif
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                #if defined(_NORMALMAP)
                o.tangentWS=half4(TransformObjectToWorldDir(i.tangentOS.xyz,false),i.tangentOS.w*GetOddNegativeScale());
                #endif
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                // World metres keep UVs continuous across road slabs and streamed terrain.
                // The procedural terrain has no tangent buffer. Derive the basis for each projection.
                if (_PackedARM > .5h)
                {
                    float3 n = o.normalWS;
                    float2 plane = p.positionWS.xz;
                    #if defined(_NORMALMAP)
                    o.tangentWS = half4(1,0,0,n.y < 0 ? 1 : -1);
                    #endif
                    if (abs(n.y) < .05)
                    {
                        bool side = abs(n.x) > abs(n.z);
                        plane = side ? p.positionWS.zy : p.positionWS.xy;
                        #if defined(_NORMALMAP)
                        o.tangentWS = side ? half4(0,0,1,-sign(n.x)) : half4(1,0,0,sign(n.z));
                        #endif
                    }
                    o.uv = TRANSFORM_TEX(plane, _BaseMap);
                }
                o.atmosphere = half3(ComputeFogFactor(p.positionCS.z), 0, 0);
                // One continuous low-frequency field across streamed cells, evaluated per vertex.
                if (_ForestSoil > .5h)
                {
                    float2 grid = p.positionWS.xz * .013;
                    o.atmosphere.y = (half)(.5 + .5 * sin(grid.x + grid.y) * sin(grid.y * 1.73 - grid.x * .41));
                    o.atmosphere.z = (half)smoothstep(55.0, 320.0, _WorldSpaceCameraPos.y - p.positionWS.y);
                }
                return o;
            }

            half4 frag(Varyings i, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                UNITY_BRANCH if (_PackedARM > .5h && _WZDetail >= 2)
                {
                    // A second, rotated octave of the same albedo breaks up tile repetition.
                    float2 broad = float2(i.uv.x+i.uv.y, i.uv.y-i.uv.x) * .093;
                    half3 macro = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,broad).rgb;
                    tex.rgb = lerp(tex.rgb,macro,.19h);
                }
                half alpha = tex.a * _BaseColor.a;
                if (_Cutoff > 0) clip(alpha - _Cutoff);
                half3 albedo = tex.rgb * _BaseColor.rgb;
                half3 n = normalize(i.normalWS);
                #if defined(_NORMALMAP)
                half4 data=SAMPLE_TEXTURE2D(_BumpMap,sampler_BumpMap,i.uv);
                half3 mapped=UnpackNormal(data);
                if (_RawGLTF>.5h)
                {
                    // BuildPrimitive flips V for Unity. Invert the bitangent component
                    // only on the unimported glTF normals to match that reflected UV basis.
                    mapped=data.xyz*2.0h-1.0h;
                    mapped.y=-mapped.y;
                }
                n = WZNormal(n, i.tangentWS, mapped, _BumpScale);
                #endif
                n *= IS_FRONT_VFACE(facing, 1.0h, -1.0h);
                half metal = _Metallic;
                half smooth = _Smoothness;
                half ao = 1;
                #if defined(_METALLICGLOSSMAP)
                half4 mask = SAMPLE_TEXTURE2D(_MetallicGlossMap,sampler_MetallicGlossMap,i.uv);
                bool arm = _RawGLTF > .5h || _PackedARM > .5h;
                metal = arm ? mask.b * _Metallic : mask.r;
                smooth = arm ? 1.0h - mask.g * (1.0h - _Smoothness) : mask.a * _Smoothness;
                if (arm) ao = lerp(1.0h, mask.r, _OcclusionStrength);
                #endif
                UNITY_BRANCH if (_OcclusionStrength > 0 && _RawGLTF < .5h && _PackedARM < .5h)
                    ao = lerp(1.0h,SAMPLE_TEXTURE2D(_OcclusionMap,sampler_OcclusionMap,i.uv).g,_OcclusionStrength);
                if (_PackedARM > .5h)
                {
                    half wetness = _WZStorm * saturate(n.y);
                    smooth = lerp(smooth,max(smooth,.68h),wetness * .8h);
                    if (_ForestSoil > .5h)
                    {
                        half slope = saturate(i.normalWS.y * 3.0h - 2.0h);
                        half dark = 1.0h - smoothstep(.13h, .38h, max(albedo.r,max(albedo.g,albedo.b)));
                        half3 soil = lerp(half3(.097h,.083h,.048h),half3(.067h,.125h,.061h),i.atmosphere.y);
                        albedo = lerp(albedo,soil,slope * dark * (.10h + i.atmosphere.z*.45h));
                    }
                    albedo *= 1.0h - wetness * .17h;
                }
                half3 col = WZShade(albedo,metal,smooth,ao,n,i.positionWS,_WZDetail >= 2 && _PackedARM < .5h && (_Metallic > 0 || _Smoothness > .45h));
                UNITY_BRANCH if (any(_EmissionColor.rgb > 0))
                    col += SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, i.uv).rgb * _EmissionColor.rgb;
                return half4(MixFog(WZDisplay(col), i.atmosphere.x), _ZWrite > .5h ? 1.0h : alpha);
            }
            ENDHLSL
        }

        // Match the forward pass layout, instancing and silhouette on the directional sun.
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex shadowVert
            #pragma fragment shadowFrag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct ShadowInput
            {
                float4 pos : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct ShadowOutput { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            ShadowOutput shadowVert(ShadowInput i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                ShadowOutput o;
                float3 world = TransformObjectToWorld(i.pos.xyz);
                o.pos = TransformWorldToHClip(ApplyShadowBias(world,TransformObjectToWorldNormal(i.normal),_LightDirection));
                #if UNITY_REVERSED_Z
                o.pos.z = min(o.pos.z,o.pos.w * UNITY_NEAR_CLIP_VALUE);
                #else
                o.pos.z = max(o.pos.z,o.pos.w * UNITY_NEAR_CLIP_VALUE);
                #endif
                o.uv = TRANSFORM_TEX(i.uv,_BaseMap);
                return o;
            }
            half4 shadowFrag(ShadowOutput i) : SV_Target
            {
                if (_Cutoff > 0) clip(SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).a * _BaseColor.a - _Cutoff);
                return 0;
            }
            ENDHLSL
        }
    }
}
