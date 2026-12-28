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
            return Search(a, placeA, b, placeB, reach, reach, ref work, out pointA, out pointB);
        }

        // The thickness of the clay that two parts share: across the largest ball that fits into both. Below zero it is the
        // gap between them. It changes by no more than the way a part moves, and along a straight way it never grows again
        // once it has shrunk. Not for parts with a cut or in a bowl.
        internal static float Depth(in SolidPart a, in ClayPiece placeA, in SolidPart b, in ClayPiece placeB, ref ContactWork work)
        {
            // A ball no rounder than the edges of both parts fits as deep as their rounded surfaces overlap.
            var rounded = 2 * math.min(a.Radius, b.Radius);
            var gap = Gap(a, placeA, b, placeB, ref work, out _);
            if (-gap < rounded)
            {
                return -gap;
            }
            // A larger one fits where its middle is in both parts without a layer as thick as its radius. From the largest
            // that fits into either, the size comes down by as much as it has to at least, so it never gets too small.
            var size = math.min(a.Thickness(), b.Thickness());
            for (var i = 0; i < 16 && size > rounded; i++)
            {
                gap = Gap(a.Shrunk(size / 2), placeA, b.Shrunk(size / 2), placeB, ref work, out var way);
                if (gap <= 2 * Met)
                {
                    return size;
                }
                size -= 2 * gap / (a.Loss(size / 2, placeA, way) + b.Loss(size / 2, placeB, way));
            }
            return math.max(size, rounded);
        }

        // The middle of the clay that two parts share, as thick as Depth found it.
        internal static float3 Middle(in SolidPart a, in ClayPiece placeA, in SolidPart b, in ClayPiece placeB, float depth,
            ref ContactWork work)
        {
            Meet(a.Shrunk(depth / 2), placeA, b.Shrunk(depth / 2), placeB, 0, ref work, out var pointA, out var pointB);
            return (pointA + pointB) / 2;
        }

        // Whether two parts share clay at least this thick. Takes cuts as they are.
        internal static bool Share(in SolidPart a, in ClayPiece placeA, in SolidPart b, in ClayPiece placeB, float depth,
            ref ContactWork work)
        {
            return math.min(a.Thickness(), b.Thickness()) > depth &&
                Meet(a.Shrunk(depth / 2), placeA, b.Shrunk(depth / 2), placeB, 0, ref work, out _, out _);
        }

        // Across the largest ball that fits into the part.
        internal readonly float Thickness()
        {
            var across = Inner;
            across[DiscAxis] = float.MaxValue;
            var thickness = 2 * (Radius + math.min(Inner[DiscAxis], Disc + math.cmin(across)));
            return Cut.x == Cut.y ? thickness : math.min(thickness, Cut.y - Cut.x);
        }

        // Half the box around the part along the axes of the ship, without its cut.
        internal readonly float3 Extents(quaternion rotation)
        {
            var axes = math.transpose(new float3x3(rotation));
            var extents = new float3();
            for (var i = 0; i < 3; i++)
            {
                var across = axes[i];
                across[DiscAxis] = 0;
                extents[i] = math.dot(math.abs(axes[i]), Inner) + Disc * math.length(across) + Radius;
            }
            return extents;
        }

        // What is left without a layer this thick. Never more than half the thickness.
        private readonly SolidPart Shrunk(float layer)
        {
            var part = this;
            var core = math.max(layer - Radius, 0);
            part.Radius = math.max(Radius - layer, 0);
            part.Disc = math.max(Disc - core, 0);
            var less = new float3(math.max(core - Disc, 0));
            less[DiscAxis] = core;
            part.Inner = math.max(Inner - less, 0);
            part.Cut += Cut.x == Cut.y ? 0 : new float2(layer, -layer);
            return part;
        }

        // How fast the part draws back in a direction while that layer grows.
        private readonly float Loss(float layer, in ClayPiece place, float3 direction)
        {
            var core = layer - Radius;
            if (core <= 0)
            {
                return 1;
            }
            var way = math.abs(math.rotate(math.conjugate(place.Rotation), direction));
            var along = way[DiscAxis];
            way[DiscAxis] = 0;
            return along + (core < Disc ? math.length(way) : math.csum(way));
        }

        // How far apart two parts are, and which way. Where they overlap, only how far their margins do, and no way once
        // their cores meet.
        private static float Gap(in SolidPart a, in ClayPiece placeA, in SolidPart b, in ClayPiece placeB, ref ContactWork work,
            out float3 way)
        {
            var margin = a.Margin() + b.Margin();
            way = 0;
            if (Search(a, placeA, b, placeB, -margin, float.MaxValue, ref work, out var pointA, out var pointB))
            {
                return -margin;
            }
            way = math.normalizesafe(pointA - pointB);
            return math.distance(pointA, pointB) - margin;
        }

        // Gives up once the gap is proven to be longer than this. If the parts do not come within reach, the points are the
        // closest ones without the margins, as far as the search went.
        private static bool Search(in SolidPart a, in ClayPiece placeA, in SolidPart b, in ClayPiece placeB, float reach,
            float longest, ref ContactWork work, out float3 pointA, out float3 pointB)
        {
            // Measured from the first solid, so that places far out lose no precision.
            var (here, there) = (placeA, placeB);
            here.Center = 0;
            there.Center -= placeA.Center;
            var meet = Search(a, here, b, there, reach, longest, ref work, out pointA, out pointB, a.Margin() + b.Margin());
            pointA += placeA.Center;
            pointB += placeA.Center;
            return meet;
        }

        private static bool Search(in SolidPart a, in ClayPiece placeA, in SolidPart b, in ClayPiece placeB, float reach,
            float longest, ref ContactWork work, out float3 pointA, out float3 pointB, float margin)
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
                if (corners.IsFull())
                {
                    // Too flat for rounding to tell that nothing is left between them, so one of its sides decides.
                    between = corners.ClosestSide(out pointA, out pointB);
                    continue;
                }
                shortest = math.min(shortest, length - margin);
                var direction = between / length;
                var nextA = a.Farthest(placeA, -direction);
                var nextB = b.Farthest(placeB, direction);
                proven = math.max(proven, math.dot(direction, nextA - nextB) - margin);
                if (proven > longest || length - margin - proven <= Met)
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

            internal readonly bool IsFull()
            {
                return _count == 4;
            }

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
                return Keep(gaps, weights, out a, out b);
            }

            // The same for four pairs that hold no place where the parts meet.
            internal float3 ClosestSide(out float3 a, out float3 b)
            {
                var gaps = _a - _b;
                return Keep(gaps, Side(gaps), out a, out b);
            }

            private float3 Keep(in float3x4 gaps, float4 weights, out float3 a, out float3 b)
            {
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
                return Side(gaps);
            }

            private static float4 Side(in float3x4 gaps)
            {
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
