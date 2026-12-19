Shader "SpaceJunkyard/Orbit Guide"
{
    Properties
    {
        _Tint ("Color", Color) = (1,1,1,1)
        _Dashed ("Dashed", Float) = 0
        _Marker ("Rendezvous marker", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                float _Dashed;
                float _Marker;
            CBUFFER_END

            struct Output
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Output Vertex(float3 position : POSITION, float2 uv : TEXCOORD0)
            {
                Output o;
                o.position = TransformObjectToHClip(position);
                // A station can cross the predicted rendezvous just before arrival.
                o.position.z = lerp(o.position.z, UNITY_NEAR_CLIP_VALUE * o.position.w, _Marker);
                o.uv = uv;
                return o;
            }

            half4 Fragment(Output i) : SV_Target
            {
                float2 aa = max(fwidth(i.uv), 0.001);
                float edge = abs(i.uv.y - 0.5);
                float gap = abs(frac(i.uv.x) - 0.5);
                half core = saturate((0.32 - edge) / aa.y + 0.5);
                half alpha = lerp(core, 1, _Marker);
                alpha *= lerp(1, saturate((0.31 - gap) / aa.x + 0.5), _Dashed);
                return half4(lerp(_Tint.rgb, half3(0.02, 0.02, 0.06), _Marker * (1 - core)), alpha * _Tint.a);
            }
            ENDHLSL
        }
    }
}
