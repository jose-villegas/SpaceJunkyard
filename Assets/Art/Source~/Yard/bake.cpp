// Bakes one picture of a yard from its file and the parts it names. It has no shape of its own, so nothing can be in the
// picture that is not in the yard. bake.py builds and runs it.
#include <atomic>
#include <thread>
#include "prints.h"
#include "yard.h"

using namespace std;

namespace
{
    // As YardDock has them: how far above the view is, and how high the middle of the picture.
    const float Pitch = 29, MiddleHeight = .1f;
    const float Far = 240, Close = .0025f;
    // What a bounce would meet farther away gives next to nothing.
    const float BounceFar = 16;
    // Single bright paths would leave dots.
    const float MostBounce = .6f, MostSample = 9, GlassInBounce = .3f;
    // How far around its edge clay lets light through.
    const float Wrap = .24f;
    // For each pixel: colour and cover, how bright the key lamp alone makes it, then without grain its paint, normal and way.
    const int Channels = 12;

    // Which solids are near a place, in cells of one unit, and how many cells away the next ones are.
    class Space
    {
    public:
        explicit Space(const Yard& yard) : _yard(yard)
        {
            V low{1e9f, 1e9f, 1e9f}, high{-1e9f, -1e9f, -1e9f};
            for (auto& s : yard.solids)
            {
                low = least(low, s.at - s.reach);
                high = most(high, s.at + s.reach);
            }
            _low = V{floor(low.x), floor(low.y), floor(low.z)} - V{2, 2, 2};
            _nx = (int)(high.x - _low.x) + 4;
            _ny = (int)(high.y - _low.y) + 4;
            _nz = (int)(high.z - _low.z) + 4;
            _cells.resize((size_t)_nx * _ny * _nz);
            for (int i = 0; i < (int)yard.solids.size(); i++) fill(i);
            measure();
        }

        // The way to the nearest solid, or a shorter one if none is near. Then the solid stays as it was.
        float near(V p, int& solid) const
        {
            const V q = p - _low, middle = V{(float)_nx, (float)_ny, (float)_nz} * .5f, out = absolute(q - middle) - middle;
            const float outside = max(out.x, max(out.y, out.z));
            if (outside > -.01f) return outside + 1;
            const size_t cell = at((int)q.x, (int)q.y, (int)q.z);
            float best = .98f + max(0, _gap[cell] - 1);
            for (int i : _cells[cell])
            {
                const float d = distance(_yard.solids[i], p);
                if (d >= best) continue;
                best = d;
                solid = i;
            }
            return best;
        }

    private:
        static const int Widest = 60;
        const Yard& _yard;
        V _low;
        int _nx, _ny, _nz;
        vector<vector<int>> _cells;
        vector<unsigned char> _gap;

        size_t at(int x, int y, int z) const { return ((size_t)z * _ny + y) * _nx + x; }

        float distance(const Solid& s, V p) const
        {
            if (s.shape < 0)
            {
                const Place& place = _yard.places[s.place];
                return partD(*place.part, place.own(p)) * place.scale;
            }
            const V q = p - s.at;
            return roundD({dot(q, s.x), dot(q, s.y), dot(q, s.z)}, s.inner, s.disc, s.ring, s.round);
        }

        void fill(int i)
        {
            const Solid& s = _yard.solids[i];
            const V a = s.at - s.reach - _low - V{1, 1, 1}, b = s.at + s.reach - _low + V{1, 1, 1};
            for (int z = max(0, (int)a.z); z <= min(_nz - 1, (int)b.z); z++)
                for (int y = max(0, (int)a.y); y <= min(_ny - 1, (int)b.y); y++)
                    for (int x = max(0, (int)a.x); x <= min(_nx - 1, (int)b.x); x++) _cells[at(x, y, z)].push_back(i);
        }

        // One axis after the other.
        void measure()
        {
            _gap.resize(_cells.size());
            for (size_t i = 0; i < _cells.size(); i++) _gap[i] = _cells[i].empty() ? Widest : 0;
            const int counts[3] = {_nx, _ny, _nz};
            const size_t strides[3] = {1, (size_t)_nx, (size_t)_nx * _ny};
            for (int a = 0; a < 3; a++)
                for (size_t i = 0; i < _gap.size(); i++)
                    if (i / strides[a] % counts[a] == 0) measure(i, counts[a], strides[a]);
        }

        void measure(size_t start, int count, size_t stride)
        {
            vector<int> line(count);
            for (int k = 0; k < count; k++) line[k] = _gap[start + k * stride];
            for (int k = 0; k < count; k++)
            {
                int best = Widest;
                for (int j = max(0, k - Widest + 1); j <= min(count - 1, k + Widest - 1); j++) best = min(best, max(line[j], abs(j - k)));
                _gap[start + k * stride] = (unsigned char)best;
            }
        }
    };

