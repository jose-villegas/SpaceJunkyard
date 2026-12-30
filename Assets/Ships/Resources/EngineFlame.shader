Shader "SpaceJunkyard/EngineFlame"
{
    Properties
    {
        [HideInInspector] _WriteDepth ("Write depth", Float) = 1
        [HideInInspector] _BlendDestination ("Blend destination", Float) = 0
        [HideInInspector] _BendShare ("Bend behind the rim, in radii", Float) = 0.6
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Flame"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Back
            ZWrite [_WriteDepth]
            Blend One [_BlendDestination]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ FLAME_VEIL
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Flame
            {
                float4 rootLength;
                float4 axisRadius;
                float4 shape;
                float4 wayRim;
            };
            StructuredBuffer<Flame> _Flames;
            float _BendShare;

            struct Varyings
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 radial : TEXCOORD1;
                half4 fire : TEXCOORD2;
            };

            Varyings Vert(float3 vertex : POSITION, uint instanceID : SV_InstanceID)
            {
                Flame flame = _Flames[instanceID];
                float3 axis = flame.axisRadius.xyz;
                float3 reference = abs(axis.y) < 0.9 ? float3(0, 1, 0) : float3(1, 0, 0);
                float3 side = normalize(cross(reference, axis));
                float3 up = cross(axis, side);
                float3 radial = side * vertex.y + up * vertex.z;
                float along = vertex.x;
                float phase = flame.shape.w;

                #if defined(FLAME_VEIL)
                    float reach = 1;
                    float width = lerp(0.82, 1.8, along);
                #else
                    float reach = 0.65;
                    float width = 0.9 * sqrt(1 - along * along) * (1 - 0.56 * along);
                #endif
                float shift = (flame.shape.x + along * reach * flame.shape.y) * flame.rootLength.w;
                float fold = sin(6 * vertex.y + 4 * vertex.z + 24 * along - phase * 25);
                width *= (1 + 0.09 * fold * along) * sqrt(flame.shape.z);

                // Along the opening, then a bend that ends at the rim, then straight. FlameBend.At is the same line.
                float3 way = flame.wayRim.xyz;
                float3 slope = way / dot(way, axis) - axis;
                float bend = clamp(flame.wayRim.w, 0.00001, _BendShare * flame.axisRadius.w);
                float inside = min(shift, flame.wayRim.w);
                float turned = max(0, inside - flame.wayRim.w + bend);
                float3 middle = axis * inside + slope * (turned * turned / (2 * bend)) + way * (shift - inside);
                // The section and its normal turn with the line.
                float3 heading = normalize(axis + slope * (turned / bend));
                radial -= (axis + heading) * (dot(radial, heading) / (1 + dot(axis, heading)));

                Varyings output;
                output.world = flame.rootLength.xyz + middle + radial * (width * flame.axisRadius.w);
                output.clip = TransformWorldToHClip(output.world);
                output.radial = radial;
                output.fire = half4(along, flame.shape.x, flame.shape.z, fold);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half facing = saturate(dot(normalize(input.radial), GetWorldSpaceNormalizeViewDir(input.world)));
                half along = input.fire.x;
                half cooling = input.fire.y;
                half bright = input.fire.z;
                #if defined(FLAME_VEIL)
                    half rim = facing * facing;
                    half end = 1 - along;
                    half fade = rim * rim * end * end * smoothstep(0, 0.09, along) * bright;
                    return half4(fade * lerp(half3(1.05, 0.34, 0.055), half3(0.55, 0.11, 0.022), along), 0);
                #else
                    half heat = saturate(1.12 - 0.95 * along - cooling + 0.10 * input.fire.w * along + 0.28 * (facing - 0.6));
                    half3 ember = lerp(half3(0.17, 0.026, 0.012), half3(2.7, 0.62, 0.08), smoothstep(0, 0.52, heat));
                    half3 fire = lerp(ember, half3(13, 8.5, 3.8), smoothstep(0.52, 1, heat));
                    return half4(fire * bright, 1);
                #endif
            }
            ENDHLSL
        }
    }
}
