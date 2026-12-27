using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation
{
    // What keeps pieces from staying where they are, by their place in the field. The worst reason comes first.
    internal struct SeatCheck
    {
        internal PartSet Outside;
        internal PartSet TooDeep;
        internal PartSet Apart;
        // Searches that came to no end. Each counts as clay that is not shared, so past zero the answer may be wrong.
        internal int Undecided;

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

    // Where a piece of clay may sit on a ship: never too deep in another one, and never apart from the rest. Bowls count as
    // filled for the depth, but nothing holds on to an empty one. Of a wing only the foot counts.
    internal static class Seat
    {
        // Clay that two pieces share at least, or they do not hold.
        internal const float Least = 0.03f;
        // The most of its thickness that the thinner of two pieces may sit in the other, and what rounding may add.
        internal const float Most = 0.65f;
        internal const float Tolerance = 0.005f;
        // How deep a part from the list goes in, as a share of the same thickness.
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

        // Leaves a piece and all that moves along where they are if they may stay there. Otherwise they go along the way out,
        // or in, no farther than they have to. Where that does not help either they stay, and the check says why.
        internal static SeatPlace Settle(in ClayField ship, in PartSet attached, in PartSet along, int piece, float3 away)
        {
            using var result = new NativeReference<SeatPlace>(Allocator.TempJob);
            new SettleJob { Search = new SeatSearch(ship, attached), Along = along, Piece = piece, Away = away, Result = result }.Run();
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

        // The middle of the thickest clay that a piece shares with the ship, or null if it does not hold anywhere.
        internal static float3? Shared(in ClayField ship, in ClayPiece piece)
        {
            using var result = new NativeReference<float4>(Allocator.TempJob);
            new SharedJob { Search = new SeatSearch(ship, default), Piece = piece, Result = result }.Run();
            return result.Value.w > 0 ? result.Value.xyz : null;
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
        private struct SettleJob : IJob
        {
            internal SeatSearch Search;
            internal PartSet Along;
            internal int Piece;
            internal float3 Away;
            internal NativeReference<SeatPlace> Result;

            public void Execute()
            {
                Result.Value = Search.Settle(Along, Piece, Away, default);
            }
        }

        [BurstCompile]
        private struct SharedJob : IJob
        {
            internal SeatSearch Search;
            internal ClayPiece Piece;
            internal NativeReference<float4> Result;

            public void Execute()
            {
                Result.Value = Search.Shared(new ShipSolid { Piece = Piece });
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
