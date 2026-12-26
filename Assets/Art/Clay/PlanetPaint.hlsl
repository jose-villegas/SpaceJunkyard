#ifndef SPACE_JUNKYARD_PLANET_PAINT
#define SPACE_JUNKYARD_PLANET_PAINT

// What is switched off, so that nothing set means all on: x the map in every pixel, y the water, z the air. Values between
// fade water and air. The game sets it in PlanetEffects. Every question about it is a UNITY_BRANCH: without that a compiler
// may work out both answers, and what is switched off costs as much as before.
float4 _PlanetOff;

TEXTURECUBE(_Map);
SAMPLER(sampler_Map);

// 1 inside, 0 outside, over an edge this wide to each side.
half Inside(float way, float edge)
{
    return saturate(0.5 + way / (2 * edge));
}

// Colour and finish of the ground from the packed map, see BakedPlanet. Sea is how much of the point is open water.
half4 PlanetPaint(float4 packed, float edge, out half sea)
{
    float3 way = packed.rgb * 2 - 1;
    way /= 1 - min(abs(way), 0.98);
    float mountain = packed.a * 2;
    float deep = -way.x;

    half3 ground = lerp(_Sand.rgb, _Land.rgb, Inside(way.x - 0.42, edge));
    // Woods and dry land begin a little inside, see PlanetBake.Edge.
    ground = lerp(ground, _Dry.rgb, Inside(-way.y - 0.15, edge));
    ground = lerp(ground, _Wood.rgb, Inside(way.y - 0.15, edge));
    ground = lerp(ground, _Rock.rgb, Inside(mountain - 0.1, max(0.04, edge)));
    ground = lerp(ground, _Snow.rgb, Inside(mountain - 0.5, max(0.03, edge)));

    half3 water = lerp(_Shallow.rgb, _Sea.rgb, Inside(deep - 0.8, edge));
    half glaze = 1 - _PlanetOff.y;
    UNITY_BRANCH
    if (glaze > 0)
    {
        // A shelf, then the deep, and a pale line where the glaze runs thin over the coast. Cold water is paler.
        half3 glazed = lerp(_Shallow.rgb * 1.15, _Sea.rgb, smoothstep(0.5, 1.3, deep));
        glazed = lerp(glazed, _Sea.rgb * 0.6, smoothstep(1.6, 3.4, deep));
        glazed = lerp(glazed, _Ice.rgb, 0.42 * smoothstep(-1.3, -0.1, way.z));
        glazed = lerp(glazed, half3(0.8, 0.86, 0.8), 0.75 * Inside(0.085 - deep, edge));
        water = lerp(water, glazed, glaze);
    }

    half ice = Inside(way.z, edge);
    half dry = max(Inside(way.x, edge), ice);
    sea = (1 - dry) * glaze;
    half3 color = lerp(lerp(water, ground, Inside(way.x, edge)), _Ice.rgb, ice);
    return half4(color, lerp(0.64, 0.3, sea));
}

// The edge of the air: blue where the sun reaches it, warm where day begins. Outward is from the middle of the planet, in
// its radii, and toward is where the eye is.
half3 PlanetAir(float3 outward, float3 toward, float3 sun)
{
    // How far out the line of sight passes the middle.
    float past = length(outward - toward * dot(outward, toward));
    float within = saturate((past - 0.8) / 0.2);
    // Mountains that rise above the air stand clear of it.
    float rim = past < 1 ? within * within * within : exp((1 - past) / (_Air.w * 0.33));
    float day = dot(normalize(outward), sun);
    float dawn = exp(-day * day * 82.6);
    float glow = (day - 0.03) * 16.7;
    return _Air.rgb * (0.75 * saturate((day + 0.12) * 2.5) * rim) + _DayLine.rgb * (0.55 * dawn * rim + 0.022 * exp(-glow * glow));
}
#endif
