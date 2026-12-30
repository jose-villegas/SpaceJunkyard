#pragma once
#include <map>
#include <memory>
#include "json.h"

// The shapes and the paint of a part, as PartBake reads them. Lengths are the part's own.
struct Shape
{
    V at, inner, step;
    float round, disc, ring, soft;
    int copies;
    bool cuts;

    V reach() const { return inner + V{round, round + disc + ring, round + disc + ring}; }
    V last() const { return step * ((copies - 1) * .5f); }
};

struct Stamp
{
    enum Mark { Band, Cap, Circle, Panel } mark;
    V at, step, color;
    // Half sizes, along x and z.
    float a, b, round, depth, soft;
    int copies, along;
    bool back, mirror, paints;
};

struct Part
{
    std::string id;
    V out, color;
    std::vector<Shape> shapes;
    std::vector<Stamp> stamps;
    // Has cuts, melts or pressed bands, so its shapes cannot be looked at one by one.
    bool whole = false;
    V low{1e9f, 1e9f, 1e9f}, high{-1e9f, -1e9f, -1e9f};
};

// As seen from the nearest of evenly spread copies.
inline V nearCopy(V p, V step, int copies)
{
    for (int a = 0; a < 3 && copies > 1; a++)
    {
        const float gap = axis(step, a);
        if (gap == 0) continue;
        const float half = (copies - 1) * .5f;
        axis(p, a) -= gap * (std::max(0.f, std::min(copies - 1.f, std::round(axis(p, a) / gap + half))) - half);
        break;
    }
    return p;
}

// A block of an inner half size, or a disc across x, with everything within a radius of it.
inline float roundD(V p, V inner, float disc, float ring, float round)
{
    if (disc + ring == 0)
    {
        const V q = absolute(p) - inner;
        return len(most(q, {0, 0, 0})) + std::min(std::max(q.x, std::max(q.y, q.z)), 0.f) - round;
    }
    const float x = std::fabs(p.x) - inner.x, y = std::fabs(std::hypot(p.y, p.z) - ring) - disc;
    return std::hypot(std::max(x, 0.f), std::max(y, 0.f)) + std::min(std::max(x, y), 0.f) - round;
}

inline float shapeD(const Shape& s, V p)
{
    return roundD(nearCopy(p - s.at, s.step, s.copies), s.inner, s.disc, s.ring, s.round);
}

inline float join(float a, float b, float soft)
{
    if (soft <= 0) return std::min(a, b);
    const float near = std::max(0.f, soft - std::fabs(b - a));
    return std::min(a, b) - near * near / (4 * soft);
}

// Bands are pressed into the first shape only, before the others join it.
inline float pressed(const Part& part, V p, float d)
{
    const Shape& first = part.shapes[0];
    for (auto& m : part.stamps)
    {
        if (m.depth <= 0) continue;
        const float off = std::max(std::fabs(nearCopy(p - m.at, m.step, m.copies).x) - (m.a - m.soft), 0.f) / m.soft;
        const float bend = sat(1 - off * off), steep = 1.5396f * m.depth / m.soft;
        V across = p - first.at;
        across.x = 0;
        d = std::max(d, (roundD(across, first.inner, 0, 0, first.round) + m.depth * bend * bend) / std::sqrt(1 + steep * steep));
    }
    return d;
}

inline float partD(const Part& part, V p)
{
    float d = pressed(part, p, shapeD(part.shapes[0], p));
    for (size_t i = 1; i < part.shapes.size(); i++)
    {
        const Shape& s = part.shapes[i];
        const float e = shapeD(s, p);
        d = s.cuts ? -join(-d, e, s.soft) : join(d, e, s.soft);
    }
    return d;
}

inline V partPaint(const Part& part, V p)
{
    V color = part.color;
    for (auto& m : part.stamps)
    {
        if (!m.paints) continue;
        V q = nearCopy(p - m.at, m.step, m.copies);
        float d;
        if (m.mark == Stamp::Band) d = std::fabs(q.x) - m.a;
        else if (m.mark == Stamp::Cap)
        {
            V from = m.at;
            const float side = m.back ? -1.f : 1.f, at = axis(from, m.along), here = axis(p, m.along);
            d = side * (at - here);
            if (m.mirror) d = std::min(d, side * (at + here));
        }
        else
        {
            d = m.mark == Stamp::Circle ? std::hypot(q.x, q.z) - m.a : roundD({q.x, 0, q.z}, {m.a, 0, m.b}, 0, 0, m.round);
            d = std::max(d, -q.y);
        }
        color = mix(color, m.color, 1 - smooth(-.01f, .01f, d));
    }
    return color;
}

// Finds parts by their Id in the folders of the project.
class PartFiles
{
public:
    PartFiles(std::vector<std::string> folders, const std::string& pigments) : _folders(std::move(folders))
    {
        std::ifstream file(pigments);
        std::string name;
        V color;
        while (file >> name >> color.x >> color.y >> color.z) _pigments[name] = color;
        if (_pigments.empty()) refuse("no colours in " + pigments);
    }

