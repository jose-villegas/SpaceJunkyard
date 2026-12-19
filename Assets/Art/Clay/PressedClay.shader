Shader "SpaceJunkyard/Pressed Clay"
{
    Properties
    {
        [NoScaleOffset] _Impressions ("Fingerprints (RG slopes, B height)", 2D) = "gray" {}
        _Grain ("Surface relief", Range(0, 1)) = 0.78
        _Scale ("Tiles per unit", Float) = 0.31
        _Wrap ("Diffuse wrap", Range(0, 0.6)) = 0.24
        _Roughness ("Clay roughness", Range(0.35, 1)) = 0.57
        _Fill ("Sky fill", Color) = (0.53, 0.62, 0.79, 1)
        _Rim ("Backlight", Color) = (1, 0.65, 0.39, 1)
        [Toggle(_CLAY_FIELD)] _FieldPaint ("Workshop brush coordinates", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _Fill;
            float4 _Rim;
            float _Grain;
            float _Scale;
            float _Wrap;
            float _Roughness;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Clay"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ClayVertex
            #pragma fragment ClayFragment
            #pragma shader_feature_local _CLAY_FIELD
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #if defined(_CLAY_FIELD)
                #include "WorkshopPaint.hlsl"
            #endif

            TEXTURE2D(_Impressions);
            SAMPLER(sampler_Impressions);

            struct ClayInput
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                #if !defined(_CLAY_FIELD)
                    half4 pigment : COLOR;
                #endif
                float4 data : TEXCOORD0;
            };

            struct ClaySurface
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalOS : TEXCOORD2;
                #if !defined(_CLAY_FIELD)
                    half4 pigment : COLOR;
                #endif
                float4 data : TEXCOORD3;
            };

            ClaySurface ClayVertex(ClayInput input)
            {
                ClaySurface o;
                o.positionOS = input.positionOS;
                o.positionWS = TransformObjectToWorld(input.positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalOS = input.normalOS;
                #if !defined(_CLAY_FIELD)
                    o.pigment = half4(PositivePow(input.pigment.rgb, 2.2), input.pigment.a);
                #endif
                o.data = input.data;
                return o;
            }

            // Object-space slopes stay on the dough as modules move, without UV seams.
            half3 PressedNormal(float3 p, half3 n, half amount, out half height)
            {
                half3 w = n * n;
                w *= w;
                w /= max(0.001h, w.x + w.y + w.z);
                half3 x = SAMPLE_TEXTURE2D(_Impressions, sampler_Impressions, p.zy).rgb - 0.5h;
                half3 y = SAMPLE_TEXTURE2D(_Impressions, sampler_Impressions, p.xz).rgb - 0.5h;
                half3 z = SAMPLE_TEXTURE2D(_Impressions, sampler_Impressions, p.xy).rgb - 0.5h;
                height = dot(w, half3(x.b, y.b, z.b));
                half3 slope = w.x * half3(0, x.g, x.r) + w.y * half3(y.r, 0, y.g) + w.z * half3(z.r, z.g, 0);
                return TransformObjectToWorldNormal(n - amount * (slope - n * dot(slope, n)));
            }

            // GGX with Smith visibility. Broaden the key on the polished visor.
            float Glint(float3 n, float3 v, float3 l, float roughness)
            {
                float3 h = SafeNormalize(v + l);
                float nl = saturate(dot(n, l));
                float nv = saturate(dot(n, v));
                float nh = saturate(dot(n, h));
                float a = roughness * roughness;
                float d = nh * nh * (a * a - 1) + 1;
                float visibility = 0.5 / max(0.001, lerp(2 * nl * nv, nl + nv, a));
                float fresnel = 0.035 + 0.965 * pow(1 - saturate(dot(v, h)), 5);
                return nl * a * a * fresnel * visibility / max(0.00001, PI * d * d);
            }

            half4 ClayFragment(ClaySurface input) : SV_Target
            {
                #if defined(_CLAY_FIELD)
                    half4 pigment = half4(WorkshopPaint(input.positionOS, input.data), 1);
                    half2 finish = half2(.64h, 0);
                #else
                    half4 pigment = input.pigment;
                    half2 finish = input.data.xy;
                #endif
                half clay = smoothstep(0.25h, 0.54h, finish.x);
                half height;
                half3 n = PressedNormal(input.positionOS * _Scale, normalize(input.normalOS), _Grain * clay, height);
                float3 v = GetWorldSpaceNormalizeViewDir(input.positionWS);
                Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half nl = dot(n, sun.direction);
                half nv = saturate(dot(n, v));
                half roughness = lerp(0.32h, _Roughness, clay);
                half3 albedo = pigment.rgb * (1 + height * clay * 0.52h);
                half ao = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(input.positionCS)).indirectAmbientOcclusion;
                ao *= ao * lerp(0.14h, 1, pigment.a);
                half3 key = sun.color * sun.distanceAttenuation * lerp(0.24h, 1, sun.shadowAttenuation);
                half wrap = _Wrap * clay;
                half diffuse = saturate((nl + wrap) / (1 + wrap));
                half3 scatter = half3(1, .32, .12) * clay * saturate(1 - abs(nl) * 2) * wrap;
                half3 fill = _Fill.rgb * (0.32h + 0.56h * saturate(n.y * .5h + .5h));
                half3 rimDir = normalize(half3(.66, .68, .68));
                half edge = (1 - nv) * saturate(dot(n, rimDir));
                half3 color = albedo * (fill + (diffuse + scatter) * key * INV_PI);
                color += Glint(n, v, sun.direction, roughness) * key;
                color += _Rim.rgb * (albedo + .38h) * edge * edge * 4.5h;
                color += _Fill.rgb * (1 - clay) * (pow(1 - nv, 3) + .36h * pow(saturate(-n.z), 26));
                color *= ao;
                color += finish.y * albedo;
                return half4(color, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitDepthNormalsPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }
    }
}
