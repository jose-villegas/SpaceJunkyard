#pragma once
#include "part.h"

// A part that lies in the yard, in the space of the picture: x to the right, y up, z away from the viewer.
struct Place
{
    V at, x, y, z, tint;
    float scale;
    const Part* part;

    V turn(V v) const { return x * v.x + y * v.y + z * v.z; }

    V own(V p) const
    {
        const V q = p - at;
        return V{dot(q, x), dot(q, y), dot(q, z)} * (1 / scale);
    }
};

// One shape of such a part, or all of it where shape is below zero.
struct Solid
{
    V at, x, y, z, inner, reach;
    float round, disc, ring;
    int place, shape, glass;
};

// A shining rectangle. u and v are half its sides, and their cross product looks the way the light goes.
struct Light { V at, u, v, color; };

// What a lamp looks like, and whether it is among the lights.
struct Glass { V color; bool strong; };

struct Yard
{
    std::vector<Place> places;
    std::vector<Solid> solids;
    std::vector<Glass> glass;
    // The one that throws the ship's shadow comes first.
    std::vector<Light> lights;
    bool hasKey = false;

    Yard(const std::string& path, PartFiles& parts)
    {
        const Json file = JsonFile::read(path);
        file.only("the yard", {"Version", "Id", "Turn", "Picture", "Zone", "Tints", "Lights", "Parts", "Lamps"});
        if (file.num("Version") != 1) refuse("another version of a yard");
        const float turn = ((float)file.num("Turn") + ViewYaw) * .0174532925f;
        _x = {std::cos(turn), 0, std::sin(turn)};
        _z = {-std::sin(turn), 0, std::cos(turn)};
        const auto tints = colors(file, "Tints");
        auto lamps = readLamps(file, colors(file, "Lights"));
        for (auto& entry : file.items("Parts")) lay(entry, parts, tints, lamps);
        for (auto& lamp : lamps) if (!lamp.second.used) refuse("a lamp is on " + lamp.first + ", but no part has that Name");
    }

private:
    struct Lamp { V color; float strength; bool key, used; };

    // Weaker lamps only glow. They light their surroundings where a bounce meets them.
    static constexpr float Weakest = 5;
    // Brighter glass would only be white.
    static constexpr float BrightestGlass = 2.2f;
    // As YardDock.Yaw. The Turn of a yard is measured from the axes of the game's dock.
    static constexpr float ViewYaw = 31.8f;
    static constexpr float Pi = 3.14159265f;

    V _x, _z;

    V out(V p) const { return _x * p.x + V{0, p.y, 0} + _z * p.z; }

    static std::map<std::string, V> colors(const Json& file, const char* list)
    {
        std::map<std::string, V> found;
        for (auto& entry : file.items(list)) found[entry.word("Name")] = entry.vec("Color");
        return found;
    }

    static V color(const std::map<std::string, V>& colors, const std::string& name)
    {
        auto found = colors.find(name);
        if (found == colors.end()) refuse("the yard has no colour " + name);
        return found->second;
    }

    std::map<std::string, Lamp> readLamps(const Json& file, const std::map<std::string, V>& hues)
    {
        std::map<std::string, Lamp> lamps;
        for (auto& entry : file.items("Lamps"))
        {
            entry.only("a lamp", {"On", "Light", "Strength", "Key"});
            const Lamp lamp{color(hues, entry.word("Light")), (float)entry.num("Strength"), entry.num("Key") != 0, false};
            if (lamp.strength <= 0) refuse("the lamp on " + entry.word("On") + " has no Strength");
            if (lamp.key && hasKey) refuse("two lamps say Key");
            hasKey |= lamp.key;
            if (!lamps.emplace(entry.word("On"), lamp).second) refuse("two lamps are on " + entry.word("On"));
        }
        return lamps;
    }

    void lay(const Json& entry, PartFiles& parts, const std::map<std::string, V>& tints, std::map<std::string, Lamp>& lamps)
    {
        const std::string id = entry.word("Id"), tint = entry.word("Tint");
        entry.only(id, {"Id", "Name", "Position", "Rotation", "Repeat", "Step", "Rows", "RowStep", "Scale", "Tint", "OffAxis", "Support"});
        auto lamp = lamps.find(entry.word("Name"));
        if (lamp != lamps.end())
        {
            if (lamp->second.used) refuse("two parts are called " + lamp->first);
            lamp->second.used = true;
        }
        Place place = turned(entry, id);
        place.part = &parts.get(id);
        place.scale = (float)entry.num("Scale", 1);
        place.tint = tint.empty() ? V{1, 1, 1} : color(tints, tint);
        const int copies = std::max(1, (int)entry.num("Repeat")), rows = std::max(1, (int)entry.num("Rows"));
        const V at = entry.vec("Position"), step = entry.vec("Step"), rowStep = entry.vec("RowStep");
        for (int row = 0; row < rows; row++)
        {
            for (int copy = 0; copy < copies; copy++)
            {
                place.at = out(at + step * (copy - (copies - 1) * .5f) + rowStep * (row - (rows - 1) * .5f));
                add(place, lamp == lamps.end() ? nullptr : &lamp->second);
            }
        }
    }

