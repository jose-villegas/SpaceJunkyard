using System;
using System.Threading;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Ships
{
    // Which way a design flies and how hard each engine pushes. Forward is the direction with the largest balanced push,
    // though the hull's own axes are preferred. Both are set once for the design and are in balance at every load: the
    // centre of mass always lies between those of four loads, tanks full or empty and holds full or empty. Only where no
    // throttles do, the engines lean their push as well, and as little as will do.
    internal struct ShipBalance
    {
        // Both ways along each of the hull's.
        private const int Axes = 6;
        // A quick look tries the ways of no more engines than this, or a ship full of them would keep it busy for long.
        private const int FewEngines = 12;
        // Directions to begin from: all around, and in the level plane, where most engines lie.
        private const int Around = 60;
        private const int Level = 36;
        // Less push than this is rounding.
        private const double Least = 0.01;
        // Engines that cancel each other out more than this give no direction to begin from.
        private const double LeastSum = 0.05;
        // 10 degrees.
        private const double MostLean = math.PI_DBL / 18;
        // Each halves what the least lean may still be off by, which ends below a tenth of a degree.
        private const int LeanSteps = 7;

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

        // Fastest is the burn of the strongest engine alone. The search gives up between two directions once stop holds
        // anything but zero, and its answer is then worth nothing. Ways takes the direction in which each engine pushes.
        internal static ShipBalance Find(ReadOnlySpan<Engine> engines, ReadOnlySpan<double3> centres, double fastest,
            Span<double> throttles, Span<double3> ways, Span<int> stop)
        {
            var search = new Search(engines, centres, throttles, ways, stackalloc double3[64]);
            LookEverywhere(ref search, engines, stop);
            if (!search.Flies() && engines.Length > 0 && !Stopped(stop))
            {
                search.Lean(MostLean);
                LookEverywhere(ref search, engines, stop);
                LeanLess(ref search, engines, stop);
            }
            return Stopped(stop) ? default : search.Finish(fastest);
        }

        // If any balanced push will do, it ends with the first.
        private static void LookEverywhere(ref Search search, ReadOnlySpan<Engine> engines, Span<int> stop, bool any = false)
        {
            for (var i = 0; i < Axes && !Ends(search, stop, any); i++)
            {
                var axis = Axis(i, out var favour);
                search.Look(axis, favour);
            }
            // Different starts lead to different directions, and a ship that only just balances is found from few of them.
            var sum = search.Sum(false);
            if (math.length(sum) > LeastSum && !Ends(search, stop, any))
            {
                search.Climb(math.normalize(sum));
            }
            for (var i = 0; i < engines.Length && !Ends(search, stop, any); i++)
            {
                search.Climb(math.normalize(engines[i].Push));
            }
            for (var i = 0; i < Around + Level && !Ends(search, stop, any); i++)
            {
                search.Climb(Start(i));
            }
        }

        private static bool Ends(in Search search, Span<int> stop, bool any)
        {
            return Stopped(stop) || any && search.Flies();
        }

        // The direction found last mostly still does with less lean. Where it does not, another one may, such as that of fewer
        // engines, so a lean is only too little once all directions have failed.
        private static void LeanLess(ref Search search, ReadOnlySpan<Engine> engines, Span<int> stop)
        {
            var (little, enough) = (0.0, MostLean);
            for (var i = 0; i < LeanSteps && search.Flies() && !Stopped(stop); i++)
            {
                var lean = (little + enough) / 2;
                var before = search;
                search.Follow(lean);
                LookEverywhere(ref search, engines, stop, any: true);
                if (search.Flies())
                {
                    enough = lean;
                }
                else
                {
                    little = lean;
                    search = before;
                }
            }
            search.Lean(enough);
        }

        // A quick look along the hull's axes and along the engines, all together and the first ones alone. A ship that only just
        // balances may need the whole search.
        internal static bool FliesAtOnce(ReadOnlySpan<Engine> engines, ReadOnlySpan<double3> centres)
        {
            Span<double> throttles = stackalloc double[engines.Length];
            for (var i = 0; i < Axes; i++)
            {
                if (Throttles.Solve(engines, centres, Axis(i, out _), throttles) > Least)
                {
                    return true;
                }
            }
            double3 sum = 0;
            for (var i = 0; i < engines.Length; i++)
            {
                sum += engines[i].Push;
                if (i < FewEngines && Throttles.Solve(engines, centres, math.normalize(engines[i].Push), throttles) > Least)
                {
                    return true;
                }
            }
            return math.length(sum) > Least && Throttles.Solve(engines, centres, math.normalize(sum), throttles) > Least;
        }

        // The same with engines that lean. No direction is known beforehand then, so it follows the push from there.
        internal static bool FliesLeaningAtOnce(ReadOnlySpan<Engine> engines, ReadOnlySpan<double3> centres)
        {
            var search = new Search(engines, centres, stackalloc double[engines.Length], stackalloc double3[engines.Length],
                stackalloc double3[FewEngines + 1]);
            search.Lean(MostLean);
            var sum = search.Sum(false);
            if (math.length(sum) > Least)
            {
                search.Climb(math.normalize(sum));
            }
            for (var i = 0; i < math.min(engines.Length, FewEngines) && !search.Flies(); i++)
            {
                search.Climb(math.normalize(engines[i].Push));
            }
            return search.Flies();
        }

        private static bool Stopped(Span<int> stop)
        {
            return Volatile.Read(ref stop[0]) != 0;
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

        private ref struct Search
        {
            private const int MostSteps = 12;
            // As good as the same direction.
            private const double Same = 0.99999;

            private readonly ReadOnlySpan<Engine> _engines;
            private readonly ReadOnlySpan<double3> _centres;
            private readonly Span<double> _throttles;
            private readonly Span<double3> _ways;
            // Where climbs have ended. Another that comes there is done.
            private readonly Span<double3> _seen;
            private int _count;
            private double3 _best;
            private double _score;
            private double _lean;

            internal Search(ReadOnlySpan<Engine> engines, ReadOnlySpan<double3> centres, Span<double> throttles, Span<double3> ways,
                Span<double3> seen)
            {
                _ways = ways;
                _lean = 0;
                _engines = engines;
                _centres = centres;
                _throttles = throttles;
                _seen = seen;
                _count = 0;
                _best = 0;
                _score = 0;
            }

            internal readonly bool Flies()
            {
                return _score > 0;
            }

            // From now on the engines may lean this far.
            internal void Lean(double lean)
            {
                (_lean, _count) = (lean, 0);
            }

            // Begins again with this lean, from the best direction so far.
            internal void Follow(double lean)
            {
                Lean(lean);
                _score = 0;
                Climb(_best);
            }

            internal void Look(double3 forward, double favour)
            {
                var push = Solve(forward, false);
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
                    Solve(forward, true);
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

            private readonly double Solve(double3 forward, bool drift)
            {
                return Throttles.Solve(_engines, _centres, forward, _throttles, drift, _lean, _lean > 0 ? _ways : default);
            }

            internal readonly double3 Sum(bool throttled)
            {
                double3 sum = 0;
                for (var i = 0; i < _engines.Length; i++)
                {
                    var push = throttled && _lean > 0 ? _ways[i] * math.length(_engines[i].Push) : _engines[i].Push;
                    sum += push * (throttled ? _throttles[i] : 1);
                }
                return sum;
            }

            internal readonly ShipBalance Finish(double fastest)
            {
                _throttles.Clear();
                var push = Flies() ? Solve(_best, false) : 0;
                push *= _lean > 0 ? OpenUp() : 1;
                for (var i = 0; i < _engines.Length; i++)
                {
                    if (_lean == 0 || _throttles[i] <= 0)
                    {
                        _ways[i] = math.normalize(_engines[i].Push);
                    }
                }
                return Flies() ? new ShipBalance { Forward = _best, Push = push, BurnSeconds = (float)(fastest / push) } : default;
            }

            // At the very least lean, rounding can hold all engines back. They stay in balance if all of them give more alike.
            private readonly double OpenUp()
            {
                var most = 0.0;
                foreach (var throttle in _throttles)
                {
                    most = math.max(most, throttle);
                }
                if (most <= 0)
                {
                    return 1;
                }
                foreach (ref var throttle in _throttles)
                {
                    throttle /= most;
                }
                return 1 / most;
            }
        }
    }
}
