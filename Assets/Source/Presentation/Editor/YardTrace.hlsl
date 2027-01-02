struct Solid
{
    float3 at, x, y, z, inner, reach;
    float radius, disc, ring;
    int place, shape, glass;
};

struct Place
{
    float3 at, x, y, z, tint;
    float scale;
    uint part;
};

struct Shape
{
    float3 at, inner, step;
    float radius, disc, ring, soft;
    int copies, cuts;
};

struct Stamp
{
    int mark;
    float3 at, step, color;
    float a, b, radius, depth, soft;
    int copies, along, back, mirror, paints;
};

struct Part
{
    float3 color;
    uint shapeStart, shapeEnd, stampStart, stampEnd;
};

struct Light
{
    float3 at, u, v, color, facing;
    float area, rootArea, flux;
    float beam; // the power of the cosine by which it falls off to the side; 1: shines evenly, as a lamp of the yard does
};

struct Glass { float3 color; int strong; };
struct Cell { uint start, end; };
// normal has the prints of fingers on it, face has not.
struct Point { float3 at, normal, paint, face; int glass; };
struct Pixel
{
    float4 light;
    float key, squaredLight;
    uint seed;
    float lost, transport;
    // For the denoiser: the light of the lamps one sees directly, which is also in light, then the paint and where it faces.
    float3 emission, paint, face;
    float over; // as key, of the light from above
};

StructuredBuffer<Solid> solids;
StructuredBuffer<Place> places;
StructuredBuffer<Shape> shapes;
StructuredBuffer<Stamp> stamps;
StructuredBuffer<Part> parts;
StructuredBuffer<Light> lights;
StructuredBuffer<Glass> glasses;
StructuredBuffer<Cell> cells;
StructuredBuffer<uint> members;
Texture2D<float4> prints;
RWStructuredBuffer<Pixel> picture;

    float3 gridLow;
    uint keys;
    int3 dimensions;
    uint lamps;
    float3 forward;
    float middleHeight;
    float3 up;
    float farDistance;
    float4 camera; // centre x/y, then world units per pixel
    uint width, height, samples, printSide;
    uint pixelStart, pixelCount, sampleStart, sampleCount;
    uint tileWide, tileHigh, pilotSamples, resumePaths;
    float sampleWeight, pilotShare;
    uint workStart;
    uint overheads; // 1 if a light hangs over the yard; it comes right after the key

uint2 tilePixel(uint tile, uint pixel)
{
    uint across = width / tileWide;
    return uint2((tile % across) * tileWide + pixel % tileWide,
        (tile / across) * tileHigh + pixel / tileWide);
}

uint pictureIndex(uint2 xy)
{
    uint tile = (xy.y / tileHigh) * (width / tileWide) + xy.x / tileWide;
    return tile * tileWide * tileHigh + (xy.y % tileHigh) * tileWide + xy.x % tileWide;
}

static const float3 Luminance = float3(.2126, .7152, .0722);
static const float BrightDot = 9;

float3 unit(float3 v)
{
    return v * (1 / max(1e-9, length(v)));
}

float roll(inout uint seed)
{
    seed ^= seed << 13;
    seed ^= seed >> 17;
    seed ^= seed << 5;
    return (seed >> 8) * (1.0 / 16777216.0);
}

float3 own(Place p, float3 at)
{
    float3 q = at - p.at;
    return float3(dot(q, p.x), dot(q, p.y), dot(q, p.z)) * (1 / p.scale);
}

float copyOffset(float p, float step, int copies)
{
    float halfCopies = (copies - 1) * .5;
    float pos = p / step + halfCopies;
    float rounded = pos < 0 ? ceil(pos - .5) : floor(pos + .5);
    return step * (clamp(rounded, 0, copies - 1) - halfCopies);
}

float3 nearCopy(float3 p, float3 step, int copies)
{
    if (copies <= 1) return p;
    if (step.x != 0) p.x -= copyOffset(p.x, step.x, copies);
    else if (step.y != 0) p.y -= copyOffset(p.y, step.y, copies);
    else if (step.z != 0) p.z -= copyOffset(p.z, step.z, copies);
    return p;
}

