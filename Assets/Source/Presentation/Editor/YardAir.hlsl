// The air of the hall: thin, even dust in a box along the axes of the yard, which ends without a surface at its faces.
// Everything here counts light once: lamps are only ever sampled, and a path that meets one by chance adds nothing.
float3 airLow, airHigh;
// There is no dust within the shell around the ship. From there it gets denser straight outwards, and upwards from the lower
// face, without an edge that would show the shape of either.
float2 airShell; // radius of the shell, and where the dust is full; 0: no shell
float airFade;   // height above the lower face where the dust is full; 0: it ends there at once
float2 airTurn; // cosine and sine of the yard's turn against the view
float airScattering, airAbsorption, airForward;
uint glowRays, glowCount;

// A lamp that has no rectangle: a ball around its shining shape. Without flux it is only met by chance.
struct Glow { float3 at; float reach, area, flux; };
StructuredBuffer<Glow> glows;

// A piece of a ray that lies in the air. mass is the chance to scatter in it, or 1 where a flight may also end behind it.
// shell: where the ray enters the fading dust, then the shell, and leaves both again. deck: where it crosses the height of
// full dust. The distance to the ship squared is (t + 2 ball.x) t + ball.y, the height above the lower face rise.x t + rise.y.
struct Span { float3 from, way; float near, far, mass; float4 shell; float deck; float2 ball, rise; };

Span spanOf(float3 from, float3 way, float near, float far)
{
    Span span = (Span)0;
    span.from = from;
    span.way = way;
    span.near = near;
    span.far = far;
    span.mass = 1;
    return span;
}

float airDensity() { return airScattering + airAbsorption; }

float3 intoYard(float3 v)
{
    return float3(airTurn.x * v.x - airTurn.y * v.z, v.y, airTurn.y * v.x + airTurn.x * v.z);
}

// The share of the full dust at t.
float dust(Span span, float t)
{
    float share = 1;
    if (airShell.x > 0)
    {
        float2 square = airShell * airShell;
        float out_ = saturate(((t + 2 * span.ball.x) * t + span.ball.y - square.x) / (square.y - square.x));
        share = out_ * out_ * (3 - 2 * out_);
    }
    if (airFade > 0)
    {
        float up_ = saturate((span.rise.x * t + span.rise.y) / airFade);
        share *= up_ * up_ * (3 - 2 * up_);
    }
    return share;
}

// The sum of dust over a piece without a bend. There it is a polynomial of degree 9 at most, for which five places are exact
// (Gauss and Legendre).
float dustBetween(Span span, float from, float to)
{
    float middle = (from + to) / 2, reach = (to - from) / 2;
    return reach * (.56888889 * dust(span, middle) +
        .47862867 * (dust(span, middle - .53846931 * reach) + dust(span, middle + .53846931 * reach)) +
        .23692689 * (dust(span, middle - .90617985 * reach) + dust(span, middle + .90617985 * reach)));
}

// The pieces of a span between the places where its dust bends. Four around the shell, each in two at the height of full dust.
float2 pieceOf(Span span, uint i)
{
    uint at = i / 2;
    float from = at == 0 ? span.near : at == 1 ? span.shell.x : at == 2 ? span.shell.z : span.shell.w;
    float to = at == 0 ? span.shell.x : at == 1 ? span.shell.y : at == 2 ? span.shell.w : span.far;
    float deck = clamp(span.deck, from, to);
    return i % 2 == 0 ? float2(from, deck) : float2(deck, to);
}

// The way to t as if all dust on it were full.
float airWay(Span span, float t)
{
    if (airShell.x <= 0 && airFade <= 0) return t - span.near;
    float way = 0;
    [loop] for (uint i = 0; i < 8; ++i)
    {
        float2 piece = pieceOf(span, i);
        piece.y = min(piece.y, t);
        if (piece.y > piece.x) way += dustBetween(span, piece.x, piece.y);
    }
    return way;
}

