#pragma once
#include <algorithm>
#include <cmath>
#include <cstdint>

struct V { float x, y, z; };

inline V operator+(V a, V b) { return {a.x + b.x, a.y + b.y, a.z + b.z}; }
inline V operator-(V a, V b) { return {a.x - b.x, a.y - b.y, a.z - b.z}; }
inline V operator*(V a, V b) { return {a.x * b.x, a.y * b.y, a.z * b.z}; }
inline V operator*(V a, float s) { return {a.x * s, a.y * s, a.z * s}; }
inline float dot(V a, V b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
inline V cross(V a, V b) { return {a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x}; }
inline float len(V a) { return std::sqrt(dot(a, a)); }
inline V norm(V a) { return a * (1 / std::max(1e-9f, len(a))); }
inline V absolute(V a) { return {std::fabs(a.x), std::fabs(a.y), std::fabs(a.z)}; }
inline V least(V a, V b) { return {std::min(a.x, b.x), std::min(a.y, b.y), std::min(a.z, b.z)}; }
inline V most(V a, V b) { return {std::max(a.x, b.x), std::max(a.y, b.y), std::max(a.z, b.z)}; }
inline float& axis(V& v, int a) { return a == 0 ? v.x : a == 1 ? v.y : v.z; }
inline float sat(float x) { return std::min(1.f, std::max(0.f, x)); }
inline float mix(float a, float b, float t) { return a + (b - a) * t; }
inline V mix(V a, V b, float t) { return a + (b - a) * t; }
inline float smooth(float a, float b, float x) { const float t = sat((x - a) / (b - a)); return t * t * (3 - 2 * t); }
inline float bright(V a) { return .2126f * a.x + .7152f * a.y + .0722f * a.z; }

// Always the same numbers for the same seed, so a bake can be repeated.
struct Dice
{
    uint32_t state;

    float roll()
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return (state >> 8) * (1.f / 16777216);
    }
};
