using System;
using System.Collections.Generic;
using System.IO;
using SpaceJunkyard.Presentation.Clay;

namespace SpaceJunkyard.Presentation.Editor
{
    // Where every part of a yard lies and which of them shine, as it is saved. The picture of the yard is baked from this file
    // and the parts it names, and from nothing else. Lengths are in units of the yard, along its own axes: y up.
    [Serializable]
    internal sealed class YardDefinition
    {
        internal const int CurrentVersion = 1;
        internal const int MostBytes = 256 * 1024;
        internal const int MostParts = 1024;
        internal const int MostLamps = 128;
        // All other lists of numbers are shorter.
        internal const int RotationNumbers = 4;
        // What the file is called in messages, and how it ends.
        internal const string What = "yard";
        private const int MostColors = 32;

        public int Version;
        public string Id;
        // How far its axes are turned against the view, in degrees.
        public double Turn;
        public YardPicture Picture;
        public YardZone Zone;
        // None: light goes through empty space.
        public YardAir Air;
        // How far light goes in the clay between two turns: red, green and blue. None: it turns back at the surface.
        public double[] Clay;
        // Each one multiplies the colours of a whole part.
        public YardColor[] Tints;
        public YardColor[] Lights;
        public YardPart[] Parts;
        public YardLamp[] Lamps;
        // None: only its lamps and the planet light the yard.
        public YardOverhead Overhead;

        // Throws a FormatException that says what is wrong.
        internal static YardDefinition Read(string text)
        {
            return DefinitionFields.Read<YardDefinition>(text, What, CurrentVersion, MostBytes, Most);
        }

        // The text importer can run before the parts. Load the complete yard once they are available.
        internal static YardDefinition Load(string path, IReadOnlyDictionary<string, BakedPart> parts)
        {
            var yard = Read(File.ReadAllText(path));
            var problems = YardCheck.Problems(yard, parts);
            if (problems.Count != 0)
            {
                throw new FormatException($"{path}: {string.Join(Environment.NewLine, problems)}");
            }
            return yard;
        }

        private static int Most(Type entry)
        {
            return entry == typeof(YardPart) ? MostParts : entry == typeof(YardLamp) ? MostLamps : entry == typeof(YardColor) ? MostColors : RotationNumbers;
        }
    }

    [Serializable]
    internal sealed class YardZone
    {
        public double[] Reach;
        public double Air;
    }

    // Thin, even dust that light scatters in. It fills a box along the axes of the yard and ends at its faces, which nothing
    // shows but the light. The game never needs it: it is in the picture.
    [Serializable]
    internal sealed class YardAir
    {
        public double[] Low;
        public double[] High;
        // How much of the light scatters, and how much is lost, for each unit of the way. One over their sum is the mean
        // free path.
        public double Scattering;
        public double Absorption;
        // From -1, all light comes back, to 1, all goes on. 0 is even.
        public double Forward;
        // How far outside the ship's room, which has no dust, and how high above its lower face the dust is full.
        public double ShipFade;
        public double DeckFade;
    }

    // Which piece of the view the picture shows: its middle, and how wide and high it is.
    [Serializable]
    internal sealed class YardPicture
    {
        public double[] Middle;
        public double[] Size;
    }

    [Serializable]
    internal sealed class YardColor
    {
        public string Name;
        public double[] Color;
    }

    [Serializable]
    internal sealed class YardPart
    {
        // Of the part file. The same part can lie in any number of places.
        public string Id;
        // Only a part that a lamp names needs one.
        public string Name;
        public double[] Position;
        // A quaternion: x, y, z, w.
        public double[] Rotation;
        // How many in all, this far apart, evenly around the place. Then how many such rows.
        public int Repeat;
        public double[] Step;
        public int Rows;
        public double[] RowStep;
        // 1 if missing.
        public double Scale;
        public string Tint;
        public string Support;
        // 1 for what is askew on purpose. Everything else keeps to the axes of the yard.
        public int OffAxis;
    }

    // Makes a part shine. The light leaves its outermost shape along the part's own Out.
    [Serializable]
    internal sealed class YardLamp
    {
        public string On;
        public string Light;
        public double Strength;
        // 1 for the one that throws the ship's shadow. The game draws that shadow, so YardDock has to know where this lamp is.
        public int Key;
    }

    // A level rectangle of light that hangs high over the yard and shines straight down, held together as by the grid before a
    // studio lamp. It is no part, because it is never in sight.
    [Serializable]
    internal sealed class YardOverhead
    {
        public string Light;
        // As of a lamp: all its light together.
        public double Strength;
        public double[] Middle;
        // Along x and along z.
        public double[] Size;
        // So many degrees beside straight down it is half as bright. 60 is a lamp without a grid.
        public double Half;
    }
}
