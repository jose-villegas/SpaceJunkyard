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
};

struct Glass { float3 color; int strong; };
struct Cell { uint start, end; float gap; };
struct Point { float3 at, normal, paint; int glass; };
struct Pixel
{
    float4 light;
#ifdef YARD_UNITY
    float key, squaredLight;
#else
    float4 keyPaint, normalWay;
#endif
    uint seed;
    float lost, transport;
};

StructuredBuffer<Solid> solids : register(t0);
StructuredBuffer<Place> places : register(t1);
StructuredBuffer<Shape> shapes : register(t2);
StructuredBuffer<Stamp> stamps : register(t3);
StructuredBuffer<Part> parts : register(t4);
StructuredBuffer<Light> lights : register(t5);
StructuredBuffer<Glass> glasses : register(t6);
StructuredBuffer<Cell> cells : register(t7);
StructuredBuffer<uint> members : register(t8);
Texture2D<float4> prints : register(t9);
RWStructuredBuffer<Pixel> picture : register(u0);

#ifndef YARD_UNITY
cbuffer Scene : register(b0) {
#endif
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
#ifndef YARD_UNITY
};
cbuffer Dispatch : register(b1) {
#endif
    uint pixelStart, pixelCount, sampleStart, sampleCount;
#ifndef YARD_UNITY
    uint firstRow;
};
#else
    uint tileWide, tileHigh, pilotSamples, resumePaths;
    float sampleWeight, pilotShare;
#endif

#ifdef YARD_UNITY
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
#endif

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

