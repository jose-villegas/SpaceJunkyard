using System;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation
{
    // What it took to compare solids. Undecided counts searches that ended before they could tell.
    internal struct ContactWork
    {
        internal int Steps;
        internal int Undecided;
    }

    // A convex part of a ship solid along the solid's own axes: a block or a disc with everything within a radius of it,
    // or a slab cut from one.
    [Serializable]
    internal struct SolidPart
    {
        // The bounds on a gap have met when they are this close.
        private const float Met = 0.0001f;
        // Rounding may keep them from meeting. Between bounds this close either answer is within the tolerance.
        private const float Enough = ShipSolid.Tolerance / 2;

        public float3 Center;
        public float3 Inner;
        public float Radius;
        // Widens the block to a disc of this radius across the axis, x or y.
        public float Disc;
        public int DiscAxis;
        // Keeps only what lies between these places along the axis. No cut where they are equal.
        public float2 Cut;
        public int CutAxis;
        // A box in a collector's bowl, where only what the collector fills counts. Keeps what lies past a plane.
        public bool Hollow;
        public float3 Out;
        public float Past;

        internal readonly SolidPart Slab(int axis, float2 between)
        {
            var slab = this;
            slab.CutAxis = axis;
            slab.Cut = between;
            return slab;
        }

        // Whether two parts come within reach. Two points in the parts prove it, a plane between them disproves it, and
        // the search for the closest points goes on until one of them does or the two agree.
        internal static bool Meet(in SolidPart a, in ClayPiece placeA, in SolidPart b, in ClayPiece placeB, float reach,
            ref ContactWork work, out float3 pointA, out float3 pointB)
        {
            // Measured from the first solid, so that places far out lose no precision.
            var (here, there) = (placeA, placeB);
            here.Center = 0;
            there.Center -= placeA.Center;
            var meet = Meet(a, here, b, there, reach, ref work, out pointA, out pointB, a.Margin() + b.Margin());
            pointA += placeA.Center;
            pointB += placeA.Center;
            return meet;
        }

        private static bool Meet(in SolidPart a, in ClayPiece placeA, in SolidPart b, in ClayPiece placeB, float reach,
            ref ContactWork work, out float3 pointA, out float3 pointB, float margin)
        {
            var corners = new Corners();
            var towards = placeB.Center + math.rotate(placeB.Rotation, b.Center) - math.rotate(placeA.Rotation, a.Center);
            corners.Add(a.Farthest(placeA, math.normalizesafe(towards)), b.Farthest(placeB, -math.normalizesafe(towards)));
            var between = corners.Closest(out pointA, out pointB);
            // The gap is never less than proven nor more than shortest.
            var proven = -margin;
            var shortest = float.MaxValue;
            for (var i = 0; i < 64; i++)
            {
                work.Steps++;
                var length = math.length(between);
                if (length <= margin + reach || length < Met)
                {
                    // Out from the inner points to the surfaces, as far as the parts do not overlap.
                    var way = between / math.max(length, Met);
                    pointA -= way * math.min(a.Margin(), length);
                    pointB += way * math.min(b.Margin(), math.max(length - a.Margin(), 0));
                    return true;
                }
                shortest = math.min(shortest, length - margin);
                var direction = between / length;
                var nextA = a.Farthest(placeA, -direction);
                var nextB = b.Farthest(placeB, direction);
                proven = math.max(proven, math.dot(direction, nextA - nextB) - margin);
                if (proven > reach || length - margin - proven <= Met)
                {
                    return false;
                }
                corners.Add(nextA, nextB);
                // Rounding can make a step longer than the one before, and the next ones still close in.
                var closer = corners.Closest(out pointA, out pointB);
                if (math.all(closer == between))
                {
                    if (shortest - proven <= Enough)
                    {
                        return false;
                    }
                    // Stuck on corners that rounding cannot tell apart, so start again from the last ones.
                    corners = new Corners();
                    corners.Add(nextA, nextB);
                    closer = corners.Closest(out pointA, out pointB);
                }
                between = closer;
            }
            // With the two bounds close enough, the gap is past the reach to within the tolerance. Otherwise nothing shows
            // that the parts hold, so they do not, but it counts.
            work.Undecided += shortest - proven > Enough ? 1 : 0;
            return false;
        }

        // A cut leaves edges that no radius goes round.
        private readonly float Margin()
        {
            return Cut.x == Cut.y ? Radius : 0;
        }

        // The point farthest in a direction, not counting the margin.
        private readonly float3 Farthest(in ClayPiece place, float3 direction)
        {
            var way = math.rotate(math.conjugate(place.Rotation), direction);
            var point = math.select(-Inner, Inner, way >= 0);
            if (Disc > 0)
            {
                var across = way;
                across[DiscAxis] = 0;
                point += Disc * math.normalizesafe(across);
            }
            if (Cut.x != Cut.y)
            {
                var round = point + Radius * way;
                var kept = math.clamp(round[CutAxis], Cut.x, Cut.y);
                if (kept != round[CutAxis])
                {
                    // On the face of the cut, which the radius reaches less far across near the ends.
                    var past = math.max(math.abs(kept) - Inner[CutAxis], 0);
                    var across = way;
                    across[CutAxis] = 0;
                    round = point + math.sqrt(math.max(Radius * Radius - past * past, 0)) * math.normalizesafe(across);
                    round[CutAxis] = kept;
                }
                point = round;
            }
            if (Hollow)
            {
                point = Beyond(point, way);
            }
            return place.Center + math.rotate(place.Rotation, Center + point);
        }

        // From a corner of the box to its plane, along the edges that lose the least on the way.
        private readonly float3 Beyond(float3 point, float3 way)
        {
            var missing = Past - math.dot(Out, Center + point);
            // Edges that lead towards the plane.
            var left = Out * point < 0;
            while (missing > 0 && math.any(left))
            {
                var loss = math.select(float.MaxValue, math.abs(way) / math.max(math.abs(Out), 1e-9f), left);
                var axis = loss.x <= math.cmin(loss.yz) ? 0 : loss.y <= loss.z ? 1 : 2;
                var step = math.min(2 * Inner[axis], missing / math.abs(Out[axis]));
                point[axis] += math.sign(Out[axis]) * step;
                missing -= step * math.abs(Out[axis]);
                left[axis] = false;
            }
            return point;
        }

        // Up to four pairs of points, one in each part. The closest place between the parts so far lies among them.
        private struct Corners
        {
            private float3x4 _a;
            private float3x4 _b;
            private int _count;

            internal void Add(float3 a, float3 b)
            {
                _a[_count] = a;
                _b[_count++] = b;
            }

            // The shortest way from the second part to the first. Drops the corners that it does not need.
            internal float3 Closest(out float3 a, out float3 b)
            {
                var gaps = _a - _b;
                var weights = _count switch
                {
                    1 => new float4(1, 0, 0, 0),
                    2 => Edge(gaps, 0, 1),
                    3 => Face(gaps, 0, 1, 2),
                    _ => Inside(gaps)
                };
                var count = 0;
                (a, b) = (float3.zero, float3.zero);
                var kept = this;
                for (var i = 0; i < _count; i++)
                {
                    if (weights[i] > 0)
                    {
                        a += weights[i] * _a[i];
                        b += weights[i] * _b[i];
                        (kept._a[count], kept._b[count]) = (_a[i], _b[i]);
                        count++;
                    }
                }
                kept._count = count;
                this = kept;
                // The points themselves lose more to rounding than the gaps between the corners.
                return math.mul(gaps, weights);
            }

            private static float4 Edge(in float3x4 gaps, int i, int j)
            {
                var along = gaps[j] - gaps[i];
                var share = math.saturate(-math.dot(gaps[i], along) / math.max(math.lengthsq(along), 1e-20f));
                var weights = float4.zero;
                weights[i] = 1 - share;
                weights[j] = share;
                return weights;
            }

            private static float4 Face(in float3x4 gaps, int i, int j, int k)
            {
                var normal = math.cross(gaps[j] - gaps[i], gaps[k] - gaps[i]);
                var weights = float4.zero;
                weights[i] = math.dot(normal, math.cross(gaps[j], gaps[k]));
                weights[j] = math.dot(normal, math.cross(gaps[k], gaps[i]));
                weights[k] = math.dot(normal, math.cross(gaps[i], gaps[j]));
                var sum = math.csum(weights);
                if (sum > 1e-20f && math.all(weights >= 0))
                {
                    return weights / sum;
                }
                return Nearer(gaps, Nearer(gaps, Edge(gaps, i, j), Edge(gaps, j, k)), Edge(gaps, k, i));
            }

            private static float4 Inside(in float3x4 gaps)
            {
                var weights = new float4(
                    math.dot(gaps.c1, math.cross(gaps.c3, gaps.c2)), math.dot(gaps.c0, math.cross(gaps.c2, gaps.c3)),
                    math.dot(gaps.c0, math.cross(gaps.c3, gaps.c1)), math.dot(gaps.c0, math.cross(gaps.c1, gaps.c2)));
                var sum = math.csum(weights);
                if (math.abs(sum) > 1e-20f && math.all(weights / sum >= 0))
                {
                    return weights / sum;
                }
                return Nearer(gaps, Nearer(gaps, Face(gaps, 0, 1, 2), Face(gaps, 0, 1, 3)),
                    Nearer(gaps, Face(gaps, 0, 2, 3), Face(gaps, 1, 2, 3)));
            }

            private static float4 Nearer(in float3x4 gaps, float4 one, float4 other)
            {
                return math.lengthsq(math.mul(gaps, one)) <= math.lengthsq(math.mul(gaps, other)) ? one : other;
            }
        }
    }
}
