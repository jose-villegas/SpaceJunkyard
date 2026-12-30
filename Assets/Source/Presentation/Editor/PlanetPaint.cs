using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Editor
{
    // The colours of the ground and its water, worked out once instead of in every pixel. Like PlanetHeight it only uses sums,
    // products, divisions and roots, so that it comes out the same on every machine.
    internal struct PlanetPaint
    {
        // How much of the clay shows through where all is open water. Planet.shader finds the sea by it.
        internal const float Glazed = 0.0789f;
        // How far a wood starts inside its edge, so that there is some land between it and a desert.
        private const float Gap = 0.15f;

        public float3 Sea;
        public float3 Shallow;
        public float3 Sand;
        public float3 Land;
        public float3 Wood;
        public float3 Dry;
        public float3 Rock;
        public float3 Snow;
        public float3 Ice;

        internal static PlanetPaint From(PlanetColors colors)
        {
            return new PlanetPaint
            {
                Sea = Of(colors.Sea), Shallow = Of(colors.Shallow), Sand = Of(colors.Sand), Land = Of(colors.Land), Wood = Of(colors.Wood),
                Dry = Of(colors.Dry), Rock = Of(colors.Rock), Snow = Of(colors.Snow), Ice = Of(colors.Ice)
            };

            float3 Of(double[] color)
            {
                return new float3((float)color[0], (float)color[1], (float)color[2]);
            }
        }

        // Linear colour, and in w how much of the clay is not glazed. Edges blend over this width to each side.
        public float4 At(PlanetPoint point, float edge)
        {
            var deep = -point.Land;
            // A shelf, then the deep, and a pale line where the glaze runs thin over the coast. Cold water is paler.
            var water = math.lerp(Shallow * 1.15f, Sea, math.smoothstep(0.5f, 1.3f, deep));
            water = math.lerp(water, Sea * 0.6f, math.smoothstep(1.6f, 3.4f, deep));
            water = math.lerp(water, Ice, 0.42f * math.smoothstep(-1.3f, -0.1f, point.Ice));
            water = math.lerp(water, new float3(0.8f, 0.86f, 0.8f), 0.75f * Inside(0.085f - deep, edge));
            var sea = 1 - math.max(Inside(point.Land, edge), Inside(point.Ice, edge));
            // The finish of clay is 0.64 and that of the glaze 0.3, see ShadeClay.
            return new float4(math.saturate(Cover(point, water, edge)), math.smoothstep(0.25f, 0.54f, math.lerp(0.64f, 0.3f, sea)));
        }

        // For the corners of the ground, between which colours blend: the water in two flat blues.
        public float3 Plain(PlanetPoint point, float edge)
        {
            return math.saturate(Cover(point, math.lerp(Shallow, Sea, Inside(-point.Land - 0.8f, edge)), edge));
        }

        // Land and ice over the water.
        private float3 Cover(PlanetPoint point, float3 water, float edge)
        {
            var plants = math.max(0, point.Wood + Gap) - math.max(0, point.Dry + Gap);
            var ground = math.lerp(Sand, Land, Inside(point.Land - 0.42f, edge));
            ground = math.lerp(ground, Dry, Inside(-plants - Gap, edge));
            ground = math.lerp(ground, Wood, Inside(plants - Gap, edge));
            ground = math.lerp(ground, Rock, Inside(point.Mountain - 0.1f, math.max(0.04f, edge)));
            ground = math.lerp(ground, Snow, Inside(point.Mountain - 0.5f, math.max(0.03f, edge)));
            return math.lerp(math.lerp(water, ground, Inside(point.Land, edge)), Ice, Inside(point.Ice, edge));
        }

        // As pictures store colours. The power of 1 / 2.4 is made of roots: a third, and a quarter of that.
        internal static float3 Stored(float3 color)
        {
            var third = new float3(0.6f);
            for (var i = 0; i < 9; i++)
            {
                third = (2 * third + color / (third * third)) / 3;
            }
            return math.select(1.055f * third * math.sqrt(math.sqrt(third)) - 0.055f, 12.92f * color, color <= 0.0031308f);
        }

        // 1 inside, 0 outside, over an edge this wide to each side.
        private static float Inside(float way, float edge)
        {
            return math.saturate(0.5f + way / (2 * edge));
        }
    }
}