float roundD(float3 p, float3 inner, float disc, float ring, float radius)
{
    if (disc + ring == 0)
    {
        float3 q = abs(p) - inner;
        return length(max(q, 0)) + min(max(q.x, max(q.y, q.z)), 0) - radius;
    }
    float2 q = float2(abs(p.x) - inner.x, abs(length(p.yz) - ring) - disc);
    return length(max(q, 0)) + min(max(q.x, q.y), 0) - radius;
}

float shapeD(Shape s, float3 p)
{
    return roundD(nearCopy(p - s.at, s.step, s.copies), s.inner, s.disc, s.ring, s.radius);
}

float join(float a, float b, float soft)
{
    if (soft <= 0) return min(a, b);
    float close = max(0, soft - abs(b - a));
    return min(a, b) - close * close / (4 * soft);
}

float partD(Part part, float3 p)
{
    Shape first = shapes[part.shapeStart];
    float d = shapeD(first, p);
    for (uint i = part.stampStart; i < part.stampEnd; ++i)
    {
        Stamp mark = stamps[i];
        if (mark.depth <= 0) continue;
        float off = max(abs(nearCopy(p - mark.at, mark.step, mark.copies).x) - (mark.a - mark.soft), 0) / mark.soft;
        float bend = saturate(1 - off * off), steep = 1.5396 * mark.depth / mark.soft;
        float3 across = p - first.at;
        across.x = 0;
        d = max(d, (roundD(across, first.inner, 0, 0, first.radius) + mark.depth * bend * bend) / sqrt(1 + steep * steep));
    }
    for (uint j = part.shapeStart + 1; j < part.shapeEnd; ++j)
    {
        Shape s = shapes[j];
        float e = shapeD(s, p);
        d = s.cuts ? -join(-d, e, s.soft) : join(d, e, s.soft);
    }
    return d;
}

float3 partPaint(Part part, float3 p)
{
    float3 color = part.color;
    for (uint i = part.stampStart; i < part.stampEnd; ++i)
    {
        Stamp mark = stamps[i];
        if (!mark.paints) continue;
        float3 q = nearCopy(p - mark.at, mark.step, mark.copies);
        float d;
        if (mark.mark == 0) d = abs(q.x) - mark.a;
        else if (mark.mark == 1)
        {
            float side = mark.back ? -1 : 1;
            float at = mark.along == 0 ? mark.at.x : (mark.along == 1 ? mark.at.y : mark.at.z);
            float here = mark.along == 0 ? p.x : (mark.along == 1 ? p.y : p.z);
            d = side * (at - here);
            if (mark.mirror) d = min(d, side * (at + here));
        }
        else
        {
            d = mark.mark == 2 ? length(q.xz) - mark.a :
                roundD(float3(q.x, 0, q.z), float3(mark.a, 0, mark.b), 0, 0, mark.radius);
            d = max(d, -q.y);
        }
        color = lerp(color, mark.color, 1 - smoothstep(-.01, .01, d));
    }
    return color;
}

// How far around a shape its cells reach. Rays find their way without them, so only what touches a place counts there.
static const float CellReach = .05; // as in YardBuffers.cs

// The way to the surface, below zero inside. Farther out than CellReach it says only that nothing is near.
float nearest(float3 p, out uint solid)
{
    solid = 0;
    float3 q = p - gridLow, middle = dimensions * .5, outside = abs(q - middle) - middle;
    float far = max(outside.x, max(outside.y, outside.z));
    if (far > -.01) return far + 1;
    int3 index = int3(q);
    Cell cell = cells[(index.z * dimensions.y + index.y) * dimensions.x + index.x];
    float best = CellReach;
    for (uint k = cell.start; k < cell.end; ++k)
    {
        uint id = members[k];
        Solid s = solids[id];
        float d;
        [branch] if (s.shape < 0)
        {
            Place place = places[s.place];
            d = partD(parts[place.part], own(place, p)) * place.scale;
        }
        else
        {
            float3 offset = p - s.at;
            float3 box = abs(offset) - s.reach;
            // An enclosing world-space box can discard a positive distance only.
            if (max(box.x, max(box.y, box.z)) > max(best, 0) + .0001) continue;
            d = roundD(float3(dot(offset, s.x), dot(offset, s.y), dot(offset, s.z)), s.inner, s.disc, s.ring, s.radius);
        }
        if (d >= best) continue;
        best = d;
        solid = id;
    }
    return best;
}