float nearest(float3 p, out uint solid)
{
    solid = 0;
    float3 q = p - gridLow, middle = dimensions * .5, outside = abs(q - middle) - middle;
    float far = max(outside.x, max(outside.y, outside.z));
    if (far > -.01) return far + 1;
    int3 index = int3(q);
    Cell cell = cells[(index.z * dimensions.y + index.y) * dimensions.x + index.x];
    float best = cell.gap;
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

bool hit(float3 from, float3 way, float far, out float t)
{
    // Nothing outside the padded grid can cast a shadow or return a bounce.
    float3 direction = float3(way.x < 0 ? -1 : 1, way.y < 0 ? -1 : 1, way.z < 0 ? -1 : 1);
    float3 face = dimensions * saturate(direction);
    float3 end = (gridLow + face - from) * direction / max(abs(way), 1e-8);
    far = min(far, min(end.x, min(end.y, end.z)));
    t = 0;
    bool found = false;
    for (int i = 0; i < 500 && t < far; ++i)
    {
        uint solid;
        float d = nearest(from + way * t, solid);
        if (d < .0025)
        {
            found = true;
            break;
        }
        t += d * .92;
    }
    return found;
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
    float3 local = own(place, p);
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
        paint * (1 + dot(w, float3(x.z, y.z, z.z)) * .52), s.glass};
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

float3 lightAt(Light light, Point p, float3 v, float weight, bool shiny, float2 uv)
{
    float du = 2 * uv.x - 1, dv = 2 * uv.y - 1;
    float3 target = light.at + light.u * du + light.v * dv;
    float3 to = target - p.at;
    float way = length(to);
    float3 l = to * (1 / way);
    float outwards = -dot(light.facing, l), side = dot(p.normal, l), t;
    if (outwards <= 0 || side <= 0) return 0;
    // Aim the offset shadow ray at the actual sample, not past it along the original direction.
    float3 start = p.at + p.normal * .03;
    float3 shadow = target - start;
    float distance = length(shadow);
    if (distance > .004 && hit(start, shadow / distance, distance - .004, t)) return 0;
    float3 energy = light.color * (weight * outwards * light.area / (way * way));
    float3 clay = p.paint * energy * (side / 3.14159);
    return shiny ? clay + energy * glint(p.normal, v, l) : clay;
}

float2 rectangleSample(inout uint seed)
{
    float vAt = roll(seed), uAt = roll(seed);
    return float2(uAt, vAt);
}

float gives(Light light, Point p)
{
    float3 to = light.at - p.at;
    float way = length(to), inverse = 1 / max(way, 1e-6), close = .5 * min(1, light.rootArea * inverse);
    float3 l = to * inverse;
    return light.flux / (way * way + light.area) * (saturate(-dot(light.facing, l)) + close) *
        (saturate(dot(p.normal, l)) + close);
}

float3 direct(Point p, float3 v, bool shiny, inout uint seed, out float3 key, float pickAt = -1, float4 area = 0)
{
    // The key's first-hit share is needed separately. After a bounce it can compete with the other lamps.
    uint first = shiny ? keys : 0;
    bool random = pickAt < 0;
    key = 0;
    if (first)
    {
        float2 uv = area.xy;
        if (random) uv = rectangleSample(seed);
        key = lightAt(lights[0], p, v, 1, shiny, uv);
    }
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
    return key + lightAt(lights[chosen], p, v, sum / give, shiny, uv);
}

struct PathState
{
    Point p;
    float3 view, throughput, light, key, emission;
    uint depth;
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

bool bounce(inout PathState state, inout uint seed, float pickAt, float4 area)
{
    Point p = state.p;
    // Strong emitters already enter through sampled rectangles. Weak emitters have no rectangle.
    bool primary = state.depth == 0;
    if (!primary && p.glass >= 0)
    {
        Glass glass = glasses[p.glass];
        if (!glass.strong) state.light += state.throughput * glass.color;
    }
    p.paint = saturate(p.paint);
    float3 lamp;
    state.light += state.throughput * direct(p, state.view, primary, seed, lamp, primary ? pickAt : -1, area);
    if (primary) state.key = lamp;
    // The cosine-weighted direction cancels the Lambert cosine and PDF.
    state.throughput *= p.paint;
    if (state.depth >= 2)
    {
        float survive = clamp(max(state.throughput.x, max(state.throughput.y, state.throughput.z)), .05, .95);
        if (roll(seed) >= survive) return false;
        state.throughput /= survive;
    }
    float3 way = scatter(p.normal, seed), start = p.at + p.normal * .03;
    float t;
    if (!hit(start, way, asfloat(0x7f800000u), t)) return false;
    state.p = pointAt(start + way * t);
    state.view = -way;
    ++state.depth;
    return true;
}

#ifndef YARD_UNITY
float3 path(Point p, float3 view, inout uint seed, out float3 key, float pickAt = -1, float4 area = 0)
{
    PathState state = startPath(p, view);
    while (bounce(state, seed, pickAt, area)) {}
    key = state.key;
    return state.light;
}

void march(uint3 lane)
{
    if (lane.x >= pixelCount) return;
    uint index = pixelStart + lane.x;
    uint2 xy = uint2(index % width, firstRow + index / width);
    uint fromSample = sampleStart;
    float weight = 1.0 / samples;
    Pixel pixel;
    if (sampleStart == 0)
    {
        pixel.light = 0;
        pixel.keyPaint = pixel.normalWay = 0;
        pixel.lost = pixel.transport = 0;
        pixel.seed = (xy.y * 73856093u ^ xy.x * 19349663u ^ 0x9e3779b9u) | 1;
        roll(pixel.seed);
        roll(pixel.seed);
        roll(pixel.seed);
        roll(pixel.seed);
    }
    else pixel = picture[index];

    float x = camera.x + (xy.x + .5 - width * .5) * camera.z;
    float y = camera.y - (xy.y + .5 - height * .5) * camera.w;
    uint lensSeed = (xy.x * 1597334677u ^ xy.y * 3812015801u ^ 0x85ebca6bu) | 1;
    roll(lensSeed);
    roll(lensSeed);
    float2 rotation = float2(roll(lensSeed), roll(lensSeed));
    uint lampSeed = (lensSeed ^ 0x94d049bbu) | 1;
    float pickRotation = roll(lampSeed);
    float4 areaRotation = float4(roll(lampSeed), roll(lampSeed), roll(lampSeed), roll(lampSeed));
    for (uint sample = 0; sample < sampleCount; ++sample)
    {
        uint sequence = fromSample + sample;
        // A per-pixel rotated low-discrepancy sequence estimates one pixel box without widening it.
        float2 offset = frac(rotation + sequence * float2(.754877666, .569840296)) - .5;
        float across = x + offset.x * camera.z;
        float along = y + offset.y * camera.w;
        float3 from = float3(across, middleHeight, 0) + up * along - forward * (farDistance / 2);
        float way;
        if (!hit(from, forward, farDistance, way)) continue;
        Point p = pointAt(from + forward * way);
        float3 key;
        // Stratify the primary lamp pick and both rectangles' samples without changing their PDFs.
        float pick = frac(pickRotation + (reversebits(sequence) >> 8) * (1.0 / 16777216.0));
        float4 area = frac(areaRotation + sequence * float4(.85667488, .73389186, .62870672, .53859726));
        float3 light = path(p, -forward, pixel.seed, key, pick, area);
        float3 emission = p.glass < 0 ? 0 : glasses[p.glass].color;
        float luminance = dot(Luminance, light);
        // Preserve the key's share and the hue while suppressing rare, single-sample highlights.
        float calm = min(1, BrightDot / max(.001, luminance));
        pixel.lost += max(0, luminance - BrightDot) * weight;
        pixel.transport += luminance * weight;
        float3 rgb = light * calm + emission;
        pixel.light += float4(rgb, 1) * weight;
        float3 paint = p.glass < 0 ? p.paint : 0;
        pixel.keyPaint += float4(dot(Luminance, key) * calm, paint) * weight;
        pixel.normalWay += float4(p.normal, way) * weight;
    }
    picture[index] = pixel;
}

// The standalone workbench compiles this entry point from the same include.
[numthreads(64, 1, 1)]
void main(uint3 lane : SV_DispatchThreadID) { march(lane); }
#endif
