#ifndef SPACE_JUNKYARD_OCTAHEDRAL_CLAY
#define SPACE_JUNKYARD_OCTAHEDRAL_CLAY
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"

TEXTURE2D(_PaintAtlas);
TEXTURE2D(_ShapeAtlas);
SAMPLER(sampler_PaintAtlas);

float3x3 TileFrame(float2 tile)
{
    float3 front = UnpackNormalOctQuadEncode(2 * tile / (_Grid - 1) - 1).xzy;
    float3 up = abs(front.y) > .999 ? float3(0, 0, 1) : float3(0, 1, 0);
    float3 side = normalize(cross(up, front));
    return float3x3(side, cross(front, side), front);
}

float2 TileUV(float2 tile, float2 pointInTile)
{
    float2 uv = .5 + pointInTile / (2 * _Radius);
    float inset = .5 / _TileSize;
    return (tile + clamp(uv, inset, 1 - inset)) / _Grid;
}

struct TileHit
{
    float4 paint;
    float3 normal;
    float depth;
    float coverage;
    float weight;
};

TileHit Reproject(float2 tile, float weight, float3 plane, float3 view)
{
    float3x3 frame = TileFrame(tile);
    float3 base = mul(frame, plane);
    float3 ray = mul(frame, view);
    float t = _Radius * .32;
    float4 shape;
    float2 uv;
    float coverage;
    float error = 0;
    // Correct parallax along the current ray using the depth stored by this view.
    [unroll] for (int i = 0; i < 3; i++)
    {
        uv = TileUV(tile, base.xy + ray.xy * t);
        shape = SAMPLE_TEXTURE2D_LOD(_ShapeAtlas, sampler_PaintAtlas, uv, 0);
        coverage = saturate(length(shape.xyz));
        float depth = (shape.w / max(coverage, .001) - base.z) / max(ray.z, .1);
        error = abs(depth - t);
        t = depth;
    }

    TileHit hit;
    hit.paint = SAMPLE_TEXTURE2D_LOD(_PaintAtlas, sampler_PaintAtlas, uv, 0) / max(coverage, .001);
    hit.normal = shape.xyz / max(coverage, .001);
    hit.depth = t;
    // Favor stable depth samples without punching holes at occlusion boundaries.
    hit.coverage = weight * coverage;
    hit.weight = hit.coverage * lerp(1, .15, smoothstep(.12, .5, error));
    return hit;
}

bool ReadImpostor(float3 plane, float3 view, out float3 p, out float3 n, out float4 paint)
{
    float coverage;
    // The top-down camera hits the center tile exactly, even as the ship turns.
    [branch] if (view.y > .999999)
    {
        float2 uv = TileUV((_Grid - 1) * .5, float2(-plane.x, plane.z));
        float4 shape = SAMPLE_TEXTURE2D_LOD(_ShapeAtlas, sampler_PaintAtlas, uv, 0);
        coverage = saturate(length(shape.xyz));
        float scale = rcp(max(coverage, .001));
        n = shape.xyz * scale;
        p = plane + view * (shape.w * scale);
        paint = SAMPLE_TEXTURE2D_LOD(_PaintAtlas, sampler_PaintAtlas, uv, 0) * scale;
    }
    else
    {
        float2 coord = saturate(PackNormalOctQuadEncode(view.xzy) * .5 + .5) * (_Grid - 1);
        float2 cell = min(floor(coord), _Grid - 2);
        float2 f = coord - cell;
        float2 corner = f.x > f.y ? float2(1, 0) : float2(0, 1);
        TileHit a = Reproject(cell, 1 - max(f.x, f.y), plane, view);
        TileHit b = Reproject(cell + corner, abs(f.x - f.y), plane, view);
        TileHit c = Reproject(cell + 1, min(f.x, f.y), plane, view);
        coverage = a.coverage + b.coverage + c.coverage;
        float3 w = float3(a.weight, b.weight, c.weight);
        w /= max(dot(w, 1), .001);
        p = plane + view * dot(w, float3(a.depth, b.depth, c.depth));
        n = a.normal * w.x + b.normal * w.y + c.normal * w.z;
        paint = a.paint * w.x + b.paint * w.y + c.paint * w.z;
    }
    return coverage > .46;
}
#endif
