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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color, _Horizon;
            CBUFFER_END
            struct Input { float4 vertex:POSITION; float2 uv:TEXCOORD0; };
            struct Out { float4 clipPos:SV_POSITION; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; };
            Out vert(Input v)
            {
                Out o;
                o.world=TransformObjectToWorld(v.vertex.xyz);
                o.clipPos=TransformWorldToHClip(o.world);
                o.uv=TRANSFORM_TEX(v.uv,_MainTex);
                return o;
            }
            half4 frag(Out i):SV_Target
            {
                float3 eye=GetCameraPositionWS()-i.world;
                half3 v=SafeNormalize(eye);
                half waveFade=saturate(1.0-dot(eye,eye)/32400.0);
                float2 phase=i.world.xz*float2(1.8,2.7)+_Time.y*float2(.95,-1.38);
                half2 slope=sin(phase+phase.yx*.42)*(.067*waveFade);
                half3 n=normalize(half3(slope.x,1,slope.y));
                half3 reflected=reflect(-v,n);
                half f=1-saturate(dot(v,n));
                half fresnel=.07+.58*f*f*f*f;
                Light sun=GetMainLight();
                half glint=pow(saturate(dot(reflected,sun.direction)),96.0);
                half3 body=_Color.rgb*SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv).rgb;
                half3 sky=_Horizon.rgb*lerp(1.0,.68,saturate(reflected.y));
                half3 lit=lerp(body,sky,fresnel)+sun.color*glint*.49;
                return half4(MixFog(lit,ComputeFogFactor(TransformWorldToHClip(i.world).z)),1);
            }
            ENDHLSL
        }
    }
}
