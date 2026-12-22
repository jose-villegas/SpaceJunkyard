// For tests only: the distance that the GPU field finds for each point, beside the point itself.
Shader "Hidden/SpaceJunkyard/Brush Distance Probe"
{
    SubShader
    {
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 _Pieces[15];
            float4 _Rotations[15];
            float _Count, _Radius, _Blend;
            #include "Assets/Art/Clay/ShipField.hlsl"

            // A local position in each texel, and the shape to measure it from plus eight times the number of the point.
            TEXTURE2D(_Points);

            float4 Vertex(uint id : SV_VertexID) : SV_POSITION
            {
                float2 corner = float2((id << 1) & 2, id & 2);
                return float4(corner * 2 - 1, 0, 1);
            }

            float4 Fragment(float4 position : SV_POSITION) : SV_Target
            {
                float4 probe = LOAD_TEXTURE2D(_Points, int2(position.xy));
                return float4(probe.w, 0, 0, BrushDistance(probe.xyz, fmod(probe.w, 8)));
            }
            ENDHLSL
        }
    }
}
