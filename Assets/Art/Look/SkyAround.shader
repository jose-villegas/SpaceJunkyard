// The sky all around a flight, as light: a small cube of soft colours, fixed in space. It fills the view whatever its mesh is,
// as long as the camera sees that, and lies behind everything.
Shader "SpaceJunkyard/Sky Around"
{
    Properties
    {
        [MainTexture][NoScaleOffset] _BaseMap ("Sky", Cube) = "black" {}
    }

    SubShader
    {
        // After the clay, which hides much of it.
        Tags { "Queue"="AlphaTest+50" "RenderType"="Background" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }

        Pass
        {
            Name "Sky"
            Cull Off
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex SkyVertex
            #pragma fragment SkyFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "FarAway.hlsl"

            // As in Sky.shader: space without a star, as a share of what the picture shows.
            #define DARKNESS 0.2

            TEXTURECUBE(_BaseMap);
            SAMPLER(sampler_BaseMap);

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 direction : TEXCOORD0;
            };

            // The mesh is a square one unit wide.
            Varyings SkyVertex(float3 positionOS : POSITION)
            {
                Varyings o;
                float2 place = positionOS.xy * 2;
                o.positionCS = FarAway(float4(place, 0, 1));
                float3 view = float3((place + UNITY_MATRIX_P._m02_m12) / UNITY_MATRIX_P._m00_m11, -1);
                o.direction = mul((float3x3)UNITY_MATRIX_I_V, view);
                return o;
            }

            half4 SkyFragment(Varyings input) : SV_Target
            {
                return half4(SAMPLE_TEXTURECUBE(_BaseMap, sampler_BaseMap, input.direction).rgb * DARKNESS, 1);
            }
            ENDHLSL
        }
    }
}
