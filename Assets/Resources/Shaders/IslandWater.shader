Shader "WarZone/IslandWater"
{
    Properties
    {
        _MainTex("Surface",2D)="white" {}
        _Color("Water",Color)=(.035,.20,.30,1)
        _Channel("River geometry",Float)=0
        _OceanSlope("Ocean slope",2D)="gray" {}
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
            #pragma multi_compile_local_fragment _ WZ_WATER_SCENE
            #pragma multi_compile_local_fragment _ WZ_WATER_LITE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../../Shaders/IslandAir.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #if defined(WZ_WATER_SCENE)
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            half _WZShoreBlend;

            // A few short screen-space probes. Reject occluders in front of the water,
            // rays leaving the viewport and far-plane hits. Retain analytical sky at misses.
            half4 ShoreReflection(float3 world, float3 ray, float surfaceZ)
            {
                float4 start = TransformWorldToHClip(world);
                float4 delta = mul(UNITY_MATRIX_VP, float4(ray,0));
                float2 bestUV = 0;
                float confidence = 0;
                float stride = 2.4;
                [unroll] for (int j=0; j<5; j++)
                {
                    float4 q = start + delta * stride;
                    float2 uv = q.xy * float2(.5, .5*_ProjectionParams.x) / max(.01,q.w) + .5;
                    float2 edge = min(uv,1.0-uv);
                    float z = LinearEyeDepth(SampleSceneDepth(saturate(uv)),_ZBufferParams);
                    float match = saturate(1.0 - abs(q.w-z) / (.6 + .24 * stride));
                    match *= step(.01,q.w) * (1.0-step(_ProjectionParams.z*.99,z));
                    match *= saturate(min(edge.x,edge.y)*18.0) * saturate((z-surfaceZ-.08)*2.0);
                    if (match > confidence) { confidence = match; bestUV = uv; }
                    stride *= 2.05;
                }
                return half4(SampleSceneColor(saturate(bestUV)), confidence);
            }
            #endif
            TEXTURE2D(_WZSurvey); SAMPLER(sampler_WZSurvey);
            TEXTURE2D(_OceanSlope); SAMPLER(sampler_OceanSlope);
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                half _Channel;
            CBUFFER_END
            half _WZStorm, _WZDusk, _WZDetail;
            struct Input { float4 vertex:POSITION; float2 uv:TEXCOORD0; };
            struct Out { float4 clipPos:SV_POSITION; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; half2 air:TEXCOORD2; };
            Out vert(Input v)
            {
                Out o;
                o.world=TransformObjectToWorld(v.vertex.xyz);
                o.clipPos=TransformWorldToHClip(o.world);
                o.air=half2(WZAir(o.clipPos.z,o.world.y),WZSunlight(o.world));
                o.uv=v.uv;
                return o;
            }
            // Reference ocean: crossed, uneven swells and narrow wind ripples.
            // World coordinates keep the pattern continuous between viewpoints.
            // The lite route evaluates only the three broad bands.
            float3 OceanBands(float2 p, float t, float fine)
            {
                t*=1.22; // A modest increase in visual wave motion.
                float a=dot(p,float2(.55,.19))+t*.72;
                float b=dot(p,float2(-.31,.91))-t*1.03;
                float c=dot(p,float2(1.23,.64))+t*1.46+.65*sin(a);
                float2 slope=float2(.94,.33)*sin(a)*.047
                    +float2(-.32,.95)*sin(b+.45*sin(a))*.036
                    +float2(.89,.46)*sin(c)*.023;
                float crest=.50+.14*cos(a)+.12*cos(b)+.07*cos(c);
                #if !defined(WZ_WATER_LITE)
                // Tileable random-phase slope field, two drifting scales.
                // Mip filtering naturally softens fine ripples at distance.
                float3 r1=SAMPLE_TEXTURE2D(_OceanSlope,sampler_OceanSlope,p*.036+float2(.008,.004)*t).rgb;
                float3 r2=SAMPLE_TEXTURE2D(_OceanSlope,sampler_OceanSlope,p*.106+float2(-.015,.010)*t).rgb;
                slope+=(r1.xy*2-1)*.28+(r2.xy*2-1)*(.085*fine);
                crest=saturate(crest*.45+r1.z*.67+r2.z*.15);
                #endif
                return float3(slope,saturate(crest));
            }
            // Signed distance from the baked shoreline: positive on the sea side.
            // A narrow broken wash advances towards the beach and fades as it recedes.
            half OceanShoreFoam(float shelf,float2 p,float clock)
            {
                float t=clock*1.22;
                float broken=.5+.5*sin(dot(p,float2(.42,-.27))+t*.31);
                float ripple=.24*sin(dot(p,float2(.61,.39))-t*.62);
                float phase=shelf*1.65+t*1.54+ripple;
                float crest=pow(saturate(.5+.5*cos(phase)),12);
                float edge=1-smoothstep(.22,.83,abs(shelf-(.55+.38*sin(t*1.54)+ripple)));
                float taper=(1-smoothstep(2.2,7.0,shelf))*smoothstep(-.6,.15,shelf);
                return half(saturate((crest*.54+edge*.48)*taper*(.32+.68*broken)));
            }
            half4 frag(Out i):SV_Target
            {
                float3 eye=GetCameraPositionWS()-i.world;
                half3 v=SafeNormalize(eye);
                float d2 = dot(eye,eye);
                #if defined(WZ_WATER_LITE)
                // Mobile ocean: animated normals and analytical sky/sun only.
                // No scene copies or shadow-map read; one survey sample close to shore.
                float3 oceanBands=OceanBands(i.world.xz,_Time.y,0);
                half2 slope=half2(oceanBands.xy);
                slope*=1.0h-smoothstep(360000.,9000000.,d2);
                half3 n=normalize(half3(slope.x,1,slope.y));
                half3 reflected=reflect(-v,n);
                half edge=1.0h-saturate(dot(v,n));
                half fresnel=.04h+.83h*edge*edge*edge;
                Light sun=GetMainLight();
                half sunDot=saturate(dot(reflected,sun.direction));
                half glint=pow(sunDot,65.0h);
                half across=reflected.x*sun.direction.z-reflected.z*sun.direction.x;
                half path=saturate(1.0h-abs(reflected.y-sun.direction.y)*1.7h);
                path*=path*saturate(dot(reflected.xz,sun.direction.xz))/(1.0h+110.0h*across*across);
                half3 sky=lerp(half3(_WZAir.xyz),half3(.13,.35,.60),sqrt(saturate(reflected.y)));
                half3 body=_Color.rgb*(.74h+.38h*oceanBands.z);
                half coastalFoam=0;
                UNITY_BRANCH if (d2<22500.0)
                {
                    float2 coastUV=saturate(i.world.xz*.00025+.5)*(2047./2048.)+.5/2048.;
                    float coastShelf=(.5-SAMPLE_TEXTURE2D(_WZSurvey,sampler_WZSurvey,coastUV).g)*210.;
                    half closeFade=1-smoothstep(10000.,22500.,d2);
                    half3 sandTint=half3(.60,.54,.41);
                    #ifndef UNITY_COLORSPACE_GAMMA
                    sandTint=SRGBToLinear(sandTint);
                    #endif
                    body=lerp(sandTint,body,smoothstep(0.,11.,coastShelf)+(1-smoothstep(0.,11.,coastShelf))*(1-closeFade));
                    coastalFoam=OceanShoreFoam(coastShelf,i.world.xz,_Time.y)*closeFade;
                }
                half3 lit=lerp(body,sky,fresnel);
                lit+=half3(.025h,.135h,.14h)*oceanBands.z*(1.0h-fresnel);
                lit=lerp(lit,half3(.80,.88,.87),coastalFoam*.63h);
                half visible=i.air.y*(1.0h-.80h*_WZStorm);
                lit+=(glint*.18h+path*.14h)*sun.color*visible;
                return half4(WZHaze(WZDisplay(lit),i.air.x),1);
                #else
                half ocean=1.0h-saturate(_Channel);
                half nearWaves = 1.0h - smoothstep(1600.0,40000.0,d2);
                // Coordinate 1 is the channel centre, 0/2 are 15 m from the centre.
                // Baked shelf distance keeps foam and shallow colour on the irregular coast.
                float bank = abs(i.uv.x - 1.0) * 15.0;
                float riverDepth = saturate((2.15 * (1.0 - smoothstep(7.0,15.0,bank)) - .55) / 1.6);
                float2 atlasUV=saturate(i.world.xz*.00025+.5)*(2047./2048.)+.5/2048.;
                float shelf=(.5-SAMPLE_TEXTURE2D(_WZSurvey,sampler_WZSurvey,atlasUV).g)*210.;
                float seaDepth=smoothstep(-.5,32.,shelf);
                half mouth = smoothstep(-3.18,-1.75,i.world.y);
                half depth = lerp(seaDepth,riverDepth,_Channel*mouth);
                half shoreWeight = 0;
                #if defined(WZ_WATER_SCENE)
                float surfaceZ = -TransformWorldToView(i.world).z;
                float2 screenUV = GetNormalizedScreenSpaceUV(i.clipPos);
                // Do not pay for a scene-depth fetch on distant ocean pixels.
                shoreWeight = _WZShoreBlend * (1.0 - smoothstep(900.,3600.,d2));
                UNITY_BRANCH if (shoreWeight > .001h)
                {
                    float bedZ = LinearEyeDepth(SampleSceneDepth(screenUV),_ZBufferParams);
                    float thickness = max(0.0,bedZ - surfaceZ) * max(.10,abs(v.y));
                    depth = lerp(depth, smoothstep(.03,lerp(3.0,1.15,_Channel*mouth),thickness), shoreWeight);
                }
                #endif
                float2 wave = float2(dot(i.world.xz,float2(.83,.32)),dot(i.world.xz,float2(-.44,1.46)));
                float phase = _Time.y + _Channel * mouth * i.uv.y * 3.0;
                half2 swell = sin(wave + phase * float2(.93,-1.14));
                half2 small = 0;
                UNITY_BRANCH if (_WZDetail >= 2 && d2 < 40000.0)
                    small = sin(wave.yx*float2(4.74,6.21)+swell+phase*float2(2.3,-2.74)) * nearWaves;
                half2 channelSlope=(swell*.05h+small*.036h)*(1.0h-smoothstep(90000.,490000.,d2));
                // Long slow rolling crests remain animated offshore. Fade the
                // fine detail earlier so distant highlights do not alias.
                float3 oceanBands=0;
                UNITY_BRANCH if (ocean>.001h)
                    oceanBands=OceanBands(i.world.xz,_Time.y,nearWaves);
                half2 seaSlope=half2(oceanBands.xy);
                seaSlope*=1.0h-smoothstep(360000.,9000000.,d2);
                half2 slope=lerp(channelSlope,seaSlope,ocean)*(1.0h+.7h*_WZStorm);
                half3 n=normalize(half3(slope.x,1,slope.y));
                half3 reflected=reflect(-v,n);
                half f=1-saturate(dot(v,n));
                // Air to water (IOR 1.333). Scene hits change radiance, not reflectance.
                half fresnel=lerp(.0204h+.9796h*f*f*f*f*f,.04h+.83h*f*f*f,ocean);
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world),i.world,half4(1,1,1,1));
                half visibility = i.air.y * sun.shadowAttenuation * (1.0h - .84h*_WZStorm);
                half spec = saturate(dot(reflected,sun.direction));
                // Widen unresolved crests instead of flashing one pixel as the camera moves.
                half spread = saturate(fwidth(spec)*86.0h);
                half gloss=lerp(lerp(52.0h,150.0h,nearWaves),lerp(58.0h,175.0h,nearWaves),ocean);
                half glint = pow(spec,lerp(gloss,32.0h,spread))*(1.0h-.56h*spread);
                // Broaden the reflection in elevation, keep it narrow across the sun's azimuth.
                half across = reflected.x*sun.direction.z - reflected.z*sun.direction.x;
                half path = saturate(1.0h-abs(reflected.y-sun.direction.y)*1.95h);
                path *= path * saturate(dot(reflected.xz,sun.direction.xz)) / (1.0h+lerp(260.0h,118.0h,ocean)*across*across);
                half3 shallows = lerp(half3(.15,.39,.37),half3(.21,.35,.26),_Channel*mouth);
                #ifndef UNITY_COLORSPACE_GAMMA
                shallows *= shallows;
                #endif
                half3 body = lerp(shallows,_Color.rgb,depth);
                body=lerp(body,body*half3(.92,1.06,1.12)*(.74h+.38h*oceanBands.z),ocean);
                half3 sandTint=half3(.60,.54,.41);
                #ifndef UNITY_COLORSPACE_GAMMA
                sandTint=SRGBToLinear(sandTint);
                #endif
                half sandWeight=ocean*(1-smoothstep(0.,11.,shelf));
                body=lerp(body,sandTint,sandWeight*.88h);
                body *= (.6h+.4h*sun.shadowAttenuation) * (1.0h-.22h*_WZStorm);
                half3 zenith = lerp(half3(.16,.40,.72),half3(.13,.23,.46),_WZDusk);
                #ifndef UNITY_COLORSPACE_GAMMA
                zenith = SRGBToLinear(zenith);
                #endif
                half3 horizon = half3(_WZAir.xyz);
                half3 sky = lerp(horizon,zenith,sqrt(saturate(reflected.y)));
                sky = lerp(sky,horizon*.75h,_WZStorm);
                // One deliberately blurred sample of the same moving layer as the dome.
                // Use the reflected direction at the fragment rather than mirroring the camera.
                UNITY_BRANCH if (_WZCloudGain > .001h && d2 < 40000.0 && reflected.y > .01h)
                {
                    float2 cloudsUV = WZCloudUV(i.world,reflected);
                    float density = SAMPLE_TEXTURE2D_LOD(_WZCloudField,sampler_WZCloudField,cloudsUV,2.1).r;
                    half cover = half(smoothstep(.43,.66,density) * smoothstep(.01,.24,float(reflected.y)));
                    half3 tint = lerp(half3(.80,.83,.90),half3(.91,.60,.39),_WZDusk);
                    sky = lerp(sky,tint,cover*nearWaves*.56h*(1.0h-_WZStorm));
                }
                // When a localized probe is bound, tint the near reflection only. The dome
                // remains the fallback for procedural districts without a probe.
                UNITY_BRANCH if (_WZDetail >= 3 && d2 < 6400.0 && unity_SpecCube0_ProbePosition.w > 0)
                {
                    half3 local = GlossyEnvironmentReflection(reflected,.26h,1.0h);
                    sky = lerp(sky,local,.38h*(1.0h-smoothstep(1600.,6400.,d2)));
                }
                #if defined(WZ_WATER_SCENE)
                UNITY_BRANCH if (shoreWeight > .001h && reflected.y > 0.0h)
                {
                    half4 scene = ShoreReflection(i.world,reflected,surfaceZ);
                    half coverage = shoreWeight * scene.a * saturate(reflected.y * 12.0h);
                    sky = lerp(sky,scene.rgb,.83h*coverage);
                    visibility *= 1.0h - .74h*coverage;
                }
                // Shallow fragments inherit the bank, including stones protruding through the water.
                UNITY_BRANCH if (shoreWeight > .001h && depth < .56h)
                    body = lerp(body, SampleSceneColor(screenUV), shoreWeight*(1.0h-smoothstep(0,.56h,depth))*.76h);
                #endif
                half shoal=(1.0h-smoothstep(.0h,.23h,depth))*nearWaves;
                half surf=OceanShoreFoam(shelf,i.world.xz,_Time.y)*ocean
                    *(1-smoothstep(22500.,90000.,d2));
                half foamCrest = swell.x+.6h*small.y;
                half wash = 1.0h-smoothstep(.015h,.08h,abs(depth-.075h-.035h*foamCrest));
                half foam = saturate(smoothstep(.46h,1.35h,foamCrest) +
                    wash*smoothstep(-.55h,.62h,foamCrest)*shoreWeight) * shoal;
                // A quiet, refracted second crest breaks up the sun path without another texture.
                half crest = saturate(.54h + .31h*swell.x - .20h*swell.y + .29h*small.x);
                path *= lerp(1.0h,.42h+1.24h*crest,nearWaves);
                half3 lit = lerp(body,sky,fresnel);
                // A subdued blue-green light pattern below the surface, not white foam.
                lit+=half3(.025h,.135h,.14h)*oceanBands.z*ocean*(1.0h-fresnel)
                    *lerp(.55h,1.0h,1.0h-depth);
                lit=lerp(lit,half3(.80,.88,.87)*(.48h+.52h*visibility),surf*.68h);
                // Ocean sheen is visible during daylight as well as at dusk.
                half sunPath=lerp(_WZDusk*.72h,lerp(.14h,.32h,_WZDusk),ocean);
                lit+=(.16h*foam*(1-ocean)+glint*lerp(.46h,.20h,ocean)+path*sunPath)*sun.color*visibility;
                return half4(WZHaze(WZDisplay(lit),i.air.x),1);
                #endif
            }
            ENDHLSL
        }
    }
}
