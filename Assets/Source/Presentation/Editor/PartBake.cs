using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Editor
{
    // Works a recipe out to plain numbers. Checks everything before anything is copied out, and refuses what it cannot make
    // exactly, with a FormatException that says why.
    internal static class PartBake
    {
        // How far clay may reach from the middle of its part. The grid of the clay has 7.6, 4 and 7.6 to each side. Parts
        // travel 5.6, 2 and 5.5 of that, melting with others may take 0.5, and the last step of 0.05 closes the surface.
        internal const float MostReach = 1.45f;
        // Our largest parts have 2 shapes, 13 stamps, 6 solids and 18 marks. More cost time at every point or pixel.
        private const int MostShapes = 8;
        private const int MostStamps = 24;
        private const int MostSolids = 32;
        private const int MostMarks = 32;
        // The hull of a beam full of the thinnest bands would not need more.
        private const int MostCopies = 16;
        // Nothing smaller than a fifth of a step of the grid would show, and nothing larger fits.
        private const double Least = 0.01;
        private const double Most = 2 * MostReach;
        // Relief as fine as the grid only bends the light. From two and a half steps on it is all clay. Between them it would
        // have to be a bit of both, which nothing draws yet.
        private const double GrooveSoft = 0.1;
        private const double DentSoft = 0.125;
        // Farther than any part reaches, for marks without an end.
        private const float Far = 16;

        // Linear pigments, as in WorkshopPaint.hlsl.
        internal static readonly Dictionary<string, float3> Pigments = new()
        {
            ["lagoon"] = new float3(0.012f, 0.48f, 0.43f), ["mint"] = new float3(0.18f, 0.77f, 0.6f),
            ["vanilla"] = new float3(1, 0.82f, 0.48f), ["navy"] = new float3(0.014f, 0.029f, 0.089f),
            ["paprika"] = new float3(0.79f, 0.036f, 0.015f), ["orange"] = new float3(1, 0.18f, 0.02f)
        };

        internal static BakedPart Bake(PartRecipe recipe)
        {
            var (shapes, stamps) = (recipe.Shapes ?? Array.Empty<RecipeShape>(), recipe.Stamps ?? Array.Empty<RecipeStamp>());
            Expect(!string.IsNullOrEmpty(recipe.Id), "A part needs an Id.");
            Expect(shapes.Length is > 0 and <= MostShapes, $"A part has 1 to {MostShapes} shapes, not {shapes.Length}.");
            Expect(stamps.Length <= MostStamps, $"A part has up to {MostStamps} stamps, not {stamps.Length}.");
            var part = ScriptableObject.CreateInstance<BakedPart>();
            part.Color = Pigment(recipe.Color);
            part.Shapes = shapes.Select(Shape).ToArray();
            Expect(!part.Shapes[0].Cuts && part.Shapes[0].Soft == 0, "The first shape can only be added.");
            Expect(part.Shapes.Sum(shape => shape.Cuts ? 0 : shape.Copies) <= MostSolids, $"A part has up to {MostSolids} shapes with all copies.");
            Expect(stamps.Sum(stamp => string.IsNullOrEmpty(stamp.Mirror) ? 1 : 2) <= MostMarks, $"A part has up to {MostMarks} marks with their mirrors.");
            var relief = stamps.Where(stamp => stamp.Depth != 0).ToLookup(stamp => stamp.Soft >= DentSoft, Dent);
            part.Grooves = relief[false].ToArray();
            part.Dents = relief[true].ToArray();
            part.Marks = stamps.SelectMany(Marks).ToArray();
            Bounds(part);
            HalfFill(part);
            return part;
        }

        private static PartShape Shape(RecipeShape entry)
        {
            var shape = new PartShape { Place = Vector(entry.Place, "Place"), Cuts = entry.Does == "cut" };
            Expect(entry.Does is null or "" or "add" or "cut" or "melt", $"This game does not know what a shape does that says {entry.Does}.");
            Expect(entry.Shape == "box" || entry.Round == 0, $"A {entry.Shape} has no Round.");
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
                default:
                    throw new FormatException($"This game does not know the shape {entry.Shape}.");
            }
            shape.Round = (float)round;
            (shape.Copies, shape.Step) = Copies(entry.Repeat, entry.Step);
            return shape;
        }

        // A band that is pressed in.
        private static PartDent Dent(RecipeStamp entry)
        {
            Expect(entry.Mark == "band", $"A {entry.Mark} cannot be pressed in yet.");
            Expect(entry.Depth < 0, "A band cannot be raised yet. Its Depth goes below zero.");
            Expect(entry.Soft is >= Least and <= GrooveSoft or >= DentSoft and <= 1,
                $"The Soft of a pressed band is {Say(Least)} to {Say(GrooveSoft)}, or {Say(DentSoft)} and more, not {Say(entry.Soft)}.");
            var width = Sizes(entry.Size, 1, "band")[0];
            var (copies, step) = Copies(entry.Repeat, entry.Step);
            Expect(copies == 1 || step.x >= width, "Pressed bands lie side by side along x.");
            // The slope is steepest at this many depths per width.
            var steepest = 8 / (3 * Math.Sqrt(3)) * -entry.Depth / entry.Soft;
            return new PartDent
            {
                Place = Vector(entry.Place, "Place").x, Step = step.x, Copies = copies, Flat = Inner(width, entry.Soft), Soft = (float)entry.Soft,
                Depth = Within(-entry.Depth, 0, 1, "Depth"), Slope = (float)(Math.Ceiling(100 * Math.Sqrt(1 + steepest * steepest)) / 100)
            };
        }

        private static IEnumerable<PartMark> Marks(RecipeStamp entry)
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
        private static void Fits(RecipeStamp entry)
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

        // Cuts and dents count as filled, so the check of a ship never misses clay.
        private static void Bounds(BakedPart part)
        {
            var swell = Swell(part.Shapes);
            var solids = new List<SolidPart>();
            for (var i = 0; i < part.Shapes.Length; i++)
            {
                var shape = part.Shapes[i];
                for (var copy = 0; copy < shape.Copies && !shape.Cuts; copy++)
                {
                    var place = shape.Place + (copy - (shape.Copies - 1) / 2f) * shape.Step;
                    var (far, round) = (math.abs(place) + shape.Inner, shape.Round + swell[i]);
                    var reach = math.length(far) + round;
                    Expect(reach <= MostReach, $"The clay of shape {i + 1} reaches {Say(reach)} from the middle of the part. {Say(MostReach)} is the most.");
                    part.Size = math.max(part.Size, far + round);
                    part.Spine = math.max(part.Spine, far.x);
                    part.Thickness = math.max(part.Thickness, math.length(far.yz) + round);
                    solids.Add(new SolidPart { Center = place, Inner = shape.Inner, Radius = round });
                }
            }
            part.Bound = math.length(part.Size);
            part.Solids = solids.ToArray();
        }

        // Half a dent smaller all round, and the full shape before, between and after the dents. They hold all of the clay and
        // reach at most half a dent past it.
        private static void HalfFill(BakedPart part)
        {
            part.HalfFilled = Array.Empty<SolidPart>();
            if (part.Dents.Length + part.Grooves.Length == 0)
            {
                return;
            }
            var (first, whole) = (part.Shapes[0], part.Solids[0]);
            Expect(first.Copies == 1 && math.all(first.Place == 0), "Bands are pressed into a single first shape in the middle of the part.");
            var end = first.Inner.x + first.Round;
            foreach (var dent in part.Dents.Concat(part.Grooves))
            {
                Expect(dent.Depth <= first.Round, "A band is pressed in no deeper than the first shape is round.");
                Expect(math.abs(dent.Place) + (dent.Copies - 1) / 2f * dent.Step + dent.Flat + dent.Soft <= end, "A pressed band goes past the end of the first shape.");
            }
            if (part.Dents.Length == 0)
            {
                return;
            }
            Expect(part.Dents.Length == 1 && part.Shapes.Length == 1, "Only a part of one shape with one row of wide pressed bands works yet.");
            var row = part.Dents[0];
            // How far from the middle of its band a dent is half as deep as there, rounded down.
            var half = (float)(Math.Floor(10000 * (row.Flat + row.Soft * Math.Sqrt(1 - Math.Sqrt(0.5)))) / 10000);
            var last = row.Copies + 1;
            part.HalfFilled = new SolidPart[last + 1];
            part.HalfFilled[0] = whole;
            part.HalfFilled[0].Radius -= row.Depth / 2;
            for (var index = 1; index <= last; index++)
            {
                var before = row.Place + (index - 1 - last / 2f) * row.Step + half;
                var after = row.Place + (index - last / 2f) * row.Step - half;
                part.HalfFilled[index] = whole.Slab(0, new float2(index == 1 ? -end : before, index == last ? end : after));
            }
        }

        private static (int Copies, float3 Step) Copies(int repeat, double[] step)
        {
            var way = Vector(step, "Step");
            Expect(repeat is >= 0 and <= MostCopies, $"A Repeat goes up to {MostCopies}, not {repeat}.");
            Expect(repeat > 1 ? math.csum((int3)(way != 0)) == 1 && math.cmax(way) >= Least : math.all(way == 0),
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
