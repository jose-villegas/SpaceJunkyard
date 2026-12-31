using System;
using SpaceJunkyard.Presentation.Clay;
using Unity.Mathematics;

namespace SpaceJunkyard.Tests.Clay
{
    // The shapes that the game had in code before parts became data.
    internal enum ClayShape : byte
    {
        Booster,
        Tank,
        Collector,
        Hold,
        LargeHold,
        Beam
    }

    // How those shapes were measured, in the part's own space. Saved ships must look and hold as they did, so these numbers
    // stay as they are and are never read from the definitions.
    internal struct ShapeReference
    {
        // Half width and depth of the dip that each band of a hold lies in. Wider than the grid of the clay, so it bends
        // smoothly and needs few vertices. The shader draws a fine groove in its middle.
        private const float DipWidth = 0.125f;
        private const float DipDepth = 0.03f;
        // How far from the middle of its band a dip is half as deep as there.
        private const float HalfDip = 0.0676f;
        // No distance may change faster than the point moves. On the slopes of a dip it would, by up to this much.
        private const float DipSlope = 1.07f;
        // Beams have a raised band every this far along them, at both ends too.
        private const float BandStep = 0.55f;
        // Inner half size and corner radius of a beam's bar and of each band.
        private static readonly float4 Bar = new(1.1f, 0.06f, 0.06f, 0.09f);
        private static readonly float4 Band = new(0.03f, 0.14f, 0.14f, 0.06f);
        // Middle and corner radius of the space cut out of a collector, and its inner half size. Open at the top, with a
        // floor above the middle.
        private static readonly float4 Bowl = new(0, 0.36f, 0, 0.06f);
        private static readonly float3 BowlBlock = new(0.12f, 0.2f, 0.28f);

        internal static readonly float3 HullCenter = new(-0.12f, -0.14f, 0);
        internal static readonly float4 HullBlock = new(1.34f, 0.095f, 0.46f, 0.81f);

        private static readonly string[] Ids =
        {
            "drive.booster", "tank.standard", "collector.scoop", "hold.standard", "hold.large", "frame.beam"
        };

        internal ClayShape Shape;

        internal static ushort Part(ClayShape shape)
        {
            return PartLibrary.TryFind(Ids[(int)shape], out var part) ? part : throw new InvalidOperationException($"No part for {shape}.");
        }

        // The part of the game that took the place of this shape.
        internal static ClayPiece Piece(ClayShape shape)
        {
            return new ClayPiece { Part = Part(shape), Rotation = quaternion.identity };
        }

        internal static ClayShape Of(in ClayPiece piece)
        {
            foreach (ClayShape shape in Enum.GetValues(typeof(ClayShape)))
            {
                if (Part(shape) == piece.Part)
                {
                    return shape;
                }
            }
            throw new ArgumentOutOfRangeException(nameof(piece), piece.Part, "No shape for this part.");
        }

        // A collector's bowl and the dips round a hold are taken out of the rounded box. They only take clay away, so the box
        // still bounds every shape.
        internal readonly float Distance(float3 p)
        {
            return Shape switch
            {
                ClayShape.Booster => math.min(Core(p), Collar(p)),
                ClayShape.Collector => math.max(Rounded(p), -ClayPiece.RoundedBlock(p - Bowl.xyz, BowlBlock, Bowl.w)),
                ClayShape.Hold => Dipped(p, math.abs(math.abs(p.x) - 0.25f)),
                ClayShape.LargeHold => Dipped(p, math.abs(p.x - 0.55f * math.clamp(math.round(p.x / 0.55f), -1, 1))),
                ClayShape.Beam => Beam(p),
                _ => Rounded(p)
            };
        }

        // The dips go round the crate's long sides, never into its ends. Band is how far the middle of the nearest one is.
        private readonly float Dipped(float3 p, float band)
        {
            var dip = math.saturate(1 - band * band / (DipWidth * DipWidth));
            var sides = Rounded(new float3(0, p.yz));
            return math.max(Rounded(p), (sides + DipDepth * dip * dip) / DipSlope);
        }

        internal readonly float Nearest(float3 p, float3 spread, float radius)
        {
            if (Shape == ClayShape.Beam)
            {
                return BeamNearest(p, spread);
            }
            var corner = math.max(math.abs(p) - spread, 0);
            return Shape switch
            {
                ClayShape.Booster => math.min(Core(corner), Collar(p) - radius),
                ClayShape.Tank => Rounded(corner),
                _ => math.max(Rounded(corner), Distance(p) - radius)
            };
        }

        private static float BeamNearest(float3 local, float3 spread)
        {
            var nearest = ClayPiece.RoundedBlock(math.max(math.abs(local) - spread, 0), Bar.xyz, Bar.w);
            for (var band = -2; band <= 2; band++)
            {
                var p = math.abs(local - new float3(BandStep * band, 0, 0)) - spread;
                nearest = math.min(nearest, ClayPiece.RoundedBlock(math.max(p, 0), Band.xyz, Band.w));
            }
            return nearest;
        }

        private readonly float Rounded(float3 p)
        {
            if (Shape == ClayShape.Tank)
            {
                p.x -= math.clamp(p.x, -0.22f, 0.22f);
                return math.length(p) - 0.55f;
            }
            var block = Block();
            return ClayPiece.RoundedBlock(p, block.xyz, block.w);
        }

        // Rounded cylinder along the thrust axis, with a raised exhaust collar.
        private static float Core(float3 p)
        {
            var q = new float2(math.abs(p.x) - 0.95f, math.length(p.yz) - 0.22f);
            return math.length(math.max(q, 0)) + math.min(math.cmax(q), 0) - 0.39f;
        }

