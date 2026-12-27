// A planet from its definition: the ground with its sea, painted from one map, or its clouds. The import makes the materials.
Shader "SpaceJunkyard/Planet"
{
    Properties
    {
        [NoScaleOffset] _Map ("Ways to coast, plants, ice, and mountains", Cube) = "black" {}
        [NoScaleOffset] _Impressions ("Fingerprints (RG slopes, B height)", 2D) = "gray" {}
        _Grain ("Surface relief", Range(0, 1)) = 0.78
        _Scale ("Tiles per diameter", Float) = 3
        _Wrap ("Diffuse wrap", Range(0, 0.6)) = 0.24
        _Roughness ("Clay roughness", Range(0.35, 1)) = 0.57
        // Vectors, because these are linear already.
        _Sea ("Deep sea", Vector) = (0, 0, 0, 0)
        _Shallow ("Shallow sea", Vector) = (0, 0, 0, 0)
        _Sand ("Sand", Vector) = (0, 0, 0, 0)
        _Land ("Land", Vector) = (0, 0, 0, 0)
        _Wood ("Woods", Vector) = (0, 0, 0, 0)
        _Dry ("Dry land", Vector) = (0, 0, 0, 0)
        _Rock ("Rock", Vector) = (0, 0, 0, 0)
        _Snow ("Snow", Vector) = (0, 0, 0, 0)
        _Ice ("Ice", Vector) = (0, 0, 0, 0)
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
            float4 _Sea;
            float4 _Shallow;
            float4 _Sand;
            float4 _Land;
            float4 _Wood;
            float4 _Dry;
            float4 _Rock;
            float4 _Snow;
            float4 _Ice;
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
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex PlanetVertex
            #pragma fragment PlanetFragment
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma shader_feature_local _CLOUDS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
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
            #include "PlanetPaint.hlsl"

            struct PlanetInput
            {
                UNITY_VERTEX_INPUT_INSTANCE_ID
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                #if !defined(_CLOUDS)
                    half4 color : COLOR;
                #endif
            };

            struct PlanetSurface
            {
                UNITY_VERTEX_INPUT_INSTANCE_ID
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                // How open the corner is to the sky in w.
                half4 normalOS : TEXCOORD2;
                half4 solar : TEXCOORD3;
                #if !defined(_CLOUDS)
                    // Only read when the map is not.
                    half4 paint : TEXCOORD4;
                #endif
            };

            PlanetSurface PlanetVertex(PlanetInput input)
            {
                PlanetSurface o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                o.positionOS = input.positionOS.xyz;
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                // Without the moon before the sun: the edge of its shadow is finer than a triangle.
                o.solar = SunExposure(o.positionWS, _SolarLight, 0);
                o.normalOS.xyz = input.normalOS;
                #if defined(_CLOUDS)
                    // Darker towards the ground.
                    o.normalOS.w = 0.55 + 0.45 * saturate((2 * length(input.positionOS.xyz) - 1.012) / 0.047);
                #else
                    o.normalOS.w = input.color.r;
                    o.paint = 0;
                    UNITY_BRANCH
                    if (_PlanetOff.x > 0)
                    {
                        half sea;
                        // Colours blend from corner to corner, so there is no edge to sharpen.
                        o.paint = PlanetPaint(SAMPLE_TEXTURECUBE_LOD(_Map, sampler_Map, input.positionOS.xyz, 0), 0.05, sea);
                    }
                #endif
                return o;
            }

            half4 PlanetFragment(PlanetSurface input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                // With multisampling a pixel at the edge of a triangle can lie outside it and read a little less than no light, which
                // would stand for the light of the studio.
                input.solar.w = _SolarLight.w < 0 ? input.solar.w : max(0, input.solar.w);
                half unblocked = _SolarLight.w > 0;
                UNITY_BRANCH
                if (unblocked > 0 && _SolarOccluder.w > 0)
                {
                    unblocked = SunPast(input.positionWS, _SolarLight.xyz, _SolarOccluder);
                    input.solar.w *= unblocked;
                }
                float3 normal = normalize(input.normalOS.xyz);
                #if defined(_CLOUDS)
                    half4 paint = half4(_Cloud.rgb, 0.64);
                #else
                    half4 paint = input.paint;
                    float edge = max(0.02, 0.7 * length(fwidth(input.positionWS)));
                    UNITY_BRANCH
                    if (_PlanetOff.x <= 0)
                    {
                        half sea;
                        paint = PlanetPaint(SAMPLE_TEXTURECUBE(_Map, sampler_Map, input.positionOS), edge, sea);
                        // Open water is the plain ball, and the dark at the foot of a coast stays on land.
                        normal = normalize(lerp(normal, normalize(input.positionOS), sea));
                        input.normalOS.w = lerp(input.normalOS.w, 1, sea);
                    }
                #endif
                half4 color = ShadeClay(input.positionOS, normal, input.positionWS, input.positionCS.xy, half4(paint.rgb, input.normalOS.w),
                    half2(paint.a, 0), input.solar);
                #if !defined(_CLOUDS)
                    UNITY_BRANCH
                    if (_PlanetOff.z < 1)
                    {
                        float3 toward = TransformWorldToObjectDir(GetWorldSpaceNormalizeViewDir(input.positionWS));
                        float3 sun = TransformWorldToObjectDir(input.solar.xyz);
                        color.rgb += (1 - _PlanetOff.z) * unblocked * PlanetAir(2 * input.positionOS, toward, sun);
                    }
                #endif
                return color;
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
