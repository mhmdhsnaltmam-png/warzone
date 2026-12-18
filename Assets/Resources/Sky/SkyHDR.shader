Shader "WarZone/SkyHDR"
{
    Properties
    {
        _MainTex ("Cloud density", 2D) = "gray" {}
        _Horizon ("Horizon", Color) = (.76,.84,.91,1)
        _Zenith ("Zenith", Color) = (.16,.40,.72,1)
        _SunDir ("Sun direction", Vector) = (0,1,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" }
        Cull Off
        ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            half4 _Horizon, _Zenith;
            float4 _SunDir;
            struct v2f { float4 pos : SV_POSITION; float3 ray : TEXCOORD0; };

            v2f vert(float4 vertex : POSITION)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(vertex);
                o.ray = vertex.xyz;
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.ray);
                float h = saturate(d.y);
                float haze = smoothstep(0.0, 0.24, h);
                half3 sky = lerp(_Horizon.rgb, _Zenith.rgb, sqrt(h));
                float3 delta = d - _SunDir.xyz;
                float r2 = dot(delta, delta);
                float edge = max(0.000008, fwidth(r2) * 0.5);
                float disc = 1.0 - smoothstep(0.000036-edge, 0.000036+edge, r2);
                float glow = 0.23 / (1.0 + 12.0*r2) + 0.58 / (1.0 + 640.0*r2);
                half3 warm = half3(1.0, 0.92, 0.76);
                sky += warm * (glow + disc) * haze;

                // Project onto a high layer with a rounded horizon; drift in world space.
                float2 uv = d.xz * (0.29 / (h + 0.12)) + float2(0.0008,0.00028) * _Time.y;
                half baseNoise = tex2D(_MainTex, uv).r;
                half detail = tex2D(_MainTex, float2(uv.x+uv.y,uv.y-uv.x)*2.65).r;
                half density = baseNoise + (detail - 0.46) * 0.38;
                half coverage = smoothstep(0.48, 0.62, density) * haze;
                half shade = smoothstep(0.53, 0.76, density);
                half3 cloud = lerp(half3(1.0,0.99,0.97), half3(0.68,0.76,0.85), shade);
                #ifndef UNITY_COLORSPACE_GAMMA
                cloud = GammaToLinearSpace(cloud);
                #endif
                cloud += warm * glow * (1.0 - shade);
                return half4(saturate(lerp(sky, cloud, coverage)), 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
