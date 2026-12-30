Shader "SpaceJunkyard/Hand Depth"
{
    SubShader
    {
        // After the ship, just before the see-through clay that lies at the same depth.
        Tags { "RenderType"="Transparent" "Queue"="Transparent-30" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Depth"
            Tags { "LightMode"="UniversalForwardOnly" }
            ColorMask 0
            ZWrite On
            Offset 1, 1
            HLSLPROGRAM
            #pragma vertex DepthVertex
            #pragma fragment DepthFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 DepthVertex(float3 positionOS : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(positionOS);
            }

            half4 DepthFragment() : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }
}
