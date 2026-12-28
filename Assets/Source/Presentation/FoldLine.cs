using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation
{
    internal interface IFoldClay
    {
        float Distance(float3 point);
    }

    // What the copies of a part stand around: a line through the middle of the clay, worked out near the place of the part.
    // So it also follows an arm that points elsewhere.
    internal struct FoldLine
    {
        // The largest ball that touches the place from inside is found in steps of this size, and may be this much too large.
        private const float Step = 0.02f;
        private const float Slack = 0.01f;
        private const float Largest = 3;
        // The clay is as long as it is within this many widths of that ball.
        private const float Wide = 1.7f;
        // Points on each side of the middle of it.
        private const int Fine = 4;
        private const int Rounds = 4;
        private const int Rays = 16;
        // The cosine of 30 degrees. The cabin makes the line lean, but engines and tanks have to stay straight.
        private const float Straight = 0.866f;

        // From the nose to the tail.
        internal static readonly float3 Along = new(1, 0, 0);

        internal float3 Point;
        internal float3 Way;

        internal static FoldLine Near<T>(in T clay, float3 place) where T : struct, IFoldClay
        {
            var inwards = -Slope(clay, place);
            var room = Step;
            while (room < Largest && -clay.Distance(place + (room + Step) * inwards) >= room + Step - Slack)
            {
                room += Step;
            }
            var home = place + room * inwards;
            var line = new FoldLine { Point = home };
            for (var i = 0; i < Rounds; i++)
            {
                var longest = Longest(clay, line.Point, 2 * Wide * room);
                line.Way = math.abs(longest.x) > Straight ? Along : longest;
                // It never wanders along the clay, or many places would share one middle.
                line.Point -= math.dot(line.Point - home, line.Way) * line.Way;
                line.Point = Middle(clay, line);
            }
            return line;
        }

        // How far a point is from the line, and in which direction.
        internal readonly float3 Off(float3 point)
        {
            return point - Point - math.dot(point - Point, Way) * Way;
        }

        // From inside the clay to where it ends.
        internal static float Exit<T>(in T clay, float3 from, float3 way) where T : struct, IFoldClay
        {
            var at = 0f;
            for (var i = 0; i < 64; i++)
            {
                var depth = -clay.Distance(from + at * way);
                if (depth < 0.004f)
                {
                    break;
                }
                at += math.max(0.9f * depth, 0.006f);
            }
            return at;
        }

        // Of the slice square to the line. Weighed by area, so a thin fin hardly counts.
        private static float3 Middle<T>(in T clay, in FoldLine line) where T : struct, IFoldClay
        {
            var side = math.normalize(math.cross(line.Way, math.abs(line.Way.y) < 0.9f ? math.up() : new float3(1, 0, 0)));
            var (sum, area) = (float3.zero, 0f);
            for (var i = 0; i < Rays; i++)
            {
                var way = math.rotate(quaternion.AxisAngle(line.Way, i * 2 * math.PI / Rays), side);
                var length = Exit(clay, line.Point, way);
                sum += length * length * length * 2 / 3 * way;
                area += length * length;
            }
            return line.Point + (area > 0 ? sum / area : 0);
        }

        // The direction in which the clay in this ball is the longest.
        private static float3 Longest<T>(in T clay, float3 middle, float radius) where T : struct, IFoldClay
        {
            var (count, sum, spread) = (0, float3.zero, float3x3.zero);
            for (var x = -Fine; x <= Fine; x++)
            {
                for (var y = -Fine; y <= Fine; y++)
                {
                    for (var z = -Fine; z <= Fine; z++)
                    {
                        var arm = new float3(x, y, z) / Fine;
                        if (math.lengthsq(arm) <= 1.07f && clay.Distance(middle + radius * arm) < 0)
                        {
                            count++;
                            sum += arm;
                            spread += new float3x3(arm * arm.x, arm * arm.y, arm * arm.z);
                        }
                    }
                }
            }
            if (count < 4)
            {
                return Along;
            }
            sum /= count;
            spread = spread / count - new float3x3(sum * sum.x, sum * sum.y, sum * sum.z);
            // Multiplied by itself often enough, only the longest direction is left.
            for (var i = 0; i < 6; i++)
            {
                spread = math.mul(spread, spread);
                spread /= math.max(spread.c0.x + spread.c1.y + spread.c2.z, float.Epsilon);
            }
            var longest = spread.c0.x >= math.max(spread.c1.y, spread.c2.z) ? spread.c0 : spread.c1.y >= spread.c2.z ? spread.c1 : spread.c2;
            return math.normalizesafe(longest, Along);
        }

        private static float3 Slope<T>(in T clay, float3 point) where T : struct, IFoldClay
        {
            var slope = float3.zero;
            for (var i = 0; i < 3; i++)
            {
                var step = float3.zero;
                step[i] = 0.004f;
                slope[i] = clay.Distance(point + step) - clay.Distance(point - step);
            }
            return math.normalizesafe(slope, math.up());
        }
    }

    // That line for all places on the command hull with its cabin and fin, worked out once. There it always runs along the
    // ship, and only its height changes.
    internal struct CoreLine
    {
        // All that a list of 128 bytes holds.
        private const int Count = 31;
        // The very ends of the hull have no slice.
        private const float Inset = 0.05f;
        // So often each height moves to between its neighbours, as copies would hop where the cabin ends.
        private const int Smooth = 6;

        private static CoreLine _ship;
        private static bool _found;

        private FixedList128Bytes<float> _heights;
        private float _low;
        private float _step;

        internal static CoreLine Ship
        {
            get
            {
                if (!_found)
                {
                    using var result = new NativeReference<CoreLine>(Allocator.TempJob);
                    new LineJob { Result = result }.Run();
                    (_ship, _found) = (result.Value, true);
                }
                return _ship;
            }
        }

        // Beyond the nose and the tail it goes on as it ends there.
        internal readonly FoldLine At(float3 place)
        {
            var at = math.clamp((place.x - _low) / _step, 0, Count - 1);
            var index = math.min((int)at, Count - 2);
            var height = math.lerp(_heights[index], _heights[index + 1], at - index);
            return new FoldLine { Point = new float3(place.x, height, 0), Way = FoldLine.Along };
        }

        private static CoreLine Find()
        {
            var clay = new Core();
            var half = ClayField.HullBlock.x + ClayField.HullBlock.w - Inset;
            var line = new CoreLine { _low = ClayField.HullCenter.x - half, _step = 2 * half / (Count - 1) };
            for (var i = 0; i < Count; i++)
            {
                var inside = ClayField.HullCenter;
                inside.x = line._low + i * line._step;
                var side = new float3(0, 0, 1);
                line._heights.Add(FoldLine.Near(clay, inside + FoldLine.Exit(clay, inside, side) * side).Point.y);
            }
            for (var i = 0; i < Smooth; i++)
            {
                var last = line._heights[0];
                for (var j = 1; j < Count - 1; j++)
                {
                    var next = (last + 2 * line._heights[j] + line._heights[j + 1]) / 4;
                    (last, line._heights[j]) = (line._heights[j], next);
                }
            }
            return line;
        }

        // Nothing that the player adds moves the line.
        private struct Core : IFoldClay
        {
            public float Distance(float3 point)
            {
                return math.min(ShipSolid.Hull.Distance(point), math.min(ShipSolid.Deck.Distance(point), ShipSolid.Fin.Distance(point)));
            }
        }

        [BurstCompile]
        private struct LineJob : IJob
        {
            internal NativeReference<CoreLine> Result;

            public void Execute()
            {
                Result.Value = Find();
            }
        }
    }
}