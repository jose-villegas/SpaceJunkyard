using System;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Ships
{
    // Which way a design flies and how hard each engine pushes. Forward is the direction with the largest balanced push.
    // Both are set once for the design and are in balance at every load: the centre of mass always lies between those of
    // four loads, tanks full or empty and holds full or empty.
    internal struct ShipBalance
    {
        private const int Loads = 4;
        // Directions to begin from: all around, and in the level plane, where most engines lie.
        private const int Around = 60;
        private const int Level = 36;
        // Less push than this is rounding.
        private const double Least = 0.01;

        // From the command hull. Zero without a balanced push.
        internal double3 Forward;
        // Along forward with these throttles, in strongest engines.
        internal double Push;
        // All engines together, at the weight that boosters are rated for. Zero without a balanced push, as for a ship
        // without engines.
        internal float BurnSeconds;

        internal readonly bool Flies => Push > 0;

        // The hull's own axes and how much each is preferred, or one engine across would make a ship fly askew. The nose
        // comes first. The small differences between the others settle a tie, always the same way.
        private static double3 Axis(int index, out double favour)
        {
            favour = index == 0 ? 1.3 : 1.25 - 0.01 * index;
            return index switch
            {
                0 => new double3(-1, 0, 0),
                1 => new double3(1, 0, 0),
                2 => new double3(0, 0, 1),
                3 => new double3(0, 0, -1),
                4 => new double3(0, 1, 0),
                _ => new double3(0, -1, 0)
            };
        }

        // Expects a design that TryDerive accepts. The throttles need room for every part; the engines come first, in the
        // order of the design, and their number is returned.
        internal static int Of(ShipBlueprint blueprint, ShipCatalog catalog, Span<double> throttles, out ShipBalance balance)
        {
            Span<Engine> room = stackalloc Engine[ShipBlueprint.MaxParts];
            var count = Collect(blueprint, catalog, room, out var fastest);
            var mass = CentreOfMass.Of(blueprint, catalog);
            Span<double3> centres = stackalloc double3[Loads];
            for (var i = 0; i < Loads; i++)
            {
                centres[i] = mass.Filled(i / 2, i % 2);
            }
            balance = Find(room[..count], centres, fastest, throttles[..count]);
            return count;
        }

        // Fastest is the burn of the strongest engine alone.
        internal static ShipBalance Find(ReadOnlySpan<Engine> engines, ReadOnlySpan<double3> centres, double fastest, Span<double> throttles)
        {
            var search = new Search(engines, centres, throttles, stackalloc double3[64]);
            for (var i = 0; i < 6; i++)
            {
                var axis = Axis(i, out var favour);
                search.Look(axis, favour);
            }
            // Different starts lead to different directions, and a ship that only just balances is found from few of them.
            var sum = search.Sum(false);
            if (math.length(sum) > 0.05)
            {
                search.Climb(math.normalize(sum));
            }
            foreach (ref readonly var engine in engines)
            {
                search.Climb(math.normalize(engine.Push));
            }
            for (var i = 0; i < Around + Level; i++)
            {
                search.Climb(Start(i));
            }
            return search.Finish(fastest);
        }

        // Evenly spread: a spiral from top to bottom by the golden angle, then a ring.
        private static double3 Start(int index)
        {
            var level = index - Around;
            var y = level < 0 ? 1 - (2 * index + 1.0) / Around : 0;
            math.sincos(level < 0 ? index * 2.399963229728653 : level * 2 * math.PI_DBL / Level, out var z, out var x);
            var flat = math.sqrt(1 - y * y);
            return new double3(flat * x, y, flat * z);
        }

        private static int Collect(ShipBlueprint blueprint, ShipCatalog catalog, Span<Engine> engines, out double fastest)
        {
            var count = 0;
            fastest = double.MaxValue;
            foreach (var part in blueprint.Parts)
            {
                if (catalog.TryFind(part.Id, out var module) && module.BurnSeconds > 0)
                {
                    fastest = math.min(fastest, module.BurnSeconds);
                    // The flame leaves along the part's own x, so the push goes the other way.
                    var way = -math.mul((quaternion)part.Rotation, math.right());
                    engines[count++] = new Engine { Place = (float3)part.Position, Push = math.normalize((double3)way) / module.BurnSeconds };
                }
            }
            for (var i = 0; i < count; i++)
            {
                engines[i].Push *= fastest;
            }
            return count;
        }

        private ref struct Search
        {
            private const int MostSteps = 12;
            // As good as the same direction.
            private const double Same = 0.99999;

            private readonly ReadOnlySpan<Engine> _engines;
            private readonly ReadOnlySpan<double3> _centres;
            private readonly Span<double> _throttles;
            // Where climbs have ended. Another that comes there is done.
            private readonly Span<double3> _seen;
            private int _count;
            private double3 _best;
            private double _score;

            internal Search(ReadOnlySpan<Engine> engines, ReadOnlySpan<double3> centres, Span<double> throttles, Span<double3> seen)
            {
                _engines = engines;
                _centres = centres;
                _throttles = throttles;
                _seen = seen;
                _count = 0;
                _best = 0;
                _score = 0;
            }

            internal void Look(double3 forward, double favour)
            {
                var push = Throttles.Solve(_engines, _centres, forward, _throttles);
                if (push > Least && push * favour > _score + 1e-6)
                {
                    _best = forward;
                    _score = push * favour;
                }
            }

            // Lets the push go to the side and then turns forward along it, until it stands still. Its throttles are in
            // balance for the new forward too, so the push never gets less on the way.
            internal void Climb(double3 forward)
            {
                var last = 0.0;
                for (var i = 0; i < MostSteps; i++)
                {
                    Throttles.Solve(_engines, _centres, forward, _throttles, true);
                    var sum = Sum(true);
                    var push = math.length(sum);
                    if (push < Least)
                    {
                        return;
                    }
                    forward = sum / push;
                    if (Seen(forward))
                    {
                        return;
                    }
                    if (push < last * 1.0005)
                    {
                        break;
                    }
                    last = push;
                }
                _seen[_count++ % _seen.Length] = forward;
                Look(forward, 1);
            }

            private readonly bool Seen(double3 forward)
            {
                foreach (var seen in _seen[..math.min(_count, _seen.Length)])
                {
                    if (math.dot(seen, forward) > Same)
                    {
                        return true;
                    }
                }
                return false;
            }

            internal readonly double3 Sum(bool throttled)
            {
                double3 sum = 0;
                for (var i = 0; i < _engines.Length; i++)
                {
                    sum += _engines[i].Push * (throttled ? _throttles[i] : 1);
                }
                return sum;
            }

            internal readonly ShipBalance Finish(double fastest)
            {
                _throttles.Clear();
                if (_score == 0)
                {
                    return default;
                }
                var push = Throttles.Solve(_engines, _centres, _best, _throttles);
                return new ShipBalance { Forward = _best, Push = push, BurnSeconds = (float)(fastest / push) };
            }
        }
    }
}
