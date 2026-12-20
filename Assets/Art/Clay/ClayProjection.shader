Shader "SpaceJunkyard/Clay Projection"
{
    Properties
    {
        [NoScaleOffset] _Impressions ("Fingerprints", 2D) = "gray" {}
        _Grain ("Surface relief", Range(0, 1)) = 0.78
        _Scale ("Tiles per unit", Float) = 0.31
        _Wrap ("Diffuse wrap", Range(0, 0.6)) = 0.24
        _Roughness ("Clay roughness", Range(0.35, 1)) = 0.57
        _Fill ("Sky fill", Color) = (0.53, 0.62, 0.79, 1)
        _Rim ("Backlight", Color) = (1, 0.65, 0.39, 1)
        [HideInInspector] _PaintAtlas ("Pigment and finish", 2D) = "black" {}
        [HideInInspector] _ShapeAtlas ("Object normal and depth", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _Fill, _Rim;
            float _Grain, _Scale, _Wrap, _Roughness;
            float4 _Pieces[15];
            float4 _Rotations[15];
            float _Count;
            float _Radius, _Blend, _Fade, _Grid, _TileSize;
        CBUFFER_END
        #define CLAY_TRACE
        #include "ShipField.hlsl"
        #include "OctahedralClay.hlsl"
        ENDHLSL

        Pass
        {
            Name "Ship"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Billboard
            #pragma fragment RenderShip
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include "ClayLighting.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"

            struct Pixel
            {
                float4 positionCS : SV_POSITION;
                float3 plane : TEXCOORD0;
            };

            Pixel Billboard(float3 vertex : POSITION)
            {
                Pixel o;
                float3 delta = mul((float3x3)UNITY_MATRIX_I_V, float3(vertex.xy * (2 * _Radius), 0));
                o.plane = TransformWorldToObjectDir(delta, false);
                o.positionCS = TransformObjectToHClip(o.plane);
                return o;
            }

            half4 RenderShip(Pixel input, out float depth : SV_Depth) : SV_Target
            {
                float3 view = TransformWorldToObjectDir(-GetViewForwardDir());
                float3 p, n;
                float4 paint;
                bool visible;
                [branch] if (_Fade > InterleavedGradientNoise(input.positionCS.xy, 0))
                    visible = ReadImpostor(input.plane, view, p, n, paint);
                else
                    visible = TraceShip(input.plane, view, p, n, paint);
                if (!visible) discard;
                float3 world = TransformObjectToWorld(p);
                float4 clipPos = TransformWorldToHClip(world);
                depth = clipPos.z / clipPos.w;
                #if !UNITY_REVERSED_Z
                    depth = (depth - UNITY_NEAR_CLIP_VALUE) / (1 - UNITY_NEAR_CLIP_VALUE);
                #endif
                return ShadeClay(p, n, world, input.positionCS.xy, half4(paint.rgb, 1), half2(paint.a, 0), half4(0, 0, 0, -1));
            }
            ENDHLSL
        }

        Pass
        {
            Name "BakeAtlas"
            Tags { "LightMode"="ClayBake" }
            ZTest Always
            ZWrite Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex BakeVertex
            #pragma fragment BakePixel

            float4 BakeVertex(uint id : SV_VertexID) : SV_POSITION
            {
                return GetFullScreenTriangleVertexPosition(id);
            }

            void BakePixel(float4 pixel : SV_POSITION, out float4 paint : SV_Target0, out float4 shape : SV_Target1)
            {
                float2 grid = pixel.xy / _TileSize;
                float3x3 frame = TileFrame(floor(grid));
                float2 xy = (frac(grid) * 2 - 1) * _Radius;
                float3 plane = frame[0] * xy.x + frame[1] * xy.y;
                float3 p, n;
                TraceShip(plane, frame[2], p, n, paint);
                shape = float4(n, dot(p, frame[2]));
            }
            ENDHLSL
        }
    }
}
