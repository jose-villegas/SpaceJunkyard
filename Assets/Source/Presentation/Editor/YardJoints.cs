using System.Collections.Generic;
using System.Linq;
using SpaceJunkyard.Presentation.Clay;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Editor
{
    // One solid of a part that lies in a yard. Cuts count as filled, as everywhere with solids.
    internal readonly struct YardSolid
    {
        private readonly float3 _center;
        // From the yard's axes to the solid's own.
        private readonly float3x3 _own;
        private readonly float3 _inner;
        private readonly float _disc;
        private readonly float _radius;

        internal readonly int Entry;
        internal readonly float3 Least;
        internal readonly float3 Most;

        internal float3 Middle => _center;

        internal YardSolid(SolidPart solid, float3 at, float3x3 turn, float scale, int entry)
        {
            _center = at + math.mul(turn, solid.Center * scale);
            _own = math.transpose(turn);
            (_inner, _disc, _radius, Entry) = (solid.Inner * scale, solid.Disc * scale, solid.Radius * scale, entry);
            var half = _inner + new float3(0, _disc, _disc);
            var reach = math.abs(turn.c0) * half.x + math.abs(turn.c1) * half.y + math.abs(turn.c2) * half.z + _radius;
            (Least, Most) = (_center - reach, _center + reach);
        }

        // The point of the solid that is nearest to this one.
        internal float3 Nearest(float3 point)
        {
            var own = math.mul(_own, point - _center);
            var core = math.clamp(own, -_inner, _inner);
            if (_disc > 0)
            {
                core.yz = own.yz * math.min(1, _disc / math.max(math.length(own.yz), _disc));
            }
            var off = own - core;
            var far = math.length(off);
            return far <= _radius ? point : _center + math.mul(math.transpose(_own), core + off * (_radius / far));
        }
    }

    // Finds what touches what.
    internal static class YardJoints
    {
        // Closer than this counts as touching. It is far less than a pixel of the picture.
        private const float Touch = 0.004f;
        private const float Still = 0.0000001f;
        private const int Tries = 400;

        // The solids that do not hang on the largest heap, one entry for each heap of them.
        internal static IEnumerable<(int Entry, int Count)> Loose(IReadOnlyList<YardSolid> solids)
        {
            var order = Enumerable.Range(0, solids.Count).OrderBy(i => solids[i].Least.x).ToArray();
            var heaps = Enumerable.Range(0, solids.Count).ToArray();
            for (var i = 0; i < order.Length; i++)
            {
                var one = solids[order[i]];
                for (var j = i + 1; j < order.Length && solids[order[j]].Least.x <= one.Most.x + Touch; j++)
                {
                    var (mine, other) = (Heap(heaps, order[i]), Heap(heaps, order[j]));
                    if (mine != other && Touches(one, solids[order[j]]))
                    {
                        heaps[other] = mine;
                    }
                }
            }
            return Enumerable.Range(0, solids.Count).GroupBy(i => Heap(heaps, i)).OrderByDescending(heap => heap.Count()).Skip(1)
                .Select(heap => (solids[heap.First()].Entry, heap.Count()));
        }

        private static int Heap(int[] heaps, int solid)
        {
            while (heaps[solid] != solid)
            {
                heaps[solid] = heaps[heaps[solid]];
                solid = heaps[solid];
            }
            return solid;
        }

        // Goes to and fro between the two until it stands still. Both are convex, so that is where they are closest.
        private static bool Touches(in YardSolid one, in YardSolid other)
        {
            if (math.any(one.Least > other.Most + Touch) || math.any(other.Least > one.Most + Touch))
            {
                return false;
            }
            var point = other.Middle;
            for (var i = 0; i < Tries; i++)
            {
                var here = one.Nearest(point);
                var there = other.Nearest(here);
                if (math.distance(here, there) <= Touch)
                {
                    return true;
                }
                if (math.distance(there, point) < Still)
                {
                    return false;
                }
                point = there;
            }
            return false;
        }
    }
}
