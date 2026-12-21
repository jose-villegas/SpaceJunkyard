#ifndef SPACE_JUNKYARD_WORKSHOP_PAINT
#define SPACE_JUNKYARD_WORKSHOP_PAINT

// Linear pigments. Evaluate markings in brush space so they stay crisp as the grid changes.
static const half3 Lagoon = half3(.012, .48, .43);
static const half3 Mint = half3(.18, .77, .60);
static const half3 Vanilla = half3(1, .82, .48);
static const half3 Navy = half3(.014, .029, .089);
static const half3 Paprika = half3(.79, .036, .015);
static const half3 Orange = half3(1, .18, .02);
// Beams raise their brush this far, where no other brush on the surface reaches.
static const float BeamMark = 8;

// Undo a piece's rotation.
float3 BrushSpace(float3 p, float4 rotation)
{
    float3 turn = 2 * cross(p, rotation.xyz);
    return p + rotation.w * turn + cross(turn, rotation.xyz);
}

half PaintMask(float d)
{
    #if defined(CLAY_TRACE)
        float width = .01;
    #else
        float width = max(.007, fwidth(d) * .65);
    #endif
    return 1 - smoothstep(-width, width, d);
}

half3 HullPaint(float3 p)
{
    float seam = p.y + .14 + .045 * p.x;
    half3 paint = lerp(Vanilla, Navy, PaintMask(seam));
    paint = lerp(paint, Lagoon, PaintMask(seam + .093));
    float2 panel = p.xy - float2(.48, .39);
    panel.x -= .2 * panel.y;
    panel.x -= .17 * clamp(round(panel.x / .17), -1, 1);
    panel.y -= clamp(panel.y, -.08, .08);
    paint = lerp(paint, Navy, PaintMask(length(panel) - .044));
    float2 nose = p.zy - float2(0, .13);
    nose.x -= .22 * clamp(round(nose.x / .22), -1, 1);
    return lerp(paint, Orange, PaintMask(length(nose) - .06) * step(p.x, -1.9));
}

half3 BoosterPaint(float3 p)
{
    half3 paint = lerp(Lagoon, Orange, PaintMask(p.x + .58));
    paint = lerp(paint, Paprika, PaintMask(p.x + .74));
    paint = lerp(paint, Mint, PaintMask(.36 - p.x));
    paint = lerp(paint, Navy, PaintMask(.51 - p.x));
    paint = lerp(paint, Orange, PaintMask(abs(p.x - .89) - .114));
    paint = lerp(paint, Lagoon, PaintMask(abs(abs(p.x - .64) - .048) - .018));
    float radius = length(p.yz);
    paint = lerp(paint, Orange, PaintMask(radius - .415));
    paint = lerp(paint, Navy, PaintMask(radius - .34));
    paint = lerp(paint, Lagoon, PaintMask(abs(radius - .21) - .025));
    paint = lerp(paint, Vanilla, PaintMask(radius - .105));
    float2 badge = p.xz + float2(.1, 0);
    paint = lerp(paint, Vanilla, PaintMask(length(badge) - .32));
    float2 q = abs(badge);
    float star = min(q.x, q.y) * 1.65 + max(q.x, q.y);
    return lerp(paint, Paprika, PaintMask(star - .236));
}

// Lagoon with a vanilla band every .55.
half3 BeamPaint(float3 p)
{
    return lerp(Lagoon, Vanilla, PaintMask(abs(p.x - .55 * clamp(round(p.x / .55), -2, 2)) - .1));
}

half3 WorkshopPaint(float3 p, float4 brush)
{
    half3 tank = lerp(half3(1, .46, .012), Paprika, PaintMask(.46 - brush.x));
    tank = lerp(tank, Vanilla, PaintMask(abs(brush.x + .19) - .09));
    half3 detail = lerp(BoosterPaint(brush.xyz), tank, step(brush.w, 0));
    detail = lerp(detail, BeamPaint(brush.xyz), step(BeamMark / 2, brush.y));
    return lerp(HullPaint(p), detail, smoothstep(.34, .66, abs(brush.w)));
}

#endif
