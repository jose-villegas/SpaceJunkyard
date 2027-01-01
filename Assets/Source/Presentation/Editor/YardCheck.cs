using System;
using System.Collections.Generic;
using System.Linq;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Models;
using SpaceJunkyard.Presentation.Yard;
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
        private const int FullTurn = 360;
        private const string Platform = "Platform";
        private const string Arm = "Arm";
        private const string Empty = "A yard needs parts.";
        private const double LeastScale = 0.1;
        private const double MostScale = 5;
        private const int MostCopies = 64;
        private const float LeastClay = 0.002f;
        private const float MostClay = 1;
        private const double MostForward = 0.95;
        private const double Rounding = 0.001;
        private const double LeastHalf = 2;
        private const double MostHalf = 60;
        private const double HalfAsBright = 0.5;
        private const float Half = 2;
        private const float Quarter = 4;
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
            Try(problems, nameof(yard.Zone), () => CheckZone(yard, parts, solids, problems));
            if (yard.Clay != null)
            {
                Try(problems, nameof(yard.Clay), () => ClayPath(yard.Clay));
            }
            if (yard.Air != null)
            {
                Try(problems, nameof(yard.Air), () => AirBox(yard.Air));
            }
            if (yard.Overhead != null)
            {
                Try(problems, nameof(yard.Overhead), () => ExpectOverhead(yard, solids));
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

        internal static float3 BuildArea(YardDefinition yard)
        {
            Expect(yard.Zone != null, "A yard needs a Zone.");
            var reach = Vector(yard.Zone.Reach, Most, nameof(yard.Zone.Reach));
            Expect(math.all(reach > 0), "Reach needs three positive half sizes.");
            Expect(yard.Zone.Air > 0 && yard.Zone.Air <= Most, "Air must be positive and within the yard.");
            return reach;
        }

        // The ship turns, so its room is a ball.
        internal static float ShipRoom(YardDefinition yard) =>
            yard.Zone == null ? 0 : math.length(Vector(yard.Zone.Reach, Most, nameof(yard.Zone.Reach))) + (float)yard.Zone.Air;

        internal static float3 ClayPath(double[] clay)
        {
            var path = Vector(clay, MostClay, nameof(YardDefinition.Clay));
            Expect(math.cmin(path) >= LeastClay, $"Clay needs three mean free paths from {LeastClay} to {MostClay}.");
            return path;
        }

        internal static (float3 Low, float3 High) AirBox(YardAir air)
        {
            var low = Vector(air.Low, Most, nameof(air.Low));
            var high = Vector(air.High, Most, nameof(air.High));
            Expect(math.all(high > low), "The air's High must lie beyond its Low.");
            Expect(air.Scattering is >= 0 and <= 1 && air.Absorption is >= 0 and <= 1, "Scattering and Absorption go from 0 to 1.");
            Expect(math.abs(air.Forward) <= MostForward, "Forward goes from -0.95 to 0.95.");
            Expect(air.ShipFade > 0 && air.ShipFade <= Most, "ShipFade must be positive and within the yard.");
            Expect(air.DeckFade >= 0 && air.DeckFade <= Most, "DeckFade goes from 0 to the size of the yard.");
            return (low, high);
        }

        // Its middle and half its size along x and z, along the axes of the yard.
        internal static (float3 Middle, float2 Reach) OverheadPlace(YardOverhead light)
        {
            var middle = Vector(light.Middle, Most, nameof(light.Middle));
            Expect(light.Size?.Length == 2 && light.Size.All(side => side > 0 && side <= Most), "Size needs two positive numbers.");
            return (middle, new float2((float)light.Size[0], (float)light.Size[1]) / 2);
        }

        // The power of the cosine by which its light falls off to the side.
        internal static float Beam(YardOverhead light)
        {
            Expect(light.Half is >= LeastHalf and <= MostHalf, $"Half goes from {LeastHalf} to {MostHalf} degrees.");
            return (float)(math.log(HalfAsBright) / math.log(math.cos(math.radians(light.Half))));
        }

        // How bright it is straight below, for each unit of its face. Held together, all its light stays what it was.
        internal static float Brightness(YardOverhead light)
        {
            var (_, reach) = OverheadPlace(light);
            return (float)light.Strength * (Beam(light) + 1) / (Half * Quarter * reach.x * reach.y);
        }

        private static void CheckZone(YardDefinition yard, IReadOnlyDictionary<string, BakedPart> parts,
            List<YardSolid> solids, List<string> problems)
        {
            var reach = BuildArea(yard);
            var extra = ClaySurface.Farthest + ClaySurface.MaxBlend;
            foreach (var part in parts.Values.Where(part => !string.IsNullOrEmpty(part.Rig)))
            {
                extra = math.max(extra, ShipClay.FoldedReach(math.length(part.RigPlace)));
            }
            var sweep = math.length(reach + math.abs((float3)ShipPicture.Middle)) + extra;
            var radius = sweep + (float)yard.Zone.Air;
            var high = YardDock.Top + YardDock.Room + sweep;
            foreach (var group in solids.GroupBy(solid => solid.Entry))
            {
                var part = yard.Parts[group.Key];
                if (!string.IsNullOrEmpty(part.Support))
                {
                    continue;
                }
                var inside = radius - group.Min(solid => Distance(solid, high));
                if (inside > 0)
                {
                    problems.Add(FormattableString.Invariant($"Parts[{group.Key}]: {part.Id} bounds enter the building zone by {inside:F4} units."));
                }
            }
        }

        // Move the box away from the camera until it comes closest to the dome's axis.
        // Once its top passes the platform it can no longer touch the clipped volume.
        private static float Distance(YardSolid solid, float high)
        {
            if (solid.Most.y < YardDock.Top)
            {
                return float.PositiveInfinity;
            }
            math.sincos(math.radians((float)YardDock.Pitch), out var down, out var away);
            var lower = solid.Least.y - high;
            var last = (solid.Most.y - YardDock.Top) / down;
            var corner = lower * down - solid.Least.z * away;
            var travel = math.clamp(math.max(-solid.Most.z / away, math.min(lower / down, corner)), 0, last);
            var axis = new float3(0, math.min(solid.Least.y, high + travel * down), -travel * away);
            return math.distance(axis, math.clamp(axis, solid.Least, solid.Most));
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

        private static void ExpectOverhead(YardDefinition yard, List<YardSolid> solids)
        {
            var light = yard.Overhead;
            Expect(Knows(yard.Lights, light.Light), $"The yard has no light {light.Light}.");
            Expect(light.Strength > 0, "It needs a Strength.");
            var (middle, _) = OverheadPlace(light);
            Expect(solids.All(solid => solid.Most.y < middle.y), "It has to hang above every part of the yard.");
            Beam(light);
        }

        private static bool Knows(YardColor[] colors, string name)
        {
            return colors != null && colors.Any(color => color.Name == name);
        }

        private static void Lay(YardDefinition yard, YardPart entry, int index, IReadOnlyDictionary<string, BakedPart> parts, List<YardSolid> solids)
        {
            Expect(!string.IsNullOrEmpty(entry.Id) && parts.ContainsKey(entry.Id), $"There is no part {entry.Id}.");
            Expect(string.IsNullOrEmpty(entry.Support) || entry.Support is Platform or Arm, "Support must be Platform or Arm.");
            Expect(string.IsNullOrEmpty(entry.Tint) || Knows(yard.Tints, entry.Tint), $"The yard has no tint {entry.Tint}.");
            foreach (var (center, turn, scale) in Places(yard, entry))
            {
                solids.AddRange(parts[entry.Id].Solids.Where(solid => !solid.Hollow).Select(solid => new YardSolid(solid, center, turn, scale, index)));
            }
        }

        internal static float ViewTurn(YardDefinition yard) => -math.radians((float)(yard.Turn % FullTurn + YardDock.Yaw));

        // The checks and picture use the same placements, with z pointing away along the floor.
        internal static IEnumerable<(float3 Center, float3x3 Turn, float Scale)> Places(YardDefinition yard, YardPart entry)
        {
            Expect(double.IsFinite(yard.Turn), "Turn must be finite.");
            var view = float3x3.RotateY(ViewTurn(yard));
            var turn = math.mul(view, Turn(entry));
            var scale = entry.Scale == 0 ? 1 : Within(entry.Scale, LeastScale, MostScale, "Scale");
            var place = Vector(entry.Position, Most, nameof(entry.Position));
            var (copies, step) = Copies(entry.Repeat, entry.Step, nameof(entry.Step));
            var (rows, rowStep) = Copies(entry.Rows, entry.RowStep, nameof(entry.RowStep));
            for (var row = 0; row < rows; row++)
            {
                for (var copy = 0; copy < copies; copy++)
                {
                    var at = place + (copy - (copies - 1) / 2f) * step + (row - (rows - 1) / 2f) * rowStep;
                    yield return (math.mul(view, at), turn, scale);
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
