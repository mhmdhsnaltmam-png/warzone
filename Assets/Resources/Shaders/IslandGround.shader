Shader "WarZone/IslandGround"
{
    Properties
    {
        _Soil("Soil",2D)="white"{}
        _Rock("Stone",2D)="white"{}
        _Sand("Beach",2D)="white"{}
        _Bank("Riverbank",2D)="white"{}
        [Normal] _SoilNormal("Soil normal",2D)="bump"{}
        [Normal] _RockNormal("Stone normal",2D)="bump"{}
        [Normal] _SandNormal("Beach normal",2D)="bump"{}
        _SoilARM("Soil ARM",2D)="white"{}
        _RockARM("Stone ARM",2D)="white"{}
        _SandARM("Beach ARM",2D)="white"{}
        _Scale("Tiling per metre",Vector)=(.2,.125,.25,.25)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../../Shaders/IslandAir.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../../Shaders/WarZoneSurface.hlsl"

            TEXTURE2D(_Soil); SAMPLER(sampler_Soil);
            TEXTURE2D(_Rock); TEXTURE2D(_Sand); TEXTURE2D(_Bank);
            TEXTURE2D(_SoilNormal); TEXTURE2D(_RockNormal); TEXTURE2D(_SandNormal);
            TEXTURE2D(_SoilARM); TEXTURE2D(_RockARM); TEXTURE2D(_SandARM);
            CBUFFER_START(UnityPerMaterial)
                float4 _Scale;
            CBUFFER_END
            half _WZDetail, _WZStorm;
            struct Input { float3 vertex:POSITION; float3 normal:NORMAL; float2 mask:TEXCOORD0; };
            struct Varyings
            {
                float4 clipPos:SV_POSITION;
                float3 world:TEXCOORD0;
                half3 normal:TEXCOORD1;
                half4 masks:TEXCOORD2;
            };
            Varyings vert(Input v)
            {
                Varyings o;
                o.world=TransformObjectToWorld(v.vertex);
                o.clipPos=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(v.normal);
                o.masks=half4(v.mask,WZAir(o.clipPos.z,o.world.y),WZSunlight(o.world));
                return o;
            }
            half4 frag(Varyings i):SV_Target
            {
                float3 eye=GetCameraPositionWS()-i.world;
                float d2=dot(eye,eye);
                half3 n=normalize(i.normal);
                float2 metres=i.world.xz;
                float2 soilUV=metres*_Scale.x;
                float2 rockUV=metres*_Scale.y;
                float2 sandUV=metres*_Scale.z;
                half3 soil=SAMPLE_TEXTURE2D(_Soil,sampler_Soil,soilUV).rgb;
                half3 rock=SAMPLE_TEXTURE2D(_Rock,sampler_Soil,rockUV).rgb;
                half3 sand=SAMPLE_TEXTURE2D(_Sand,sampler_Soil,sandUV).rgb;
                half patchiness=i.masks.y-.5h;
                half edge=patchiness*16.0h+clamp((rock.g-soil.g)*4.0h,-1.5h,1.5h);
                half slope=1.0h-saturate(n.y);
                half cliff=max(smoothstep(.065h,.33h,slope),smoothstep(29.,57.,i.world.y+edge));
                half coast=smoothstep(1890.,1954.,length(metres)+edge);
                half wetBank=1.0h-smoothstep(10.0h,21.0h,i.masks.x+edge*.32h);
                half3 weights=half3((1.0h-cliff)*(1.0h-coast),cliff*(1.0h-coast),coast);
                // Blend the two vertical projections only on nearby, steep rock faces.
                float2 xFace=i.world.zy*_Scale.y, zFace=i.world.xy*_Scale.y;
                half wall=smoothstep(.10h,.38h,slope)*(1.0h-smoothstep(16384.,65536.,d2));
                half ratio=n.x*n.x/max(.001h,n.x*n.x+n.z*n.z);
                UNITY_BRANCH if (_WZDetail >= 2 && wall > .001h)
                {
                    half3 sideX=SAMPLE_TEXTURE2D(_Rock,sampler_Soil,xFace).rgb;
                    half3 sideZ=SAMPLE_TEXTURE2D(_Rock,sampler_Soil,zFace).rgb;
                    rock=lerp(rock,lerp(sideZ,sideX,ratio),wall);
                }
                half3 ground=soil*weights.x+rock*weights.y+sand*weights.z;
                half3 bank=SAMPLE_TEXTURE2D(_Bank,sampler_Soil,metres*_Scale.w).rgb;
                ground=lerp(ground,bank*.84h,wetBank);
                ground*=1.0h+patchiness*half3(.34,.24,.14);
                half ao=1, gloss=.14h;
                UNITY_BRANCH if (_WZDetail >= 2 && d2 < 14400.0)
                {
                    half detail=1.0h-smoothstep(2304.,14400.,d2);
                    half3 arm=SAMPLE_TEXTURE2D(_SoilARM,sampler_Soil,soilUV).rgb*weights.x
                        +SAMPLE_TEXTURE2D(_RockARM,sampler_Soil,rockUV).rgb*weights.y
                        +SAMPLE_TEXTURE2D(_SandARM,sampler_Soil,sandUV).rgb*weights.z;
                    half3 mapped=UnpackNormal(SAMPLE_TEXTURE2D(_SoilNormal,sampler_Soil,soilUV))*weights.x
                        +UnpackNormal(SAMPLE_TEXTURE2D(_RockNormal,sampler_Soil,rockUV))*weights.y
                        +UnpackNormal(SAMPLE_TEXTURE2D(_SandNormal,sampler_Soil,sandUV))*weights.z;
                    half3 top=WZNormal(n,half4(1,0,0,-1),mapped,detail*.76h);
                    UNITY_BRANCH if (wall > .001h && weights.y > .1h)
                    {
                        half3 mx=UnpackNormal(SAMPLE_TEXTURE2D(_RockNormal,sampler_Soil,xFace));
                        half3 mz=UnpackNormal(SAMPLE_TEXTURE2D(_RockNormal,sampler_Soil,zFace));
                        half3 nx=WZNormal(n,half4(0,0,1,-sign(n.x)),mx,detail*.76h);
                        half3 nz=WZNormal(n,half4(1,0,0,sign(n.z)),mz,detail*.76h);
                        top=normalize(lerp(top,lerp(nz,nx,ratio),wall*weights.y));
                    }
                    n=top;
                    ao=lerp(1.0h,arm.r,detail*.82h);
                    gloss=lerp(gloss,clamp(1.0h-arm.g,.05h,.45h),detail);
                }
                half moisture=max(wetBank,_WZStorm);
                half3 lit=WZShade(ground*(1.0h-.16h*moisture),0,gloss+.17h*moisture,ao,n,i.world,false,i.masks.w);
                return half4(WZHaze(WZDisplay(lit),i.masks.z),1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "TerrainShadow"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex shadowVert
            #pragma fragment shadowFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            // URP 14.0.12 Shadows.hlsl uses LerpWhiteTo even in this standalone caster.
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 shadowVert(float3 pos:POSITION,float3 normal:NORMAL):SV_POSITION
            {
                float3 world=TransformObjectToWorld(pos);
                float4 clipPos=TransformWorldToHClip(ApplyShadowBias(world,TransformObjectToWorldNormal(normal),_LightDirection));
                #if UNITY_REVERSED_Z
                clipPos.z=min(clipPos.z,clipPos.w*UNITY_NEAR_CLIP_VALUE);
                #else
                clipPos.z=max(clipPos.z,clipPos.w*UNITY_NEAR_CLIP_VALUE);
                #endif
                return clipPos;
            }
            half4 shadowFrag():SV_Target { return 0; }
            ENDHLSL
        }
    }
}
