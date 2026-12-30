#ifndef SPACE_JUNKYARD_WORKSHOP_PAINT
#define SPACE_JUNKYARD_WORKSHOP_PAINT

// Linear pigments. Evaluate markings in brush space so they stay crisp as the grid changes.
static const half3 Lagoon = half3(.012, .48, .43);
static const half3 Mint = half3(.18, .77, .60);
static const half3 Vanilla = half3(1, .82, .48);
static const half3 Navy = half3(.014, .029, .089);
static const half3 Paprika = half3(.79, .036, .015);
static const half3 Orange = half3(1, .18, .02);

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
    float2 badge = p.xy + float2(.1, 0);
    paint = lerp(paint, Vanilla, PaintMask(length(badge) - .32));
    float2 q = abs(badge);
    float star = min(q.x, q.y) * 1.65 + max(q.x, q.y);
    return lerp(paint, Paprika, PaintMask(star - .236));
}

// Rounded box. Keep in sync with ClayPiece.RoundedBlock.
float RoundedBlock(float3 p, float3 inner, float radius)
{
    float3 q = abs(p) - inner;
    return length(max(q, 0)) + min(max(max(q.x, q.y), q.z), 0) - radius;
}

// The space cut out of a collector, as in collector.scoop.part.
float CollectorBowl(float3 p)
{
    return RoundedBlock(p - float3(0, .36, 0), float3(.12, .2, .28), .06);
}

// Inner half size and corner radius of a hold, as in hold.standard.part and hold.large.part.
float4 HoldBlock(bool large)
{
    return large ? float4(.93, .48, .68, .16) : float4(.56, .34, .46, .16);
}

// Where along a hold, from the middle of its nearest band. The large one has three bands.
float HoldBand(float3 p, bool large)
{
    return p.x - (large ? .55 * clamp(round(p.x / .55), -1, 1) : p.x < 0 ? -.25 : .25);
}

// Cream, with two paprika rings and navy valve caps.
half3 TankPaint(float3 p)
{
    half3 paint = lerp(Vanilla, Paprika, PaintMask(abs(abs(p.x) - .2) - .06));
    return lerp(paint, Navy, PaintMask(.6 - abs(p.x)));
}

// A mint bucket, navy inside, with a vanilla rim.
half3 CollectorPaint(float3 p)
{
    float bowl = CollectorBowl(p);
    half3 paint = lerp(Mint, Vanilla, PaintMask(bowl - .075));
    return lerp(paint, Navy, PaintMask(bowl - .012));
}

// An orange crate with a vanilla band in each dip and navy hatches with vanilla handles on top.
half3 HoldPaint(float3 p, bool large)
{
    half3 paint = lerp(Orange, Vanilla, PaintMask(abs(HoldBand(p, large)) - .055));
    float top = step(large ? .48 : .34, p.y);
    float2 hatch = float2(large ? abs(abs(p.x) - .275) : abs(p.x), abs(p.z)) - (large ? float2(.15, .48) : float2(.12, .3));
    float panel = length(max(hatch, 0)) + min(max(hatch.x, hatch.y), 0) - .04;
    paint = lerp(paint, Navy, PaintMask(panel) * top);
    float2 handle = float2(p.x - (large ? sign(p.x) * .275 : 0), p.z + (large ? .3 : .18));
    return lerp(paint, Vanilla, PaintMask(length(handle) - .045) * top);
}

// Lagoon with a vanilla band every .55.
half3 BeamPaint(float3 p)
{
    return lerp(Lagoon, Vanilla, PaintMask(abs(p.x - .55 * clamp(round(p.x / .55), -2, 2)) - .1));
}

// The booster, tank, collector, two holds, the beam and the foot of a wing are shapes 0 to 6.
half3 PartPaint(float3 p, float shape)
{
    if (shape > 5.5) return Vanilla;
    if (shape > 4.5) return BeamPaint(p);
    if (shape < .5) return BoosterPaint(p);
    if (shape < 1.5) return TankPaint(p);
    if (shape < 2.5) return CollectorPaint(p);
    return HoldPaint(p, shape > 3.5);
}

// How much of a part's own paint shows, from the signed weight of its brush.
float PartShare(float weight)
{
    return smoothstep(.34, .66, abs(weight));
}

half3 WorkshopPaint(float3 p, float4 brush, float shape)
{
    return lerp(HullPaint(p), PartPaint(brush.xyz, shape), PartShare(brush.w));
}

#endif
