using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Yard.Checks
{
    // What keeps pieces from staying where they are, by their place in the field. The worst reason comes first.
    internal struct SeatCheck
    {
        internal PartSet Outside;
        // Too much of them is hidden in other clay. One that did not move can be among them, if another went over it.
        internal PartSet TooDeep;
        internal PartSet Apart;
        // Searches that came to no end. Each counts as clay that is not shared, so past zero the answer may be wrong.
        internal int Undecided;
        // The steps of all searches, for this answer and for finding the place.
        internal int Steps;

        internal readonly bool Valid => (Outside | TooDeep | Apart).IsEmpty;
    }

    internal struct SeatPlace
    {
        // Whether the piece came at least the least depth into any clay on its way. If not, there is no place.
        internal bool Found;
        internal float3 Center;
        internal SeatCheck Check;

        internal readonly bool Valid => Found && Check.Valid;
    }

    // Where a piece of clay may sit on a ship: a third of it stays in sight, wherever the rest is, and it is never apart from the
    // others. On its way in a bowl counts as filled, but nothing holds on to an empty one. Of a wing only the foot counts.
    internal static class Seat
    {
        // Clay that two pieces share at least, or they do not hold.
        internal const float Least = 0.03f;
        // The most of its clay that a piece may have in other clay, so that a third of it stays in sight, and what rounding may add.
        internal const float Most = 2 / 3f;
        internal const float Tolerance = 0.005f;
        // A turn may hide this much more. A part right at the limit would get stuck otherwise, as turned it is hidden a little
        // more or less, and points do not count exactly.
        internal const float Room = 0.05f;
        // No part gets deeper than this by hand, whatever rounding adds. One that is comes from an old design.
        internal const float Deepest = Most + Room + 2 * Tolerance;
        // How deep a part from the list goes in, as a share of the thickness of the thinner of the two pieces.
        internal const float Usual = 0.25f;

        // Brings a piece in from a start in the open until it sits this share deep, and with it all that moves along. Where
        // it only grazes the ship it stops at the deepest place on the way, and where it would not hold it goes on to where it
        // does. Attached are the pieces that reach the hull.
        internal static SeatPlace From(in ClayField ship, in PartSet attached, in PartSet along, int piece, float3 start,
            float3 direction, float share = Usual)
        {
            using var result = new NativeReference<SeatPlace>(Allocator.TempJob);
            new FromJob
            {
                Search = new SeatSearch(ship, attached), Along = along, Piece = piece, Start = start,
                Direction = math.normalize(direction), Share = share, Result = result
            }.Run();
            return result.Value;
        }

        // Each body is a set of pieces that move as one. They are compared with the rest of the ship and with the other
        // bodies, but not with each other.
        internal static SeatCheck Check(in ClayField ship, in PartSet attached, in FixedList512Bytes<PartSet> bodies)
        {
            using var result = new NativeReference<SeatCheck>(Allocator.TempJob);
            new CheckJob { Search = new SeatSearch(ship, attached), Bodies = bodies, Result = result }.Run();
            return result.Value;
        }

        // The clay that two pieces share, or the gap between them below zero.
        internal static float Depth(in ShipSolid a, in ShipSolid b, ref ContactWork work)
        {
            var depth = float.MinValue;
            for (var i = 0; i < a.FilledParts(); i++)
            {
                for (var j = 0; j < b.FilledParts(); j++)
                {
                    depth = math.max(depth, SolidPart.Depth(a.FilledPart(i), a.Piece, b.FilledPart(j), b.Piece, ref work));
                }
            }
            return depth;
        }

        [BurstCompile]
        private struct FromJob : IJob
        {
            internal SeatSearch Search;
            internal PartSet Along;
            internal int Piece;
            internal float3 Start;
            internal float3 Direction;
            internal float Share;
            internal NativeReference<SeatPlace> Result;

            public void Execute()
            {
                Result.Value = Search.From(Along, Piece, Start, Direction, Share);
            }
        }

        [BurstCompile]
        private struct CheckJob : IJob
        {
            internal SeatSearch Search;
            internal FixedList512Bytes<PartSet> Bodies;
            internal NativeReference<SeatCheck> Result;

            public void Execute()
            {
                Result.Value = Search.Check(Bodies);
            }
        }
    }
}
