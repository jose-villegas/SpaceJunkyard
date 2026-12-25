// The stars around a flight, over SkyAround. Each vertex holds the direction of its star, and which corner of it it is. A star
// is a pale point of the same width wherever it stands on the screen. See skies.py for how bright one may be.
Shader "SpaceJunkyard/Star Dust"
{
    SubShader
    {
        // Right after the sky and before anything else that is see-through.
        Tags { "Queue"="AlphaTest+51" "RenderType"="Background" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }

        Pass
        {
            Name "Stars"
            Blend One One
            Cull Off
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex StarVertex
            #pragma fragment StarFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "FarAway.hlsl"

            // The light of a star whose colour is one.
            #define BRIGHTEST 0.06
            // Standard deviation, as a tangent. 1.7 pixels across at half its light with 720 lines, so that it does not flicker.
            #define SIZE 0.00143
            // Where a star ends, in standard deviations.
            #define REACH 3

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 colour : COLOR;
                float2 corner : TEXCOORD0;
            };

            Varyings StarVertex(float3 direction : POSITION, half4 colour : COLOR, float2 corner : TEXCOORD0)
            {
                Varyings o;
                o.corner = corner * REACH;
                o.positionCS = mul(UNITY_MATRIX_P, float4(mul((float3x3)UNITY_MATRIX_V, direction), 0));
                o.positionCS.xy += Beside(o.corner * SIZE, o.positionCS.w);
                o.positionCS = FarAway(o.positionCS);
                o.colour = colour.rgb * BRIGHTEST;
                return o;
            }

            half4 StarFragment(Varyings input) : SV_Target
            {
                return half4(input.colour * exp(-0.5 * dot(input.corner, input.corner)), 0);
            }
            ENDHLSL
        }
    }
}
