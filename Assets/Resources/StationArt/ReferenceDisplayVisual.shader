Shader "WarZone/UI/ReferenceDisplayVisual"
{
    Properties
    {
        [PerRendererData] _MainTex ("Original artwork",2D) = "white" {}
        _Color ("Tint",Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags {"Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="False"}
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            fixed4 _Color;
            struct appdata {float4 vertex:POSITION; fixed4 color:COLOR; float2 uv:TEXCOORD0;};
            struct v2f {float4 vertex:SV_POSITION; fixed4 color:COLOR; float2 uv:TEXCOORD0;};
            v2f vert(appdata v)
            {
                v2f o; o.vertex=UnityObjectToClipPos(v.vertex);o.color=v.color*_Color;o.uv=v.uv;return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                fixed4 c=tex2D(_MainTex,i.uv);
                // A graphical color mask on the supplied 16:9 artwork.
                // It suppresses the painted amber sector so a separate rotating
                // decorative mesh is visible through the artwork.
                float2 p=(i.uv-float2(.5,.5))*float2(16.0/9.0,1);
                float inside=1.0-smoothstep(.33,.365,length(p));
                float quadrant=smoothstep(-.016,0,p.x)*smoothstep(-.016,0,p.y)*
                    (1.0-smoothstep(.008,.032,p.x-p.y*1.4));
                float chroma=smoothstep(.075,.18,c.r-c.b)*smoothstep(.015,.085,c.g-c.b)*
                    smoothstep(.035,.14,c.r-c.g);
                c.a*=1.0-inside*quadrant*chroma;
                return c*i.color;
            }
            ENDCG
        }
    }
}
