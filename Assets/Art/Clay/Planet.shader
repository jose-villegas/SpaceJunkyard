// A planet from its definition: the ground with its sea, with its finished colours in one map, or its clouds. The import makes
// the materials. What is the same for a whole triangle is worked out at its corners, and light is counted in the space of the planet.
Shader "SpaceJunkyard/Planet"
{
    Properties
    {
        [NoScaleOffset] _Map ("Colours, and how much clay is not glazed", Cube) = "gray" {}
        [NoScaleOffset] _Impressions ("Fingerprints (RG slopes, B height)", 2D) = "gray" {}
        _Grain ("Surface relief", Range(0, 1)) = 0.78
        _Scale ("Tiles per diameter", Float) = 3
        _Wrap ("Diffuse wrap", Range(0, 0.6)) = 0.24
        _Roughness ("Clay roughness", Range(0.35, 1)) = 0.57
        // Vectors, because these are linear already.
        _Cloud ("Clouds", Vector) = (0, 0, 0, 0)
        _Air ("Air, and its thickness in radii", Vector) = (0, 0, 0, 0.035)
        _DayLine ("Air where day begins", Vector) = (0, 0, 0, 0)
        [HideInInspector] _SolarLight ("Solar light", Vector) = (0, 0, 0, -1)
        [HideInInspector] _SolarOccluder ("Solar occluder", Vector) = (0, 0, 0, 0)
        [Toggle(_CLOUDS)] _Clouds ("Clouds", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _SolarLight;
            float4 _SolarOccluder;
            float4 _Cloud;
            float4 _Air;
            float4 _DayLine;
            float _Grain;
            float _Scale;
            float _Wrap;
            float _Roughness;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Planet"
            Tags { "LightMode"="UniversalForwardOnly" }
            // As in PressedClay.shader: these pixels show a planet.
            Stencil
            {
                Ref 1
                WriteMask 1
                Pass Replace
            }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex PlanetVertex
            #pragma fragment PlanetFragment
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma shader_feature_local _CLOUDS
            // Colours from the corners alone. Compiled on its own, because a phone also pays for what it only skips. See PlanetEffects.
            #pragma multi_compile _ _PLANET_PLAIN
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #ifdef UNITY_DOTS_INSTANCING_ENABLED
                UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
                    UNITY_DOTS_INSTANCED_PROP(float4, _SolarLight)
                    UNITY_DOTS_INSTANCED_PROP(float4, _SolarOccluder)
                UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)
                #define _SolarLight UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _SolarLight)
                #define _SolarOccluder UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _SolarOccluder)
            #endif
            #include "ClayLighting.hlsl"
            #include "ClaySun.hlsl"
            #if !defined(_CLOUDS) && !defined(_PLANET_PLAIN)
                #define PAINTED
            #endif

            TEXTURECUBE(_Map);
            SAMPLER(sampler_Map);
            // From 0, so that nothing set means all of it. The game sets it in PlanetEffects.
            float _PlanetAirOff;

            struct PlanetInput
            {
                UNITY_VERTEX_INPUT_INSTANCE_ID
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                #if !defined(_CLOUDS)
                    // Roots of the colour, and how open the corner is to the sky.
                    half4 color : COLOR;
                #endif
            };

            struct PlanetSurface
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                // How open the corner is to the sky in w.
                half4 normalOS : TEXCOORD1;
                // Towards the sun, and in w how much of it is above the horizon.
                half4 sun : TEXCOORD2;
                float3 eye : TEXCOORD3;
                // From the middle of the shadow of a moon, in its radii. It hardly bends across a triangle, so the edge stays round.
                float3 moon : TEXCOORD4;
                half3 air : TEXCOORD5;
                nointerpolation half3 up : TEXCOORD6;
                #if defined(PAINTED)
                    nointerpolation half3 ahead : TEXCOORD7;
                #elif !defined(_CLOUDS)
                    half3 paint : TEXCOORD7;
                #endif
            };

            // The edge of the air: blue where the sun reaches it, warm where day begins. Outward is from the middle of the
            // planet, in its radii, and toward is where the eye is.
            half3 PlanetAir(float3 outward, float3 toward, float3 sun)
            {
                // How far out the line of sight passes the middle.
                float past = length(outward - toward * dot(outward, toward));
                float within = saturate((past - 0.8) / 0.2);
                // Mountains that rise above the air stand clear of it.
                float rim = past < 1 ? within * within * within : exp((1 - past) / (_Air.w * 0.33));
                float day = dot(normalize(outward), sun);
                float dawn = exp(-day * day * 82.6);
                float glow = (day - 0.03) * 8;
                return _Air.rgb * (0.75 * saturate((day + 0.12) * 2.5) * rim) + _DayLine.rgb * (0.55 * dawn * rim + 0.009 * exp(-glow * glow));
            }

            float3 FromShadow(float3 world, float3 source, float4 moon)
            {
                if (moon.w <= 0)
                    return float3(9, 0, 0);
                float3 ray = source - world;
                float3 offset = moon.xyz - world;
                return (offset - ray * saturate(dot(offset, ray) / max(dot(ray, ray), 1e-6))) / moon.w;
            }

            PlanetSurface PlanetVertex(PlanetInput input)
            {
                PlanetSurface o;
                UNITY_SETUP_INSTANCE_ID(input);
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                float4 source = _SolarLight;
                o.positionCS = TransformWorldToHClip(world);
                o.positionOS = input.positionOS.xyz;
                o.normalOS.xyz = input.normalOS;
                // Without the moon, whose edge is finer than a triangle. Where there is no such sun the light of the scene shines.
                half4 solar = source.w < 0 ? half4(_MainLightPosition.xyz, 1) : SunExposure(world, source, 0);
                o.sun = half4(TransformWorldToObjectDir(solar.xyz), solar.w);
                o.eye = TransformWorldToObjectDir(GetWorldSpaceViewDir(world), false);
                o.moon = FromShadow(world, source.xyz, _SolarOccluder);
                o.up = TransformWorldToObjectDir(float3(0, 1, 0));
                o.air = 0;
                #if defined(_CLOUDS)
                    // Darker towards the ground.
                    o.normalOS.w = 0.55 + 0.45 * saturate((2 * length(input.positionOS.xyz) - 1.012) / 0.047);
                #else
                    o.normalOS.w = input.color.a;
                    UNITY_BRANCH
                    if (_PlanetAirOff < 1 && source.w > 0)
                        o.air = (1 - _PlanetAirOff) * PlanetAir(2 * input.positionOS.xyz, normalize(o.eye), o.sun.xyz);
                #endif
                #if defined(PAINTED)
                    o.ahead = TransformWorldToObjectDir(float3(0, 0, 1));
                #elif !defined(_CLOUDS)
                    o.paint = input.color.rgb * input.color.rgb;
                #endif
                return o;
            }

            // ShadeClay for one sun and no studio, in the space of the planet.
            half4 PlanetFragment(PlanetSurface input) : SV_Target
            {
                half open = input.normalOS.w;
                half3 n = normalize(input.normalOS.xyz);
                #if defined(PAINTED)
                    half4 paint = SAMPLE_TEXTURECUBE(_Map, sampler_Map, input.positionOS);
                    half clay = paint.a;
                    // Open water is the plain ball, and the dark at the foot of a coast stays on land. PlanetPaint.Glazed is all sea.
                    half sea = saturate((1 - clay) * 1.0857h);
                    n = normalize(lerp(n, half3(input.positionOS * 2), sea));
                    open = lerp(open, 1, sea);
                #elif defined(_CLOUDS)
                    half3 paint = _Cloud.rgb;
                    const half clay = 1;
                #else
                    half3 paint = input.paint;
                    const half clay = 1;
                #endif
                half height;
                n = normalize(PressedSlope(input.positionOS * _Scale, n, _Grain * clay, height));
                half3 v = normalize(input.eye);
                half3 l = input.sun.xyz;
                half moonlit = smoothstep(.97, 1.03, length(input.moon));
                // With multisampling a pixel at the edge of a triangle can lie outside it and read less than no light.
                half lit = saturate(input.sun.w) * moonlit;
                half nl = dot(n, l);
                half nv = saturate(dot(n, v));
                half3 albedo = paint.rgb * (1 + height * clay * 0.52h);
                half3 key = _MainLightColor.rgb * lit;
                half wrap = _Wrap * clay;
                half diffuse = saturate((nl + wrap) / (1 + wrap));
                half3 scatter = half3(1, .32, .12) * (clay * saturate(1 - abs(nl) * 2) * wrap);
                half day = lit * smoothstep(-.22h, .4h, nl);
                half3 fill = ClayFill * (0.6h + 0.28h * dot(n, input.up)) * lerp(half3(.12h, .17h, .32h), half3(.7h, .78h, .9h), day);
                half edge = (1 - nv) * saturate(nl);
                half3 color = albedo * (fill + (diffuse + scatter) * key * INV_PI);
                color += Glint(n, v, l, lerp(0.32h, _Roughness, clay)) * key;
                color += ClayRim * lit * (albedo + .38h) * (edge * edge * 4.5h);
                #if defined(PAINTED)
                    half g = 1 - nv;
                    color += ClayFill * ((.1h + .9h * day) * (1 - clay) * (g * g * g + .36h * pow(saturate(-dot(n, input.ahead)), 26)));
                #endif
                half ao = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(input.positionCS)).indirectAmbientOcclusion;
                color *= ao * ao * lerp(0.14h, 1, open);
                return half4(color + input.air * moonlit, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitDepthNormalsPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }
    }
}
