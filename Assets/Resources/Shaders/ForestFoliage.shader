// Alpha-tested two-sided foliage for the forest (leaves, needles, bark share one atlas).
Shader "WarZone/ForestFoliage"
{
    Properties
    {
        _BaseMap("Atlas", 2D) = "white" {}
        _Grass("Grass",Float)=0
        _Cutoff("Alpha cutoff", Range(0,1)) = 0.4
    }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "RenderPipeline"="UniversalPipeline" "Queue"="AlphaTest" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            AlphaToMask On
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                half _Cutoff, _Grass;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 light : TEXCOORD1;
                half fogFactor : TEXCOORD2;
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(i.positionOS.xyz);
                // Top half of atlas contains leaf cards. Trunks and impostors stay anchored.
                float weight = saturate((i.uv.y - 0.502) * 2.02);
                weight=lerp(weight,saturate(i.uv.y),_Grass);
                float3 eyeDelta = world - _WorldSpaceCameraPos;
                weight *= saturate(1.0 - dot(eyeDelta,eyeDelta) / 14400.0);
                float gust = sin(dot(world.xz,float2(0.37,0.19)) + _Time.y * 1.48);
                world.xz += float2(0.065,0.024) * (weight * gust);
                o.positionCS = TransformWorldToHClip(world);
                o.uv = i.uv;
                half3 n = normalize(TransformObjectToWorldNormal(i.normalOS));
                Light l = GetMainLight();
                half wrap = saturate(dot(n, l.direction) * 0.6 + 0.4);
                o.light = i.color.rgb * (l.color * wrap * 0.9 + SampleSH(n));
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                clip(tex.a - _Cutoff);
                return half4(MixFog(tex.rgb * i.light, i.fogFactor), 1);
            }
            ENDHLSL
        }
    }
}
