using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SpaceJunkyard.Presentation.Editor
{
    // What a part looks like, as it is saved: one format for the parts of the game and those that players will sculpt.
    // Lengths are in yard units and sizes are full sizes, along the part's own axes: x along it, y up. Doubles, so that each
    // number is rounded only once. A field that is missing, zero or empty means its default. Whatever this game does not
    // know is refused by name, never skipped.
    [Serializable]
    internal sealed class PartDefinition
    {
        // Goes up when old games could misread a definition. Not the version of the bake, which is the importer's.
        internal const int CurrentVersion = 1;
        // The longest definition of ours has 2.6 KB. This leaves room and keeps a ship with many different parts small.
        internal const int MostBytes = 8 * 1024;

        public int Version;
        // For ever: designs and saved games name their parts by it. One that is renamed or gone keeps them from opening.
        public string Id;
        // Hull for the one part that all others hang on. It never moves, so it may be larger than they.
        public string Role;
        public string Color;
        // The first one is the body. The others join it in this order.
        public DefinitionShape[] Shapes;
        public DefinitionStamp[] Stamps;
        // Where the exhaust of an engine leaves it, along x.
        public double[] Flame;
        // Which way it points away from what it stands on, and which way its front looks. All but the hull have both.
        public double[] Out;
        public double[] Front;
        // The point that lies level with the clay it stands on, so what is below it sinks in. The middle if missing.
        public double[] Pivot;
        // How far along x a long part can touch with an end instead: one below zero, one above, or both.
        public double[] Ends;
        // What moves on the clay. Only parts of the game have one.
        public DefinitionRig Rig;

        // Throws a FormatException that says what is wrong.
        internal static PartDefinition Read(string text)
        {
            if (Encoding.UTF8.GetByteCount(text) > MostBytes)
            {
                throw new FormatException($"The part definition is longer than {MostBytes / 1024} KB.");
            }
            var fields = DefinitionText.Read(text) as Dictionary<string, object> ?? throw new FormatException("A part definition starts with a brace.");
            // First, because a newer definition may have fields that this game does not know.
            var version = fields.TryGetValue(nameof(Version), out var given) ? given : 0;
            if (version is not int)
            {
                throw new FormatException("The Version is a whole number.");
            }
            if (version is not CurrentVersion)
            {
                throw new FormatException($"This game reads part definitions of version {CurrentVersion}, not {version}.");
            }
            return (PartDefinition)Fill(typeof(PartDefinition), fields, "");
        }

        private static object Fill(Type type, Dictionary<string, object> fields, string where)
        {
            var target = Activator.CreateInstance(type);
            foreach (var (name, value) in fields)
            {
                var field = type.GetField(name) ?? throw new FormatException($"This game does not know the field {where}{name}.");
                field.SetValue(target, Fit(field.FieldType, value, where + name));
            }
            return target;
        }

        private static object Fit(Type type, object value, string where)
        {
            switch (value)
            {
                case List<object> items when type.IsArray:
                    var entry = type.GetElementType()!;
                    var most = entry == typeof(DefinitionShape) ? PartBake.MostShapes : entry == typeof(DefinitionStamp) ? PartBake.MostStamps : 3;
                    if (items.Count > most)
                    {
                        throw new FormatException($"{where} has {items.Count} entries. {most} is the most.");
                    }
                    var array = Array.CreateInstance(entry, items.Count);
                    for (var i = 0; i < items.Count; i++)
                    {
                        array.SetValue(Fit(entry, items[i], $"{where}[{i}]"), i);
                    }
                    return array;
                case Dictionary<string, object> fields when type.IsClass && type.Namespace == typeof(PartDefinition).Namespace:
                    return Fill(type, fields, where + ".");
                case int number when type == typeof(double):
                    return (double)number;
                default:
                    return value.GetType() == type ? value : throw new FormatException($"{where} is not what belongs there.");
            }
        }
    }

    [Serializable]
    internal sealed class DefinitionRig
    {
        public string Name;
        // Where it is hung up, straight out from the middle of the part.
        public double[] Place;
    }

    [Serializable]
    internal sealed class DefinitionShape
    {
        // Box, ball, or capsule, cylinder and ring along x.
        public string Shape;
        // Add, unless it says cut or melt.
        public string Does;
        public double[] Place;
        // Three sizes of a box, the width of a ball, length and width of a capsule or a cylinder, or width and thickness of
        // a ring.
        public double[] Size;
        // Corner radius of a box or a cylinder.
        public double Round;
        // How far a melt flows, or how far the rim of a cut is rounded.
        public double Soft;
        // How many in all, this far apart along one axis, evenly around the place.
        public int Repeat;
        public double[] Step;
    }

    [Serializable]
    internal sealed class DefinitionStamp
    {
        // Band across x, cap beyond a place, or panel and circle on a face.
        public string Mark;
        // Where a cap lies: x, y, z, or -x, -y, -z.
        public string Along;
        // Only up so far. The mark shows from the height of its place on.
        public string Face;
        public double[] Place;
        public double[] Size;
        public double Round;
        // Presses a band in where it is below zero, with slopes this wide inside its edges.
        public double Depth;
        public double Soft;
        // Without one nothing is painted.
        public string Color;
        public int Repeat;
        public double[] Step;
        // The axis to show a cap at both ends of.
        public string Mirror;
    }
}