// Where that way is this long.
float afterWay(Span span, float way)
{
    if (airShell.x <= 0 && airFade <= 0) return span.near + way;
    float2 piece = span.far;
    bool found = false;
    [loop] for (uint i = 0; i < 8; ++i)
    {
        float2 next = pieceOf(span, i);
        if (found || next.y <= next.x) continue;
        float all = dustBetween(span, next.x, next.y);
        piece = next;
        found = way <= all;
        if (!found) way -= all;
    }
    if (!found) return span.far;
    float low = piece.x, high = piece.y, t = (low + high) / 2;
    [loop] for (uint k = 0; k < 12; ++k)
    {
        float over = dustBetween(span, piece.x, t) - way;
        if (over > 0) high = t;
        else low = t;
        // Newton, or the middle where that would leave the piece. Once it is exact it stays on the bound it has just set.
        float next = t - over / max(1e-6, dust(span, t));
        t = next >= low && next <= high ? next : (low + high) / 2;
    }
    return t;
}

bool inAir(inout Span span)
{
    if (airDensity() <= 0) return false;
    float3 from = intoYard(span.from), way = intoYard(span.way);
    way = float3(abs(way.x) < 1e-7 ? 1e-7 : way.x, abs(way.y) < 1e-7 ? 1e-7 : way.y, abs(way.z) < 1e-7 ? 1e-7 : way.z);
    float3 a = (airLow - from) / way, b = (airHigh - from) / way, first = min(a, b), last = max(a, b);
    span.near = max(span.near, max(first.x, max(first.y, first.z)));
    span.far = min(span.far, min(last.x, min(last.y, last.z)));
    if (span.far <= span.near) return false;
    span.shell = span.deck = span.far;
    if (airShell.x > 0)
    {
        span.ball = float2(dot(span.from, span.way), dot(span.from, span.from));
        float2 halves = sqrt(max(0, airShell * airShell - span.ball.y + span.ball.x * span.ball.x));
        span.shell = clamp(float4(-halves.y, -halves.x, halves.x, halves.y) - span.ball.x, span.near, span.far);
    }
    if (airFade > 0)
    {
        span.rise = float2(way.y, from.y - airLow.y);
        span.deck = clamp((airFade - span.rise.y) / way.y, span.near, span.far);
    }
    return airWay(span, span.far) > 0;
}

// How much light is left after this way.
float clearAir(float3 from, float3 way, float far)
{
    Span span = spanOf(from, way, 0, far);
    return inAir(span) ? exp(-airDensity() * airWay(span, span.far)) : 1;
}

// Henyey-Greenstein, for the cosine between the ways the light goes before and after.
float phase(float turn)
{
    float g = airForward, d = max(1e-6, 1 + g * g - 2 * g * turn);
    return (1 - g * g) / (12.5663706 * d * sqrt(d));
}

float3 around(float3 axis, float turn, float a)
{
    float3 t = unit(cross(axis, abs(axis.y) < .9 ? float3(0, 1, 0) : float3(1, 0, 0))), b = cross(axis, t);
    float s = sqrt(max(0, 1 - turn * turn));
    return unit(t * (s * cos(a)) + b * (s * sin(a)) + axis * turn);
}

float3 turnInAir(float3 way, inout uint seed)
{
    float g = airForward, u = roll(seed), turn = 1 - 2 * u;
    if (abs(g) > .001)
    {
        float f = (1 - g * g) / (1 - g + 2 * g * u);
        turn = clamp((1 + g * g - f * f) / (2 * g), -1, 1);
    }
    return around(way, turn, 6.2831853 * roll(seed));
}

// The chance of the lamp in the whole span, and at one place in it. Only choices: neither may be zero where the lamp shines.
float spanGives(Span span, float3 at, float area, float flux, float3 facing)
{
    float t = clamp(dot(at - span.from, span.way), span.near, span.far);
    float3 to = span.from + span.way * t - at;
    float way = length(to);
    return flux / sqrt(way * way + area) * (saturate(dot(facing, to) / max(way, 1e-6)) + .1);
}

float lampSpanGives(Span span, Light light)
{
    if (light.beam == 1) return spanGives(span, light.at, light.area, light.flux, light.facing);
    float t = clamp(dot(light.at - span.from, span.way), span.near, span.far);
    float3 p = span.from + span.way * t, to = p - light.at;
    float most = max(mostTowards(light, p), max(mostTowards(light, span.from + span.way * span.near), mostTowards(light, span.from + span.way * span.far)));
    return light.flux / sqrt(dot(to, to) + light.area) * most;
}

