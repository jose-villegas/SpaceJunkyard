using System;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Ships
{
    // Which way a design flies and how hard each engine pushes. Forward is the direction with the largest balanced push.
    // Both are set once for the design, from the worst of four loads: tanks full or empty, holds full or empty. In flight
    // nothing follows the load.
    internal struct ShipBalance
    {
        private const int Loads = 4;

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
            var specs = CentreOfMass.Of(blueprint, catalog);
            Span<double3> centres = stackalloc double3[Loads + 1];
            for (var i = 0; i < Loads; i++)
            {
                centres[i] = specs.Filled(i / 2, i % 2);
            }
            centres[Loads] = specs.Filled(0.5, 0.5);
            balance = Find(room[..count], centres[..Loads], centres[Loads], throttles[..count]);
            balance.BurnSeconds = balance.Flies ? (float)(fastest / balance.Push) : 0;
            return count;
        }

        // The middle is one more centre of mass, only to look for directions from.
        internal static ShipBalance Find(ReadOnlySpan<Engine> engines, ReadOnlySpan<double3> centres, double3 middle, Span<double> throttles)
        {
            var search = new Search(engines, centres, throttles);
            for (var i = 0; i < 6; i++)
            {
                var axis = Axis(i, out var favour);
                search.Look(axis, favour);
            }
            search.Follow(middle);
            return search.Finish();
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
            private readonly ReadOnlySpan<Engine> _engines;
            private readonly ReadOnlySpan<double3> _centres;
            private readonly Span<double> _throttles;
            private double3 _best;
            private double _score;

            internal Search(ReadOnlySpan<Engine> engines, ReadOnlySpan<double3> centres, Span<double> throttles)
            {
                _engines = engines;
                _centres = centres;
                _throttles = throttles;
                _best = 0;
                _score = 0;
            }

            internal void Look(double3 forward, double favour)
            {
                var push = Worst(forward, out _);
                if (push > 0.001 && push * favour > _score + 1e-6)
                {
                    _best = forward;
                    _score = push * favour;
                }
            }

            // Throttling turns the sum of all pushes, so follow the balanced push until it stands still. Once from each
            // centre of mass and with more and less tolerance, as each may lead to another direction.
            internal void Follow(double3 middle)
            {
                var sum = Sum(false);
                var start = math.length(sum) > 0.05 ? math.normalize(sum) : new double3(-1, 0, 0);
                Look(start, 1);
                for (var i = -1; i < _centres.Length; i++)
                {
                    foreach (var share in stackalloc double[] { 0.95, 0.5, 0 })
                    {
                        Look(Follow(start, i < 0 ? middle : _centres[i], Throttles.Miss * share), 1);
                    }
                }
                for (var i = 0; _score == 0 && i < _engines.Length; i++)
                {
                    Look(math.normalize(_engines[i].Push), 1);
                }
            }

            private readonly double3 Follow(double3 forward, double3 centre, double miss)
            {
                for (var i = 0; i < 3; i++)
                {
                    Throttles.Solve(_engines, centre, forward, _throttles, miss, true);
                    var sum = Sum(true);
                    if (math.length(sum) < 0.05)
                    {
                        break;
                    }
                    forward = math.normalize(sum);
                }
                return forward;
            }

            private readonly double3 Sum(bool throttled)
            {
                double3 sum = 0;
                for (var i = 0; i < _engines.Length; i++)
                {
                    sum += _engines[i].Push * (throttled ? _throttles[i] : 1);
                }
                return sum;
            }

            private readonly double Worst(double3 forward, out int load)
            {
                var worst = double.MaxValue;
                load = 0;
                for (var i = 0; i < _centres.Length; i++)
                {
                    var push = Throttles.Solve(_engines, _centres[i], forward, _throttles);
                    if (push < worst)
                    {
                        worst = push;
                        load = i;
                    }
                }
                return worst;
            }

            internal readonly ShipBalance Finish()
            {
                _throttles.Clear();
                if (_score == 0)
                {
                    return default;
                }
                Worst(_best, out var load);
                return new ShipBalance { Forward = _best, Push = Throttles.Solve(_engines, _centres[load], _best, _throttles) };
            }
        }
    }
}
