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
        // Rings are looked for this far apart along the ship.
        private const float Slice = 0.2f;
        private const int Slices = 40;
        // Once there is a good place where the ship tips, no more than this many are looked at for one where it does not. Some
        // ships do not balance with the part anywhere.
        private const int Enough = 200;
        // Where one starts that the example says nothing about, and where a wing stands that is the only one: up on the cabin.
        private const float Usual = 0.9f;
        private const float Top = -0.9f;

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
        // The pieces that nothing may stand behind.
        private PartSet _engines;
        private Symmetry _symmetry;
        private PushKeeper _push;
        // How much of each piece of the ship is hidden already.
        private FixedList512Bytes<float> _cover;
        // Only a quick try at each place.
        private bool _hasty;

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
            // Where its copies go.
            internal FixedList512Bytes<Pose> Copies;
            // Places that were looked at.
            internal int Tried;
            // There was a good place, but the ship would have no balanced push with the part there.
            internal bool Tips;
        }

        // Prefer where Mochi carries the same kind of module. False if the ship is full, or if no place is left.
        internal static bool TryFind(ShipCatalog catalog, string id, ShipBlueprint ship, ShipBlueprint example, out Pose pose)
        {
            var spot = Find(catalog, id, ship, example);
            pose = spot.Pose;
            return spot.Found;
        }

        // For one part or as many copies of it, all of them or none. Unless it is hasty, it takes its time from the start. Both
        // find a place if there is one.
        internal static Spot Find(ShipCatalog catalog, string id, ShipBlueprint ship, ShipBlueprint example, int count = 1,
            bool hasty = true)
        {
            if (ship.Parts.Count + count > ShipBlueprint.MaxParts)
            {
                return new Spot { Pose = Pose.identity };
            }
            using var result = new NativeReference<Spot>(Allocator.TempJob);
            var search = Of(catalog, id, ship, example);
            search._symmetry = new Symmetry { Count = count, Core = CoreLine.Ship };
            search._hasty = hasty;
            var job = new FindJob { Search = search, Result = result };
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
            var piece = 0;
            foreach (var other in ship.Parts)
            {
                if (!ShipClay.IsPiece(other))
                {
                    continue;
                }
                if (PartLibrary.TryFindStand(other.Id, out var stand) && stand.Engine)
                {
                    search._engines.Add(piece);
                }
                piece++;
            }
            if (!catalog.TryFind(id, out var own))
            {
                return search;
            }
            search._push = PushKeeper.Of(ship, catalog, own);
            if (example == null)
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
            _cover = new SeatSearch(_wings.Field, default).Cover();
            var spot = Look();
            if (_hasty && !spot.Found)
            {
                // Never says that there is no room before it has looked closely.
                _hasty = false;
                spot = spot.Tips ? spot : LookAgain(spot.Tried);
            }
            if (!spot.Found && spot.Tips)
            {
                // Then balance does not count at all, and the part goes where it would have gone without it.
                _push = default;
                spot = LookAgain(spot.Tried);
            }
            return spot;
        }

        private Spot LookAgain(int tried)
        {
            var spot = Look();
            spot.Tried += tried;
            return spot;
        }

        private Spot Look()
        {
            var spot = new Spot();
            var openWings = !_wings.Blocked();
            _loose = ~new ShipAttachment(_wings.Field).Attach();
            if (_symmetry.Count > 2)
            {
                spot.Found = FitsRing(ref spot, openWings);
                return spot;
            }
            spot.Found = _symmetry.Count == 1 && FitsMiddle(ref spot, openWings);
            for (var i = 0; i < _likes.Length && !spot.Found; i++)
            {
                spot.Pose = _likes[i].Pose;
                spot.Found = _likes[i].Same ? FitsAsItIs(ref spot, openWings) : Fits(_likes[i].Pose.position, ref spot, openWings);
            }
            if (!spot.Found)
            {
                FitSpare(ref spot, openWings);
            }
            for (var cell = 0; !spot.Found && !(spot.Tips && spot.Tried >= Enough) && OnHull(ref cell, out var place);)
            {
                spot.Found = Fits(place, ref spot, openWings);
            }
            return spot;
        }

        // One wing stands up on the cabin. One engine pushes from the tail, behind whatever is there but another engine, and so
        // does a part of a kind that the example has none of. All others are in the middle where the example has them.
        private readonly bool FitsMiddle(ref Spot spot, bool openWings)
        {
            if (_stand.Rig)
            {
                return FitsFrom(_symmetry.Core.At(new float3(Top, 0, 0)).Point, math.up(), new Footing(), ref spot, openWings);
            }
            if (!_stand.Engine && _likes.Length > 0)
            {
                return false;
            }
            var ship = new Footing { Clay = _wings.Field };
            var tail = _symmetry.Core.At(ShipBlueprint.Reach);
            ship.Look(tail.Point, -tail.Way, 0, ShipBlueprint.Reach.x, out var at, out _);
            var place = tail.Point - at * tail.Way;
            for (var i = _engines.Next(-1); i < _wings.Field.Pieces.Length; i = _engines.Next(i))
            {
                if (_wings.Field.Pieces[i].Distance(place) < Shifted)
                {
                    return false;
                }
            }
            return FitsFrom(place, tail.Way, ship, ref spot, openWings);
        }

        // As near along the ship as they can be to where the example has the part. Three have one below, so that none is in the
        // way of the fin, and four stand to both sides of it.
        private readonly bool FitsRing(ref Spot spot, bool openWings)
        {
            var from = _likes.Length > 0 ? _likes[0].Pose.position.x : Usual;
            // As its copies are, the first one is set down on the ship as it is, or a second ring would be uneven.
            var ship = new Footing { Clay = _wings.Field };
            var angle = _symmetry.Count % 2 != 0 ? math.PI / 2 : _symmetry.Count % 4 == 0 ? math.PI / _symmetry.Count : 0;
            for (var i = 0; i < Slices; i++)
            {
                var x = from + (i % 2 == 0 ? -1 : 1) * (i + 1) / 2 * Slice;
                // Round the nose or the tail they would crowd each other.
                if (math.abs(x - ClayField.HullCenter.x) > ClayField.HullBlock.x)
                {
                    continue;
                }
                var line = _symmetry.Core.At(new float3(x, 0, 0));
                if (FitsFrom(line.Point, math.rotate(quaternion.AxisAngle(line.Way, angle), new float3(0, 0, 1)), ship, ref spot, openWings))
                {
                    return true;
                }
            }
            return false;
        }

        // On the clay that is met from here, inside or outside of it.
        private readonly bool FitsFrom(float3 from, float3 away, in Footing ground, ref Spot spot, bool openWings)
        {
            ground.Look(from, -away, 0, Shifted, out var at, out _);
            var stance = Stance.New(_stand);
            stance.Normal = away;
            spot.Pose = ground.At(from - at * away, ref stance, _stand);
            return Fits(stance, ref spot, openWings);
        }

        // The first good spot that it need not leave, or else the first that it fits near.
        private void FitSpare(ref Spot spot, bool openWings)
        {
            // With its copies, as each place that is tried after it leaves its own.
            var (near, shifted, copies) = (false, Pose.identity, new FixedList512Bytes<Pose>());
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
                (near, shifted, copies) = near ? (true, shifted, copies) : (true, spot.Pose, spot.Copies);
            }
            (spot.Found, spot.Pose, spot.Copies) = (near, shifted, copies);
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
            return IsFree(spot.Pose.position) && new Footing { Clay = _wings.Field, Loose = _loose }
                    .TrySeat(_piece, stance, _stand, ref spot.Pose, _cover, _hasty) &&
                IsFree(spot.Pose.position) && Spreads(stance, ref spot) && (!openWings || LeavesWingsOpen(spot)) && KeepsPush(ref spot);
        }

        // A swapped hold must not ground a ship that would fly with the new one elsewhere.
        private readonly bool KeepsPush(ref Spot spot)
        {
            var keeps = _push.Keeps(spot.Pose, spot.Copies);
            spot.Tips |= !keeps;
            return keeps;
        }

        private readonly bool Spreads(in Stance stance, ref Spot spot)
        {
            if (_symmetry.Count == 1)
            {
                return true;
            }
            var first = new Held { Pose = spot.Pose, Stance = stance, OnClay = true };
            var seat = HandSeat.Alone(_wings.Field, ~_loose, _piece, _stand, _symmetry);
            seat.Cover = _cover;
            var free = seat.TrySpread(first, ref spot.Copies);
            for (var i = 0; i < spot.Copies.Length && free; i++)
            {
                free = IsFree(spot.Copies[i].position);
            }
            return free;
        }

        private readonly bool LeavesWingsOpen(in Spot spot)
        {
            var wings = _wings;
            Add(ref wings, spot.Pose);
            foreach (var copy in spot.Copies)
            {
                Add(ref wings, copy);
            }
            return !wings.Blocked();
        }

        private readonly void Add(ref WingClearance wings, Pose part)
        {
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
