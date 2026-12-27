using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Editor
{
    // Works a part definition out to plain numbers. Checks everything before anything is copied out, and refuses what it cannot make
    // exactly, with a FormatException that says why.
    internal static class PartBake
    {
        // How far clay may reach from the middle of its part. The grid of the clay has 7.6, 4 and 7.6 to each side. Parts
        // travel 5.6, 2 and 5.5 of that, melting with others may take 0.5, and the last step of 0.05 closes the surface.
        internal const float MostReach = 1.45f;
        // Our largest parts have 2 shapes, 13 stamps, 6 solids and 18 marks. More cost time at every point or pixel.
        internal const int MostShapes = 8;
        internal const int MostStamps = 24;
        private const int MostSolids = 32;
        private const int MostMarks = 32;
        // The hull of a beam full of the thinnest bands would not need more.
        private const int MostCopies = 16;
        // Nothing smaller than a fifth of a step of the grid would show. Nothing larger than the grid is high fits.
        private const double Least = 0.01;
        private const double Most = 8;
        // Relief as fine as the grid only bends the light. From two and a half steps on it is all clay. Between them it would
        // have to be a bit of both, which nothing draws yet.
        private const double GrooveSoft = 0.1;
        private const double DentSoft = 0.125;
        // Two sums that should be equal may differ by this much.
        private const float Rounding = 0.00001f;
        // Farther than any part reaches, for marks without an end.
        private const float Far = 16;

        // Linear pigments, as in WorkshopPaint.hlsl.
        internal static readonly Dictionary<string, float3> Pigments = new()
        {
            ["lagoon"] = new float3(0.012f, 0.48f, 0.43f), ["mint"] = new float3(0.18f, 0.77f, 0.6f),
            ["vanilla"] = new float3(1, 0.82f, 0.48f), ["navy"] = new float3(0.014f, 0.029f, 0.089f),
            ["paprika"] = new float3(0.79f, 0.036f, 0.015f), ["orange"] = new float3(1, 0.18f, 0.02f)
        };

        internal static BakedPart Bake(PartDefinition definition)
        {
            var (shapes, stamps) = (definition.Shapes ?? Array.Empty<DefinitionShape>(), definition.Stamps ?? Array.Empty<DefinitionStamp>());
            // As much as a saved ship keeps of it.
            Expect(!string.IsNullOrEmpty(definition.Id) && Encoding.UTF8.GetByteCount(definition.Id) <= FixedString64Bytes.UTF8MaxLengthInBytes,
                $"A part needs an Id of up to {FixedString64Bytes.UTF8MaxLengthInBytes} bytes.");
            Expect(shapes.Length is > 0 and <= MostShapes, $"A part has 1 to {MostShapes} shapes, not {shapes.Length}.");
            Expect(stamps.Length <= MostStamps, $"A part has up to {MostStamps} stamps, not {stamps.Length}.");
            Expect(definition.Role is null or "" or "hull", $"This game does not know the role {definition.Role}.");
            var color = Pigment(definition.Color);
            var bodies = shapes.Select(Shape).ToArray();
            Expect(!bodies[0].Cuts && bodies[0].Soft == 0, "The first shape can only be added.");
            Expect(bodies.Sum(shape => shape.Cuts ? 0 : shape.Copies) <= MostSolids, $"A part has up to {MostSolids} shapes with all copies.");
            Expect(stamps.Sum(stamp => string.IsNullOrEmpty(stamp.Mirror) ? 1 : 2) <= MostMarks, $"A part has up to {MostMarks} marks with their mirrors.");
            var relief = stamps.Where(stamp => stamp.Depth != 0).ToLookup(stamp => stamp.Soft >= DentSoft, Dent);
            var (grooves, dents) = (relief[false].ToArray(), relief[true].ToArray());
            var marks = stamps.SelectMany(Marks).ToArray();
            var hull = definition.Role == "hull";
            Expect(!hull || bodies.Length == 1 && bodies[0].Copies == 1 && bodies[0].Disc + bodies[0].Ring == 0 && dents.Length == 0,
                "A hull is a single box, ball or capsule without wide pressed bands. The ship check knows no other yet.");
            var solids = Solids(bodies, hull);
            ExpectOnStraightSides(bodies[0], dents.Concat(grooves));
            var halfFilled = HalfFilled(bodies, solids[0], dents);
            var flame = Vector(definition.Flame, "Flame");
            Expect(math.all(flame.yz == 0), "A Flame leaves the part along x.");
            Expect(flame.x >= 0, "A Flame cannot turn yet, so its place along x is not below zero.");
            var stand = Stand(definition, hull, flame.x > 0, bodies);
            var (rig, place) = Rig(definition.Rig, stand.Out);
            // Only now, because nobody would throw away the asset of a definition that was refused.
            var part = ScriptableObject.CreateInstance<BakedPart>();
            part.Hull = hull;
            (part.Out, part.Front, part.Pivot, part.Ends) = (stand.Out, stand.Front, stand.Pivot, stand.Ends);
            (part.Rig, part.RigPlace) = (rig, place);
            (part.Color, part.Shapes, part.Dents, part.Grooves, part.Marks) = (color, bodies, dents, grooves, marks);
            (part.Solids, part.HalfFilled, part.Flame) = (IsBowl(bodies) ? BowlSolids(solids[0], bodies[1]) : solids, halfFilled, flame);
            foreach (var solid in solids)
            {
                var far = Box(solid);
                part.Size = math.max(part.Size, far + solid.Radius);
                part.Spine = math.max(part.Spine, far.x);
                part.Thickness = math.max(part.Thickness, Across(solid) + solid.Radius);
            }
            part.Bound = math.length(part.Size);
            return part;
        }

        private static PartStand Stand(PartDefinition definition, bool hull, bool engine, PartShape[] shapes)
        {
            var stand = new PartStand
            {
                Out = Vector(definition.Out, "Out"), Front = Vector(definition.Front, "Front"), Pivot = Vector(definition.Pivot, "Pivot")
            };
            var ends = definition.Ends ?? Array.Empty<double>();
            if (hull)
            {
                Expect(math.all(stand.Out == 0) && math.all(stand.Front == 0) && math.all(stand.Pivot == 0) && ends.Length == 0,
                    "A hull stands on nothing, so it has no Out, Front, Pivot or Ends.");
                return stand;
            }
            Expect(IsAxis(stand.Out) && IsAxis(stand.Front), "Out and Front are both given, each as 1 or -1 along one axis.");
            Expect(math.dot(stand.Out, stand.Front) == 0, "Front is square to Out.");
            // Then the mirror image of a part is a turn of the same part.
            Expect(stand.Pivot.z == 0 && stand.Out.z == 0 && stand.Front.z == 0, "Out, Front and Pivot have no z, so that both sides of a ship can be alike.");
            var solids = shapes.Select(shape => new TableShape(shape)).ToArray();
            ExpectInClay(solids, stand.Pivot, stand.Out, "Pivot");
            Expect(ends.Length <= 2, $"A part touches with up to two Ends, not {ends.Length}.");
            Expect(ends.Length == 0 || stand.Front.x != 0, "Only a part whose Front is along x has Ends.");
            foreach (var number in ends)
            {
                var end = Within(number, -Most, Most, "Ends");
                var side = end < 0 ? 0 : 1;
                Expect(end != 0 && stand.Ends[side] == 0, "Two Ends lie on either side of the middle.");
                Expect(!engine || end < 0, "An engine cannot stand on its Flame.");
                ExpectInClay(solids, new float3(end, 0, 0), new float3(-math.sign(end), 0, 0), "End");
                stand.Ends[side] = end;
            }
            return stand;
        }

        // A part goes in as deep as there is clay below this point.
        private static void ExpectInClay(TableShape[] shapes, float3 point, float3 away, string what)
        {
            var distance = shapes[0].Distance(point);
            var (below, above) = (shapes[0].Extent(-away), shapes[0].Extent(away));
            foreach (var shape in shapes.Skip(1))
            {
                distance = shape.Join(distance, shape.Distance(point));
                below = shape.Cuts ? below : math.max(below, shape.Extent(-away));
                above = shape.Cuts ? above : math.max(above, shape.Extent(away));
            }
            Expect(distance < 0, $"The {what} lies in the clay of the part, not outside of it or in a cut.");
            var depth = below + math.dot(point, away);
            Expect(depth >= Seat.Least - Rounding && depth <= Seat.Most * (below + above) + Rounding,
                $"Below the {what} there is {Say(depth)} of clay. It has to be {Say(Seat.Least)} to {Say(Seat.Most * (below + above))}.");
        }

        private static bool IsAxis(float3 way)
        {
            return math.csum(math.abs(way)) == 1 && math.cmax(math.abs(way)) == 1;
        }

        private static (string Name, float3 Place) Rig(DefinitionRig rig, float3 away)
        {
            var place = Vector(rig?.Place, "Place");
            if (string.IsNullOrEmpty(rig?.Name))
            {
                Expect(math.all(place == 0), "A Rig needs a Name.");
                return ("", 0);
            }
            Expect(math.any(away != 0), "A hull carries no Rig.");
            var height = math.dot(place, away);
            Expect(height >= 0 && math.all(place == height * away), "The Place of a Rig is straight out from the middle of the part.");
            return (rig.Name, place);
        }

        private static PartShape Shape(DefinitionShape entry)
        {
            var shape = new PartShape { Place = Vector(entry.Place, "Place"), Cuts = entry.Does == "cut" };
            Expect(entry.Does is null or "" or "add" or "cut" or "melt", $"This game does not know what a shape does that says {entry.Does}.");
            Expect(entry.Shape is "box" or "cylinder" || entry.Round == 0, $"A {entry.Shape} has no Round.");
            var soft = entry.Does is "cut" or "melt";
            Expect(soft || entry.Soft == 0, "Only a cut or a melt has a Soft.");
            shape.Soft = Within(entry.Soft, entry.Does == "melt" ? Least : 0, 1, "Soft");
            var round = entry.Round;
            switch (entry.Shape)
            {
                case "box":
                    var box = Sizes(entry.Size, 3, "box");
                    shape.Inner = new float3(Inner(box[0], round), Inner(box[1], round), Inner(box[2], round));
                    break;
                case "ball":
                    round = Sizes(entry.Size, 1, "ball")[0] / 2;
                    break;
                case "capsule":
                    var capsule = Sizes(entry.Size, 2, "capsule");
                    round = capsule[1] / 2;
                    shape.Inner.x = Inner(capsule[0], round);
                    break;
                case "cylinder":
                    var cylinder = Sizes(entry.Size, 2, "cylinder");
                    shape.Inner.x = Inner(cylinder[0], round);
                    shape.Disc = Inner(cylinder[1], round);
                    break;
                case "ring":
                    var ring = Sizes(entry.Size, 2, "ring");
                    round = ring[1] / 2;
                    shape.Ring = Inner(ring[0], round);
                    Expect(entry.Repeat <= 1, "A ring cannot repeat yet.");
                    break;
                default:
                    throw new FormatException($"This game does not know the shape {entry.Shape}.");
            }
            shape.Round = (float)round;
            (shape.Copies, shape.Step) = Copies(entry.Repeat, entry.Step);
            return shape;
        }

        // A band that is pressed in.
        private static PartDent Dent(DefinitionStamp entry)
        {
            Expect(entry.Mark == "band", $"A {entry.Mark} cannot be pressed in yet.");
            Expect(entry.Depth < 0, "A band cannot be raised yet. Its Depth goes below zero.");
            Expect(entry.Soft is >= Least and <= GrooveSoft or >= DentSoft and <= 1,
                $"The Soft of a pressed band is {Say(Least)} to {Say(GrooveSoft)}, or {Say(DentSoft)} and more, not {Say(entry.Soft)}.");
            var width = Sizes(entry.Size, 1, "band")[0];
            var (copies, step) = Copies(entry.Repeat, entry.Step);
            Expect(copies == 1 || entry.Step[0] >= width, "Pressed bands lie side by side along x.");
            // The slope is steepest at this many depths per width.
            var steepest = 8 / (3 * Math.Sqrt(3)) * -entry.Depth / entry.Soft;
            return new PartDent
            {
                Place = Vector(entry.Place, "Place").x, Step = step.x, Copies = copies, Flat = Inner(width, entry.Soft), Soft = (float)entry.Soft,
                Depth = Within(-entry.Depth, 0, 1, "Depth"), Slope = (float)(Math.Ceiling(100 * Math.Sqrt(1 + steepest * steepest)) / 100)
            };
        }

        private static IEnumerable<PartMark> Marks(DefinitionStamp entry)
        {
            Fits(entry);
            if (string.IsNullOrEmpty(entry.Color))
            {
                yield break;
            }
            var mark = new PartMark { Place = Vector(entry.Place, "Place"), Inner = Far, Round = (float)entry.Round, Color = Pigment(entry.Color) };
            (mark.Copies, mark.Step) = Copies(entry.Repeat, entry.Step);
            switch (entry.Mark)
            {
                case "band":
                    mark.Inner.x = Inner(Sizes(entry.Size, 1, "band")[0], 0);
                    break;
                case "cap":
                    mark.Place[Axis(entry.Along)] += entry.Along[0] == '-' ? -Far : Far;
                    break;
                case "circle":
                    mark.Round = (float)(Sizes(entry.Size, 1, "circle")[0] / 2);
                    mark.Inner.xz = 0;
                    mark.Place.y += Far + mark.Round;
                    break;
                case "panel":
                    var panel = Sizes(entry.Size, 2, "panel");
                    mark.Inner.xz = new float2(Inner(panel[0], entry.Round), Inner(panel[1], entry.Round));
                    mark.Place.y += Far + mark.Round;
                    break;
            }
            yield return mark;
            if (!string.IsNullOrEmpty(entry.Mirror))
            {
                mark.Place[Axis(entry.Mirror)] *= -1;
                yield return mark;
            }
        }

        // Refuses what the mark has no use for, so that nobody wonders why it changes nothing.
        private static void Fits(DefinitionStamp entry)
        {
            var (band, cap, face) = (entry.Mark == "band", entry.Mark == "cap", entry.Mark is "panel" or "circle");
            Expect(band || cap || face, $"This game does not know the mark {entry.Mark}.");
            Expect(!string.IsNullOrEmpty(entry.Color) || entry.Depth != 0, $"A {entry.Mark} needs a Color or a Depth.");
            Expect(entry.Soft == 0 || entry.Depth != 0, "Only a pressed band has a Soft.");
            Expect(entry.Round == 0 || entry.Mark == "panel", $"A {entry.Mark} has no Round.");
            Expect(face ? entry.Face == "up" : string.IsNullOrEmpty(entry.Face), face ? $"A {entry.Mark} needs the Face up. No other works yet." : $"A {entry.Mark} has no Face.");
            Expect(cap || string.IsNullOrEmpty(entry.Along) && string.IsNullOrEmpty(entry.Mirror), $"A {entry.Mark} has no Along and no Mirror.");
            Expect(!cap || entry.Repeat == 0 && entry.Size is null or { Length: 0 }, "A cap has no Size and no Repeat.");
            Expect(!cap || string.IsNullOrEmpty(entry.Mirror) || Axis(entry.Mirror) == Axis(entry.Along), "A cap is mirrored along its own axis.");
            // A band goes all round and a mark on top goes all the way up, so copies along those axes would change nothing.
            var step = Vector(entry.Step, "Step");
            Expect(!band || math.all(step.yz == 0), "Bands repeat along x only.");
            Expect(!face || step.y == 0, $"A {entry.Mark} on top repeats along x or z only.");
            // A band and a cap go all round, so only their place along one axis counts.
            var place = Vector(entry.Place, "Place");
            place[cap ? Axis(entry.Along) : 0] = 0;
            Expect(face || math.all(place == 0), $"The Place of a {entry.Mark} is only along its axis.");
        }

        // How much each shape can swell. A melt takes at most a quarter of its softness off the distance, whatever it joins,
        // and every shape goes through all the melts from its own on. Cuts only add to the distance.
        private static float[] Swell(PartShape[] shapes)
        {
            var swell = new float[shapes.Length];
            var sum = 0f;
            for (var i = shapes.Length - 1; i >= 0; i--)
            {
                sum += shapes[i].Cuts ? 0 : shapes[i].Soft / 4;
                swell[i] = sum;
            }
            return swell;
        }

        // Cuts, dents and the hole of a ring count as filled, so the check of a ship never misses clay.
        private static SolidPart[] Solids(PartShape[] shapes, bool hull)
        {
            var swell = Swell(shapes);
            var solids = new List<SolidPart>();
            for (var i = 0; i < shapes.Length; i++)
            {
                var shape = shapes[i];
                for (var copy = 0; copy < shape.Copies && !shape.Cuts; copy++)
                {
                    var place = shape.Place + (copy - (shape.Copies - 1) / 2f) * shape.Step;
                    var solid = new SolidPart { Center = place, Inner = shape.Inner, Disc = shape.Disc + shape.Ring, Radius = shape.Round + swell[i] };
                    var far = Box(solid);
                    var reach = math.length(new float2(far.x, Across(solid))) + solid.Radius;
                    // Views and berths count on that much for the hull, whatever hangs on it.
                    var most = hull ? ClayField.HullReach : MostReach;
                    Expect(reach <= most, $"The clay of shape {i + 1} reaches {Say(reach)} from the middle of the part. {Say(most)} is the most.");
                    solids.Add(solid);
                }
            }
            return solids.ToArray();
        }

        // Half the box around the inner block or disc of a solid, from the middle of the part.
        private static float3 Box(SolidPart solid)
        {
            return math.abs(solid.Center) + solid.Inner + new float3(0, solid.Disc, solid.Disc);
        }

        // How far it reaches from x.
        private static float Across(SolidPart solid)
        {
            return solid.Disc > 0 ? math.length(solid.Center.yz) + solid.Disc : math.length(Box(solid).yz);
        }

        // One crisp box cut out of the top of another, with a floor and walls on all sides. Only this cut splits into convex
        // parts. Every other one counts as filled.
        private static bool IsBowl(PartShape[] shapes)
        {
            if (shapes.Length != 2 || !shapes[1].Cuts || shapes[1].Soft > 0)
            {
                return false;
            }
            var (box, cut) = (shapes[0], shapes[1]);
            var (outer, inner) = (box.Inner + box.Round, cut.Inner + cut.Round);
            return box.Copies == 1 && cut.Copies == 1 && box.Disc + box.Ring + cut.Disc + cut.Ring == 0 && math.all(box.Place == 0) &&
                math.all(cut.Place.xz == 0) && math.all(inner.xz < outer.xz) && cut.Place.y - inner.y > -outer.y &&
                cut.Place.y + cut.Inner.y > outer.y;
        }

        // The floor, the four walls and the box around the bowl's corners.
        private static SolidPart[] BowlSolids(SolidPart whole, PartShape cut)
        {
            var bowl = cut.Inner + cut.Round;
            var floor = cut.Place.y - bowl.y;
            var top = whole.Inner + whole.Radius;
            var (x, z) = (new float2(bowl.x, top.x), new float2(bowl.z, top.z));
            var half = (top.y - floor) / 2;
            return new[]
            {
                whole.Slab(1, new float2(-top.y, floor)), whole.Slab(0, -x.yx), whole.Slab(0, x), whole.Slab(2, -z.yx), whole.Slab(2, z),
                new SolidPart { Center = new float3(0, floor + half, 0), Inner = new float3(bowl.x, half, bowl.z), Hollow = true }
            };
        }

        // On a rounded end a dent would lie deeper than the solids that stand for it, and they would miss clay.
        private static void ExpectOnStraightSides(PartShape first, IEnumerable<PartDent> dents)
        {
            foreach (var dent in dents)
            {
                Expect(first.Copies == 1 && math.all(first.Place == 0), "Bands are pressed into a single first shape in the middle of the part.");
                Expect(first.Disc + first.Ring == 0, "Bands are pressed into a box or a capsule only.");
                Expect(dent.Depth <= first.Round, "A band is pressed in no deeper than the first shape is round.");
                Expect(math.abs(dent.Place) + (dent.Copies - 1) / 2f * dent.Step + dent.Flat + dent.Soft <= first.Inner.x + Rounding,
                    "A pressed band goes past the straight sides of the first shape.");
            }
        }

        // Half a dent smaller all round, and the full shape before, between and after the dents. They hold all of the clay and
        // reach at most half a dent past it.
        private static SolidPart[] HalfFilled(PartShape[] shapes, SolidPart whole, PartDent[] dents)
        {
            if (dents.Length == 0)
            {
                return Array.Empty<SolidPart>();
            }
            Expect(dents.Length == 1 && shapes.Length == 1, "Only a part of one shape with one row of wide pressed bands works yet.");
            var row = dents[0];
            var end = whole.Inner.x + whole.Radius;
            // How far from the middle of its band a dent is half as deep as there, rounded down.
            var half = (float)(Math.Floor(10000 * (row.Flat + row.Soft * Math.Sqrt(1 - Math.Sqrt(0.5)))) / 10000);
            var last = row.Copies + 1;
            var solids = new SolidPart[last + 1];
            solids[0] = whole;
            solids[0].Radius -= row.Depth / 2;
            for (var index = 1; index <= last; index++)
            {
                var before = row.Place + (index - 1 - last / 2f) * row.Step + half;
                var after = row.Place + (index - last / 2f) * row.Step - half;
                solids[index] = whole.Slab(0, new float2(index == 1 ? -end : before, index == last ? end : after));
            }
            return solids;
        }

        private static (int Copies, float3 Step) Copies(int repeat, double[] step)
        {
            var way = Vector(step, "Step");
            Expect(repeat is >= 0 and <= MostCopies, $"A Repeat goes up to {MostCopies}, not {repeat}.");
            // As they are written: rounded to a float, a step of 0.01 would be too small.
            var ways = (step ?? Array.Empty<double>()).Where(number => number != 0).ToArray();
            Expect(repeat > 1 ? ways.Length == 1 && ways[0] >= Least : ways.Length == 0,
                "A Repeat of 2 or more needs a Step along one axis, and a Step needs a Repeat.");
            return (math.max(repeat, 1), way);
        }

        private static float Inner(double size, double round)
        {
            Expect(round >= 0 && 2 * round <= size, $"A size of {Say(size)} is too small for a rounding or a slope of {Say(round)}.");
            return (float)(size / 2 - round);
        }

        private static double[] Sizes(double[] sizes, int count, string what)
        {
            Expect(sizes?.Length == count, $"A {what} needs {count} numbers as its Size.");
            foreach (var size in sizes)
            {
                Within(size, Least, Most, "Size");
            }
            return sizes;
        }

        private static float3 Vector(double[] numbers, string what)
        {
            if (numbers is null or { Length: 0 })
            {
                return 0;
            }
            Expect(numbers.Length == 3, $"A {what} needs 3 numbers.");
            return new float3(Within(numbers[0], -Most, Most, what), Within(numbers[1], -Most, Most, what), Within(numbers[2], -Most, Most, what));
        }

        // Neither infinite nor NaN is within anything.
        private static float Within(double number, double least, double most, string what)
        {
            Expect(number >= least && number <= most, $"A {what} is between {Say(least)} and {Say(most)}, not {Say(number)}.");
            return (float)number;
        }

        private static int Axis(string name)
        {
            return name switch
            {
                "x" or "-x" => 0, "y" or "-y" => 1, "z" or "-z" => 2, _ => throw new FormatException($"An axis is x, y or z, not {name}.")
            };
        }

        private static float3 Pigment(string name)
        {
            return Pigments.TryGetValue(name ?? "", out var pigment) ? pigment : throw new FormatException($"This game does not know the colour {name}.");
        }

        private static string Say(double number)
        {
            return FormattableString.Invariant($"{number:0.###}");
        }

        private static void Expect(bool right, string otherwise)
        {
            if (!right)
            {
                throw new FormatException(otherwise);
            }
        }
    }
}
