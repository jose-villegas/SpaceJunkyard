Shader "SpaceJunkyard/Panel Ghost"
{
    Properties
    {
        _Clear ("Free space", Color) = (0.62, 0.95, 0.9, 1)
        _Warn ("Blocked space", Color) = (1, 0.6, 0.48, 1)
        _Stain ("Blocked clay", Color) = (0.93, 0.13, 0.08, 1)
        _Line ("Where it enters", Color) = (1, 0.93, 0.85, 1)
        [HideInInspector] _Shown ("Shown", Float) = 0
        [HideInInspector] _Blocked ("Blocked", Float) = 0
        [HideInInspector][NoScaleOffset] _Reach ("Reach of the panels", 2D) = "black" {}
    }

    SubShader
    {
        // After the ship, before the handles.
        Tags { "RenderType"="Transparent" "Queue"="Transparent-10" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Clear;
            half4 _Warn;
            half4 _Stain;
            half4 _Line;
            float4x4 _ToMount;
            half _Shown;
            half _Blocked;
        CBUFFER_END
        TEXTURE2D(_Reach);
        SAMPLER(sampler_Reach);
        ENDHLSL

        // The skin of the space, brightest at its rim and gone a little way from the clay.
        Pass
        {
            Name "Space"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex SpaceVertex
            #pragma fragment SpaceFragment

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 normalWS : TEXCOORD0;
                half beyond : TEXCOORD1;
            };

            Varyings SpaceVertex(float3 positionOS : POSITION, float3 normalOS : NORMAL, float beyond : TEXCOORD0)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS);
                o.normalWS = TransformObjectToWorldNormal(normalOS);
                o.beyond = beyond;
                return o;
            }

            half4 SpaceFragment(Varyings input) : SV_Target
            {
                // The yard's camera sees everything from the same direction.
                half facing = abs(dot(normalize(input.normalWS), (half3)UNITY_MATRIX_V[2].xyz));
                half near = 1 - smoothstep(.8h, 3.2h, input.beyond);
                half touch = 1 - smoothstep(0, .8h, input.beyond);
                half alpha = (.1h + .62h * pow(1 - facing, 2.6h)) * near + .14h * touch;
                return half4(lerp(_Clear.rgb, _Warn.rgb, _Blocked), saturate(alpha) * _Shown);
            }
            ENDHLSL
        }

        // The ship's clay once more, only where it is inside the space.
        Pass
        {
            Name "Mark"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex MarkVertex
            #pragma fragment MarkFragment

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 place : TEXCOORD0;
                half3 normalVS : TEXCOORD1;
            };

            Varyings MarkVertex(float3 positionOS : POSITION, float3 normalOS : NORMAL)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(positionOS);
                o.positionCS = TransformWorldToHClip(world);
                o.place = mul(_ToMount, float4(world, 1)).xyz;
                o.normalVS = TransformWorldToViewNormal(TransformObjectToWorldNormal(normalOS));
                return o;
            }

            // How far the panels reach in this direction, from the folded map that PanelSpace keeps.
            float ReachOf(float3 direction)
            {
                direction /= dot(abs(direction), 1);
                float2 at = direction.xz;
                if (direction.y < 0)
                {
                    at = (1 - abs(at.yx)) * (step(0, at) * 2 - 1);
                }
                return SAMPLE_TEXTURE2D_LOD(_Reach, sampler_Reach, ((at + 1) * 24 + .5) / 49, 0).r;
            }

            half4 MarkFragment(Varyings input) : SV_Target
            {
                float inside = ReachOf(input.place) - length(input.place);
                half pixel = max(fwidth(inside), 1e-4);
                half stain = saturate(inside / pixel);
                half rim = saturate(2.5h - abs(inside / pixel));
                clip(max(stain, rim) - .01h);
                half light = saturate((dot(normalize(input.normalVS), half3(-.43, .67, .6)) + .5h) / 1.5h);
                half3 color = lerp(_Stain.rgb * lerp(.6h, 1.1h, light), _Line.rgb, rim);
                return half4(color, max(stain * .85h, rim) * _Shown);
            }
            ENDHLSL
        }
    }
}
