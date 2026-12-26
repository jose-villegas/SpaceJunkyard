using Unity.Collections;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Editor
{
    // A ball or a long shape on the ground, given by points at sea level.
    internal struct PlanetForm
    {
        public float3 From;
        public float3 To;
        public float Radius;
        public float Soft;
        public float High;
        public bool Long;
        public bool Cuts;
    }

    // What there is in one direction. Ways are measured along the ground to the edge and are positive inside.
    internal struct PlanetPoint
    {
        public float Height;
        public float Land;
        public float Wood;
        public float Dry;
        public float Ice;
        public float Mountain;
    }

    // The ground of a planet at any point. Only sums, products, divisions and roots, which come out the same on every machine;
    // sines and powers do not.
    internal struct PlanetHeight
    {
        private const float Far = 1000;
        private const float PatchWobble = 0.7f;
        private const float IceRound = 1.1f;
        private const float MountainMelt = 0.5f;

        [ReadOnly] public NativeArray<PlanetForm> Continents;
        [ReadOnly] public NativeArray<PlanetForm> Woods;
        [ReadOnly] public NativeArray<PlanetForm> DryLands;
        [ReadOnly] public NativeArray<PlanetForm> Ices;
        [ReadOnly] public NativeArray<PlanetForm> Mountains;
        public float Radius;
        public float Wobble;
        public float WobbleScale;
        public float LandHigh;
        public float LandRound;
        public float LandRise;
        public float LandDents;
        public float Beach;
        public float WoodHigh;
        public float DryHigh;
        public float IceHigh;
        public float Peak;

        // The direction has a length of one.
        public PlanetPoint At(float3 direction)
        {
            var place = direction * Radius;
            var coarse = Noise(place * WobbleScale) * Wobble;
            var fine = Noise(place * (WobbleScale * 2.7f) + new float3(31, 7, 3));
            var point = new PlanetPoint { Land = -(Way(Continents, place) + coarse + fine * 0.22f * Wobble) };
            var inland = math.saturate(point.Land);
            point.Height = math.max(0, LandHigh * Lip(point.Land, LandRound) + LandRise * Smooth(0, 5, point.Land) + LandDents * fine * inland);
            var stray = fine * PatchWobble + coarse * 0.4f;
            point.Wood = Patch(Woods, place, stray, point.Land);
            point.Dry = Patch(DryLands, place, stray, point.Land);
            point.Height += WoodHigh * Lip(point.Wood, 0.5f) + DryHigh * Lip(point.Dry, 0.5f);
            point.Mountain = Mountain(place, fine) * Smooth(-0.1f, 0.7f, point.Land);
            point.Height += point.Mountain;
            point.Ice = -(Way(Ices, place) + coarse * 0.5f + fine * 0.3f);
            if (point.Ice > 0)
            {
                var top = IceHigh * Lip(point.Ice, IceRound) + 0.12f * math.saturate(point.Ice) * (fine + 0.5f);
                point.Height = math.max(point.Height, top) + 0.25f * math.min(point.Height, math.max(top, 0));
            }
            return point;
        }

        private float Patch(NativeArray<PlanetForm> forms, float3 place, float stray, float land)
        {
            return math.min(-(Way(forms, place) + stray), land - Beach);
        }

        private float Mountain(float3 place, float fine)
        {
            var height = 0f;
            for (var i = 0; i < Mountains.Length; i++)
            {
                var form = Mountains[i];
                var up = math.saturate(1 - (math.distance(place, form.From) + fine * 0.22f * form.Radius) / form.Radius);
                var next = form.High * math.lerp(up * up * (3 - 2 * up), up, Peak);
                var over = math.max(0, MountainMelt - math.abs(height - next));
                height = math.max(height, next) + over * over / (4 * MountainMelt) * math.saturate(math.min(height, next) * 4);
            }
            return height;
        }

        // Negative inside. Measured straight through the ball, which is hardly shorter for shapes of this size.
        private float Way(NativeArray<PlanetForm> forms, float3 place)
        {
            var way = Far;
            for (var i = 0; i < forms.Length; i++)
            {
                var form = forms[i];
                var middle = form.From;
                if (form.Long)
                {
                    var along = form.To - form.From;
                    var share = math.saturate(math.dot(place - form.From, along) / math.lengthsq(along));
                    middle = math.normalize(form.From + along * share) * Radius;
                }
                var next = math.distance(place, middle) - form.Radius;
                way = form.Cuts ? -Melt(-way, next, form.Soft) : Melt(way, next, form.Soft);
            }
            return way;
        }

        // As in ClayField.
        internal static float Melt(float a, float b, float soft)
        {
            var over = math.max(0, soft - math.abs(a - b));
            return math.min(a, b) - over * over / math.max(4 * soft, 0.00001f);
        }

        // From 0 outside to 1 inside, over a rounded edge.
        private static float Lip(float inside, float round)
        {
            var left = 1 - math.saturate(inside / round);
            return 1 - left * left * (0.65f + 0.35f * left);
        }

        private static float Smooth(float from, float to, float at)
        {
            var share = math.saturate((at - from) / (to - from));
            return share * share * (3 - 2 * share);
        }

        private static float Noise(float3 at)
        {
            return 0.6f * Grain(at) + 0.28f * Grain(at * 2.03f + new float3(7, 3, 5)) + 0.12f * Grain(at * 4.1f + new float3(1, 9, 2));
        }

        private static float Grain(float3 at)
        {
            var low = math.floor(at);
            var cell = (int3)low;
            var share = at - low;
            share = share * share * share * (share * (share * 6 - 15) + 10);
            var x = math.lerp(
                new float4(Chance(cell), Chance(cell + new int3(0, 1, 0)), Chance(cell + new int3(0, 0, 1)), Chance(cell + new int3(0, 1, 1))),
                new float4(Chance(cell + new int3(1, 0, 0)), Chance(cell + new int3(1, 1, 0)), Chance(cell + new int3(1, 0, 1)), Chance(cell + new int3(1, 1, 1))),
                share.x);
            var y = math.lerp(x.xz, x.yw, share.y);
            return math.lerp(y.x, y.y, share.z);
        }

        // From -1 to 1. Always the same for the same cell. Changing it changes every coast.
        private static float Chance(int3 cell)
        {
            unchecked
            {
                var mixed = (uint)cell.x * 374761393u + (uint)cell.y * 668265263u + (uint)cell.z * 2147483647u;
                mixed = (mixed ^ (mixed >> 13)) * 1274126177u;
                mixed ^= mixed >> 16;
                return (mixed & 0xffffff) / 8388607.5f - 1;
            }
        }
    }
}
