// A round mark that stands in the world and faces the camera: the ring of the meeting point, the dots of Pe and Ap. What is solid
// hides it pixel by pixel, and the hidden part is a dark fill. The two passes never draw the same pixel.
Shader "SpaceJunkyard/Space Mark"
{
    Properties
    {
        [NoScaleOffset] _Full ("In the open", 2D) = "black" {}
        [NoScaleOffset] _Covered ("Behind something", 2D) = "black" {}
        _FullPlace ("Its place on the square", Vector) = (1,1,0,0)
        _CoveredPlace ("Its place on the square", Vector) = (1,1,0,0)
        _CoveredTint ("How much darker", Color) = (1,1,1,1)
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "LookUndo.hlsl"

        TEXTURE2D(_Full);
        SAMPLER(sampler_Full);
        TEXTURE2D(_Covered);
        SAMPLER(sampler_Covered);
        CBUFFER_START(UnityPerMaterial)
            float4 _FullPlace;
            float4 _CoveredPlace;
            half4 _CoveredTint;
        CBUFFER_END

        struct Varyings
        {
            float4 position : SV_POSITION;
            float2 uv : TEXCOORD0;
        };

        Varyings Vertex(float3 position : POSITION, float2 uv : TEXCOORD0)
        {
            Varyings o;
            o.position = TransformObjectToHClip(position);
            o.uv = uv;
            return o;
        }

        // The colours are finished, as in the UI, so the look must not bend them again.
        half4 Finished(half4 colour)
        {
            return half4(LookUndo(colour.rgb), colour.a);
        }
        ENDHLSL

        // The pipeline draws one pass for each light mode, so only this one names it.
        Pass
        {
            Name "In the open"
            Tags { "LightMode"="UniversalForward" }
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment

            half4 Fragment(Varyings i) : SV_Target
            {
                return Finished(SAMPLE_TEXTURE2D(_Full, sampler_Full, i.uv * _FullPlace.xy + _FullPlace.zw));
            }
            ENDHLSL
        }

        Pass
        {
            Name "Behind something"
            ZTest Greater
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment

            half4 Fragment(Varyings i) : SV_Target
            {
                return Finished(SAMPLE_TEXTURE2D(_Covered, sampler_Covered, i.uv * _CoveredPlace.xy + _CoveredPlace.zw) * _CoveredTint);
            }
            ENDHLSL
        }
    }
}
