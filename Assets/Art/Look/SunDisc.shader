// The sun, as a disc that is round at every edge of the screen, and the glow around it. Its mesh is a ball one unit wide that says
// where it is and how large, and the half that faces the camera is laid flat into both. What hides the sun hides its glow.
Shader "SpaceJunkyard/Sun Disc"
{
    Properties
    {
        [MainColor][HDR] _BaseColor ("Light in the middle", Color) = (4.9, 4.2, 1.28, 1)
        [HDR] _EdgeColor ("Light at the edge", Color) = (4.9, 1.89, 0.345, 1)
        [HDR] _GlowColor ("Glow beside the edge", Color) = (0.128, 0.093, 0.033, 1)
    }

    SubShader
    {
        // Over the stars, behind everything see-through.
        Tags { "Queue"="Transparent-200" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }

        Pass
        {
            Name "Sun"
            // The disc covers what is behind it, the glow adds to it.
            Blend One OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SunVertex
            #pragma fragment SunFragment
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "FarAway.hlsl"

            // How many times as wide as the sun its ball is, as Sun.prefab has it. Only for culling, so the glow has to end inside it.
            #define BALL 2.4
            // Where the glow ends, in radii of the sun. What is drawn ends there too, so less costs less.
            #define REACH 2.3
            // The ball is made of flat sides and ends within its radius. This much more covers the whole glow.
            #define COVER 1.04

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _EdgeColor;
                half4 _GlowColor;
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
                float radius = 0.5 / BALL * length(TransformObjectToWorld(float3(1, 0, 0)) - centre);
                float3 view = TransformWorldToView(centre);
                // What the eye sees of a ball is a little wider than the ball, as it looks past its near side.
                float seen = radius / sqrt(max(dot(view, view) - radius * radius, 0.01 * radius * radius));
                o.disc = input.positionOS.xy * 2 * REACH * COVER;
                o.positionCS = TransformWViewToHClip(Beside(view, o.disc * seen));
                return o;
            }

            half4 SunFragment(Varyings input) : SV_Target
            {
                float from = length(input.disc);
                half inside = saturate((1 - from) / max(fwidth(from), 1e-5) + 0.5);
                half3 light = lerp(_EdgeColor.rgb, _BaseColor.rgb, saturate(1 - from * from));
                // Runs out so softly that it has no edge of its own.
                half near = saturate((REACH - from) / (REACH - 1));
                half3 glow = _GlowColor.rgb * near * near * near;
                return half4(lerp(glow, light, inside), inside);
            }
            ENDHLSL
        }
    }
}