// One box around each of the solids, for the card's own ray tracing. What is hit in a box is the same shape as in nearest.
RaytracingAccelerationStructure boxes;
static const float BoxMargin = .003; // as in YardBuffers.cs; more than the distance that counts as a hit
static const uint MostSteps = 1000; // for one ray in all its boxes together, so that no ray can keep the card busy

float solidD(Solid s, float3 p)
{
    if (s.shape < 0)
    {
        Place place = places[s.place];
        return partD(parts[place.part], own(place, p)) * place.scale;
    }
    float3 offset = p - s.at;
    return roundD(float3(dot(offset, s.x), dot(offset, s.y), dot(offset, s.z)), s.inner, s.disc, s.ring, s.radius);
}

bool solidHit(Solid s, float3 from, float3 way, float far, inout uint steps, out float t)
{
    float3 over = 1 / (abs(way) < 1e-8 ? 1e-8 : way), middle = (s.at - from) * over, half_ = (s.reach + BoxMargin) * abs(over);
    float3 first = middle - half_, last = middle + half_;
    t = max(0, max(first.x, max(first.y, first.z)));
    far = min(far, min(last.x, min(last.y, last.z)));
    [loop] for (; steps < MostSteps && t < far; ++steps)
    {
        float d = solidD(s, from + way * t);
        if (d < .0025) return true;
        t += d * .92;
    }
    return false;
}

// any: whatever is in the way will do, for shadows.
bool hit(float3 from, float3 way, float far, out float t, bool any = false)
{
    t = far = min(far, 1e9);
    // The card's answer to a ray that is no ray is not defined, so it never gets one.
    if (!all(isfinite(from)) || !(dot(way, way) > .5 && dot(way, way) < 2) || !(far > 0)) return false;
    RayDesc ray = {from, 0, way, far};
    uint steps = 0;
    RayQuery<RAY_FLAG_SKIP_TRIANGLES> query;
    query.TraceRayInline(boxes, any ? RAY_FLAG_ACCEPT_FIRST_HIT_AND_END_SEARCH : RAY_FLAG_NONE, 255, ray);
    [loop] while (query.Proceed())
    {
        float at;
        if (solidHit(solids[query.CandidatePrimitiveIndex()], from, way, query.CommittedRayT(), steps, at)) query.CommitProceduralPrimitiveHit(at);
        if (steps >= MostSteps) query.Abort();
    }
    t = query.CommittedRayT();
    return query.CommittedStatus() == COMMITTED_PROCEDURAL_PRIMITIVE_HIT;
}

float3 texel(int2 at)
{
    return prints.Load(int3(at & (printSide - 1), 0)).rgb - .5;
}

float3 printAt(float2 uv)
{
    float2 p = uv * printSide - .5, cell = floor(p), f = p - cell;
    int2 at = int2(cell);
    return lerp(lerp(texel(at), texel(at + int2(1, 0)), f.x),
        lerp(texel(at + int2(0, 1)), texel(at + 1), f.x), f.y);
}

