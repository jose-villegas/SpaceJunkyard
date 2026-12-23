#ifndef SPACE_JUNKYARD_SHIP_FIELD
#define SPACE_JUNKYARD_SHIP_FIELD
#include "WorkshopPaint.hlsl"

// Keep the editable primitives in sync with ClayPiece. Both GPU passes use this same field.
// A square bar with five raised bands.
float Beam(float3 p)
{
    float bar = RoundedBlock(p, float3(1.1, .06, .06), .09);
    p.x -= .55 * clamp(round(p.x / .55), -2, 2);
    return min(bar, RoundedBlock(p, float3(.03, .14, .14), .06));
}

// A rounded box with a shallow dip round it under each band, .25 wide and .03 deep. See ClayPiece.Dipped.
float Hold(float3 p, bool large)
{
    float4 block = HoldBlock(large);
    float band = HoldBand(p, large) / .125;
    float dip = saturate(1 - band * band);
    float sides = RoundedBlock(float3(0, p.yz), block.xyz, block.w);
    return max(RoundedBlock(p, block.xyz, block.w), (sides + .03 * dip * dip) / 1.07);
}

// The booster, tank, collector, two holds and the beam are shapes 0 to 5.
float BrushDistance(float3 p, float shape)
{
    if (shape > 4.5)
        return Beam(p);
    if (shape > 2.5)
        return Hold(p, shape > 3.5);
    if (shape > 1.5)
        return max(RoundedBlock(p, float3(.16, .1, .3), .16), -CollectorBowl(p));
    if (shape > .5)
    {
        p.x -= clamp(p.x, -.22, .22);
        return length(p) - .55;
    }
    float r = length(p.yz);
    float2 q = float2(abs(p.x) - .95, r - .22);
    float core = length(max(q, 0)) + min(max(q.x, q.y), 0) - .39;
    return min(core, length(float2(p.x - .89, r - .54)) - .115);
}

float3 FinSpace(float3 p)
{
    p -= float3(1.34, 1.01, 0);
    p.xy = mul(float2x2(.86, -.51, .51, .86), p.xy);
    return p;
}

// Return distance and material ID. The compiler drops paint data on distance-only calls.
float2 ShipField(float3 p, out float4 brush, out float brushShape)
{
    float hull = RoundedBlock(p + float3(.12, .14, 0), float3(1.34, .095, .46), .81);
    float distance = hull;
    float hard = 100;
    float closest = 100;
    float4 hardBrush = 0;
    float hardShape = 0;
    brush = 0;
    brushShape = 0;
    [loop] for (int i = 0; i < _Count; i++)
    {
        float4 piece = _Pieces[i];
        // Hard pieces add 8 to their shape. They are cut in after the soft ones have melted together.
        bool crisp = piece.w > 7.5;
        float shape = crisp ? piece.w - 8 : piece.w;
        float3 local = BrushSpace(p - piece.xyz, _Rotations[i]);
        float d = BrushDistance(local, shape);
        float4 paint = float4(local, saturate(.5 + 3 * (hull - d)) * (shape > .5 ? -1 : 1));
        if (crisp)
        {
            if (d < hard)
            {
                hardBrush = paint;
                hardShape = shape;
            }
            hard = min(hard, d);
        }
        else
        {
            float overlap = max(0, _Blend - abs(d - distance));
            distance = min(distance, d) - overlap * overlap / max(4 * _Blend, .00001);
            if (d < closest)
            {
                brush = paint;
                brushShape = shape;
            }
            closest = min(closest, d);
        }
    }
    // Each surface of a mixed ship only takes paint from its own kind. 100 means there are no soft pieces.
    if (closest == 100 || hard < distance)
    {
        brush = hardBrush;
        brushShape = hardShape;
    }
    distance = min(distance, hard);

    float2 surface = float2(distance, 0);
    float cabin = RoundedBlock(p - float3(-.72, .98, 0), float3(.64, .09, .43), .68);
    float visor = RoundedBlock(p - float3(-1.35, 1.085, 0), float3(.48, .05, .6), .4);
    float fin = RoundedBlock(FinSpace(p), float3(.28, .61, .035), .164);
    if (cabin < surface.x) surface = float2(cabin, 1);
    if (visor < surface.x) surface = float2(visor, 2);
    if (fin < surface.x) surface = float2(fin, 3);

    float3 stem = p - float3(-.19, 1.59, .12);
    float3 axis = float3(.28, .78, 0);
    float wire = length(stem - axis * saturate(dot(stem, axis) / dot(axis, axis))) - .049;
    float bead = length(stem - axis) - .17;
    if (wire < surface.x) surface = float2(wire, 4);
    if (bead < surface.x) surface = float2(bead, 5);
    return surface;
}

float DistanceToShip(float3 p)
{
    float4 brush;
    float shape;
    return ShipField(p, brush, shape).x;
}

float3 ShipNormal(float3 p)
{
    const float2 s = float2(.004, -.004);
    return normalize(s.xyy * DistanceToShip(p + s.xyy) + s.yyx * DistanceToShip(p + s.yyx)
                   + s.yxy * DistanceToShip(p + s.yxy) + s.xxx * DistanceToShip(p + s.xxx));
}

float4 ShipPaint(float3 p, float3 n)
{
    float4 brush;
    float shape;
    float id = ShipField(p, brush, shape).y;
    half3 color = WorkshopPaint(p, brush, shape);
    half finish = .64;
    if (id == 1)
    {
        color = lerp(Orange, half3(1, .48, .009), smoothstep(.83, .86, p.y));
        float disc = length(p.xy - float2(-.33, 1.06));
        color = lerp(color, Orange, PaintMask(disc - .22));
        color = lerp(color, Vanilla, PaintMask(disc - .154));
        color = lerp(color, Orange, PaintMask(disc - .077));
    }
    else if (id == 2)
    {
        float2 rim = abs(float2(p.y - 1.085, p.z)) - float2(.05, .6);
        float edge = length(max(0, rim));
        color = lerp(half3(.007, .019, .064), Navy, smoothstep(.365, .38, edge));
        color = lerp(color, Orange, smoothstep(.395, .399, edge));
        finish = lerp(.22, .64, smoothstep(.365, .38, edge));
        float2 shine = p.yz - float2(1.27, -.29);
        shine.y -= clamp(shine.y, -.19, .19);
        color = lerp(color, Mint, PaintMask(length(shine) - .025) * step(p.x, -2));
    }
    else if (id == 3)
    {
        float2 f = FinSpace(p).xy;
        color = lerp(Paprika, Orange, smoothstep(.38, .406, f.y));
        float2 q = abs(f - float2(0, .1));
        color = lerp(color, Vanilla, PaintMask(min(q.x, q.y) * 1.65 + max(q.x, q.y) - .22));
    }
    else if (id > 3) color = id == 4 ? Navy : Paprika;

    float contact = saturate(DistanceToShip(p + .26 * n) / .26);
    return float4(color * lerp(.48, 1, contact), finish);
}

bool TraceShip(float3 plane, float3 view, out float3 p, out float3 n, out float4 paint)
{
    float t = _Radius;
    [loop] for (int i = 0; i < 96 && t >= -_Radius; i++)
    {
        p = plane + view * t;
        float d = DistanceToShip(p);
        if (d < .0018)
        {
            n = ShipNormal(p);
            paint = ShipPaint(p, n);
            return true;
        }
        t -= d;
    }
    p = 0;
    n = 0;
    paint = 0;
    return false;
}
#endif
