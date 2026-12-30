using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using UnityEditor;
using static SpaceJunkyard.Presentation.Editor.DefinitionChecks;

namespace SpaceJunkyard.Presentation.Editor
{
    // Whether a yard can be built: every part exists, every lamp is a part, nothing hangs in the air and nothing is askew by
    // accident.
    internal static class YardCheck
    {
        private const double Most = 200;
        private const string Empty = "A yard needs parts.";
        private const double LeastScale = 0.1;
        private const double MostScale = 5;
        private const int MostCopies = 64;
        private const double Rounding = 0.001;
        // The cosine of a tenth of a degree.
        private const float Straight = 0.9999985f;

        // What is wrong, in words. Nothing if the yard is fine.
        internal static List<string> Problems(YardDefinition yard, IReadOnlyDictionary<string, BakedPart> parts)
        {
            var problems = new List<string>();
            var solids = new List<YardSolid>();
            var entries = yard.Parts ?? Array.Empty<YardPart>();
            if (entries.Length == 0)
            {
                problems.Add(Empty);
                return problems;
            }
            for (var i = 0; i < entries.Length; i++)
            {
                Try(problems, $"Parts[{i}]", () => Lay(yard, entries[i], i, parts, solids));
            }
            var lamps = yard.Lamps ?? Array.Empty<YardLamp>();
            for (var i = 0; i < lamps.Length; i++)
            {
                Try(problems, $"Lamps[{i}]", () => ExpectLamp(yard, lamps[i]));
            }
            problems.AddRange(Twice(entries.Select(entry => entry.Name)).Select(name => $"Two parts are called {name}."));
            problems.AddRange(Twice(lamps.Select(lamp => lamp.On)).Select(name => $"Two lamps are on {name}."));
            Try(problems, nameof(yard.Lamps), () => Expect(lamps.Count(lamp => lamp.Key == 1) <= 1, "Only one lamp can throw the shadow of the ship."));
            problems.AddRange(YardJoints.Loose(solids).Select(loose =>
                $"Parts[{loose.Entry}]: {entries[loose.Entry].Id} hangs in the air, with {loose.Count} shapes in all."));
            return problems;
        }

        // Every part of the project by its Id, those of ships and those of the kit.
        internal static Dictionary<string, BakedPart> AllParts()
        {
            return AssetDatabase.FindAssets($"t:{nameof(BakedPart)}").Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<BakedPart>).ToDictionary(part => part.name);
        }

        private static void Try(List<string> problems, string where, Action check)
        {
            try
            {
                check();
            }
            catch (FormatException e)
            {
                problems.Add($"{where}: {e.Message}");
            }
        }

        private static IEnumerable<string> Twice(IEnumerable<string> names)
        {
            return names.Where(name => !string.IsNullOrEmpty(name)).GroupBy(name => name).Where(group => group.Count() > 1).Select(group => group.Key);
        }

        private static void ExpectLamp(YardDefinition yard, YardLamp lamp)
        {
            Expect(!string.IsNullOrEmpty(lamp.On) && yard.Parts.Any(entry => entry.Name == lamp.On), $"There is no part called {lamp.On} that could shine.");
            Expect(Knows(yard.Lights, lamp.Light), $"The yard has no light {lamp.Light}.");
            Expect(lamp.Strength > 0, "A lamp needs a Strength.");
            Expect(lamp.Key is 0 or 1, "Key is 0 or 1.");
        }

        private static bool Knows(YardColor[] colors, string name)
        {
            return colors != null && colors.Any(color => color.Name == name);
        }

        private static void Lay(YardDefinition yard, YardPart entry, int index, IReadOnlyDictionary<string, BakedPart> parts, List<YardSolid> solids)
        {
            Expect(!string.IsNullOrEmpty(entry.Id) && parts.ContainsKey(entry.Id), $"There is no part {entry.Id}.");
            Expect(string.IsNullOrEmpty(entry.Tint) || Knows(yard.Tints, entry.Tint), $"The yard has no tint {entry.Tint}.");
            var turn = Turn(entry);
            var scale = entry.Scale == 0 ? 1 : Within(entry.Scale, LeastScale, MostScale, "Scale");
            var place = Vector(entry.Position, Most, nameof(entry.Position));
            var (copies, step) = Copies(entry.Repeat, entry.Step, nameof(entry.Step));
            var (rows, rowStep) = Copies(entry.Rows, entry.RowStep, nameof(entry.RowStep));
            for (var row = 0; row < rows; row++)
            {
                for (var copy = 0; copy < copies; copy++)
                {
                    var at = place + (copy - (copies - 1) / 2f) * step + (row - (rows - 1) / 2f) * rowStep;
                    solids.AddRange(parts[entry.Id].Solids.Where(solid => !solid.Hollow).Select(solid => new YardSolid(solid, at, turn, scale, index)));
                }
            }
        }

        private static float3x3 Turn(YardPart entry)
        {
            Expect(entry.OffAxis is 0 or 1, "OffAxis is 0 or 1.");
            var numbers = entry.Rotation ?? Array.Empty<double>();
            if (numbers.Length == 0)
            {
                return float3x3.identity;
            }
            Expect(numbers.Length == YardDefinition.RotationNumbers, "A Rotation needs 4 numbers.");
            var rotation = new double4(numbers[0], numbers[1], numbers[2], numbers[3]);
            Expect(math.abs(math.length(rotation) - 1) < Rounding, "A Rotation has a length of 1.");
            var turn = new float3x3(math.normalize(new quaternion((float4)rotation)));
            var straight = math.min(math.cmax(math.abs(turn.c0)), math.min(math.cmax(math.abs(turn.c1)), math.cmax(math.abs(turn.c2))));
            Expect(entry.OffAxis == 1 || straight > Straight, "It is askew and does not say OffAxis.");
            return turn;
        }

        private static (int Copies, float3 Step) Copies(int copies, double[] step, string what)
        {
            var way = Vector(step, Most, what);
            Expect(copies is >= 0 and <= MostCopies, $"There are up to {MostCopies} copies in a row, not {copies}.");
            Expect(copies > 1 == math.any(way != 0), $"Copies need a {what}, and a {what} needs copies.");
            return (math.max(copies, 1), way);
        }
    }
}