float airGives(Light light, float3 p)
{
    float3 to = p - light.at;
    float way = max(length(to), 1e-6);
    if (light.beam != 1) return light.flux / (way * way + light.area) * mostTowards(light, p);
    return light.flux / (way * way + light.area) * (saturate(dot(light.facing, to) / way) + .5 * min(1, light.rootArea / way));
}

float glowGives(Glow glow, float3 p)
{
    float3 to = glow.at - p;
    return glow.flux / (dot(to, to) + glow.area);
}

// Equiangular sampling: places on the ray evenly by the angle at which the lamp sees them.
struct Angles { float middle, off, low, high; };

Angles anglesOf(Span span, float3 at)
{
    Angles a;
    a.middle = dot(at - span.from, span.way);
    a.off = max(.01, length(at - span.from - span.way * a.middle));
    a.low = atan((span.near - a.middle) / a.off);
    a.high = atan((span.far - a.middle) / a.off);
    return a;
}

float angleDensity(Span span, Angles a, float t)
{
    // Too narrow for the numbers: evenly by length.
    if (a.high - a.low < .001) return 1 / (span.far - span.near);
    float d = t - a.middle;
    return a.off / ((a.high - a.low) * (a.off * a.off + d * d));
}

float byAngle(Span span, Angles a, float u)
{
    float t = a.high - a.low < .001 ? lerp(span.near, span.far, u) : a.middle + a.off * tan(lerp(a.low, a.high, u));
    return clamp(t, span.near, span.far);
}

float flightDensity(Span span, float t)
{
    return airDensity() * dust(span, t) * exp(-airDensity() * airWay(span, t)) / span.mass;
}

// The light of a rectangle that one place in the air sends along the ray, for each unit of its way.
float3 rectangleInAir(Light light, float3 p, float3 way, float2 uv)
{
    float3 target = light.at + light.u * (2 * uv.x - 1) + light.v * (2 * uv.y - 1), to = target - p;
    float distance = max(length(to), 1e-4), t;
    float3 l = to / distance;
    float outwards = -dot(light.facing, l);
    if (outwards <= 0 || (distance > .004 && hit(p, l, distance - .004, t, true))) return 0;
    return light.color * (airScattering * phase(dot(l, way)) * towards(light, outwards) * light.area / (distance * distance) *
        clearAir(p, l, distance));
}

// Looks for a shining shape within the ball around it. room is one over the density of the direction.
float3 towardsGlow(uint id, float3 from, inout uint seed, out float room, out float3 seen)
{
    Glow glow = glows[id];
    float3 to = glow.at - from;
    float far = length(to), ratio = glow.reach / max(far, 1e-6), t;
    // Without 1 - cos, which has no digits left for a far lamp.
    float rise = ratio >= 1 ? 2 : ratio * ratio / (1 + sqrt(max(0, 1 - ratio * ratio)));
    float3 l = around(far > 1e-6 ? to / far : float3(0, 1, 0), 1 - rise * roll(seed), 6.2831853 * roll(seed));
    room = 6.2831853 * rise;
    seen = 0;
    if (hit(from, l, far + glow.reach, t))
    {
        uint solid;
        nearest(from + l * t, solid);
        if (solids[solid].glass == int(id)) seen = glasses[id].color * clearAir(from, l, t);
    }
    return l;
}

float3 glowInAir(uint id, float3 p, float3 way, inout uint seed)
{
    float room;
    float3 seen, l = towardsGlow(id, p, seed, room, seen);
    return seen * (airScattering * phase(dot(l, way)) * room);
}

