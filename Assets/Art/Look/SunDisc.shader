// The sun, as a disc that is round at every edge of the screen. Its mesh is a ball one unit wide that says where it is and how
// large, and the half that faces the camera is laid flat into the disc.
Shader "SpaceJunkyard/Sun Disc"
{
    Properties
    {
        [MainColor] _BaseColor ("Light", Color) = (3, 1.9, 0.62, 1)
        _Limb ("Light at the edge", Range(0, 1)) = 0.6
    }

    SubShader
    {
        // Over the stars, behind everything see-through.
        Tags { "Queue"="Transparent-200" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }

        Pass
        {
            Name "Sun"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SunVertex
            #pragma fragment SunFragment
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "FarAway.hlsl"

            // The ball is made of flat sides and ends within its radius. This much more covers the whole disc.
            #define COVER 1.1

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Limb;
            CBUFFER_END

            struct SunInput
            {
                UNITY_VERTEX_INPUT_INSTANCE_ID
                float3 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 disc : TEXCOORD0;
            };

            Varyings SunVertex(SunInput input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings o;
                float3 centre = TransformObjectToWorld(float3(0, 0, 0));
                float radius = 0.5 * length(TransformObjectToWorld(float3(1, 0, 0)) - centre);
                float3 view = TransformWorldToView(centre);
                // What the eye sees of a ball is a little wider than the ball, as it looks past its near side.
                float seen = radius / sqrt(max(dot(view, view) - radius * radius, 0.01 * radius * radius));
                o.disc = input.positionOS.xy * 2 * COVER;
                o.positionCS = TransformWViewToHClip(view);
                o.positionCS.xy += Beside(o.disc * seen, o.positionCS.w);
                return o;
            }

            half4 SunFragment(Varyings input) : SV_Target
            {
                float from = length(input.disc);
                half inside = saturate((1 - from) / max(fwidth(from), 1e-5) + 0.5);
                half3 light = _BaseColor.rgb * lerp(_Limb, 1, sqrt(saturate(1 - from * from)));
                return half4(light, inside);
            }
            ENDHLSL
        }
    }
}
