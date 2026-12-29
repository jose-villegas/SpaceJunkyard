Shader "SpaceJunkyard/Orbit Guide"
{
    Properties
    {
        _Tint ("Color", Color) = (1,1,1,1)
        _Dashed ("Dashed", Float) = 0
        _Route ("Remaining path", Float) = 0
        _Strength ("Opacity", Float) = 1
        _Hole ("Meeting centre and radius", Vector) = (0,0,0,0)
        _Exposure ("Orbit sunlight", 2D) = "white" {}
        _ShadowTint ("Shadow", Color) = (0.63,0.69,1,1)
        _DashCount ("Dashes", Float) = 1
        _Covered ("Fill over a planet", Color) = (1,1,1,1)
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        HLSLINCLUDE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_Exposure);
            SAMPLER(sampler_Exposure);
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                half4 _ShadowTint;
                float4 _Exposure_TexelSize;
                float _DashCount;
                float _Dashed;
                float _Route;
                float _Strength;
                float4 _Hole;
                half4 _Covered;
            CBUFFER_END

            struct Output
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                // From the camera.
                float3 seen : TEXCOORD1;
                nointerpolation float3 meeting : TEXCOORD2;
            };

            Output Vertex(float3 position : POSITION, float2 uv : TEXCOORD0)
            {
                Output o;
                float3 world = TransformObjectToWorld(position);
                o.position = TransformWorldToHClip(world);
                o.seen = TransformWorldToView(world);
                o.meeting = TransformWorldToView(TransformObjectToWorld(_Hole.xyz));
                o.uv = uv;
                return o;
            }

            // The ring faces the camera, so its gap is round across the view, at the depth of the meeting point. A line that passes much
            // nearer or farther stays whole.
            void LeaveRing(Output i)
            {
                float2 beside = i.seen.xy * (i.meeting.z / i.seen.z) - i.meeting.xy;
                clip(max(dot(beside, beside) - _Hole.w * _Hole.w, abs(i.seen.z - i.meeting.z) - 10 * _Hole.w));
            }

            // The colour, and how much of the pixel lies on the line and on one of its dashes.
            half4 Line(Output i, out half cover)
            {
                float dash = i.uv.x * _DashCount;
                float2 aa = max(fwidth(float2(dash, i.uv.y)), 0.001);
                float edge = abs(i.uv.y - 0.5);
                cover = saturate((0.32 - edge) / aa.y + 0.5);
                LeaveRing(i);
                if (_Dashed > 0)
                {
                    // Texel zero sits on vertex zero. Wrap around the closing segment.
                    float2 uv = float2(i.uv.x * (1 - _Route * _Exposure_TexelSize.x) + 0.5 * _Exposure_TexelSize.x, 0.5);
                    half light = SAMPLE_TEXTURE2D(_Exposure, sampler_Exposure, uv).r;
                    float gap = abs(frac(dash) - 0.5);
                    float length = lerp(0.20, 0.31, light);
                    cover *= saturate((length - gap) / aa.x + 0.5);
                    return lerp(_ShadowTint, _Tint, light);
                }
                return _Tint;
            }
        ENDHLSL

        Pass
        {
            Name "In the open"
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment

            half4 Fragment(Output i) : SV_Target
            {
                half cover;
                half4 seen = Line(i, cover);
                return half4(seen.rgb, seen.a * cover * _Strength);
            }
            ENDHLSL
        }

        // The far side, where a planet covers it and never over a ship: the shader of a planet marks its pixels, see Docs/Clay. A dark
        // fill that lets a little through: a light one would make the planet look like glass. Faint orbits stay fainter, but not as
        // much as in the open.
        Pass
        {
            Name "Behind a planet"
            Tags { "LightMode"="UniversalForward" }
            ZTest Greater
            Stencil
            {
                Ref 1
                Comp Equal
            }
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment

            half4 Fragment(Output i) : SV_Target
            {
                half cover;
                half4 seen = Line(i, cover);
                return half4(seen.rgb * _Covered.rgb, _Covered.a * cover * sqrt(_Strength));
            }
            ENDHLSL
        }
    }
}
