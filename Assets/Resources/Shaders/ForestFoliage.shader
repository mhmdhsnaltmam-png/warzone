// One atlas for trunks, foliage and distant cards. Rocks have a zero cutoff.
Shader "WarZone/ForestFoliage"
{
    Properties
    {
        _BaseMap("Atlas",2D)="white" {}
        _Grass("Grass",Float)=0
        _TreeBlend("Tree transition",Float)=1
        _Horizon("Far crowns",Float)=0
        _TreeRange("Planar forest falloff",Vector)=(0,0,0,0)
        _Cutoff("Alpha cutoff",Range(0,1))=.4
    }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "RenderPipeline"="UniversalPipeline" "Queue"="AlphaTest" }
        Cull Off
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../../Shaders/IslandAir.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        CBUFFER_START(UnityPerMaterial)
            half _Cutoff, _Grass, _TreeBlend, _Horizon;
            float4 _TreeRange;
        CBUFFER_END
        half _WZStorm, _WZDetail;
        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;
            half4 color : COLOR;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        float3 WindPosition(Attributes i)
        {
            float3 world = TransformObjectToWorld(i.positionOS.xyz);
            if (_Cutoff <= 0) return world;
            float3 eye = world - _WorldSpaceCameraPos;
            float weight = lerp(saturate((i.uv.y-.502)*2.02),i.color.a*i.color.a,_Grass);
            weight *= saturate(1.0 - dot(eye,eye)/14400.0);
            float gust = sin(dot(world.xz,float2(.37,.19)) + _Time.y*1.48);
            float flutter = sin(dot(world.xz,float2(1.72,-1.96)) - _Time.y*3.3);
            world.xz += float2(.067,.024)*weight*(gust+.21*flutter+.33)*(.9+_WZStorm);
            return world;
        }
        ENDHLSL
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            AlphaToMask On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 ambientFog : TEXCOORD1;
                half4 directFade : TEXCOORD2;
                float3 world : TEXCOORD3;
            };
            Varyings vert(Attributes i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                Varyings o;
                o.world = WindPosition(i);
                o.pos = TransformWorldToHClip(o.world);
                o.uv = i.uv;
                half3 n = TransformObjectToWorldNormal(i.normalOS);
                Light sun = GetMainLight();
                half ndl = dot(n,sun.direction);
                half leaf = _Cutoff > 0 ? max(_Grass,step(.502h,i.uv.y)) : 0;
                half wrap = saturate(ndl*.74h+.26h);
                half3 transmission = half3(.21h,.32h,.12h)*leaf*saturate(-ndl);
                half root = lerp(1.0h,lerp(.56h,1.0h,i.color.a),_Grass);
                half3 tint = i.color.rgb * root;
                // Cluster grass in world space, without changing the clump placement or atlas.
                if (_Grass > .5h)
                {
                    half meadow = .5h + .5h*sin(dot(o.world.xz,float2(.48,.27))
                        + 1.4*sin(dot(o.world.xz,float2(-.18,.39))));
                    tint *= lerp(half3(.79,.91,.82),half3(1.12,1.03,.86),meadow);
                }
                if (_Cutoff<=0)
                {
                    // Lichen on upward-facing rock, dark moist undersides towards the river.
                    half moss = smoothstep(.32h,.88h,n.y);
                    tint *= lerp(half3(.75,.72,.71),half3(.92,1,.83),moss);
                    tint *= 1.0h-.14h*max(_WZStorm,1.0h-smoothstep(-.3,1.0,o.world.y));
                }
                o.ambientFog = half4(tint*SampleSH(n),WZAir(o.pos.z,o.world.y));
                half fade = 1;
                if (_Grass > .5h)
                {
                    float end = _WZDetail >= 3 ? 34 : _WZDetail >= 2 ? 27 : _WZDetail >= 1 ? 18 : 12;
                    fade = 1 - smoothstep(end*.63,end,distance(_WorldSpaceCameraPos,o.world));
                }
                else if (_TreeRange.w > 0)
                {
                    float d = distance(_TreeRange.xy,o.world.xz);
                    fade = _Horizon > .5h ? smoothstep(_TreeRange.z,_TreeRange.z+76,d)
                        * (1-smoothstep(_TreeRange.w-230,_TreeRange.w,d)) :
                        1-smoothstep(_TreeRange.z,_TreeRange.w,d);
                }
                o.directFade = half4(tint*sun.color*(wrap*.83h+transmission)*WZSunlight(o.world),fade);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv);
                if (_Cutoff > 0)
                {
                    half green = max(0.0h,tex.g-max(tex.r,tex.b));
                    tex.rgb += green*half3(.18h,-.20h,.10h);
                }
                half edge = tex.a * lerp(1.0h,i.directFade.a,_Grass) - _Cutoff;
                // Complementary screen-door masks share the depth buffer and keep opaque sorting.
                UNITY_BRANCH if (_Grass < .5h && (_TreeBlend < 1 || i.directFade.a < 1))
                {
                    float noise = frac(52.982f*frac(dot(floor(i.pos.xy),float2(.06711056,.00583715))));
                    // Match the opposite side of the threshold on distant crowns.
                    // Reusing the same half of the mask leaves holes at mid-transition.
                    float pattern = _Horizon > .5h ? 1.0-noise : noise;
                    clip(i.directFade.a-pattern-.00001);
                    clip(_TreeBlend < 0 ? noise+1+_TreeBlend : _TreeBlend-noise-.00001);
                }
                half coverage = saturate(.5h + edge / max(fwidth(edge),.025h));
                clip(edge);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world),i.world,half4(1,1,1,1));
                half shade = 1.0h - sun.shadowAttenuation;
                half3 indirect = i.ambientFog.rgb * lerp(half3(1,1,1),half3(.86,.96,1.08),shade);
                half3 light = indirect + i.directFade.rgb*sun.shadowAttenuation;
                return half4(WZHaze(WZDisplay(tex.rgb*light),i.ambientFog.a),coverage);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex shadowVert
            #pragma fragment shadowFrag
            #pragma multi_compile_instancing
            float3 _LightDirection;
            struct ShadowOutput { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            ShadowOutput shadowVert(Attributes i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                ShadowOutput o;
                float3 n = TransformObjectToWorldNormal(i.normalOS);
                o.pos = TransformWorldToHClip(ApplyShadowBias(WindPosition(i),n,_LightDirection));
                #if UNITY_REVERSED_Z
                o.pos.z = min(o.pos.z,o.pos.w*UNITY_NEAR_CLIP_VALUE);
                #else
                o.pos.z = max(o.pos.z,o.pos.w*UNITY_NEAR_CLIP_VALUE);
                #endif
                o.uv = i.uv;
                return o;
            }
            half4 shadowFrag(ShadowOutput i) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).a - _Cutoff);
                return 0;
            }
            ENDHLSL
        }
    }
}
