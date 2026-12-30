#ifndef LOOK_UNDO_INCLUDED
#define LOOK_UNDO_INCLUDED

// Apart from LookCurve.hlsl, because the pictures of the parts are baked anew whenever that file changes.
// The light that LookCurve turns into this colour, but for the darkest. Ends below the light that starts to glow.
float3 LookUndo(float3 seen)
{
    seen = min(seen, 0.9);
    float peak = max(seen.r, max(seen.g, seen.b));
    float together = peak > 0.6 ? peak / (0.2 + 0.16 / (1 - peak)) : 1;
    // Below its bend the curve is a line, above it this solves a square.
    float3 low = seen / (0.7 + 0.3 * together);
    float3 rest = 0.7 + 0.06 * together - seen;
    float3 high = 0.2 + (sqrt(rest * rest + 0.1344 * together) - rest) / (0.6 * together);
    return lerp(high, low, step(low, 0.6));
}
#endif