    struct Point { V at, normal, paint; int glass; };

    class Bake
    {
    public:
        Bake(const Yard& yard, const Prints& prints) : _yard(yard), _prints(prints), _space(yard), _lights(yard.lights), _keys(yard.hasKey)
        {
            // The planet below the hatch: wide, blue, and so far away that it is no thing in the yard.
            const V at{-9, -16, 8}, aim = norm(at * -1), u = norm(cross({0, 1, .01f}, aim)), v = cross(aim, u);
            _lights.push_back({at, u * 7, v * 3, V{.30f, .52f, 1} * (401.f / 84)});
            const float pitch = Pitch * .0174532925f;
            _forward = {0, -sin(pitch), cos(pitch)};
            _up = {0, cos(pitch), sin(pitch)};
        }

        void pixel(float x, float y, float wide, float high, int samples, Dice& dice, float* out) const
        {
            for (int s = 0; s < samples; s++)
            {
                const float across = x + (dice.roll() - .5f) * wide, along = y + (dice.roll() - .5f) * high;
                const V from = V{across, MiddleHeight, 0} + _up * along - _forward * (Far / 2);
                float way;
                if (!hit(from, _forward, Far, way)) continue;
                const Point p = point(from + _forward * way);
                V key{0, 0, 0};
                const V light = shade(p, _forward * -1, dice, key), paint = p.glass < 0 ? p.paint : V{0, 0, 0};
                const float calm = min(1.f, MostSample / max(1e-3f, bright(light)));
                const float add[Channels] = {light.x * calm, light.y * calm, light.z * calm, 1, bright(key) * calm,
                    paint.x, paint.y, paint.z, p.normal.x, p.normal.y, p.normal.z, way};
                for (int i = 0; i < Channels; i++) out[i] += add[i] / samples;
            }
        }

    private:
        const Yard& _yard;
        const Prints& _prints;
        const Space _space;
        vector<Light> _lights;
        const int _keys;
        V _forward, _up;

        float near(V p) const
        {
            int solid;
            return _space.near(p, solid);
        }

        bool hit(V from, V way, float far, float& t) const
        {
            t = 0;
            for (int i = 0; i < 500 && t < far; i++)
            {
                const float d = near(from + way * t);
                if (d < Close) return true;
                t += d * .92f;
            }
            return false;
        }

        Point point(V p) const
        {
            const float h = .012f;
            int solid = 0;
            _space.near(p, solid);
            const Solid& s = _yard.solids[solid];
            const Place& place = _yard.places[s.place];
            V normal = norm({near({p.x + h, p.y, p.z}) - near({p.x - h, p.y, p.z}), near({p.x, p.y + h, p.z}) - near({p.x, p.y - h, p.z}),
                near({p.x, p.y, p.z + h}) - near({p.x, p.y, p.z - h})});
            const V paint = partPaint(*place.part, place.own(p)) * place.tint;
            if (s.glass >= 0) return {p, normal, paint, s.glass};
            // Prints are as large on a large piece as on a small one, and each piece has others.
            V bent{dot(normal, place.x), dot(normal, place.y), dot(normal, place.z)};
            const V other = V{.37f, .71f, .53f} * (float)(s.place % 997);
            const float lighter = _prints.press(place.own(p) * place.scale + other, bent);
            normal = place.turn(bent);
            return {p, normal, paint * lighter, s.glass};
        }

        // Around the normal, more often straight out.
        static V scatter(V n, Dice& dice)
        {
            const float u = dice.roll(), a = 6.2831853f * dice.roll(), s = sqrt(u);
            const V t = norm(cross(n, fabs(n.y) < .9f ? V{0, 1, 0} : V{1, 0, 0})), b = cross(n, t);
            return norm(t * (s * cos(a)) + b * (s * sin(a)) + n * sqrt(1 - u));
        }

        static float glint(V n, V v, V l)
        {
            const float rough = .57f * .57f;
            const V h = norm(v + l);
            const float nl = sat(dot(n, l)), nv = sat(dot(n, v)), nh = sat(dot(n, h)), d = nh * nh * (rough * rough - 1) + 1;
            const float seen = .5f / max(.001f, mix(2 * nl * nv, nl + nv, rough)), edge = .035f + .965f * pow(1 - sat(dot(v, h)), 5.f);
            return nl * rough * rough * edge * seen / max(1e-5f, 3.14159f * d * d);
        }

        // Clay as the game draws it: light goes a little around the edge and comes out warmer there.
        static V clay(V n, V v, V l, V paint, V light, bool shiny)
        {
            const float nl = dot(n, l), lit = sat((nl + Wrap) / (1 + Wrap)), through = sat(1 - fabs(nl) * 2) * Wrap;
            const V c = paint * (V{lit + through, lit + .32f * through, lit + .12f * through} * light) * (1 / 3.14159f);
            return shiny ? c + light * glint(n, v, l) : c;
        }

