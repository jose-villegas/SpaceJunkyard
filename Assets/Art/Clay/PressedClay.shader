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
            #include "ClaySun.hlsl"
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

                // Full relief reads as a net on a large flat face, so it loses this much there.
                static const half FlatCalm = .52h;
                // The large faces of the hull, as ClayBrushes.LargeFaces finds them. Those of the pieces come with their paint.
                static const float3 HullFaces = float3(0, 1, 0);

                // How far the clay faces straight out of a large flat face. The normal says so without a seam: how fast it turns
                // is one value for a whole triangle, and hardly a vertex is left in the middle of a flat face.
                float Flatness(float3 normal, float3 faces)
                {
                    float3 facing = faces * smoothstep(.5, .95, normal * normal);
                    return max(facing.x, max(facing.y, facing.z));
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
                    // How flat the clay is as part of its piece.
                    half flatness : TEXCOORD7;
                #endif
            };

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
                    // Which part the piece is, for the rest of its paint, and its large faces.
                    int column = (int)round(input.normalOS.w * 127);
                    float4 look = LOAD_TEXTURE2D_LOD(_ClayBrushes, int2(column, 2), 0);
                    o.shape = look.x;
                    o.flatness = Flatness(BrushSpace(normalize(input.normalOS.xyz), LOAD_TEXTURE2D_LOD(_ClayBrushes, int2(column, 1), 0)), look.yzw);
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
                    half relief = 1 - FlatCalm * lerp(Flatness(normal, HullFaces), input.flatness, PartShare(input.data.w));
                    pigment.a = PressGroove(input.data, input.shape, input.axis, fwidth(input.data.x), normal);
                    input.normalOS = normal;
                #else
                    half4 pigment = input.pigment;
                    half2 finish = input.data.xy;
                    const half relief = 1;
                #endif
                half4 shade = ShadeClay(input.positionOS, input.normalOS, input.positionWS, input.positionCS.xy, pigment, finish, input.solar, relief);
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
