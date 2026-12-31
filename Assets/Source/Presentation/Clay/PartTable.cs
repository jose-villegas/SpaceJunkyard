using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Clay
{
    // One shape of a part as the clay is measured with it.
    internal struct TableShape
    {
        internal float3 Place;
        internal float Round;
        internal float3 Inner;
        internal float Disc;
        internal float Ring;
        internal float Soft;
        // Copies lie this far apart along one axis: from Low steps on, and half a step further where their number is even.
        internal float Gap;
        internal float Low;
        internal float Half;
        internal int Axis;
        internal bool Copied;
        internal bool Cuts;

        internal TableShape(in PartShape shape)
        {
            this = default;
            (Place, Round, Inner, Disc, Ring) = (shape.Place, shape.Round, shape.Inner, shape.Disc, shape.Ring);
            (Soft, Cuts, Copied) = (shape.Soft, shape.Cuts, shape.Copies > 1);
            Axis = shape.Step.y > 0 ? 1 : shape.Step.z > 0 ? 2 : 0;
            Gap = shape.Step[Axis];
            Low = -(shape.Copies / 2);
            Half = shape.Copies % 2 == 0 ? 0.5f : 0;
        }

        // The nearest copy decides. The bake only copies shapes that grow away from their middle along every axis, and for
        // those no other copy is nearer.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal readonly float Distance(float3 p)
        {
            p -= Place;
            if (Copied)
            {
                p[Axis] -= Gap * (math.clamp(math.round(p[Axis] / Gap - Half), Low, -Low - 2 * Half) + Half);
            }
            return Measure(p);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private readonly float Measure(float3 p)
        {
            if (Disc + Ring == 0)
            {
                return ClayPiece.RoundedBlock(p, Inner, Round);
            }
            var q = new float2(math.abs(p.x) - Inner.x, math.abs(math.length(p.yz) - Ring) - Disc);
            return math.length(math.max(q, 0)) + math.min(math.cmax(q), 0) - Round;
        }

        // Adds this shape to what came before it, or takes it out.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal readonly float Join(float before, float own)
        {
            return Cuts ? -Both(-before, own) : Both(before, own);
        }

        private readonly float Both(float one, float other)
        {
            return Soft > 0 ? ClayField.Melt(one, other, Soft) : math.min(one, other);
        }

        // Never more than the distance from any point of a box around p that reaches this far along each axis. Exact for
        // a point.
        internal readonly float Nearest(float3 p, float3 spread, float radius)
        {
            // A ring does not simply grow away from its middle.
            if (Ring > 0)
            {
                return Distance(p) - radius;
            }
            p -= Place;
            if (!Copied)
            {
                return Measure(math.max(math.abs(p) - spread, 0));
            }
            // The copies come and go along the part, so each takes its own corner.
            var nearest = float.MaxValue;
            for (var copy = Low; copy <= -Low - 2 * Half; copy++)
            {
                var away = p;
                away[Axis] -= Gap * (copy + Half);
                nearest = math.min(nearest, Measure(math.max(math.abs(away) - spread, 0)));
            }
            return nearest;
        }

        // How far it reaches from the middle of the part in a direction.
        internal readonly float Extent(float3 direction)
        {
            var way = math.abs(direction);
            return math.dot(Place, direction) + way[Axis] * Gap * (-Low - Half) + math.dot(way, Inner) + (Disc + Ring) * math.length(way.yz) + Round;
        }
    }

    // What is asked of a part all the time, and where its lists begin.
    internal struct PartRow
    {
        // Inner half size, corner radius and middle of the first shape.
        internal float4 Block;
        internal float3 Middle;
        internal float Bound;
        // The first shape is one box, ball or capsule, so the numbers above are all of it.
        internal bool Plain;
        // There is more to it than the first shape.
        internal bool More;
        // Something is taken out, so the shapes that were added only bound it.
        internal bool Carved;
        internal int FirstShape;
        internal int Shapes;
        internal int FirstDent;
        internal int Dents;
        internal int FirstSolid;
        internal int Solids;
        internal int FirstHalf;
        // With its dents only half filled. None without dents.
        internal int Halves;
        internal float3 Size;
        internal float Spine;
        internal float Thickness;
        // What the melts of its own can add to any shape.
        internal float Swell;
        internal float DentDepth;
        // Middle, corner radius and inner half size of the space cut out of a bowl.
        internal float4 Bowl;
        internal float3 BowlBlock;
        // Points spread evenly through its clay, and how wide the clay is that each of them stands for.
        internal int FirstPoint;
        internal int Points;
        internal float Grain;
        // Which of the painted looks it wears. Until paint comes from the definition too.
        internal int Paint;
    }

    // The numbers of every part of the game, for Burst. The hull comes first. Filled once before the first scene. Only in the
    // Editor another fill can follow. Readers look the lists up at every call and would mix both fills, so PartLibrary first
    // waits for the jobs that can outlive whoever started them. The old lists stay until the scripts are loaded anew.
    internal static class PartTable
    {
        // The place of the hull.
        internal const int Hull = 0;

        private struct Lists
        {
            internal UnsafeList<PartRow> Rows;
            internal UnsafeList<TableShape> Shapes;
            internal UnsafeList<PartDent> Dents;
            internal UnsafeList<SolidPart> Solids;
            internal UnsafeList<float3> Points;

            internal void Dispose()
            {
                Rows.Dispose();
                Shapes.Dispose();
                Dents.Dispose();
                Solids.Dispose();
                Points.Dispose();
            }
        }

        private sealed class Key { }

        // Every fill there was. Apart from the table, because Burst takes no class that sets up a managed list.
        private static class Fills
        {
            internal static readonly List<Lists> All = new();
        }

        private static readonly SharedStatic<Lists> Shared = SharedStatic<Lists>.GetOrCreate<Key>();

        internal static int Count => Shared.Data.Rows.Length;

        // Every list gets exactly the room it needs, so none can run over.
        internal static void Fill(IReadOnlyList<BakedPart> parts)
        {
            if (parts.Count is 0 or > ushort.MaxValue || !parts[Hull].Hull || parts.Count(part => part.Hull) != 1)
            {
                throw new ArgumentException("The table takes one hull, before all other parts.");
            }
            var hull = parts[Hull];
            if (hull.Shapes.Length != 1 || hull.Dents.Length > 0 || hull.Shapes[0].Copies > 1 || hull.Shapes[0].Disc + hull.Shapes[0].Ring > 0)
            {
                throw new ArgumentException("The ship check only knows a hull of one block.");
            }
            var lists = Build(parts);
            if (Fills.All.Count == 0)
            {
                AppDomain.CurrentDomain.DomainUnload += (_, _) =>
                {
                    // The shared memory outlives the scripts, and must not point at lists that are gone.
                    Shared.Data = default;
                    Fills.All.ForEach(old => old.Dispose());
                };
            }
            Fills.All.Add(lists);
            Shared.Data = lists;
        }

        // The centre of mass of the clay of a part that need not be in the table.
        internal static float3 Mass(BakedPart part)
        {
            var lists = Build(new[] { part });
            var mass = ClayMass.Middle(p => Distance(ref lists, 0, p), part.Size);
            lists.Dispose();
            return mass;
        }

        private static Lists Build(IReadOnlyList<BakedPart> parts)
        {
            var lists = new Lists
            {
                Rows = new UnsafeList<PartRow>(parts.Count, Allocator.Persistent),
                Shapes = new UnsafeList<TableShape>(parts.Sum(part => part.Shapes.Length), Allocator.Persistent),
                Dents = new UnsafeList<PartDent>(math.max(parts.Sum(part => part.Dents.Length), 1), Allocator.Persistent),
                Solids = new UnsafeList<SolidPart>(parts.Sum(part => part.Solids.Length + part.HalfFilled.Length), Allocator.Persistent),
                Points = new UnsafeList<float3>(ClayMass.Points * parts.Count, Allocator.Persistent)
            };
            foreach (var part in parts)
            {
                Add(ref lists, part);
            }
            return lists;
        }

        private static void Add(ref Lists lists, BakedPart part)
        {
            var first = part.Shapes[0];
            var bowl = part.Solids.Any(solid => solid.Hollow) ? part.Shapes.First(shape => shape.Cuts) : default;
            lists.Rows.AddNoResize(new PartRow
            {
                Block = new float4(first.Inner, first.Round), Middle = first.Place, Bound = part.Bound,
                Plain = first.Copies == 1 && first.Disc + first.Ring == 0,
                More = part.Shapes.Length > 1 || part.Dents.Length > 0,
                Carved = part.Dents.Length > 0 || part.Shapes.Any(shape => shape.Cuts),
                FirstShape = lists.Shapes.Length, Shapes = part.Shapes.Length,
                FirstDent = lists.Dents.Length, Dents = part.Dents.Length,
                FirstSolid = lists.Solids.Length, Solids = part.Solids.Length,
                FirstHalf = lists.Solids.Length + part.Solids.Length, Halves = part.HalfFilled.Length,
                Size = part.Size, Spine = part.Spine, Thickness = part.Thickness,
                Swell = part.Shapes.Sum(shape => shape.Cuts ? 0 : shape.Soft / 4),
                DentDepth = part.Dents.Select(dent => dent.Depth).DefaultIfEmpty().Max(),
                Bowl = new float4(bowl.Place, bowl.Round), BowlBlock = bowl.Inner, Paint = ClayBrushes.Paint(part.name)
            });
            foreach (var shape in part.Shapes)
            {
                lists.Shapes.AddNoResize(new TableShape(shape));
            }
            foreach (var dent in part.Dents)
            {
                lists.Dents.AddNoResize(dent);
            }
            foreach (var solid in part.Solids.Concat(part.HalfFilled))
            {
                lists.Solids.AddNoResize(solid);
            }
            var (filled, place) = (lists, lists.Rows.Length - 1);
            var points = ClayMass.Spread(p => Distance(ref filled, place, p), part.Size, out var grain);
            ref var row = ref lists.Rows.ElementAt(place);
            (row.FirstPoint, row.Points, row.Grain) = (lists.Points.Length, points.Count, grain);
            foreach (var point in points)
            {
                lists.Points.AddNoResize(point);
            }
        }

        internal static ref readonly PartRow Row(int part)
        {
            return ref Shared.Data.Rows.ElementAt(part);
        }

        internal static ref readonly TableShape Shape(int index)
        {
            return ref Shared.Data.Shapes.ElementAt(index);
        }

        internal static ref readonly PartDent Dent(int index)
        {
            return ref Shared.Data.Dents.ElementAt(index);
        }

        internal static ref readonly float3 Point(int index)
        {
            return ref Shared.Data.Points.ElementAt(index);
        }

        internal static SolidPart Solid(int index)
        {
            return Shared.Data.Solids.ElementAt(index);
        }

        // From a point in the part's own space.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static float Distance(int part, float3 p)
        {
            return Distance(ref Shared.Data, part, p);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float Distance(ref Lists lists, int part, float3 p)
        {
            ref var row = ref lists.Rows.ElementAt(part);
            var distance = row.Plain ? ClayPiece.RoundedBlock(p - row.Middle, row.Block.xyz, row.Block.w)
                : lists.Shapes.ElementAt(row.FirstShape).Distance(p);
            return row.More ? Rest(ref lists, row, distance, p) : distance;
        }

        // The dents go into the first shape only, so they come before anything that reaches past it.
        private static float Rest(ref Lists lists, in PartRow row, float distance, float3 p)
        {
            for (var i = 0; i < row.Dents; i++)
            {
                distance = Dented(lists.Dents.ElementAt(row.FirstDent + i), distance, p, row.Block);
            }
            for (var i = 1; i < row.Shapes; i++)
            {
                ref var shape = ref lists.Shapes.ElementAt(row.FirstShape + i);
                distance = shape.Join(distance, shape.Distance(p));
            }
            return distance;
        }

        // The dents of a row lie side by side, so only the nearest one matters. They go round the long sides, never into the
        // ends.
        private static float Dented(in PartDent dent, float distance, float3 p, float4 around)
        {
            var (low, half) = (-(dent.Copies / 2), dent.Copies % 2 == 0 ? 0.5f : 0);
            var x = p.x - dent.Place;
            x -= dent.Copies > 1 ? dent.Step * (math.clamp(math.round(x / dent.Step - half), low, -low - 2 * half) + half) : 0;
            var t = math.max(math.abs(x) - dent.Flat, 0) / dent.Soft;
            var depth = math.saturate(1 - t * t);
            var sides = ClayPiece.RoundedBlock(new float3(0, p.yz), around.xyz, around.w);
            return math.max(distance, (sides + dent.Depth * depth * depth) / dent.Slope);
        }

        // Never more than the distance from any point of a box around p. Cuts only take clay away, and no point of the box
        // comes closer than its middle less the radius. Exact for a point, so a bowl or a dent is never mistaken for clay.
        internal static float Nearest(int part, float3 p, float3 spread, float radius)
        {
            ref var lists = ref Shared.Data;
            ref var row = ref lists.Rows.ElementAt(part);
            var nearest = lists.Shapes.ElementAt(row.FirstShape).Nearest(p, spread, radius);
            for (var i = 1; i < row.Shapes; i++)
            {
                ref var shape = ref lists.Shapes.ElementAt(row.FirstShape + i);
                nearest = shape.Cuts ? nearest : shape.Join(nearest, shape.Nearest(p, spread, radius));
            }
            return row.Carved ? math.max(nearest, Distance(part, p) - radius) : nearest;
        }

        // How far a part reaches from its middle in a direction of its own space.
        internal static float Extent(int part, float3 direction)
        {
            ref var lists = ref Shared.Data;
            ref var row = ref lists.Rows.ElementAt(part);
            var extent = float.MinValue;
            for (var i = 0; i < row.Shapes; i++)
            {
                ref var shape = ref lists.Shapes.ElementAt(row.FirstShape + i);
                extent = shape.Cuts ? extent : math.max(extent, shape.Extent(direction));
            }
            return extent + row.Swell;
        }
    }
}
