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
        _Portrait("Portrait mask", Float)=0
        _PackedARM("Packed AO, roughness and metal", Float)=0
        _OcclusionStrength("Ambient occlusion",Range(0,1))=0
        _OcclusionMap("Unity occlusion",2D)="white" {}
        [HDR] _EmissionColor("Emission", Color)=(0,0,0,0)
        _EmissionMap("Emission map",2D)="white" {}
        [HideInInspector] _WZFlow("Motion",Vector)=(0,0,0,0)
        [HideInInspector] _WZInterior("Room finish", Color)=(0,0,0,0)
        [HideInInspector] _WZBuilding("Vertex visibility",Float)=0
        [HideInInspector] _WZExterior("Distant fraction",Float)=0
        [HideInInspector] _WZTip("Fabric tip motion",Vector)=(0,0,0,0)
        [HideInInspector] _WZTrim("Trim",Vector)=(0,0,0,0)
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
            half _Portrait, _PackedARM, _OcclusionStrength, _Cutoff, _ZWrite;
            float _WZExterior;
            half4 _WZInterior;
            half _WZBuilding;
            half4 _EmissionColor, _WZFlow, _WZTrim, _WZTip;
            float4 _BaseMap_ST;
            half4 _BaseColor;
        CBUFFER_END
        half _WZDetail, _WZStorm;

        float3 FabricPosition(float3 world,half2 mask)
        {
            UNITY_BRANCH if (_WZFlow.w > .001h)
            {
                float phase = dot(world - TransformObjectToWorld(float3(0,0,0)),float3(2.7,8.5,1.5)) + _Time.y * 3.5;
                half gust = sin(phase)*.009h + sin(phase*.45)*.013h;
                half3 air = half3(1,.12,.38)*gust*(.7h+_WZStorm);
                half3 cloth = lerp(_WZFlow.xyz,_WZTip.xyz,mask.x*mask.x) + air;
                cloth.y -= .006h;
                half3 hair = lerp(_WZFlow.xyz,_WZTip.xyz,mask.y)*.46h + air*.52h;
                hair.y -= .003h;
                world += (cloth*mask.x + hair*mask.y) * _WZFlow.w;
            }
            return world;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ _NORMALMAP
            #pragma multi_compile_local _ _METALLICGLOSSMAP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            #include "WarZoneSurface.hlsl"
            #include "IslandAir.hlsl"


            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0;
                half4 access : COLOR;
                float4 tangentOS : TANGENT;
                half2 mask : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                half fogFactor : TEXCOORD3;
                half trim : TEXCOORD5;
                half4 access : TEXCOORD6;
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
                o.positionWS = FabricPosition(p.positionWS,i.mask);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.access = half4(i.access.rg * _WZBuilding,WZSunlight(o.positionWS),i.access.b * _WZInterior.a);
                o.trim = saturate(i.mask.x*_WZTrim.w)*_WZFlow.w;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                // World metres keep UVs continuous across road slabs and streamed terrain.
                // The procedural terrain has no tangent buffer. Derive the basis for each projection.
                #if defined(_NORMALMAP)
                if (_PackedARM > .5h)
                {
                    float3 n = o.normalWS;
                    float2 plane = p.positionWS.xz;
                    o.tangentWS = half4(1,0,0,n.y < 0 ? 1 : -1);
                    if (abs(n.y) < .05)
                    {
                        bool side = abs(n.x) > abs(n.z);
                        plane = side ? p.positionWS.zy : p.positionWS.xy;
                        o.tangentWS = side ? half4(0,0,1,-sign(n.x)) : half4(1,0,0,sign(n.z));
                    }
                    o.uv = TRANSFORM_TEX(plane, _BaseMap);
                }
                #endif
                o.fogFactor = WZAir(o.positionCS.z,o.positionWS.y);
                return o;
            }

            half4 frag(Varyings i, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
            {
                if (_WZExterior > 0)
                {
                    float noise = frac(52.982 * frac(dot(floor(i.positionCS.xy),float2(.06711056,.00583715))));
                    clip(noise-_WZExterior);
                }
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                UNITY_BRANCH if (_PackedARM > .5h && _WZDetail >= 2)
                {
                    // A second, rotated octave of the same albedo breaks up tile repetition.
                    float2 broad = float2(i.uv.x+i.uv.y, i.uv.y-i.uv.x) * .093;
                    half3 macro = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,broad).rgb;
                    // Modulate broad luminance without painting a second image over material detail.
                    half modulation = dot(macro-tex.rgb, half3(.213,.715,.072));
                    tex.rgb *= 1.0h + clamp(modulation*.42h,-.13h,.13h);
                }
                half alpha = tex.a * _BaseColor.a;
                if (_Cutoff > 0) clip(alpha - _Cutoff);
                half3 albedo = tex.rgb * _BaseColor.rgb;
                if (i.access.w > 0.0h)
                {
                    half grain = dot(albedo,half3(.2126h,.7152h,.0722h));
                    albedo = lerp(albedo,_WZInterior.rgb * (.45h + .65h * grain),.72h * i.access.w);
                }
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
                UNITY_BRANCH if (_Portrait > .5h && _WZDetail >= 2)
                {
                    Light sun = GetMainLight();
                    half ndl = dot(n,sun.direction);
                    half wrap = saturate((ndl+.35h)*.74h)-saturate(ndl);
                    albedo *= 1.0h + half3(.24h,.085h,.04h)*wrap*mask.g*i.access.z;
                }
                if (arm) ao = lerp(1.0h, mask.r, _OcclusionStrength);
                #endif
                UNITY_BRANCH if (_OcclusionStrength > 0 && _RawGLTF < .5h && _PackedARM < .5h)
                    ao = lerp(1.0h,SAMPLE_TEXTURE2D(_OcclusionMap,sampler_OcclusionMap,i.uv).g,_OcclusionStrength);
                if (_PackedARM > .5h)
                {
                    half wetness = _WZStorm * saturate(n.y);
                    smooth = lerp(smooth,max(smooth,.68h),wetness * .8h);
                    albedo *= 1.0h - wetness * .17h;
                }
                // Local contact and room enclosure are distinct. Keep a readable ambient floor.
                half sheltered = saturate((i.access.y-.55h)*2.22h);
                ao *= 1.0h-.32h*i.access.x;
                albedo *= lerp(half3(1,1,1),half3(.83,.86,.92),sheltered);
                smooth = lerp(smooth,max(smooth,.61h),_WZStorm * _WZBuilding *
                    saturate(n.y) * (1.0h-sheltered)*.64h);
                half3 col = WZShade(albedo,metal,smooth,ao,n,i.positionWS,_WZDetail >= 2 && _PackedARM < .5h && (_Metallic > 0 || _Smoothness > .45h), i.access.z);
                UNITY_BRANCH if (i.trim > .002h)
                {
                    float band = i.uv.y*49.0 + sin(i.uv.x*26.0+_Time.y*2.5)*2.1 - _Time.y*5.7;
                    half curl = sin(i.uv.y*73.0-i.uv.x*18.0+_Time.y*3.8);
                    half ember = saturate(.54h+.35h*sin(band+curl)+.15h*curl);
                    half rim = 1.0h-saturate(dot(n,SafeNormalize(GetWorldSpaceViewDir(i.positionWS))));
                    half core = Pow4(ember);
                    half edgeHeat = rim*rim;
                    // The hot core follows the existing trim mask, never the full silhouette.
                    half3 hot = lerp(_WZTrim.rgb,half3(1,.85,.58),core*.48h*saturate(_WZTrim.r-_WZTrim.b));
                    col += hot*i.trim*(.08h+edgeHeat*.45h+core*(.46h+edgeHeat*.39h));
                }
                UNITY_BRANCH if (any(_EmissionColor.rgb > 0))
                    col += SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, i.uv).rgb * _EmissionColor.rgb;
                return half4(WZHaze(WZDisplay(col), i.fogFactor), _ZWrite > .5h ? 1.0h : alpha);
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
            #pragma target 3.5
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
                half2 mask : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct ShadowOutput { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            ShadowOutput shadowVert(ShadowInput i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                ShadowOutput o;
                float3 world = FabricPosition(TransformObjectToWorld(i.pos.xyz),i.mask);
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
