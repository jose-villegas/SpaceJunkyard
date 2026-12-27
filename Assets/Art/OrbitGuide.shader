Shader "SpaceJunkyard/Orbit Guide"
{
    Properties
    {
        _Tint ("Color", Color) = (1,1,1,1)
        _Dashed ("Dashed", Float) = 0
        _Marker ("Rendezvous marker", Float) = 0
        _Route ("Remaining path", Float) = 0
        _Strength ("Opacity", Float) = 1
        [HideInInspector] _DepthTest ("Depth test", Float) = 4
        _Rim ("Rim", Color) = (0,0,0,1)
        _Hole ("Meeting centre and radius", Vector) = (0,0,0,0)
        _Exposure ("Orbit sunlight", 2D) = "white" {}
        _ShadowTint ("Shadow", Color) = (0.63,0.69,1,1)
        _DashCount ("Dashes", Float) = 1
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            ZTest [_DepthTest]
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_Exposure);
            SAMPLER(sampler_Exposure);
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                half4 _ShadowTint;
                float4 _Exposure_TexelSize;
                float _DashCount;
                float _Dashed;
                float _Marker;
                float _Route;
                float _Strength;
                half4 _Rim;
                float4 _Hole;
            CBUFFER_END

            struct Output
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 fromMeeting : TEXCOORD1;
            };

            Output Vertex(float3 position : POSITION, float2 uv : TEXCOORD0)
            {
                Output o;
                o.position = TransformObjectToHClip(position);
                o.fromMeeting = position - _Hole.xyz;
                o.uv = uv;
                return o;
            }

            half4 Fragment(Output i) : SV_Target
            {
                float dash = i.uv.x * _DashCount;
                float2 aa = max(fwidth(float2(dash, i.uv.y)), 0.001);
                float edge = abs(i.uv.y - 0.5);
                half core = saturate((0.32 - edge) / aa.y + 0.5);
                clip(dot(i.fromMeeting, i.fromMeeting) - _Hole.w * _Hole.w);
                if (_Dashed > 0)
                {
                    // Texel zero sits on vertex zero. Wrap around the closing segment.
                    float2 uv = float2(i.uv.x * (1 - _Route * _Exposure_TexelSize.x) + 0.5 * _Exposure_TexelSize.x, 0.5);
                    half light = SAMPLE_TEXTURE2D(_Exposure, sampler_Exposure, uv).r;
                    half4 tint = lerp(_ShadowTint, _Tint, light);
                    float gap = abs(frac(dash) - 0.5);
                    float length = lerp(0.20, 0.31, light);
                    tint.a *= _Strength * core * saturate((length - gap) / aa.x + 0.5);
                    return tint;
                }
                half alpha = lerp(core, 1, _Marker);
                return half4(lerp(_Tint.rgb, _Rim.rgb, _Marker * (1 - core)), alpha * _Tint.a * _Strength);
            }
            ENDHLSL
        }
    }
}
