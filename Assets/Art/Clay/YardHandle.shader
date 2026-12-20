Shader "SpaceJunkyard/Yard Handle"
{
    Properties
    {
        _Color ("Clay", Color) = (1, 1, 1, 1)
        _Rind ("Outline", Color) = (0.05, 0.07, 0.17, 1)
        _Width ("Outline width", Float) = 2.6
    }

    SubShader
    {
        // After the ship, which never hides a handle.
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            half4 _Rind;
            float _Width;
        CBUFFER_END

        // The handles hide each other as usual, but all of them fit in front of everything else.
        float4 InFront(float3 positionOS)
        {
            float4 clip = TransformObjectToHClip(positionOS);
            clip.z = lerp(UNITY_NEAR_CLIP_VALUE * clip.w, clip.z, 0.01);
            return clip;
        }
        ENDHLSL

        Pass
        {
            Name "Rind"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Front
            HLSLPROGRAM
            #pragma vertex RindVertex
            #pragma fragment RindFragment

            float4 RindVertex(float3 positionOS : POSITION, float3 normalOS : NORMAL) : SV_POSITION
            {
                return InFront(positionOS + normalOS * _Width);
            }

            half4 RindFragment() : SV_Target
            {
                return _Rind;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Clay"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex ClayVertex
            #pragma fragment ClayFragment

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 normalVS : TEXCOORD0;
            };

            Varyings ClayVertex(float3 positionOS : POSITION, float3 normalOS : NORMAL)
            {
                Varyings o;
                o.positionCS = InFront(positionOS);
                o.normalVS = TransformWorldToViewNormal(TransformObjectToWorldNormal(normalOS));
                return o;
            }

            // Lit from the upper left wherever the camera is, and never in the shadow of the ship.
            half4 ClayFragment(Varyings input) : SV_Target
            {
                half3 n = normalize(input.normalVS);
                half3 l = half3(-.43, .67, .6);
                half light = saturate((dot(n, l) + .5h) / 1.5h);
                half3 shade = _Color.rgb * lerp(half3(.58, .5, .68), 1.12h, light);
                half gloss = pow(saturate(dot(n, normalize(l + half3(0, 0, 1)))), 24);
                return half4(shade + gloss * .28h, 1);
            }
            ENDHLSL
        }
    }
}