        static V facing(const Light& light) { return norm(cross(light.u, light.v)); }
        static float size(const Light& light) { return 4 * len(light.u) * len(light.v); }

        V lit(const Light& light, const Point& p, V v, float weight, bool shiny, Dice& dice) const
        {
            const V to = light.at + light.u * (2 * dice.roll() - 1) + light.v * (2 * dice.roll() - 1) - p.at;
            const float way = len(to);
            const V l = to * (1 / way);
            const float out = -dot(facing(light), l), side = dot(p.normal, l);
            float t;
            if (out <= 0 || side < -Wrap || hit(p.at + p.normal * (.03f + .09f * sat(.5f - side)), l, way - .1f, t)) return {0, 0, 0};
            return clay(p.normal, v, l, p.paint, light.color * (weight * out * size(light) / (way * way)), shiny);
        }

        // About how much a lamp gives here. Only for the choice among them.
        static float gives(const Light& light, const Point& p)
        {
            const V to = light.at - p.at;
            const float way = len(to), wide = size(light), close = .5f * min(1.f, sqrt(wide) / way);
            const V l = to * (1 / way);
            return bright(light.color) * wide / (way * way + wide) * (sat(-dot(facing(light), l)) + close) *
                (sat((dot(p.normal, l) + Wrap) / (1 + Wrap)) + close);
        }

        // The key lamp every time, and one of the others.
        V direct(const Point& p, V v, bool shiny, Dice& dice, V& key) const
        {
            if (_keys) key = lit(_lights[0], p, v, 1, shiny, dice);
            thread_local vector<float> give;
            give.assign(_lights.size(), 0);
            float sum = 0;
            for (size_t i = _keys; i < _lights.size(); i++) sum += give[i] = gives(_lights[i], p);
            float pick = dice.roll() * sum;
            size_t i = _keys;
            while (i + 1 < _lights.size() && pick > give[i]) pick -= give[i++];
            return give[i] > 0 ? key + lit(_lights[i], p, v, sum / give[i], shiny, dice) : key;
        }

        V bounce(const Point& p, Dice& dice) const
        {
            const V way = scatter(p.normal, dice), start = p.at + p.normal * .03f;
            float t;
            if (!hit(start, way, BounceFar, t)) return {0, 0, 0};
            const Point q = point(start + way * t);
            V light{0, 0, 0}, key{0, 0, 0};
            if (q.glass < 0) light = direct(q, way * -1, false, dice, key);
            // The strong ones were counted as lights.
            else if (!_yard.glass[q.glass].strong) light = _yard.glass[q.glass].color * GlassInBounce;
            return p.paint * light * min(1.f, MostBounce / max(1e-3f, bright(light)));
        }

        V shade(const Point& p, V v, Dice& dice, V& key) const
        {
            if (p.glass >= 0) return _yard.glass[p.glass].color * (.55f + .45f * sat(dot(p.normal, v)));
            const V light = direct(p, v, true, dice, key);
            return light + bounce(p, dice);
        }
    };
}

int main(int count, char** given)
{
    if (count < 16) refuse("bake yard pigments prints out width height middleX middleY sizeX sizeY samples fromRow toRow threads folder...");
    PartFiles parts(vector<string>(given + 15, given + count), given[2]);
    const Yard yard(given[1], parts);
    const Prints prints(given[3]);
    given++;
    const int width = atoi(given[4]), height = atoi(given[5]), samples = atoi(given[10]), from = atoi(given[11]), to = atoi(given[12]);
    const float middleX = atof(given[6]), middleY = atof(given[7]), wide = atof(given[8]) / width, high = atof(given[9]) / height;
    const Bake bake(yard, prints);
    vector<float> picture((size_t)width * (to - from) * Channels);
    atomic<int> next{from};
    auto work = [&]
    {
        for (int y; (y = next++) < to;)
        {
            for (int x = 0; x < width; x++)
            {
                Dice dice{(uint32_t)(y * 73856093u ^ x * 19349663u ^ 0x9e3779b9u) | 1};
                for (int k = 0; k < 4; k++) dice.roll();
                bake.pixel(middleX + (x + .5f - width * .5f) * wide, middleY - (y + .5f - height * .5f) * high, wide, high, samples, dice,
                    &picture[((size_t)(y - from) * width + x) * Channels]);
            }
        }
    };
    vector<thread> workers;
    for (int i = 0; i < atoi(given[13]); i++) workers.emplace_back(work);
    for (auto& worker : workers) worker.join();
    FILE* file = fopen(given[3], "wb");
    if (!file || fwrite(picture.data(), 4, picture.size(), file) != picture.size()) refuse(string("cannot write ") + given[3]);
    fclose(file);
    printf("%d parts, %d shapes, %d lights\n", (int)yard.places.size(), (int)yard.solids.size(), (int)yard.lights.size());
}
