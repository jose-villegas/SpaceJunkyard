using System.Collections.Generic;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // Looks for a place for one more part that is tapped on the tray: on the hull, no deeper than it may be in anything, and
    // with room for all solar wings, unless something is in their way already.
    internal readonly struct SpotSearch
    {
        // As close to each other as the middles of two parts may be.
        private const float Apart = 0.5f;
        private const float Grid = 0.25f;
        // A part that had to make way by less still is where it was meant to be.
        private const float Shifted = 0.1f;

        // Where extra modules land. Each spot is near the bare hull.
        private static readonly float3[] Spares =
        {
            new(-1.25f, -0.2f, 1.55f), new(-1.25f, -0.2f, -1.55f), new(0.55f, -0.13f, 1.84f), new(0.55f, -0.13f, -1.84f),
            new(0.55f, -1.15f, 0), new(-1.2f, -1.15f, 0), new(1.3f, -1.1f, 0), new(-0.3f, -0.95f, 0.95f),
            new(-0.3f, -0.95f, -0.95f), new(0.95f, -0.95f, 0.95f), new(0.95f, -0.95f, -0.95f)
        };

        private readonly ShipBlueprint _ship;
        private readonly string _id;
        private readonly PartStand _stand;
        // The ship as it is.
        private readonly WingClearance _wings;
        private readonly bool _openWings;

        private SpotSearch(ShipBlueprint ship, string id)
        {
            _ship = ship;
            _id = id;
            PartLibrary.TryFindStand(id, out _stand);
            _wings = new WingClearance { Field = ShipClay.Build(ship), Wings = ShipClay.Masts(ship) };
            var wings = _wings;
            _openWings = !wings.Blocked();
        }

        // Prefer where Mochi carries the same kind of module. False if the ship is full, or if no place is left.
        internal static bool TryFind(ShipCatalog catalog, string id, ShipBlueprint ship, ShipBlueprint example, out Pose pose)
        {
            pose = Pose.identity;
            if (ship.Parts.Count >= ShipBlueprint.MaxParts)
            {
                return false;
            }
            var search = new SpotSearch(ship, id);
            if (example != null)
            {
                foreach (var part in example.Parts)
                {
                    if (search.FitsLike(part, catalog, out pose))
                    {
                        return true;
                    }
                }
            }
            if (search.FitsSpare(out pose))
            {
                return true;
            }
            foreach (var spot in OnHull())
            {
                if (search.Fits(spot, out pose))
                {
                    return true;
                }
            }
            return false;
        }

        // For the ships that run out of good spots. Only close to the hull, however large the build area, and not in the
        // flight deck.
        internal static IEnumerable<float3> OnHull()
        {
            var half = ClayField.HullBlock.xyz + ClayField.HullBlock.w + Grid;
            var low = math.floor((ClayField.HullCenter - half) / Grid) * Grid;
            var high = ClayField.HullCenter + half;
            for (var y = low.y; y <= high.y; y += Grid)
            {
                for (var x = low.x; x <= high.x; x += Grid)
                {
                    for (var z = low.z; z <= high.z; z += Grid)
                    {
                        var spot = new float3(x, y, z);
                        if (math.abs(ShipSolid.Hull.Distance(spot)) <= Grid / 2 && ShipSolid.Deck.Distance(spot) > 0)
                        {
                            yield return spot;
                        }
                    }
                }
            }
        }

        // The very same part stands just as this one does, and another of its kind at the same spot.
        private bool FitsLike(ShipPart part, ShipCatalog catalog, out Pose pose)
        {
            if (part.Id == _id)
            {
                return Fits(new Pose(part.Position, part.Rotation), out pose);
            }
            pose = Pose.identity;
            return catalog.TryFind(_id, out var own) && catalog.TryFind(part.Id, out var other) && other.Kind == own.Kind &&
                Fits(part.Position, out pose);
        }

        // The first good spot that it need not leave, or else the first that it fits near.
        private bool FitsSpare(out Pose pose)
        {
            Pose? shifted = null;
            foreach (var spot in Spares)
            {
                var fits = Fits(spot, out pose);
                if (fits && (!_stand.Long || math.distance(spot, pose.position) < Shifted))
                {
                    return true;
                }
                shifted ??= fits ? pose : null;
            }
            pose = shifted ?? Pose.identity;
            return shifted != null;
        }

        private bool Fits(float3 spot, out Pose pose)
        {
            var stance = Stance.New(_stand);
            pose = new Footing().At(spot, ref stance, _stand);
            // Half sunk into the clay. Hanging from it, a heavy part would pull the weight of a small ship out of line.
            pose.position = _stand.Long ? spot : pose.position;
            return Fits(stance, ref pose);
        }

        private bool Fits(Pose part, out Pose pose)
        {
            pose = part;
            return Fits(new Footing().Hold(part, _stand), ref pose);
        }

        private bool Fits(in Stance stance, ref Pose pose)
        {
            if (!IsFree(pose.position))
            {
                return false;
            }
            var part = new ShipPart { Id = _id, Position = pose.position, Rotation = pose.rotation, Join = _ship.Join };
            if (!new Footing { Clay = _wings.Field }.TrySeat(ShipClay.Alone(part).Value.Pieces[0], stance, _stand, ref pose) ||
                !IsFree(pose.position))
            {
                return false;
            }
            if (!_openWings)
            {
                return true;
            }
            part.Position = pose.position;
            var wings = _wings;
            wings.Field.Pieces.Add(ShipClay.Alone(part).Value.Pieces[0]);
            wings.Field.Blend = part.Join == ClayJoin.Soft ? _ship.Blend : wings.Field.Blend;
            if (ShipClay.TryMount(part, out var mast))
            {
                wings.Wings.Add(mast);
            }
            return !wings.Blocked();
        }

        // Away from the middles of all other parts.
        private bool IsFree(Vector3 spot)
        {
            foreach (var part in _ship.Parts)
            {
                // Every part sits on the hull, so its centre does not count.
                if (part.Id != ShipClay.Hull && Vector3.Distance(part.Position, spot) < Apart)
                {
                    return false;
                }
            }
            return true;
        }
    }
}
