#ifndef SPACE_JUNKYARD_CLAY_SUN
#define SPACE_JUNKYARD_CLAY_SUN

// Where the sun of the solar system is, and in w how much of it reaches this place. Below zero there is no such sun.
half4 SunExposure(float3 world, float4 source, float4 blocker)
{
    if (source.w <= 0)
        return half4(0, 0, 1, source.w);

    float3 ray = source.xyz - world;
    float3 direction = SafeNormalize(ray);
    half light = 1;
    if (source.w > 1)
    {
        // The radial horizon also shadows raised clouds and surface relief.
        float3 outward = SafeNormalize(world - TransformObjectToWorld(float3(0, 0, 0)));
        light = smoothstep(-.09, .09, dot(outward, direction));
    }
    if (blocker.w > 0)
    {
        float3 offset = blocker.xyz - world;
        float nearest = saturate(dot(offset, ray) / max(dot(ray, ray), 1e-6));
        float separation = length(offset - ray * nearest);
        light *= smoothstep(blocker.w * .97, blocker.w * 1.03, separation);
    }
    return half4(direction, light);
}
#endif
