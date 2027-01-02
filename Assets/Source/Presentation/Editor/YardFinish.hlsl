RWStructuredBuffer<uint> colors, shares;
RWStructuredBuffer<float2> losses;
RWStructuredBuffer<float> tileNoise;
groupshared float2 tileSum[64];
int preview, denoised;
// The light of a pixel, the key's part of it and that of the light from above.
struct Lit { float3 light; float2 own; };
// After the denoiser, without the lamps one sees directly.
StructuredBuffer<Lit> cleaned;

float2 sumTile(uint local, float2 value)
{
    tileSum[local] = value;
    GroupMemoryBarrierWithGroupSync();
    [unroll] for (uint stride = 32; stride > 0; stride >>= 1)
    {
        if (local < stride) tileSum[local] += tileSum[local + stride];
        GroupMemoryBarrierWithGroupSync();
    }
    return tileSum[0];
}

[numthreads(64, 1, 1)]
void Noise(uint local : SV_GroupIndex, uint3 group : SV_GroupID)
{
    uint tile = pixelStart + group.x;
    float2 score = 0;
    [unroll] for (uint probe = 0; probe < 4; ++probe)
    {
        uint at = ((local + probe * 64) * 503 + tile * 313) % (tileWide * tileHigh);
        Pixel p = picture[tile * tileWide * tileHigh + at];
        // Measure the opaque surface, not the silhouette against the sky.
        if (p.light.w < pilotShare * (airDensity() > 0 ? .001 : .99)) continue;
        const float gamma = 1 / 2.2;
        float mean = dot(p.light.rgb, Luminance) / pilotShare;
        float variance = max(0, p.squaredLight / pilotShare - mean * mean);
        float view = max(.004, 2 * mean / (1 + mean));
        float slope = mean >= 1 ? 0 : (2 * gamma * pow(view, gamma - 1)) / ((1 + mean) * (1 + mean));
        score += float2(variance * slope * slope, 1);
    }
    float2 sum = sumTile(local, score);
    if (local == 0) tileNoise[tile] = sum.x / max(1, sum.y);
}

uint4 bytes(float4 value)
{
    return uint4(saturate(value) * 255 + .5);
}

// The picture ends at 4. Up to 2, brighter than any lit clay, light stays as it is. Above that all three colours shrink
// alike, so that a lamp keeps its hue instead of losing it channel by channel.
float3 intoRange(float3 rgb)
{
    float most = max(rgb.r, max(rgb.g, rgb.b));
    return most <= 2 ? rgb : rgb * ((4 - 2 * exp(1 - most / 2)) / most);
}

// Lamps that one sees directly have no grain and must stay sharp.
Lit lighting(uint index)
{
    Pixel p = picture[index];
    Lit lit = {p.light.rgb, float2(p.key, p.over)};
    if (denoised)
    {
        lit = cleaned[index];
        lit.light += p.emission;
    }
    lit.light = max(lit.light, 0);
    lit.own = max(lit.own, 0);
    return lit;
}

float2 packColor(uint index)
{
    uint area = tileWide * tileHigh;
    uint2 at = tilePixel(index / area, index % area);
    Pixel p = picture[index];
    float3 rgb = lighting(index).light;
    float3 display = sqrt(intoRange(rgb)) / 2;
    if (preview)
    {
        rgb += float3(.0015, .002, .01) * (1 - p.light.w);
        display = pow(saturate(rgb / (1 + rgb) * 2), 1 / 2.2);
    }
    uint4 rgba = bytes(float4(display, p.light.w));
    uint word = rgba.x | (rgba.y << 8) | (rgba.z << 16) | (rgba.w << 24);
    // A traced pixel has a seed. Empty sky says 1, so that 0 is only what was never traced or never written.
    colors[(height - 1 - at.y) * width + at.x] = p.seed == 0 ? 0 : max(word, 1);
    return float2(p.lost, p.transport);
}

[numthreads(64, 1, 1)]
void Color(uint3 lane : SV_DispatchThreadID, uint local : SV_GroupIndex, uint3 group : SV_GroupID)
{
    float2 loss = 0;
    if (lane.x < pixelCount) loss = packColor(pixelStart + lane.x);
    float2 sum = sumTile(local, loss);
    if (local == 0) losses[pixelStart / 64 + group.x] = sum;
}

[numthreads(64, 1, 1)]
void Key(uint3 lane : SV_DispatchThreadID)
{
    if (lane.x >= pixelCount) return;
    uint index = pixelStart + lane.x, across = width / 2;
    uint2 at = uint2(index % across, index / across);
    uint2 top = at * 2;
    Lit a = lighting(pictureIndex(top)), b = lighting(pictureIndex(top + uint2(1, 0))),
        c = lighting(pictureIndex(top + uint2(0, 1))), d = lighting(pictureIndex(top + 1));
    float all = max(dot(a.light + b.light + c.light + d.light, Luminance), .0004);
    uint2 share = uint2(saturate((a.own + b.own + c.own + d.own) / all) * 255 + .5);
    shares[(height / 2 - 1 - at.y) * across + at.x] = share.x | share.y << 8 | (picture[pictureIndex(top)].seed == 0 ? 0 : 1 << 16);
}
