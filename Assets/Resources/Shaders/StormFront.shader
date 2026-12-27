Shader "WarZone/StormFront"
{
    Properties { _MainTex("Cloud", 2D)="gray" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            ZTest LEqual
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            struct Varyings { float4 clipPos:SV_POSITION; float3 world:TEXCOORD0; };
            Varyings vert(float3 positionOS:POSITION)
            {
                Varyings o;
                o.world=TransformObjectToWorld(positionOS);
                o.clipPos=TransformWorldToHClip(o.world);
                return o;
            }
            half4 frag(Varyings i):SV_Target
            {
                float3 delta=i.world-GetCameraPositionWS();
                float d2=dot(delta,delta);
                half visibility=1.0-smoothstep(110.*110.,420.*420.,d2);
                visibility*=1.0-smoothstep(18.,348.,i.world.y);
                // World projection avoids a UV seam or texture stretch as the circle closes.
                float2 p=float2(i.world.x+.42*i.world.z, i.world.y);
                float2 q=float2(i.world.z-.31*i.world.x, i.world.y);
                half a=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,p*float2(.025,.008)+_Time.y*float2(.031,.016)).r;
                half b=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,q*float2(.12,.019)+_Time.y*float2(-.048,.09)).r;
                half haze=smoothstep(.23h,.81h,a*.61h+b*.39h);
                return half4(lerp(half3(.21,.44,.60),half3(.59,.85,.96),haze),
                    visibility*(.081h+.22h*haze)*lerp(.24h,1.0h,smoothstep(.04,9.,d2)));
            }
            ENDHLSL
        }
    }
}
