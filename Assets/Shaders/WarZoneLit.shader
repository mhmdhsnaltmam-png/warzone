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
        [MainTexture] _BaseMap("Texture", 2D) = "white" {}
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
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ _NORMALMAP
            #pragma multi_compile_local _ _METALLICGLOSSMAP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_MetallicGlossMap); SAMPLER(sampler_MetallicGlossMap);
            CBUFFER_START(UnityPerMaterial)
                half _Metallic, _Smoothness, _BumpScale, _RawGLTF;
                float4 _BaseMap_ST;
                half4 _BaseColor;
            CBUFFER_END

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
                half fogFactor : TEXCOORD3;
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
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half3 albedo = tex.rgb * _BaseColor.rgb;
                half3 n = normalize(i.normalWS);
                #if defined(_NORMALMAP)
                half4 data=SAMPLE_TEXTURE2D(_BumpMap,sampler_BumpMap,i.uv);
                half3 mapped=UnpackNormal(data);
                if (_RawGLTF>.5h) mapped=data.xyz*2.0h-1.0h;
                half3 tangent=i.tangentWS.xyz-n*dot(n,i.tangentWS.xyz);
                if (dot(tangent,tangent)>.0001h && abs(i.tangentWS.w)>.5h)
                {
                    tangent=normalize(tangent);
                    half3 b=cross(n,tangent)*i.tangentWS.w;
                    n=normalize(max(mapped.z,.05h)*n+_BumpScale*(mapped.x*tangent+mapped.y*b));
                }
                #endif
                half metal=_Metallic;
                half smooth=_Smoothness;
                #if defined(_METALLICGLOSSMAP)
                half4 mask=SAMPLE_TEXTURE2D(_MetallicGlossMap,sampler_MetallicGlossMap,i.uv);
                metal=lerp(mask.r,mask.b*_Metallic,_RawGLTF);
                smooth=lerp(mask.a*_Smoothness,1.0h-mask.g*(1.0h-_Smoothness),_RawGLTF);
                #endif
                float4 sc = TransformWorldToShadowCoord(i.positionWS);
                Light l = GetMainLight(sc);
                half ndl = saturate(dot(n, l.direction));
                half3 ambient = SampleSH(n);
                half3 eye=SafeNormalize(GetWorldSpaceViewDir(i.positionWS));
                half3 halfway=SafeNormalize(l.direction+eye);
                half3 f0=lerp(half3(.04,.04,.04),albedo,metal);
                half shine=pow(saturate(dot(n,halfway)),exp2(2.0h+smooth*7.0h));
                half3 direct=l.color*ndl*l.shadowAttenuation;
                half3 col=albedo*(direct+ambient)*(1.0h-metal*.46h);
                col+=direct*f0*shine*(.15h+smooth*1.35h);
                #if defined(_METALLICGLOSSMAP)
                half3 reflected=reflect(-eye,n);
                half3 env=GlossyEnvironmentReflection(reflected,1.0h-smooth,1.0h);
                col+=env*f0*(.22h+.52h*smooth);
                #endif
                col = MixFog(col, i.fogFactor);
                return half4(col, 1);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }
}
