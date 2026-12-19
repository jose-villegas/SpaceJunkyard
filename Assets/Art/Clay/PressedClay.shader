Shader "SpaceJunkyard/Pressed Clay"
{
    Properties
    {
        [NoScaleOffset] _Impressions ("Fingerprints (RG slopes, B height)", 2D) = "gray" {}
        _Grain ("Surface relief", Range(0, 1)) = 0.78
        _Scale ("Tiles per unit", Float) = 0.31
        _Wrap ("Diffuse wrap", Range(0, 0.6)) = 0.24
        _Roughness ("Clay roughness", Range(0.35, 1)) = 0.57
        _Fill ("Sky fill", Color) = (0.53, 0.62, 0.79, 1)
        _Rim ("Backlight", Color) = (1, 0.65, 0.39, 1)
        [Toggle(_CLAY_FIELD)] _FieldPaint ("Workshop brush coordinates", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _Fill;
            float4 _Rim;
            float _Grain;
            float _Scale;
            float _Wrap;
            float _Roughness;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Clay"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ClayVertex
            #pragma fragment ClayFragment
            #pragma shader_feature_local _CLAY_FIELD
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include "ClayLighting.hlsl"
            #if defined(_CLAY_FIELD)
                #include "WorkshopPaint.hlsl"
            #endif

            struct ClayInput
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                #if !defined(_CLAY_FIELD)
                    half4 pigment : COLOR;
                #endif
                float4 data : TEXCOORD0;
            };

            struct ClaySurface
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalOS : TEXCOORD2;
                #if !defined(_CLAY_FIELD)
                    half4 pigment : COLOR;
                #endif
                float4 data : TEXCOORD3;
            };

            ClaySurface ClayVertex(ClayInput input)
            {
                ClaySurface o;
                o.positionOS = input.positionOS;
                o.positionWS = TransformObjectToWorld(input.positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalOS = input.normalOS;
                #if !defined(_CLAY_FIELD)
                    o.pigment = half4(PositivePow(input.pigment.rgb, 2.2), input.pigment.a);
                #endif
                o.data = input.data;
                return o;
            }

            half4 ClayFragment(ClaySurface input) : SV_Target
            {
                #if defined(_CLAY_FIELD)
                    half4 pigment = half4(WorkshopPaint(input.positionOS, input.data), 1);
                    half2 finish = half2(.64h, 0);
                #else
                    half4 pigment = input.pigment;
                    half2 finish = input.data.xy;
                #endif
                return ShadeClay(input.positionOS, input.normalOS, input.positionWS, input.positionCS.xy, pigment, finish);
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
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }
    }
}