    const Part& get(const std::string& id)
    {
        auto& known = _parts[id];
        if (!known) known.reset(new Part(read(id)));
        return *known;
    }

private:
    std::vector<std::string> _folders;
    std::map<std::string, V> _pigments;
    std::map<std::string, std::unique_ptr<Part>> _parts;

    V pigment(const Json& entry, const std::string& id) const
    {
        auto found = _pigments.find(entry.word("Color"));
        if (found == _pigments.end()) refuse(id + ": no colour " + entry.word("Color"));
        return found->second;
    }

    std::string find(const std::string& id) const
    {
        std::string found;
        for (auto& folder : _folders)
        {
            const std::string path = folder + "/" + id + ".part";
            if (!std::ifstream(path)) continue;
            if (!found.empty()) refuse("two parts have the Id " + id);
            found = path;
        }
        if (found.empty()) refuse("there is no part " + id);
        return found;
    }

    Part read(const std::string& id) const
    {
        const Json file = JsonFile::read(find(id));
        file.only(id, {"Version", "Id", "Role", "Color", "Shapes", "Stamps", "Flame", "Out", "Front", "Pivot", "Ends", "Rig"});
        if (file.num("Version") != 1 || file.word("Id") != id) refuse(id + " has another Version or Id");
        Part part;
        part.id = id;
        part.out = file.vec("Out");
        part.color = pigment(file, id);
        for (auto& entry : file.items("Shapes"))
        {
            const Shape s = shape(entry, id);
            part.whole |= s.cuts || s.soft > 0;
            part.shapes.push_back(s);
            if (s.cuts) continue;
            part.low = least(part.low, s.at - s.last() - s.reach());
            part.high = most(part.high, s.at + s.last() + s.reach());
        }
        if (part.shapes.empty()) refuse(id + " has no shapes");
        for (auto& entry : file.items("Stamps"))
        {
            part.stamps.push_back(stamp(entry, id));
            part.whole |= part.stamps.back().depth > 0;
        }
        return part;
    }

    static Shape shape(const Json& entry, const std::string& id)
    {
        entry.only(id, {"Shape", "Does", "Place", "Size", "Round", "Soft", "Repeat", "Step"});
        const std::string kind = entry.word("Shape"), does = entry.word("Does");
        const auto size = entry.nums("Size");
        if (size.size() != (kind == "box" ? 3u : kind == "ball" ? 1u : 2u)) refuse(id + ": the Size of a " + kind + " does not fit");
        Shape s{};
        s.at = entry.vec("Place");
        s.step = entry.vec("Step");
        s.copies = std::max(1, (int)entry.num("Repeat"));
        s.round = (float)entry.num("Round");
        s.soft = (float)entry.num("Soft");
        s.cuts = does == "cut";
        if (!s.cuts && !does.empty() && does != "add" && does != "melt") refuse(id + ": no shape can " + does);
        if (kind == "box") s.inner = V{size[0], size[1], size[2]} * .5f - V{s.round, s.round, s.round};
        else if (kind == "ball") s.round = size[0] / 2;
        else if (kind == "capsule")
        {
            s.round = size[1] / 2;
            s.inner.x = size[0] / 2 - s.round;
        }
        else if (kind == "cylinder")
        {
            s.inner.x = size[0] / 2 - s.round;
            s.disc = size[1] / 2 - s.round;
        }
        else if (kind == "ring")
        {
            s.round = size[1] / 2;
            s.ring = size[0] / 2 - s.round;
        }
        else refuse(id + ": no shape " + kind);
        return s;
    }

    Stamp stamp(const Json& entry, const std::string& id) const
    {
        entry.only(id, {"Mark", "Along", "Face", "Place", "Size", "Round", "Depth", "Soft", "Color", "Repeat", "Step", "Mirror"});
        const std::string mark = entry.word("Mark"), along = entry.word("Along");
        const auto size = entry.nums("Size");
        Stamp m{};
        m.at = entry.vec("Place");
        m.step = entry.vec("Step");
        m.copies = std::max(1, (int)entry.num("Repeat"));
        m.round = (float)entry.num("Round");
        m.depth = -(float)entry.num("Depth");
        m.soft = (float)entry.num("Soft");
        m.mirror = !entry.word("Mirror").empty();
        m.paints = entry.find("Color") != nullptr;
        if (m.paints) m.color = pigment(entry, id);
        if (mark == "band" && size.size() == 1)
        {
            m.mark = Stamp::Band;
            m.a = size[0] / 2;
        }
        else if (mark == "cap" && !along.empty())
        {
            m.mark = Stamp::Cap;
            m.along = along.back() - 'x';
            m.back = along[0] == '-';
        }
        else if (mark == "circle" && size.size() == 1)
        {
            m.mark = Stamp::Circle;
            m.a = size[0] / 2;
        }
        else if (mark == "panel" && size.size() == 2)
        {
            m.mark = Stamp::Panel;
            m.a = size[0] / 2 - m.round;
            m.b = size[1] / 2 - m.round;
        }
        else refuse(id + ": no stamp " + mark + " like this");
        return m;
    }
};
