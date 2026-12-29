Shader "WarZone/SheetLight"
{
    Properties
    {
        _MainTex("Frames", 2D) = "white" {}
        [HideInInspector] _Dest("Destination", Float) = 10
        [HideInInspector] _Smoke("Smoke opacity", Float) = 0
        [HideInInspector] _BlackPlate("Video plate", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend One [_Dest]
            ColorMask RGB
            Cull Off ZWrite Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                half _Smoke, _BlackPlate;
            CBUFFER_END
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            V vert(float3 p : POSITION, float2 uv : TEXCOORD0, half4 color : COLOR)
            {
                V o;
                o.pos = TransformObjectToHClip(p);
                o.uv = uv;
                o.color = color;
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half4 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv) * i.color;
                half peak = max(c.r, max(c.g, c.b));
                // Screen-blend black video plates. Retain smoke opacity in the cooler blast frames.
                half a = c.a * lerp(1.0h, smoothstep(.003h,.035h,peak), _BlackPlate);
                return half4(c.rgb * a, a * _Smoke * (1.0h - smoothstep(.25h,.9h,peak)));
            }
            ENDHLSL
        }
    }
}
