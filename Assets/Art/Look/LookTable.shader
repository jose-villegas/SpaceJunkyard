// Takes the place of the pipeline's own table for HDR pictures, so the curve costs no pass of its own. Color grading in
// volumes has no effect: every scene has the one look.
Shader "Hidden/SpaceJunkyard/Look Table"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        ZTest Always
        ZWrite Off
        Cull Off

        Pass
        {
            Name "LookTable"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FillTable
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/PostProcessing/Common.hlsl"
            #include "LookCurve.hlsl"

            float4 _Lut_Params;

            float4 FillTable(Varyings input) : SV_Target
            {
                float3 light = LogCToLinear(GetLutStripValue(input.texcoord, _Lut_Params));
                return float4(LookCurve(max(light, 0)), 1);
            }
            ENDHLSL
        }
    }
}
