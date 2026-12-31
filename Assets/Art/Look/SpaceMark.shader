// A mark that stands in the world: the dots of Pe and Ap and the corners of the target, squares that face the camera, and the ring of
// the meeting point, a roll.
// What is solid hides it pixel by pixel, and the hidden part is a dark fill. The two passes never draw the same pixel.
// At the edge of a planet a line may run in front of it and a mark behind it, or the other way round. So whatever is drawn in the open
// sets the second bit of the stencil, and a dark fill keeps off it. A fill
// that came first shows through a soft edge or a faint line, as the planet itself does.
Shader "SpaceJunkyard/Space Mark"
{
    Properties
    {
        [NoScaleOffset] _Full ("In the open", 2D) = "black" {}
        [NoScaleOffset] _Covered ("Behind something", 2D) = "black" {}
        _FullPlace ("Its place on the square", Vector) = (1,1,0,0)
        _CoveredPlace ("Its place on the square", Vector) = (1,1,0,0)
        _CoveredTint ("How much darker", Color) = (1,1,1,1)
        _Ball ("Of a roll: the radius of the dot on its square", Float) = 0
        _Opacity ("Visibility", Range(0, 1)) = 1
        _Apart ("How far the pieces of a square stand apart, along their normals", Float) = 0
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
            float _Ball;
            half _Opacity;
            float _Apart;
        CBUFFER_END

        struct Varyings
        {
            float4 position : SV_POSITION;
            float2 uv : TEXCOORD0;
            float3 normal : TEXCOORD1;
            // From the camera.
            float3 seen : TEXCOORD2;
        };

        Varyings Vertex(float3 position : POSITION, float2 uv : TEXCOORD0, float3 normal : NORMAL)
        {
            Varyings o;
            // The normal of a whole square points along z only.
            position.xy += normal.xy * _Apart;
            float3 world = TransformObjectToWorld(position);
            o.position = TransformWorldToHClip(world);
            o.uv = uv;
            o.normal = TransformWorldToViewDir(TransformObjectToWorldNormal(normal));
            o.seen = TransformWorldToView(world);
            return o;
        }

        // Where on the square a pixel finds its clay. A roll looks where the dot turns the same way, and thins out over the last pixel
        // before its edge, since nothing else smooths it.
        float2 Clay(Varyings i, out half cover)
        {
            cover = 1;
            if (_Ball <= 0)
            {
                return i.uv;
            }
            float3 eye = -normalize(i.seen);
            float3 right = normalize(cross(float3(0, 1, 0), eye));
            float3 normal = normalize(i.normal);
            float facing = dot(normal, eye);
            cover = saturate(facing / max(fwidth(facing), 0.001));
            return 0.5 + _Ball * float2(dot(normal, right), dot(normal, cross(eye, right)));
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
            Stencil
            {
                Ref 2
                WriteMask 2
                Pass Replace
            }
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment

            half4 Fragment(Varyings i) : SV_Target
            {
                half cover;
                float2 at = Clay(i, cover);
                half4 clay = SAMPLE_TEXTURE2D(_Full, sampler_Full, at * _FullPlace.xy + _FullPlace.zw);
                half alpha = clay.a * cover * _Opacity;
                clip(alpha - 0.01);
                return Finished(half4(clay.rgb, alpha));
            }
            ENDHLSL
        }

        Pass
        {
            Name "Behind something"
            ZTest Greater
            Stencil
            {
                Ref 0
                ReadMask 2
                Comp Equal
            }
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment

            half4 Fragment(Varyings i) : SV_Target
            {
                half cover;
                float2 at = Clay(i, cover);
                half4 clay = SAMPLE_TEXTURE2D(_Covered, sampler_Covered, at * _CoveredPlace.xy + _CoveredPlace.zw) * _CoveredTint;
                return Finished(half4(clay.rgb, clay.a * cover * _Opacity));
            }
            ENDHLSL
        }
    }
}
