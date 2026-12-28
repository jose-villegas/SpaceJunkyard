using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // Looks for a place for one more part that is tapped on the tray: on the hull, no deeper than it may be in anything, and
    // with room for all solar wings, unless something is in their way already.
    internal struct SpotSearch
    {
        // As close to each other as the middles of two parts may be.
        private const float Apart = 0.5f;
        private const float Grid = 0.25f;
        // A part that had to make way by less still is where it was meant to be.
        private const float Shifted = 0.1f;

        // Where extra modules land. Each spot is near the bare hull. The first two are behind the cabin: the usual view shows
        // them, and high up a heavy part makes up for the tank under Mochi.
        private static readonly float3[] Spares =
        {
            new(0.9f, 0.62f, -0.95f), new(0.9f, 0.62f, 0.95f),
            new(-1.25f, -0.2f, 1.55f), new(-1.25f, -0.2f, -1.55f), new(0.55f, -0.13f, 1.84f), new(0.55f, -0.13f, -1.84f),
            new(0.55f, -1.15f, 0), new(-1.2f, -1.15f, 0), new(1.3f, -1.1f, 0), new(-0.3f, -0.95f, 0.95f),
            new(-0.3f, -0.95f, -0.95f), new(0.95f, -0.95f, 0.95f), new(0.95f, -0.95f, -0.95f)
        };

        // The ship as it is, and how its clay melts with the part.
        private WingClearance _wings;
        private float _blend;
        // Its pieces that do not hang on the hull, as at launch.
        private PartSet _loose;
        // The part, wherever it is, and its mast if it is a wing.
        private ClayPiece _piece;
        private PartStand _stand;
        private SolarMast _mast;
        private bool _wing;
        private FixedList4096Bytes<Like> _likes;

        // Where the example carries the same kind of part. The very same one also stands as that does.
        private struct Like
        {
            internal Pose Pose;
            internal bool Same;
        }

        internal struct Spot
        {
            internal bool Found;
            internal Pose Pose;
            // Places that were looked at.
            internal int Tried;
        }

        // Prefer where Mochi carries the same kind of module. False if the ship is full, or if no place is left.
        internal static bool TryFind(ShipCatalog catalog, string id, ShipBlueprint ship, ShipBlueprint example, out Pose pose)
        {
            var spot = Find(catalog, id, ship, example);
            pose = spot.Pose;
            return spot.Found;
        }

        internal static Spot Find(ShipCatalog catalog, string id, ShipBlueprint ship, ShipBlueprint example)
        {
            if (ship.Parts.Count >= ShipBlueprint.MaxParts)
            {
                return new Spot { Pose = Pose.identity };
            }
            using var result = new NativeReference<Spot>(Allocator.TempJob);
            var job = new FindJob { Search = Of(catalog, id, ship, example), Result = result };
            // Too large to be passed on as a copy.
            job.RunByRef();
            return result.Value;
        }

        // For the ships that run out of good spots. Only close to the hull, however large the build area, and not in the
        // flight deck. Goes on from this cell of the grid and leaves with the one after.
        internal static bool OnHull(ref int cell, out float3 spot)
        {
            var half = ClayField.HullBlock.xyz + ClayField.HullBlock.w + Grid;
            var low = math.floor((ClayField.HullCenter - half) / Grid) * Grid;
            var count = (int3)math.floor((ClayField.HullCenter + half - low) / Grid) + 1;
            while (cell < count.x * count.y * count.z)
            {
                spot = low + Grid * new float3(cell / count.z % count.x, cell / count.z / count.x, cell % count.z);
                cell++;
                if (math.abs(ShipSolid.Hull.Distance(spot)) <= Grid / 2 && ShipSolid.Deck.Distance(spot) > 0)
                {
                    return true;
                }
            }
            spot = default;
            return false;
        }

        private static SpotSearch Of(ShipCatalog catalog, string id, ShipBlueprint ship, ShipBlueprint example)
        {
            var part = new ShipPart { Id = id, Position = Vector3.zero, Rotation = Quaternion.identity, Join = ship.Join };
            var search = new SpotSearch
            {
                _wings = new WingClearance { Field = ShipClay.Build(ship), Wings = ShipClay.Masts(ship) },
                _piece = ShipClay.Alone(part).Value.Pieces[0]
            };
            search._blend = part.Join == ClayJoin.Soft ? ship.Blend : search._wings.Field.Blend;
            search._wing = ShipClay.TryMount(part, out search._mast);
            PartLibrary.TryFindStand(id, out search._stand);
            if (example == null || !catalog.TryFind(id, out var own))
            {
                return search;
            }
            foreach (var like in example.Parts)
            {
                if (catalog.TryFind(like.Id, out var other) && other.Kind == own.Kind)
                {
                    search._likes.Add(new Like { Pose = new Pose(like.Position, like.Rotation), Same = like.Id == id });
                }
            }
            return search;
        }

        private Spot Find()
        {
            var spot = new Spot();
            var openWings = !_wings.Blocked();
            _loose = ~new ShipAttachment(_wings.Field).Attach();
            for (var i = 0; i < _likes.Length && !spot.Found; i++)
            {
                spot.Pose = _likes[i].Pose;
                spot.Found = _likes[i].Same ? FitsAsItIs(ref spot, openWings) : Fits(_likes[i].Pose.position, ref spot, openWings);
            }
            if (!spot.Found)
            {
                FitSpare(ref spot, openWings);
            }
            for (var cell = 0; !spot.Found && OnHull(ref cell, out var place);)
            {
                spot.Found = Fits(place, ref spot, openWings);
            }
            return spot;
        }

        // The first good spot that it need not leave, or else the first that it fits near.
        private void FitSpare(ref Spot spot, bool openWings)
        {
            var (near, shifted) = (false, Pose.identity);
            for (var i = 0; i < Spares.Length; i++)
            {
                if (!Fits(Spares[i], ref spot, openWings))
                {
                    continue;
                }
                if (!_stand.Long || math.distance(Spares[i], spot.Pose.position) < Shifted)
                {
                    spot.Found = true;
                    return;
                }
                (near, shifted) = (true, near ? shifted : spot.Pose);
            }
            (spot.Found, spot.Pose) = (near, shifted);
        }

        private readonly bool Fits(float3 place, ref Spot spot, bool openWings)
        {
            var stance = Stance.New(_stand);
            spot.Pose = new Footing().At(place, ref stance, _stand);
            // Half sunk into the clay. Hanging from it, a heavy part would pull the weight of a small ship out of line.
            spot.Pose.position = _stand.Long ? place : spot.Pose.position;
            return Fits(stance, ref spot, openWings);
        }

        private readonly bool FitsAsItIs(ref Spot spot, bool openWings)
        {
            return Fits(new Footing().Hold(spot.Pose, _stand), ref spot, openWings);
        }

        private readonly bool Fits(in Stance stance, ref Spot spot, bool openWings)
        {
            spot.Tried++;
            return IsFree(spot.Pose.position) && new Footing { Clay = _wings.Field, Loose = _loose }.TrySeat(_piece, stance, _stand, ref spot.Pose) &&
                IsFree(spot.Pose.position) && (!openWings || LeavesWingsOpen(spot.Pose));
        }

        private readonly bool LeavesWingsOpen(Pose part)
        {
            var wings = _wings;
            var piece = _piece;
            (piece.Center, piece.Rotation) = (part.position, math.normalize(part.rotation));
            wings.Field.Pieces.Add(piece);
            wings.Field.Blend = _blend;
            if (_wing)
            {
                var mast = _mast;
                mast.Hinge = math.mul(new RigidTransform(piece.Rotation, piece.Center), mast.Hinge);
                wings.Wings.Add(mast);
            }
            return !wings.Blocked();
        }

        // Away from the middles of all other parts. Every part sits on the hull, so its middle does not count.
        private readonly bool IsFree(float3 spot)
        {
            for (var i = 0; i < _wings.Field.Pieces.Length; i++)
            {
                if (math.distance(_wings.Field.Pieces[i].Center, spot) < Apart)
                {
                    return false;
                }
            }
            return true;
        }

        [BurstCompile]
        private struct FindJob : IJob
        {
            internal SpotSearch Search;
            internal NativeReference<Spot> Result;

            public void Execute()
            {
                Result.Value = Search.Find();
            }
        }
    }
}
