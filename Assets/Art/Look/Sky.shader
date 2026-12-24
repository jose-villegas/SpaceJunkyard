// The sky behind every scene, as light. The picture holds the colours, and its alpha how much brighter a star is, because
// eight bits cannot hold a dark sky and bright stars at once. A star's halo is part of the picture.
Shader "SpaceJunkyard/Sky"
{
    Properties
    {
        [MainTexture] _BaseMap ("Sky", 2D) = "black" {}
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Name "Sky"
            HLSLPROGRAM
            #pragma vertex SkyVertex
            #pragma fragment SkyFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // Space without a star, as a share of what the picture shows.
            #define DARKNESS 0.2
            // Full alpha makes a star this many doublings brighter than that.
            #define DOUBLINGS 6

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings SkyVertex(float3 positionOS : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS);
                o.uv = TRANSFORM_TEX(uv, _BaseMap);
                return o;
            }

            half4 SkyFragment(Varyings input) : SV_Target
            {
                half4 sky = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                return half4(sky.rgb * DARKNESS * exp2(DOUBLINGS * sky.a), 1);
            }
            ENDHLSL
        }
    }
}
