#ifndef SPACE_JUNKYARD_CLAY_GROOVE
#define SPACE_JUNKYARD_CLAY_GROOVE
// A fine groove along the middle of each band of a hold. The clay itself only has the wide dip around it, because the
// groove is as fine as the grid of the clay: here it bends the light and keeps some of it out.
static const float GrooveHalf = .05;
static const float GrooveDepth = .02;
// How much light the bottom keeps.
static const float GrooveLight = .55;

// Bends the normal and returns how much light gets in. Brush holds the place in the part and its paint weight, axis is
// the way along the part in the space of the normal, and width is how much of that way a pixel covers.
half PressGroove(float4 brush, float shape, float3 axis, float width, inout float3 normal)
{
    if (shape < 2.5 || shape > 4.5) return 1;
    bool large = shape > 3.5;
    float band = HoldBand(brush.xyz, large);
    if (abs(band) > GrooveHalf + width) return 1;
    // Clay that melts over the crate fills the groove.
    float4 block = HoldBlock(large);
    float show = PartShare(brush.w) * (1 - smoothstep(.01, .04, RoundedBlock(brush.xyz, block.xyz, block.w)));
    // The bands go round the long sides only.
    float3 across = axis - normal * dot(axis, normal);
    float lying = length(across);
    show *= smoothstep(.3, .6, lying);
    // The mean over the pixel, not what its middle happens to hit.
    width = max(width, .001);
    float3 height = smoothstep(0, GrooveHalf, abs(band) + float3(-.5, 0, .5) * width);
    float slope = GrooveDepth * (height.z - height.x) / width;
    // Only a few pixels wide, bent light flickers as the ship turns. The shade stays.
    float bend = show * (1 - smoothstep(.004, .015, width));
    normal = normalize(normal - bend * slope * sign(band) * across / max(lying, .001));
    return 1 - show * (1 - GrooveLight) * (1 - (height.x + 4 * height.y + height.z) / 6);
}
#endif