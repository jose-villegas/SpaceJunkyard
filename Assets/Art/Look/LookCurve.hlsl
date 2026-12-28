#ifndef SPACE_JUNKYARD_LOOK_CURVE
#define SPACE_JUNKYARD_LOOK_CURVE

// The game's look from light to screen, both linear. White paper in full light is 1 and stays below the screen's white,
// so that real lights still have room above it.
float3 LookBend(float3 light)
{
    return lerp(1 - 0.16 / (max(light, 0.6) - 0.2), light, step(light, 0.6));
}

// The light that LookBend turns into this colour. Ends below the light that starts to glow.
float3 LookUnbend(float3 seen)
{
    return lerp(0.2 + 0.16 / (1 - clamp(seen, 0.6, 0.9)), seen, step(seen, 0.6));
}

float3 LookCurve(float3 light)
{
    // Darker darks.
    float most = max(light.r, max(light.g, light.b));
    light *= 1 - 0.45 * (1 - smoothstep(0, 0.14, most));
    // Bending each channel alone washes colours out, bending them together keeps them too strong.
    float peak = max(light.r, max(light.g, light.b));
    float3 seen = lerp(LookBend(light), light * (LookBend(peak.xxx).x / max(peak, 0.00001)), 0.3);
    // Far above paper a light runs towards white, as a real one does.
    float white = 0.85 * smoothstep(0, 1, log(max(most, 0.0001) / 5) / log(4.0));
    return lerp(seen, max(seen.r, max(seen.g, seen.b)).xxx, white);
}
#endif