Point pointAt(float3 p)
{
    uint id, unused;
    nearest(p, id);
    Solid s = solids[id];
    Place place = places[s.place];
    const float h = .012;
    float3 n = unit(float3(
        nearest(p + float3(h, 0, 0), unused) - nearest(p - float3(h, 0, 0), unused),
        nearest(p + float3(0, h, 0), unused) - nearest(p - float3(0, h, 0), unused),
        nearest(p + float3(0, 0, h), unused) - nearest(p - float3(0, 0, h), unused)));
    float3 face = n, local = own(place, p);
    float3 paint = partPaint(parts[place.part], local) * place.tint;
    n = float3(dot(n, place.x), dot(n, place.y), dot(n, place.z));
    float3 at = (local * place.scale + float3(.37, .71, .53) * (uint(s.place) % 997u)) * .31;
    float3 w = n * n;
    w *= w;
    w *= 1 / max(.001, w.x + w.y + w.z);
    float3 x = printAt(at.zy), y = printAt(at.xz), z = printAt(at.xy);
    float3 slope = float3(0, x.y, x.x) * w.x + float3(y.x, 0, y.y) * w.y + float3(z.x, z.y, 0) * w.z;
    n = unit(n - (slope - n * dot(slope, n)) * .78);
    Point result = {p, place.x * n.x + place.y * n.y + place.z * n.z,
        paint * (1 + dot(w, float3(x.z, y.z, z.z)) * .52), face, s.glass};
    return result;
}

float3 scatter(float3 n, inout uint seed)
{
    float u = roll(seed), a = 6.2831853 * roll(seed), s = sqrt(u);
    float3 t = unit(cross(n, abs(n.y) < .9 ? float3(0, 1, 0) : float3(1, 0, 0))), b = cross(n, t);
    return unit(t * (s * cos(a)) + b * (s * sin(a)) + n * sqrt(1 - u));
}

float glint(float3 n, float3 v, float3 l)
{
    const float rough = .57 * .57;
    float3 h = unit(v + l);
    float nl = saturate(dot(n, l)), nv = saturate(dot(n, v)), nh = saturate(dot(n, h));
    float d = nh * nh * (rough * rough - 1) + 1;
    float seen = .5 / max(.001, lerp(2 * nl * nv, nl + nv, rough));
    float edge = 1 - saturate(dot(v, h));
    edge = .035 + .965 * edge * edge * edge * edge * edge;
    return nl * rough * rough * edge * seen / max(1e-5, 3.14159 * d * d);
}

float2 rectangleSample(inout uint seed)
{
    float vAt = roll(seed), uAt = roll(seed);
    return float2(uAt, vAt);
}

float towards(Light light, float outwards)
{
    return light.beam == 1 ? outwards : pow(outwards, light.beam);
}

// The most that any place on a light that is held together sends this way, and never nothing. Only for choices.
float mostTowards(Light light, float3 p)
{
    float3 to = p - light.at;
    to -= light.u * clamp(dot(to, light.u) / dot(light.u, light.u), -1, 1) + light.v * clamp(dot(to, light.v) / dot(light.v, light.v), -1, 1);
    return pow(saturate(dot(light.facing, to) / max(length(to), 1e-6)), light.beam) + .01;
}

#include "YardAir.hlsl"
#include "YardClay.hlsl"

float3 lightAt(Light light, Point p, float3 v, float weight, bool shiny, float2 uv, out float3 shine)
{
    float du = 2 * uv.x - 1, dv = 2 * uv.y - 1;
    float3 target = light.at + light.u * du + light.v * dv;
    float3 to = target - p.at;
    float way = length(to);
    float3 l = to * (1 / way);
    float outwards = -dot(light.facing, l), side = dot(p.normal, l), t;
    shine = 0;
    if (outwards <= 0 || side <= 0) return 0;
    // Aim the offset shadow ray at the actual sample, not past it along the original direction.
    float3 start = p.at + p.normal * .03;
    float3 shadow = target - start;
    float distance = length(shadow);
    if (distance > .004 && hit(start, shadow / distance, distance - .004, t, true)) return 0;
    float3 energy = light.color * (weight * towards(light, outwards) * light.area / (way * way));
    if (airDensity() > 0) energy *= clearAir(p.at, l, way);
    float3 clay = p.paint * energy * (side / 3.14159);
    if (shiny) shine = energy * glint(p.normal, v, l);
    return shiny ? clay + shine : clay;
}

