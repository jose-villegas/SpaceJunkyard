// The yard's dock as one picture with its light in it, and the soft shadow of the ship on the flat top of its platform. The
// picture is drawn right after the sky and before the ship. YardDock draws the other passes when the ship has moved:
// the ship as the lamp sees it and as the light from above does, then both shadows, worked out once for the whole top instead of
// for every pixel. Or, where that costs too much, only a soft spot for each.
Shader "SpaceJunkyard/Dock"
{
    Properties
    {
        // Half the square root of the light, which is already multiplied by the alpha: how much the dock covers of the sky.
        [MainTexture] _BaseMap ("Dock", 2D) = "black" {}
        [NoScaleOffset] _Around ("Whole hall", 2D) = "black" {}
        [HideInInspector] _AroundBounds ("Middle and size", Vector) = (0,0,0,0)
        // How much of that light comes from the lamp.
        _LampShare ("Share of the lamp", 2D) = "black" {}
        _OverheadShare ("Share of the light from above", 2D) = "black" {}
        // What falls of it on the ship, where it comes from in the dock's space, and how soft it is. Written by the bake.
        [HideInInspector] _OverheadLight ("Light from above", Vector) = (0,0,0,0)
        [HideInInspector] _OverheadWay ("Way to it and spread", Vector) = (0,0,0,0)
        // White is lit: red by the lamp, green from above.
        [HideInInspector] _Shadow ("Shadow", 2D) = "white" {}
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Background+1" "RenderPipeline"="UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _MiddleUV;
            float4 _AroundBounds;
            // Where the platform's top is seen: at the picture's lower left corner, and from there to the right and up.
            // Then how far the top goes from its middle, and one over the width of the shadow.
            float4 _TopFrom;
            float4 _TopAlong;
        CBUFFER_END

        float4x4 _DockToLamp;
        // Depth is y / way - x. z is half the lamp's view for each unit of the way.
        float4 _DockLampDepth;
        // The height of the platform's top, how wide a square the shadow covers, and the pixels of the shadow and of the
        // lamp's view.
        float4 _DockFlat;
        // Middle and half size of the soft spot, then those of the one from above.
        float4 _DockSpot;
        float4 _DockOverSpot;
        // The ship from above: height over the top is x + y * depth, then one over the width of that view, and how far the
        // shadow's edge is blurred there. 0: no light from above.
        float4 _DockAbove;

        // One triangle over all pixels. Not the library's, which also turns with a phone's screen: this never draws to one.
        float4 WholeVertex(uint id : SV_VertexID) : SV_POSITION
        {
            return float4((id & 1) * 4.0 - 1, (id >> 1) * 4.0 - 1, UNITY_NEAR_CLIP_VALUE, 1);
        }

        // Which place on the top a pixel of the shadow is. From the pixel's own number, so it does not matter which way up a
        // device draws.
        float2 OnTop(float4 positionCS)
        {
            return (positionCS.xy / _DockFlat.z - 0.5) * _DockFlat.y;
        }
        ENDHLSL

        Pass
        {
            Name "Dock"
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex DockVertex
            #pragma fragment DockFragment
            #pragma target 3.0

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_Around);
            SAMPLER(sampler_Around);
            TEXTURE2D(_LampShare);
            TEXTURE2D(_OverheadShare);
            TEXTURE2D(_Shadow);

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 top : TEXCOORD1;
                float2 around : TEXCOORD2;
            };

            Varyings DockVertex(float3 positionOS : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS);
                o.around = uv;
                o.uv = (uv - 0.5) * _MiddleUV.xy + _MiddleUV.zw + 0.5;
                o.top = _TopFrom.xy + _TopAlong.xy * o.uv.x + _TopAlong.zw * o.uv.y;
                return o;
            }

            half4 DockFragment(Varyings input) : SV_Target
            {
                // Both pictures cover the join. Blend their decoded light and cover together, including over open sky.
                float2 edge = abs(input.uv - 0.5);
                float outer = _AroundBounds.z > 0 ? smoothstep(0.43, 0.49, max(edge.x, edge.y)) : 0;
                float2 dx = ddx(input.around), dy = ddy(input.around);
                half4 hall = 0;
                UNITY_BRANCH
                if (outer > 0)
                {
                    hall = SAMPLE_TEXTURE2D_GRAD(_Around, sampler_Around, input.around, dx, dy);
                    hall.rgb *= hall.rgb * 4;
                }
                UNITY_BRANCH
                if (outer >= 1)
                {
                    return hall;
                }
                half4 dock = SAMPLE_TEXTURE2D_GRAD(_BaseMap, sampler_BaseMap, input.uv, dx * _MiddleUV.xy, dy * _MiddleUV.xy);
                dock.rgb *= dock.rgb * 4;
                half onTop = saturate((_TopFrom.z - length(input.top)) / 0.06);
                UNITY_BRANCH
                if (onTop > 0)
                {
                    half2 share = half2(SAMPLE_TEXTURE2D_LOD(_LampShare, sampler_LinearClamp, input.uv, 0).r,
                        SAMPLE_TEXTURE2D_LOD(_OverheadShare, sampler_LinearClamp, input.uv, 0).r);
                    half2 lit = SAMPLE_TEXTURE2D_LOD(_Shadow, sampler_LinearClamp, input.top * _TopFrom.w + 0.5, 0).rg;
                    dock.rgb *= 1 - onTop * dot(share, 1 - lit);
                }
                return lerp(dock, hall, outer);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Ship from the lamp"
            Tags { "LightMode"="DockShip" }
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex ShipVertex
            #pragma fragment ShipFragment

            float4 ShipVertex(float3 positionOS : POSITION) : SV_POSITION
            {
                return mul(_DockToLamp, float4(positionOS, 1));
            }

            half4 ShipFragment() : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Shadow on the top"
            Tags { "LightMode"="DockShadow" }

            HLSLPROGRAM
            #pragma vertex WholeVertex
            #pragma fragment ShadowFragment

            // How wide the lamp is, and how much nearer to it than the top a thing has to be to count.
            #define LAMP 0.82
            #define CLEAR 0.06
            #define SEARCHES 8
            #define READS 16
            // Points spread evenly over a disc when each is turned this far from the last.
            #define GOLDEN 2.39996

            TEXTURE2D_FLOAT(_DockShip);
            TEXTURE2D_FLOAT(_DockShipAbove);

            // The way from the lamp to the first thing in this direction.
            float Way(float2 uv)
            {
                float depth = SAMPLE_TEXTURE2D_LOD(_DockShip, sampler_PointClamp, uv, 0).r;
                return _DockLampDepth.y / max(depth + _DockLampDepth.x, 0.00001);
            }

            float2 OnDisc(int read, int reads)
            {
                float2 side;
                sincos(read * GOLDEN, side.y, side.x);
                return side * sqrt((read + 0.5) / reads);
            }

            // The light from above is so soft that one blur fits the whole ship: that of its middle.
            float FromAbove(float2 top)
            {
                if (_DockAbove.w <= 0)
                {
                    return 1;
                }
                float lit = 0;
                UNITY_UNROLL
                for (int i = 0; i < READS; i++)
                {
                    float2 uv = top * _DockAbove.z + 0.5 + _DockAbove.w * OnDisc(i, READS);
                    lit += step(_DockAbove.x + _DockAbove.y * SAMPLE_TEXTURE2D_LOD(_DockShipAbove, sampler_PointClamp, uv, 0).r, CLEAR);
                }
                return lit / READS;
            }

            // First how near to the top the ship is, which makes the shadow's edge narrow or wide, then how much of the lamp
            // it hides.
            float FromLamp(float2 top)
            {
                float4 clip = mul(_DockToLamp, float4(top.x, _DockFlat.x, top.y, 1));
                float2 uv = clip.xy / clip.w * 0.5 + 0.5;
                float across = LAMP / (2 * _DockLampDepth.z * clip.w);
                float nearer = 0;
                float found = 0;
                UNITY_UNROLL
                for (int i = 0; i < SEARCHES; i++)
                {
                    float way = Way(uv + 0.75 * across * OnDisc(i, SEARCHES));
                    float hides = step(way, clip.w - CLEAR);
                    nearer += way * hides;
                    found += hides;
                }
                if (found == 0)
                {
                    return 1;
                }
                nearer /= found;
                float wide = max(across * (clip.w - nearer) / nearer, 0.75 / _DockFlat.w);
                float lit = 0;
                UNITY_UNROLL
                for (int j = 0; j < READS; j++)
                {
                    lit += step(clip.w - CLEAR, Way(uv + wide * OnDisc(j, READS)));
                }
                return lit / READS;
            }

            half4 ShadowFragment(float4 positionCS : SV_POSITION) : SV_Target
            {
                float2 top = OnTop(positionCS);
                return half4(FromLamp(top), FromAbove(top), 0, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Soft spot"
            Tags { "LightMode"="DockSpot" }

            HLSLPROGRAM
            #pragma vertex WholeVertex
            #pragma fragment SpotFragment

            // How dark the middle gets. A ship seldom fills its outline.
            #define DARKEST 0.85

            half4 SpotFragment(float4 positionCS : SV_POSITION) : SV_Target
            {
                float2 top = OnTop(positionCS);
                float2 from = float2(length((top - _DockSpot.xy) / max(_DockSpot.zw, 0.01)), length((top - _DockOverSpot.xy) / max(_DockOverSpot.zw, 0.01)));
                return half4(1 - DARKEST * (1 - smoothstep(0.4, 1.1, from)), 0, 1);
            }
            ENDHLSL
        }
    }
}