// The small lamps on a surface.
float3 glowOn(Point p, inout uint seed)
{
    float3 from = p.at + p.normal * .03;
    float sum = 0, give = 0, room;
    uint chosen = 0;
    [loop] for (uint i = 0; i < glowCount; ++i)
    {
        Glow glow = glows[i];
        if (glow.flux <= 0) continue;
        float3 to = glow.at - from;
        float far = max(length(to), 1e-6);
        // Zero only where the whole ball is behind the surface.
        float gives = glowGives(glow, from) * saturate(dot(p.normal, to) / far + glow.reach / far);
        sum += gives;
        // One pass: each takes over with its share of the sum so far.
        if (gives > 0 && roll(seed) * sum <= gives)
        {
            chosen = i;
            give = gives;
        }
    }
    if (give <= 0) return 0;
    float3 seen, l = towardsGlow(chosen, from, seed, room, seen);
    return p.paint * seen * (saturate(dot(p.normal, l)) / 3.14159265 * room * sum / give);
}

// Light that a place on the span gets from one rectangle and one small lamp. Both ways to choose the place may choose any
// place and lamp, so each result is divided by the density of both together: the balance heuristic.
float3 lampsInAir(Span span, bool byAngles, float often, float flight, inout uint seed)
{
    float3 result = 0;
    float left = airDensity(), sum = 0, give = 0;
    uint chosen = 0;
    [loop] for (uint kind = 0; kind < 2; ++kind)
    {
        uint count = kind == 0 ? lamps : (glowRays ? glowCount : 0);
        float3 p = span.from + span.way * flight;
        sum = give = 0;
        [loop] for (uint i = 0; i < count; ++i)
        {
            float gives;
            if (kind == 0)
            {
                Light light = lights[i];
                gives = byAngles ? lampSpanGives(span, light) : airGives(light, p);
            }
            else
            {
                Glow glow = glows[i];
                gives = byAngles ? spanGives(span, glow.at, glow.area, glow.flux, 0) : glowGives(glow, p);
            }
            sum += gives;
            if (gives > 0 && roll(seed) * sum <= gives)
            {
                chosen = i;
                give = gives;
            }
        }
        if (give <= 0) continue;
        float3 at = kind == 0 ? lights[chosen].at : glows[chosen].at;
        Angles angles = anglesOf(span, at);
        float t = byAngles ? byAngle(span, angles, roll(seed)) : flight;
        p = span.from + span.way * t;
        // The chance that the other way would have chosen this lamp.
        float otherSum = 0, otherGive = 0;
        [loop] for (uint j = 0; j < count; ++j)
        {
            float gives;
            if (kind == 0)
            {
                Light light = lights[j];
                gives = byAngles ? airGives(light, p) : lampSpanGives(span, light);
            }
            else
            {
                Glow glow = glows[j];
                gives = byAngles ? glowGives(glow, p) : spanGives(span, glow.at, glow.area, glow.flux, 0);
            }
            otherSum += gives;
            if (j == chosen) otherGive = gives;
        }
        float mine = give / sum, other = otherSum > 0 ? otherGive / otherSum : 0;
        float density = often * angleDensity(span, angles, t) * (byAngles ? mine : other) +
            flightDensity(span, t) * (byAngles ? other : mine);
        float3 light = kind == 0 ? rectangleInAir(lights[chosen], p, span.way, rectangleSample(seed))
            : glowInAir(chosen, p, span.way, seed);
        result += light * (dust(span, t) * exp(-left * airWay(span, t)) / density);
    }
    return result;
}

// The light of all lamps that is scattered once in the span, and where the path itself scatters if ends is 1.
struct Flight { float3 light; float t; uint ends; };

Flight throughAir(Span span, inout uint seed)
{
    Flight flight;
    float length = airWay(span, span.far);
    // A thin span seldom gets its own place near a lamp. The density above knows how often.
    float often = span.mass < 1 ? 1 : clamp(4 * airScattering * length, .05, 1);
    float3 byAngles = 0, byFlight = 0;
    if (roll(seed) <= often) byAngles = lampsInAir(span, true, often, 0, seed);
    float way = -log(max(1e-12, 1 - roll(seed) * span.mass)) / airDensity();
    if (span.mass < 1) way = min(way, length);
    flight.ends = way <= length ? 1 : 0;
    flight.t = span.far;
    if (flight.ends) flight.t = min(span.far, afterWay(span, way));
    if (flight.ends) byFlight = lampsInAir(span, false, often, flight.t, seed);
    flight.light = byAngles + byFlight;
    return flight;
}
