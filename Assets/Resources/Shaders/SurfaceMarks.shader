Shader "WarZone/SurfaceMarks"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-20" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Mark { float4 p:SV_POSITION; half3 disk:TEXCOORD0; half4 tint:COLOR; };
            Mark vert(float3 vertex:POSITION, half4 color:COLOR, half3 uv:TEXCOORD0)
            {
                Mark o;
                o.p=TransformWorldToHClip(vertex);
                o.disk=uv;
                o.tint=color;
                return o;
            }
            half4 frag(Mark i):SV_Target
            {
                half r2=dot(i.disk.xy,i.disk.xy);
                half mask=saturate(1.0h-r2);
                mask*=mask;
                if (i.disk.z>.5h)
                {
                    half edge=max(.045h,fwidth(r2));
                    half ring=1.0h-smoothstep(.018h,.02h+edge,abs(r2-.71h));
                    half echo=1.0h-smoothstep(.0h,.04h+edge,abs(r2-.4h));
                    half glow = saturate(1.0h-abs(r2-.71h)*4.6h);
                    mask = ring + echo*.35h + glow*glow*(i.disk.z>1.5h ? .35 : .09);
                    if (i.disk.z>1.5h) i.tint.rgb+=half3(.38,.45,.44)*ring;
                }
                return half4(i.tint.rgb,i.tint.a*saturate(mask));
            }
            ENDHLSL
        }
    }
}
