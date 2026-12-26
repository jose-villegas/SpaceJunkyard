using System;

namespace SpaceJunkyard.Presentation.Editor
{
    // What a planet looks like, as it is saved. Lengths are in units of the world and measured along the ground. A place is a
    // latitude and a longitude in degrees. A field that is missing means zero.
    [Serializable]
    internal sealed class PlanetDefinition
    {
        // Goes up when old games could misread a definition. Not the version of the bake, which is the importer's.
        internal const int CurrentVersion = 1;
        // The Earth has 13 KB.
        internal const int MostBytes = 32 * 1024;
        internal const int MostShapes = 256;
        internal const int MostLumps = 128;

        public int Version;
        // For ever, as with parts.
        public string Id;
        // Diameter at sea level.
        public double Ball;
        public PlanetLook Look;
        // Shapes of one tag melt together in this order.
        public PlanetShape[] Shapes;
        public PlanetLump[] Clouds;

        // Throws a FormatException that says what is wrong.
        internal static PlanetDefinition Read(string text)
        {
            return DefinitionFields.Read<PlanetDefinition>(text, "planet", CurrentVersion, MostBytes, Most);
        }

        private static int Most(Type entry)
        {
            return entry == typeof(PlanetShape) ? MostShapes : entry == typeof(PlanetLump) ? MostLumps : 2;
        }
    }

    [Serializable]
    internal sealed class PlanetLook
    {
        // How far edges stray from the plain shapes, and how fine that is.
        public double Wobble;
        public double WobbleScale;
        // How high the slab of the land stands, how far its edge is rounded, and how much more it rises inland.
        public double LandHigh;
        public double LandRound;
        public double LandRise;
        public double LandDents;
        // Woods and dry land keep this far from the coast.
        public double Beach;
        public double WoodHigh;
        public double DryHigh;
        public double IceHigh;
        // 0 is a round hill, 1 a cone.
        public double Peak;
    }

    [Serializable]
    internal sealed class PlanetShape
    {
        // Continent, wood, dry, ice or mountain.
        public string Tag;
        // Empty, or cut to take away from the shapes of its tag before it.
        public string Does;
        public double[] Place;
        // The other end, for a long shape.
        public double[] To;
        // Its width.
        public double Size;
        // How far it melts into the others.
        public double Soft;
        // Of a mountain.
        public double High;
    }

    // Lumps with the same bank melt into one cloud.
    [Serializable]
    internal sealed class PlanetLump
    {
        public int Bank;
        public double[] Place;
        public double Size;
        // Its middle above the sea.
        public double Up;
    }
}