        private static float Collar(float3 p)
        {
            return math.length(new float2(p.x - 0.89f, math.length(p.yz) - 0.54f)) - 0.115f;
        }

        internal readonly int Parts()
        {
            return Shape switch
            {
                ClayShape.Booster => 2,
                ClayShape.Collector or ClayShape.Beam => 6,
                _ => 1
            };
        }

        internal readonly SolidPart Solid(int index)
        {
            var block = Block();
            var whole = new SolidPart { Inner = block.xyz, Radius = block.w };
            switch (Shape)
            {
                // The core fills the middle of the collar, so the collar counts as a disc.
                case ClayShape.Booster:
                    return index == 0
                        ? new SolidPart { Inner = new float3(0.95f, 0, 0), Disc = 0.22f, Radius = 0.39f }
                        : new SolidPart { Center = new float3(0.89f, 0, 0), Disc = 0.54f, Radius = 0.115f };
                case ClayShape.Tank:
                    return new SolidPart { Inner = new float3(0.22f, 0, 0), Radius = 0.55f };
                case ClayShape.Collector:
                    return CollectorPart(whole, index);
                case ClayShape.Beam:
                    return index == 0
                        ? new SolidPart { Inner = Bar.xyz, Radius = Bar.w }
                        : new SolidPart { Center = new float3(BandStep * (index - 3), 0, 0), Inner = Band.xyz, Radius = Band.w };
            }
            return whole;
        }

        internal readonly bool Banded => Shape is ClayShape.Hold or ClayShape.LargeHold;

        // Convex parts of a hold with its dips only half filled: a crate half a dip smaller all round, and the full crate
        // before, between and after the bands. They hold all of its clay and reach at most half a dip past it.
        internal readonly int HalfFilledParts()
        {
            return Shape == ClayShape.Hold ? 4 : 5;
        }

        internal readonly SolidPart HalfFilled(int index)
        {
            var whole = Solid(0);
            if (index == 0)
            {
                whole.Radius -= DipDepth / 2;
                return whole;
            }
            var (step, last) = (Shape == ClayShape.Hold ? 0.5f : 0.55f, HalfFilledParts() - 1);
            var end = whole.Inner.x + whole.Radius;
            // The bands before and after this part of the crate.
            var before = (index - 1 - last / 2f) * step + HalfDip;
            var after = (index - last / 2f) * step - HalfDip;
            return whole.Slab(0, new float2(index == 1 ? -end : before, index == last ? end : after));
        }

        // The floor, the four walls and the box around the bowl's corners.
        private static SolidPart CollectorPart(in SolidPart whole, int index)
        {
            var bowl = BowlBlock + Bowl.w;
            var floor = Bowl.y - bowl.y;
            var top = whole.Inner + whole.Radius;
            if (index == 0)
            {
                return whole.Slab(1, new float2(-top.y, floor));
            }
            if (index == 5)
            {
                var half = (top.y - floor) / 2;
                return new SolidPart
                {
                    Center = new float3(0, floor + half, 0), Inner = new float3(bowl.x, half, bowl.z), Hollow = true
                };
            }
            var axis = index < 3 ? 0 : 2;
            var wall = new float2(bowl[axis], top[axis]);
            return whole.Slab(axis, index % 2 == 0 ? wall : -wall.yx);
        }

        // A square bar 0.3 thick and five bands 0.4 across, 2.38 from end to end.
        private static float Beam(float3 p)
        {
            var bar = ClayPiece.RoundedBlock(p, Bar.xyz, Bar.w);
            p.x -= BandStep * math.clamp(math.round(p.x / BandStep), -2, 2);
            return math.min(bar, ClayPiece.RoundedBlock(p, Band.xyz, Band.w));
        }

        // How far the surface reaches from the middle in this direction. The collar of a booster is on one end only.
        internal readonly float Extent(float3 direction)
        {
            var axis = math.abs(direction);
            var across = math.length(axis.yz);
            var block = Block();
            return Shape switch
            {
                ClayShape.Booster => math.max(0.95f * axis.x + 0.22f * across + 0.39f, 0.89f * direction.x + 0.54f * across + 0.115f),
                ClayShape.Tank => 0.22f * axis.x + 0.55f,
                _ => math.dot(axis, block.xyz) + block.w
            };
        }

        // Radius of a ball around the middle that holds the whole piece, as its box does.
        internal readonly float Bound()
        {
            return math.length(Size());
        }

        // The same box along the piece's own axes.
        internal readonly float3 Size()
        {
            var block = Block();
            return Shape switch
            {
                ClayShape.Booster => new float3(1.34f, 0.655f, 0.655f),
                ClayShape.Tank => new float3(0.77f, 0.55f, 0.55f),
                _ => block.xyz + block.w
            };
        }

        // From its middle to the far end of a capsule around it.
        internal readonly float Reach()
        {
            var block = Block();
            var (spine, thickness) = Shape switch
            {
                ClayShape.Booster => (0.95f, 0.655f),
                ClayShape.Tank => (0.22f, 0.55f),
                _ => (block.x, math.length(block.yz) + block.w)
            };
            return spine + thickness;
        }

        // Inner half size and corner radius. Holds are crates with tight corners, in the same boxes as the rounder holds
        // that came before. A beam's is the box around it, which its end bands fill.
        private readonly float4 Block()
        {
            return Shape switch
            {
                ClayShape.Collector => new float4(0.16f, 0.1f, 0.3f, 0.16f),
                ClayShape.Hold => new float4(0.56f, 0.34f, 0.46f, 0.16f),
                ClayShape.Beam => new float4(1.13f, 0.14f, 0.14f, 0.06f),
                _ => new float4(0.93f, 0.48f, 0.68f, 0.16f)
            };
        }
    }
}
