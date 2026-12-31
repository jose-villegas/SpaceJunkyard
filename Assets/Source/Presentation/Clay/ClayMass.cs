using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Clay
{
    // Measures clay by the distance to its surface alone, so clay that a player has shaped can be measured the same way.
    internal static class ClayMass
    {
        // Enough to tell how much of a part is hidden to within 3 %.
        internal const int Points = 256;
        private const int Tries = 20000;
        // Along its longest side.
        private const int Cells = 32;
        private const float Exact = 10000;

        // The centre of mass of the clay in a box with this half size.
        internal static float3 Middle(Func<float3, float> distance, float3 half)
        {
            var step = 2 * math.cmax(half) / Cells;
            if (step <= 0)
            {
                return 0;
            }
            var count = (int3)math.ceil(2 * half / step);
            var (sum, mass) = (float3.zero, 0f);
            for (var i = 0; i < count.x * count.y * count.z; i++)
            {
                var cell = new int3(i % count.x, i / count.x % count.y, i / count.x / count.y);
                var point = ((float3)cell + 0.5f - (float3)count / 2) * step;
                var share = Share(distance(point), step);
                sum += share * point;
                mass += share;
            }
            // Rounding would move it a little to one side.
            return mass > 0 ? math.round(Exact * sum / mass) / Exact + 0f : 0;
        }

        // Points spread evenly through the clay, always the same ones, and how wide the clay is that each of them stands for.
        internal static List<float3> Spread(Func<float3, float> distance, float3 half, out float grain)
        {
            var points = new List<float3>(Points);
            var tries = 0;
            while (tries < Tries && points.Count < Points)
            {
                tries++;
                // Steps by these shares of a box fill it evenly, however many they are.
                var point = (2 * math.frac(new float3(0.8191725f, 0.6710436f, 0.5497005f) * tries + 0.5f) - 1) * half;
                if (distance(point) <= 0)
                {
                    points.Add(point);
                }
            }
            grain = math.max(math.pow(8 * half.x * half.y * half.z / tries, 1 / 3f), 1e-4f);
            return points;
        }

        // How much of the clay around a point is on this side of a surface so far away. All or nothing would jump.
        internal static float Share(float distance, float grain)
        {
            return math.saturate(0.5f - distance / grain);
        }
    }
}