float gives(Light light, Point p)
{
    float3 to = light.at - p.at;
    float way = length(to), inverse = 1 / max(way, 1e-6), close = .5 * min(1, light.rootArea * inverse);
    float3 l = to * inverse;
    if (light.beam != 1) return light.flux / (way * way + light.area) * mostTowards(light, p.at) * (saturate(dot(p.normal, l)) + close);
    return light.flux / (way * way + light.area) * (saturate(-dot(light.facing, l)) + close) *
        (saturate(dot(p.normal, l)) + close);
}

// The shine of all lamps is in the result, and once more by itself. own is the part of the key, then that of the light from above.
float3 direct(Point p, float3 v, bool primary, bool shiny, inout uint seed, out float3 own[2], out float3 ownShine[2], out float3 shine,
    float pickAt = -1, float4 area = 0, float2 overArea = 0)
{
    // Their first-hit shares are needed separately. After a bounce they can compete with the other lamps.
    uint first = primary ? keys + overheads : 0;
    bool random = pickAt < 0;
    shine = 0;
    [unroll] for (uint k = 0; k < 2; ++k)
    {
        own[k] = ownShine[k] = 0;
        if (!primary || (k == 0 ? keys : overheads) == 0) continue;
        float2 uv = k == 0 ? area.xy : overArea;
        if (random) uv = rectangleSample(seed);
        own[k] = lightAt(lights[k == 0 ? 0 : keys], p, v, 1, shiny, uv, ownShine[k]);
    }
    float3 key = own[0] + own[1];
    float sum = 0;
    for (uint i = first; i < lamps; ++i) sum += gives(lights[i], p);
    if (sum <= 0) return key;
    if (random) pickAt = roll(seed);
    float pick = pickAt * sum;
    uint chosen = first;
    float give = 0;
    for (uint j = first; j < lamps; ++j)
    {
        give = gives(lights[j], p);
        chosen = j;
        if (pick <= give || j + 1 == lamps) break;
        pick -= give;
    }
    if (give <= 0) return key;
    float2 uv = area.zw;
    if (random) uv = rectangleSample(seed);
    return key + lightAt(lights[chosen], p, v, sum / give, shiny, uv, shine);
}

struct PathState
{
    Point p;
    float3 view, throughput, light, key[2], emission;
    uint depth, air, clay;
    ClayWalks walks;
};

PathState startPath(Point p, float3 view)
{
    PathState state = (PathState)0;
    state.p = p;
    state.view = view;
    state.throughput = 1;
    state.emission = p.glass < 0 ? 0 : glasses[p.glass].color;
    return state;
}

// Goes on with the walks in the clay, one right after the other, and perhaps in the next dispatch. True once all are done;
// then the path leaves where one of them did.
bool doneInClay(inout PathState state, inout uint seed)
{
    ClayWalks walks = state.walks;
    uint most = state.depth == 0 ? FirstWalks : 1;
    float3 turns = clayTurns(state.p.paint), density = clayDensity(turns);
    [loop] for (uint i = 0; i < ClayTurns && walks.count < most; ++i)
    {
        walkInClay(walks.now, density, turns, seed);
        if (walks.now.where == InClay && !walks.now.lost) continue;
        if (!walks.now.lost)
        {
            // Brighter ones have a better chance to be the one that goes on.
            float chance = dot(walks.now.throughput, 1);
            walks.sum += walks.now.throughput;
            walks.chances += chance;
            if (roll(seed) * walks.chances <= chance)
            {
                walks.at = walks.now.at;
                walks.throughput = walks.now.throughput / max(1e-20, chance);
            }
        }
        ++walks.count;
        walks.now = beginWalk(state.p, seed);
    }
    state.walks = walks;
    if (walks.count < most) return false;
    state.walks.sum /= most;
    state.walks.throughput *= walks.chances / most;
    // The walks have already coloured the light.
    if (walks.chances > 0) state.p = pointAt(walks.at);
    state.p.paint = 1;
    state.clay = LeavesClay;
    return true;
}

