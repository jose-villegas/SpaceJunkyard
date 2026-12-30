Shader "SpaceJunkyard/Pressed Clay"
{
    Properties
    {
        [NoScaleOffset] _Impressions ("Fingerprints (RG slopes, B height)", 2D) = "gray" {}
        _Grain ("Surface relief", Range(0, 1)) = 0.78
        _Scale ("Tiles per unit", Float) = 0.31
        _Wrap ("Diffuse wrap", Range(0, 0.6)) = 0.24
        _Roughness ("Clay roughness", Range(0.35, 1)) = 0.57
        [HideInInspector] _SolarLight ("Solar light", Vector) = (0, 0, 0, -1)
        [HideInInspector] _SolarOccluder ("Solar occluder", Vector) = (0, 0, 0, 0)
        [Toggle] _PlainClay ("Unpainted sphere", Float) = 0
        [Toggle(_CLAY_FIELD)] _FieldPaint ("Workshop brush coordinates", Float) = 0
        [HideInInspector][NoScaleOffset] _ClayBrushes ("Piece poses", 2D) = "black" {}
        // Only the clay of a part in hand is ever see-through.
        [HideInInspector] _Cover ("Cover", Float) = 1
        [HideInInspector] _SrcBlend ("Source blend", Float) = 1
        [HideInInspector] _DstBlend ("Target blend", Float) = 0
        [HideInInspector] _ZWrite ("Depth", Float) = 1
        // 1 marks the pixels of a planet, for what is drawn over it. Whatever stands in front of it takes the mark away.
        [HideInInspector] _Planet ("Planet", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _SolarLight;
            float4 _SolarOccluder;
            float _PlainClay;
            float _Grain;
            float _Scale;
            float _Wrap;
            float _Roughness;
            float _Cover;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Clay"
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            Stencil
            {
                Ref [_Planet]
                WriteMask 1
                Pass Replace
            }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ClayVertex
            #pragma fragment ClayFragment
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma shader_feature_local _CLAY_FIELD
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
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
            #if defined(_CLAY_FIELD)
                #include "WorkshopPaint.hlsl"
                #include "ClayGroove.hlsl"
                TEXTURE2D(_ClayBrushes);

                // The vertex carries its paint weight in w and the piece that paints it in the normal's w. Its place in
                // that piece's paint is the same rotation the field uses, so it stays exact across large triangles.
                float4 BrushData(float4 position, float piece)
                {
                    int column = (int)round(piece * 127);
                    float4 center = LOAD_TEXTURE2D_LOD(_ClayBrushes, int2(column, 0), 0);
                    float4 rotation = LOAD_TEXTURE2D_LOD(_ClayBrushes, int2(column, 1), 0);
                    return float4(BrushSpace(position.xyz - center.xyz, rotation), position.w * center.w);
                }

                float3 BrushAxis(float piece)
                {
                    float4 rotation = LOAD_TEXTURE2D_LOD(_ClayBrushes, int2((int)round(piece * 127), 1), 0);
                    // BrushSpace undoes a rotation. The opposite one puts the axis where the part has it.
                    return BrushSpace(float3(1, 0, 0), float4(-rotation.xyz, rotation.w));
                }

                // Which part the piece is, for the rest of its paint.
                float BrushShape(float piece)
                {
                    return LOAD_TEXTURE2D_LOD(_ClayBrushes, int2((int)round(piece * 127), 2), 0).x;
                }
            #endif

            struct ClayInput
            {
                UNITY_VERTEX_INPUT_INSTANCE_ID
                float4 positionOS : POSITION;
                float4 normalOS : NORMAL;
                #if !defined(_CLAY_FIELD)
                    half4 pigment : COLOR;
                    float4 data : TEXCOORD0;
                #endif
            };

            struct ClaySurface
            {
                UNITY_VERTEX_INPUT_INSTANCE_ID
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalOS : TEXCOORD2;
                #if !defined(_CLAY_FIELD)
                    half4 pigment : COLOR;
                #endif
                float4 data : TEXCOORD3;
                half4 solar : TEXCOORD4;
                #if defined(_CLAY_FIELD)
                    // The same for the whole triangle, which never blends two shapes' markings.
                    nointerpolation float shape : TEXCOORD5;
                    // Which way that part's length lies.
                    nointerpolation half3 axis : TEXCOORD6;
                #endif
            };

            half4 SunExposure(float3 world, float4 source, float4 blocker)
            {
                if (source.w <= 0)
                    return half4(0, 0, 1, source.w);

                float3 ray = source.xyz - world;
                float3 direction = SafeNormalize(ray);
                half light = 1;
                if (source.w > 1)
                {
                    // The radial horizon also shadows raised clouds and surface relief.
                    float3 outward = SafeNormalize(world - TransformObjectToWorld(float3(0, 0, 0)));
                    light = smoothstep(-.09, .09, dot(outward, direction));
                }
                if (blocker.w > 0)
                {
                    float3 offset = blocker.xyz - world;
                    float nearest = saturate(dot(offset, ray) / max(dot(ray, ray), 1e-6));
                    float separation = length(offset - ray * nearest);
                    light *= smoothstep(blocker.w * .97, blocker.w * 1.03, separation);
                }
                return half4(direction, light);
            }

            ClaySurface ClayVertex(ClayInput input)
            {
                ClaySurface o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                o.positionOS = input.positionOS.xyz;
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.solar = SunExposure(o.positionWS, _SolarLight, _SolarOccluder);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalOS = input.normalOS.xyz;
                #if defined(_CLAY_FIELD)
                    o.data = BrushData(input.positionOS, input.normalOS.w);
                    o.shape = BrushShape(input.normalOS.w);
                    o.axis = BrushAxis(input.normalOS.w);
                #else
                    o.pigment = half4(PositivePow(input.pigment.rgb, 2.2), input.pigment.a);
                    o.data = input.data;
                    if (_PlainClay > 0)
                    {
                        o.pigment = half4(.56h, .53h, .52h, 1);
                        o.data.xy = float2(.64, 0);
                    }
                #endif
                return o;
            }

            half4 ClayFragment(ClaySurface input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                #if defined(_CLAY_FIELD)
                    half4 pigment = half4(WorkshopPaint(input.positionOS, input.data, input.shape), 1);
                    half2 finish = half2(.64h, 0);
                    float3 normal = normalize(input.normalOS);
                    pigment.a = PressGroove(input.data, input.shape, input.axis, fwidth(input.data.x), normal);
                    input.normalOS = normal;
                #else
                    half4 pigment = input.pigment;
                    half2 finish = input.data.xy;
                #endif
                half4 shade = ShadeClay(input.positionOS, input.normalOS, input.positionWS, input.positionCS.xy, pigment, finish, input.solar);
                return half4(shade.rgb, shade.a * _Cover);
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
