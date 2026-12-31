using SpaceJunkyard.Presentation.Clay;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Yard.Checks
{
    // What the copies of a part stand around near one place: a point in the middle of the clay, and the way the line runs there.
    internal struct FoldLine
    {
        // From the nose to the tail.
        internal static readonly float3 Along = new(1, 0, 0);

        internal float3 Point;
        internal float3 Way;

        // How far a point is from the line, and in which direction.
        internal readonly float3 Off(float3 point)
        {
            return point - Point - math.dot(point - Point, Way) * Way;
        }
    }

    // The line of the command hull with its cabin and fin, worked out once from all of its clay. It runs along the ship, or
    // engines would not push straight, and only its height changes: through the middle of each slice.
    internal struct CoreLine
    {
        // All that a list of 128 bytes holds. The middle one is in the middle of the hull.
        private const int Count = 31;
        // The very ends of the hull have no slice.
        private const float Inset = 0.05f;
        // Each middle is looked for this often, from the one beside it.
        private const int Rounds = 6;
        private const int Rays = 48;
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

        // The line for this place. Beyond the nose and the tail it goes on as it ends there.
        internal readonly FoldLine At(float3 place)
        {
            var at = math.clamp((place.x - _low) / _step, 0, Count - 1);
            var index = math.min((int)at, Count - 2);
            var height = math.lerp(_heights[index], _heights[index + 1], at - index);
            return new FoldLine { Point = new float3(place.x, height, 0), Way = FoldLine.Along };
        }

        private static CoreLine Find()
        {
            var half = ClayField.HullBlock.x + ClayField.HullBlock.w - Inset;
            var line = new CoreLine { _low = ClayField.HullCenter.x - half, _step = 2 * half / (Count - 1) };
            line._heights.Length = Count;
            for (var side = -1; side <= 1; side += 2)
            {
                var height = ClayField.HullCenter.y;
                for (var i = Count / 2; i >= 0 && i < Count; i += side)
                {
                    height = Middle(line._low + i * line._step, height);
                    line._heights[i] = height;
                }
            }
            for (var i = 0; i < Smooth; i++)
            {
                var last = line._heights[0];
                for (var j = 0; j < Count; j++)
                {
                    var next = (last + 2 * line._heights[j] + line._heights[math.min(j + 1, Count - 1)]) / 4;
                    (last, line._heights[j]) = (line._heights[j], next);
                }
            }
            return line;
        }

        // How high the middle of the slice here is. Weighed by area, so a thin fin hardly counts.
        private static float Middle(float x, float height)
        {
            for (var i = 0; i < Rounds; i++)
            {
                var (sum, area) = (0f, 0f);
                for (var j = 0; j < Rays; j++)
                {
                    math.sincos(j * 2 * math.PI / Rays, out var side, out var up);
                    var length = Exit(new float3(x, height, 0), new float3(0, up, side));
                    sum += length * length * length * 2 / 3 * up;
                    area += length * length;
                }
                height += area > 0 ? sum / area : 0;
            }
            return height;
        }

        // From inside the clay to where it ends.
        private static float Exit(float3 from, float3 way)
        {
            var at = 0f;
            for (var i = 0; i < 64; i++)
            {
                var point = from + at * way;
                var depth = -math.min(ShipSolid.Hull.Distance(point), math.min(ShipSolid.Deck.Distance(point), ShipSolid.Fin.Distance(point)));
                if (depth < 0.004f)
                {
                    break;
                }
                at += math.max(0.9f * depth, 0.006f);
            }
            return at;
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