    Place turned(const Json& entry, const std::string& id) const
    {
        auto q = entry.nums("Rotation");
        if (q.empty()) q = {0, 0, 0, 1};
        if (q.size() != 4) refuse(id + ": a Rotation needs 4 numbers");
        const float size = std::sqrt(q[0] * q[0] + q[1] * q[1] + q[2] * q[2] + q[3] * q[3]);
        const float x = q[0] / size, y = q[1] / size, z = q[2] / size, w = q[3] / size;
        Place place{};
        place.x = out({1 - 2 * (y * y + z * z), 2 * (x * y + z * w), 2 * (x * z - y * w)});
        place.y = out({2 * (x * y - z * w), 1 - 2 * (x * x + z * z), 2 * (y * z + x * w)});
        place.z = out({2 * (x * z + y * w), 2 * (y * z - x * w), 1 - 2 * (x * x + y * y)});
        return place;
    }

    void add(const Place& place, const Lamp* lamp)
    {
        const Part& part = *place.part;
        const int index = (int)places.size(), bright = lamp ? shine(place, *lamp) : -1;
        places.push_back(place);
        if (part.whole)
        {
            Solid s = solid(place, (part.low + part.high) * .5f, (part.high - part.low) * .5f);
            s.place = index;
            s.shape = -1;
            solids.push_back(s);
            return;
        }
        for (int i = 0; i < (int)part.shapes.size(); i++)
        {
            const Shape& shape = part.shapes[i];
            for (int copy = 0; copy < shape.copies; copy++)
            {
                Solid s = solid(place, shape.at + shape.step * (copy - (shape.copies - 1) * .5f), shape.reach());
                s.inner = shape.inner * place.scale;
                s.round = shape.round * place.scale;
                s.disc = shape.disc * place.scale;
                s.ring = shape.ring * place.scale;
                s.place = index;
                s.shape = i;
                s.glass = i == bright ? (int)glass.size() - 1 : -1;
                solids.push_back(s);
            }
        }
    }

    static Solid solid(const Place& place, V middle, V half)
    {
        Solid s{};
        s.at = place.at + place.turn(middle) * place.scale;
        s.x = place.x;
        s.y = place.y;
        s.z = place.z;
        s.reach = (absolute(place.x) * half.x + absolute(place.y) * half.y + absolute(place.z) * half.z) * place.scale;
        s.glass = -1;
        return s;
    }

    // The light leaves the shape that lies outermost along Out: the tube or the panel of the lamp. Returns which one that is.
    int shine(const Place& place, const Lamp& lamp)
    {
        const Part& part = *place.part;
        if (part.whole) refuse(part.id + " has cuts, so it cannot shine yet");
        int bright = 0;
        float far = -1e9f;
        for (int i = 0; i < (int)part.shapes.size(); i++)
        {
            const Shape& s = part.shapes[i];
            const float reach = dot(s.at, part.out) + dot(s.reach() + s.last(), absolute(part.out));
            if (reach <= far) continue;
            far = reach;
            bright = i;
        }
        const Shape& s = part.shapes[bright];
        if (s.copies > 1) refuse(part.id + ": its outermost shape repeats, so it cannot shine");
        const V side = part.out.y != 0 ? V{1, 0, 0} : V{0, 1, 0}, other = cross(part.out, side);
        const float a = dot(s.reach(), absolute(side)) * place.scale, b = dot(s.reach(), absolute(other)) * place.scale;
        const float size = s.ring > 0 ? 4 * Pi * s.ring * s.round * place.scale * place.scale : 4 * a * b, strength = lamp.strength / size;
        const bool strong = lamp.strength >= Weakest;
        if (strong && s.ring > 0) refuse(part.id + " is a ring, so it can only glow: its Strength must stay below 5");
        glass.push_back({lamp.color * std::min(BrightestGlass, strength), strong});
        if (strong)
        {
            const V front = s.at + part.out * (far - dot(s.at, part.out));
            const V at = place.at + place.turn(front) * place.scale + place.turn(part.out) * .02f;
            const Light light{at, place.turn(side) * a, place.turn(other) * b, lamp.color * strength};
            lights.insert(lamp.key ? lights.begin() : lights.end(), light);
        }
        return bright;
    }
};
