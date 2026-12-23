Shader "SpaceJunkyard/Panel Ghost"
{
    Properties
    {
        _Clear ("Free space", Color) = (0.62, 0.95, 0.9, 1)
        _Warn ("Blocked space", Color) = (1, 0.6, 0.48, 1)
        _Stain ("Stripes on blocked clay", Color) = (1, 0.36, 0.27, 1)
        _Dark ("Stripes between them", Color) = (0.05, 0.07, 0.19, 1)
        _Line ("Where it enters", Color) = (1, 0.93, 0.85, 1)
        [HideInInspector] _Shown ("Shown", Float) = 0
        [HideInInspector] _Blocked ("Blocked", Float) = 0
        [HideInInspector][NoScaleOffset] _Reach ("Reach of the panels", 2D) = "black" {}
        [HideInInspector] _Spot ("Contact that the map has little of", Vector) = (0, 0, 0, 0)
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
            half4 _Dark;
            half4 _Line;
            float4x4 _ToMount;
            float4x4 _ToGrain;
            float4 _Spot;
            half _Shown;
            half _Blocked;
        CBUFFER_END
        TEXTURE2D(_Reach);
        SAMPLER(sampler_Reach);

        // Length of a pair of bands or stripes, light and dark together, and how many pairs pass in a second.
        static const float BandLength = .7;
        static const float BandPace = .45;
        static const float StripeLength = .3;
        static const float StripePace = .4;
        ENDHLSL

        // The skin of the space, brightest at its rim and gone a little way from the clay. Bands move over it the way that the
        // panels unfold, away from the ship.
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
                float along : TEXCOORD2;
            };

            Varyings SpaceVertex(float3 positionOS : POSITION, float3 normalOS : NORMAL, float beyond : TEXCOORD0)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS);
                o.normalWS = TransformObjectToWorldNormal(normalOS);
                o.beyond = beyond;
                o.along = positionOS.z / BandLength - frac(_Time.y * BandPace);
                return o;
            }

            half4 SpaceFragment(Varyings input) : SV_Target
            {
                // The yard's camera sees everything from the same direction.
                half facing = abs(dot(normalize(input.normalWS), (half3)UNITY_MATRIX_V[2].xyz));
                half near = 1 - smoothstep(.8h, 3.2h, input.beyond);
                half touch = 1 - smoothstep(0, .8h, input.beyond);
                half rim = .62h * pow(1 - facing, 2.6h);
                // Soft at the edges, and an even mix where the bands are too fine to see.
                half band = saturate((.25 - abs(frac(input.along) - .5)) / max(fwidth(input.along), .06) + .5);
                half alpha = max((.05h + rim) * near, band * ((.24h + rim) * near + .14h * touch));
                return half4(lerp(_Clear.rgb, _Warn.rgb, _Blocked), saturate(alpha) * _Shown);
            }
            ENDHLSL
        }

        // The ship's clay once more, only where it is inside the space. Stripes tell it from any paint, also without colour.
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
                float along : TEXCOORD2;
            };

            Varyings MarkVertex(float3 positionOS : POSITION, float3 normalOS : NORMAL)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(positionOS);
                o.positionCS = TransformWorldToHClip(world);
                o.place = mul(_ToMount, float4(world, 1)).xyz;
                o.normalVS = TransformWorldToViewNormal(TransformObjectToWorldNormal(normalOS));
                // Layers through the clay, tilted so that they come out slanted on every face of a part. Counts stripe pairs.
                o.along = dot(mul(_ToGrain, float4(world, 1)).xyz, float3(.8, .5, .35)) / StripeLength + frac(_Time.y * StripePace);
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
                inside = _Spot.w > 0 ? max(inside, _Spot.w - distance(input.place, _Spot.xyz)) : inside;
                // A light line runs along the inside of the edge and a thin dark one outside, which shows on pale clay
                // too. Their width is measured in the clay, because slopes on the screen jump from triangle to triangle.
                float pixel = 2 * unity_OrthoParams.y / _ScreenParams.y;
                float width = max(.085, 4 * pixel);
                float soft = clamp(fwidth(inside), .5 * pixel, 2 * pixel);
                half cover = saturate((inside + width * .4) / soft + .5);
                clip(cover - .01h);
                half area = saturate((inside - width) / soft + .5);
                half rim = saturate(inside / soft + .5) * (1 - area);
                // Softened over one pixel, and an even mix where the stripes are too fine to see.
                half stripe = saturate((abs(frac(input.along) - .5) - .25) / max(fwidth(input.along), 1e-4) + .5);
                half light = saturate((dot(normalize(input.normalVS), half3(-.43, .67, .6)) + .5h) / 1.5h);
                half3 color = lerp(_Dark.rgb, lerp(_Dark.rgb, _Stain.rgb, stripe) * lerp(.65h, 1.1h, light), area);
                return half4(lerp(color, _Line.rgb, rim), cover * _Shown);
            }
            ENDHLSL
        }
    }
}
