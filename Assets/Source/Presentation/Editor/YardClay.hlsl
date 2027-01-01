// Clay lets light in. It scatters below the surface and leaves somewhere near, red after the longest way. The walk goes
// through the real shapes, all pressed together as one, so thin parts and edges let light through.
float3 clayPath; // mean free path of red, green and blue in white clay; 0: light turns back right where it falls

// The skin is a few steps of a float at the walls of the hall, and far thinner than the shortest path, so that little light is lost
// in it. That path in turn is a quarter of a pixel.
static const float ClaySkin = .00003, ShortestClayPath = .002, ClayFaint = .02;
static const uint FirstWalks = 8; // for each path of the camera; later places need only one
static const uint ClayTurns = 16; // steps at a time; every other path waits for the longest of its group
static const uint OnClay = 0, InClay = 1, LeavesClay = 2;

// How much of the light goes on at each turn, for a deep flat piece to give back just this paint (Kulla and Conty 2017,
// even scattering). Paint stays the colour one sees.
float3 clayTurns(float3 paint)
{
    float3 s = 4.09712 + 4.20863 * paint - sqrt(9.59217 + 41.6808 * paint + 17.7126 * paint * paint);
    return saturate(1 - s * s);
}

// Pigment swallows light and turns none, so it comes on top of what white clay does: the darker the clay, the shorter the way in
// it. Otherwise light would go through the edges of dark clay almost without its colour.
float3 clayDensity(float3 turns) { return 1 / max(clayPath * turns, ShortestClayPath); }

// From the surface to just below it. False if there is no clay to speak of.
bool enterClay(inout Point p)
{
    uint solid;
    float3 at = p.at;
    float d = 0;
    for (uint i = 0; i < 4; ++i)
    {
        d = nearest(at, solid);
        if (d < 0) break;
        at -= p.face * (d + ClaySkin);
    }
    if (d >= 0) return false;
    p.at = at;
    return true;
}

struct ClayWalk { float3 at, way, throughput; uint where; uint lost; };

// All walks from one place: their light together, and one of them that goes on. here and keyHere: see bounce.
struct ClayWalks
{
    ClayWalk now;
    float3 sum, at, throughput, here, keyHere[2];
    float chances;
    uint count;
};

ClayWalk beginWalk(Point inside, inout uint seed)
{
    ClayWalk walk = {inside.at, scatter(-inside.face, seed), float3(1, 1, 1), InClay, 0};
    return walk;
}

// One step of the walk, never longer than the way to the nearest surface, so one look at the shapes is enough. A flight
// that is cut short there simply goes on, which changes nothing about it.
void walkInClay(inout ClayWalk walk, float3 density, float3 turns, inout uint seed)
{
    uint solid;
    float d = nearest(walk.at, solid);
    if (d >= 0)
    {
        walk.where = LeavesClay;
        return;
    }
    float room = max(-d, ClaySkin);
    // One colour chooses the way. Dividing by the chance that any of them would have chosen it keeps all three right.
    float3 share = walk.throughput / max(1e-20, dot(walk.throughput, 1));
    float pick = roll(seed);
    float chosen = pick < share.x ? density.x : pick < share.x + share.y ? density.y : density.z;
    float flight = -log(max(1e-12, 1 - roll(seed))) / chosen;
    if (flight >= room)
    {
        float3 left = exp(-density * room);
        walk.at += walk.way * room;
        walk.throughput *= left / dot(share, left);
        return;
    }
    float3 ends = density * exp(-density * flight);
    walk.at += walk.way * flight;
    walk.throughput *= turns * ends / dot(share, ends);
    walk.way = around(float3(0, 0, 1), 1 - 2 * roll(seed), 6.2831853 * roll(seed));
    float most = max(walk.throughput.x, max(walk.throughput.y, walk.throughput.z));
    // Late, or dark clay turns grainy: few walks would stand for all the others.
    if (most < ClayFaint)
    {
        if (roll(seed) * ClayFaint >= most) walk.lost = 1;
        walk.throughput *= ClayFaint / max(1e-20, most);
    }
}
