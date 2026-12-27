Shader "WarZone/IslandWater"
{
    Properties
    {
        _MainTex("Surface",2D)="white" {}
        _Color("Water",Color)=(.035,.20,.30,1)
        _Horizon("Sky",Color)=(.76,.84,.91,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color, _Horizon;
            CBUFFER_END
            half _WZStorm;
            struct Input { float4 vertex:POSITION; float2 uv:TEXCOORD0; };
            struct Out { float4 clipPos:SV_POSITION; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; half fog:TEXCOORD2; };
            Out vert(Input v)
            {
                Out o;
                o.world=TransformObjectToWorld(v.vertex.xyz);
                o.clipPos=TransformWorldToHClip(o.world);
                o.fog=ComputeFogFactor(o.clipPos.z);
                o.uv=TRANSFORM_TEX(v.uv,_MainTex);
                return o;
            }
            half4 frag(Out i):SV_Target
            {
                float3 eye=GetCameraPositionWS()-i.world;
                half3 v=SafeNormalize(eye);
                float d2 = dot(eye,eye);
                half nearWaves = 1.0h - smoothstep(1600.0,40000.0,d2);
                // Directional swell and shorter cross-waves. Band-limit the ripples at distance.
                float2 wave = float2(dot(i.world.xz,float2(.67,.25)),dot(i.world.xz,float2(-.34,1.31)));
                half2 swell = sin(wave + _Time.y * float2(.93,-1.14));
                half2 ripple = sin(wave.yx * float2(5.06,7.71) + swell + _Time.y*float2(2.3,-2.74));
                half2 slope = (swell*.048h + ripple*(.038h*nearWaves)) * (1.0h+.65h*_WZStorm);
                slope *= 1.0h - smoothstep(90000.0,490000.0,d2);
                half3 n=normalize(half3(slope.x,1,slope.y));
                half3 reflected=reflect(-v,n);
                half f=1-saturate(dot(v,n));
                half fresnel=.025h+.875h*f*f*f*f*f;
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world),i.world,half4(1,1,1,1));
                half glint=pow(saturate(dot(reflected,sun.direction)),lerp(42.0h,144.0h,nearWaves));
                half3 body=_Color.rgb*SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv).rgb;
                half3 sky = lerp(_Horizon.rgb,half3(.16,.40,.72),sqrt(saturate(reflected.y)));
                sky = lerp(sky,unity_FogColor.rgb*.75h,_WZStorm);
                body *= .66h + .34h * sun.shadowAttenuation;
                half3 lit=lerp(body,sky,fresnel)+sun.color*glint*.49h*sun.shadowAttenuation*(1.0h-.75h*_WZStorm);
                return half4(MixFog(lit,i.fog),1);
            }
            ENDHLSL
        }
    }
}
