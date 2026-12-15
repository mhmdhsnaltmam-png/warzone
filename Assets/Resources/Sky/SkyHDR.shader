// سماء HDRI (equirectangular) للقبة: يطبّق tone mapping ثم ترميز gamma عند الحاجة.
// CG عادي (UnityCG) ليعمل مع Built-in و URP معاً، مثل UI/Default المستخدم في القبة القديمة.
Shader "WarZone/SkyHDR"
{
    Properties
    {
        _MainTex ("Sky (equirectangular HDR)", 2D) = "black" {}
        _Exposure ("Exposure", Float) = 1
        _Tonemap ("Tonemap HDR", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _Exposure;
            float _Tonemap;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 c = tex2D(_MainTex, i.uv).rgb * _Exposure;
                if (_Tonemap < 0.5) return fixed4(saturate(c), 1);
                // ACES (Narkowicz): يحوّل قيم HDR (الشمس > 1) إلى 0..1
                c = saturate((c * (2.51 * c + 0.03)) / (c * (2.43 * c + 0.59) + 0.14));
                #ifdef UNITY_COLORSPACE_GAMMA
                c = pow(c, 1.0 / 2.2);   // مشروعك Gamma، فنرمّز يدوياً
                #endif
                return fixed4(c, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
