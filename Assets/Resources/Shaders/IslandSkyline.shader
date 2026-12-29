Shader "WarZone/IslandSkyline"
{
    Properties { [HideInInspector] _WZExterior("Distant fraction",Float)=1 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../../Shaders/IslandAir.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _WZExterior;
            CBUFFER_END
            struct Input
            {
                float3 vertex:POSITION;
                half3 normal:NORMAL;
                half4 color:COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings { float4 pos:SV_POSITION; half4 lit:TEXCOORD0; };
            Varyings vert(Input i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                Varyings o;
                o.pos=TransformObjectToHClip(i.vertex);
                half3 n=TransformObjectToWorldNormal(i.normal);
                Light sun=GetMainLight();
                half3 albedo=i.color.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                albedo=SRGBToLinear(albedo);
                #endif
                float3 world=TransformObjectToWorld(i.vertex);
                half3 light=SampleSH(n)+sun.color*saturate(dot(n,sun.direction))*WZSunlight(world);
                o.lit=half4(albedo*light,WZAir(o.pos.z,world.y));
                return o;
            }
            half4 frag(Varyings i):SV_Target
            {
                if (_WZExterior < 1.0)
                {
                    float noise = frac(52.982 * frac(dot(floor(i.pos.xy),float2(.06711056,.00583715))));
                    if (noise >= _WZExterior) discard;
                }
                return half4(WZHaze(WZDisplay(i.lit.rgb),i.lit.w),1);
            }
            ENDHLSL
        }
    }
}