bool bounce(inout PathState state, inout uint seed, float pickAt, float4 area, float2 overArea)
{
    bool primary = state.depth == 0;
    if (state.clay == InClay)
    {
        bool done = doneInClay(state, seed);
        if (!done) return true;
        if (state.walks.chances <= 0) return false;
    }
    Point p = state.p;
    float3 way, start = p.at;
    // Strong emitters already enter through sampled rectangles, and small ones through sampled directions where they can.
    if (!state.air)
    {
        bool leaves = state.clay == LeavesClay;
        if (!primary && !leaves && p.glass >= 0)
        {
            Glass glass = glasses[p.glass];
            if (!glass.strong && (!glowRays || glows[p.glass].flux <= 0)) state.light += state.throughput * glass.color;
        }
        p.paint = saturate(p.paint);
        float3 lamp[2], lampShine[2], shine;
        Point inside = p;
        bool enters = false;
        if (!leaves && clayPath.x > 0 && p.glass < 0) enters = enterClay(inside);
        state.clay = enters ? InClay : OnClay;
        if (enters)
        {
            state.walks = (ClayWalks)0;
            state.walks.now = beginWalk(inside, seed);
            state.p = inside;
            if (primary)
            {
                // Only the shine comes from the very surface. The light that white clay would give back here is what the
                // light where the walks end is compared with.
                p.paint = 1;
                float3 here = direct(p, state.view, true, true, seed, lamp, lampShine, shine, pickAt, area, overArea);
                state.walks.here = here - lampShine[0] - lampShine[1] - shine;
                state.light += lampShine[0] + lampShine[1] + shine;
                [unroll] for (uint k = 0; k < 2; ++k)
                {
                    state.walks.keyHere[k] = lamp[k] - lampShine[k];
                    state.key[k] += lampShine[k];
                }
            }
            return true;
        }
        float3 light = direct(p, state.view, primary, primary && !leaves, seed, lamp, lampShine, shine, primary ? pickAt : -1, area, overArea);
        if (leaves)
        {
            // All walks together say how much comes back. Only the difference between both places is left to one of them.
            state.light += state.throughput * state.walks.sum * state.walks.here;
            [unroll] for (uint i = 0; i < 2; ++i)
            {
                state.key[i] += state.throughput * state.walks.sum * state.walks.keyHere[i];
                lamp[i] -= state.walks.keyHere[i];
            }
            state.throughput *= state.walks.throughput;
            light -= state.walks.here;
        }
        state.light += state.throughput * light;
        if (primary)
        {
            state.key[0] += state.throughput * lamp[0];
            state.key[1] += state.throughput * lamp[1];
        }
        if (glowRays) state.light += state.throughput * glowOn(p, seed);
        // The cosine-weighted direction cancels the Lambert cosine and PDF.
        state.throughput *= p.paint;
    }
    if (state.depth >= 2)
    {
        float survive = clamp(max(state.throughput.x, max(state.throughput.y, state.throughput.z)), .05, .95);
        if (roll(seed) >= survive) return false;
        state.throughput /= survive;
    }
    if (state.air) way = turnInAir(-state.view, seed);
    else
    {
        way = scatter(p.normal, seed);
        start = p.at + p.normal * .03;
    }
    float t;
    bool found = hit(start, way, asfloat(0x7f800000u), t);
    ++state.depth;
    state.view = -way;
    Span span = spanOf(start, way, 0, found ? t : 1e9);
    Flight flight = (Flight)0;
    if (inAir(span)) flight = throughAir(span, seed);
    state.light += state.throughput * flight.light;
    if (flight.ends)
    {
        state.throughput *= airScattering / airDensity();
        state.p.at = start + way * flight.t;
        state.air = 1;
        return true;
    }
    if (!found) return false;
    state.p = pointAt(start + way * t);
    state.air = 0;
    return true;
}
