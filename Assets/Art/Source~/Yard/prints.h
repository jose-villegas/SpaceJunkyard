#pragma once
#include "json.h"

// The fingerprints in the clay, as ClayLighting.hlsl presses them into everything that is made of it.
class Prints
{
public:
    explicit Prints(const std::string& path)
    {
        std::ifstream file(path, std::ios::binary);
        file.read((char*)&_side, sizeof _side);
        if (!file || _side <= 0 || _side > 8192) refuse("no fingerprints in " + path);
        _texels.resize((size_t)_side * _side * 3);
        file.read((char*)_texels.data(), _texels.size());
        if (!file) refuse("too few fingerprints in " + path);
    }

    // Bends the normal at a place of a thing, both along its own axes, and returns how much lighter its paint is there.
    float press(V at, V& n) const
    {
        const V p = at * Scale;
        V w = n * n;
        w = w * w;
        w = w * (1 / std::max(.001f, w.x + w.y + w.z));
        const V x = sample(p.z, p.y), y = sample(p.x, p.z), z = sample(p.x, p.y);
        const V slope = V{0, x.y, x.x} * w.x + V{y.x, 0, y.y} * w.y + V{z.x, z.y, 0} * w.z;
        n = norm(n - (slope - n * dot(slope, n)) * Grain);
        return 1 + dot(w, {x.z, y.z, z.z}) * Shade;
    }

private:
    // As in Workshop.mat, and how much the paint of a print differs.
    static constexpr float Scale = .31f, Grain = .78f, Shade = .52f;
    int _side = 0;
    std::vector<unsigned char> _texels;

    V texel(int u, int v) const
    {
        const unsigned char* t = &_texels[((size_t)(v & (_side - 1)) * _side + (u & (_side - 1))) * 3];
        return V{(float)t[0], (float)t[1], (float)t[2]} * (1 / 255.f) - V{.5f, .5f, .5f};
    }

    V sample(float u, float v) const
    {
        u = u * _side - .5f;
        v = v * _side - .5f;
        const float a = std::floor(u), b = std::floor(v);
        const int i = (int)a, j = (int)b;
        return mix(mix(texel(i, j), texel(i + 1, j), u - a), mix(texel(i, j + 1), texel(i + 1, j + 1), u - a), v - b);
    }
};
