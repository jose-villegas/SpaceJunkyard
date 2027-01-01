using System.Collections.Generic;
using System.Linq;
using SpaceJunkyard.World.Ships;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Yard.Checks
{
    // What another count makes of a part on the ship. That part stays. A copy stays with what hangs on it where the new ring has a
    // place for it, and all others go with what hangs on them. With the same count only the gaps are filled.
    internal sealed class CopyPlan
    {
        // A copy this near to a place of the new ring has that place.
        private const float Near = 0.1f;

        private readonly ShipBlueprint _ship;
        private readonly ShipPart _part;
        private readonly int _ring;
        private readonly List<ShipPart> _copies;
        // Where each copy stands in its ring, counted from the part.
        private readonly int[] _numbers;

        // The others of the new ring in their order around the ship, those that stay and new ones.
        internal List<ShipPart> Others { get; } = new();
        internal HashSet<ShipPart> Gone { get; } = new();

        private CopyPlan(ShipBlueprint ship, int part)
        {
            _ship = ship;
            _part = ship.Parts[part];
            var copies = ship.Copies(part);
            var slots = ship.Slots(copies, out _ring);
            var first = slots[copies.IndexOf(part)];
            _copies = copies.ConvertAll(copy => ship.Parts[copy]);
            _numbers = slots.Select(slot => (slot - first + _ring) % _ring).ToArray();
        }

        // Null if there is no room for one of them. The ship itself stays as it is.
        internal static CopyPlan Of(ShipBlueprint ship, int part, int count)
        {
            var plan = new CopyPlan(ship, part);
            if (count > 1 && !plan.Spread(count))
            {
                return null;
            }
            foreach (var copy in plan._copies.Where(copy => copy != plan._part && !plan.Others.Contains(copy)))
            {
                plan.Gone.UnionWith(Carried(plan.Left(), copy).Append(copy));
            }
            return plan.Fits() ? plan : null;
        }

        private bool Spread(int count)
        {
            // What hangs on the copies must not be in the way of those themselves.
            var bare = _copies.Where(copy => copy != _part).SelectMany(copy => Carried(_ship, copy)).ToHashSet();
            var ship = With(_ship.Parts.Where(part => !bare.Contains(part)));
            if (!HandSeat.TryCopies(ship, ship.Parts.IndexOf(_part), count, out var places))
            {
                return false;
            }
            for (var i = 0; i < places.Length; i++)
            {
                Others.Add(Standing(i + 1, count, places[i]) ?? New(places[i]));
            }
            return true;
        }

        // The copy that has this place already, or null.
        private ShipPart Standing(int number, int count, Pose place)
        {
            return _copies.Where((copy, i) => copy != _part && !Others.Contains(copy) &&
                    (count == _ring ? _numbers[i] == number : Vector3.Distance(copy.Position, place.position) < Near))
                .FirstOrDefault();
        }

        private ShipPart New(Pose place)
        {
            var copy = _part.Copy();
            (copy.Position, copy.Rotation) = (place.position, place.rotation);
            return copy;
        }

        // New ones may be too deep in what stays on the others.
        private bool Fits()
        {
            var ship = Left();
            foreach (var copy in Others.Where(copy => !_copies.Contains(copy)))
            {
                ship.Parts.Add(copy);
                if (ship.Parts.Count > ShipBlueprint.MaxParts || !HandSeat.HasRoom(ship, ship.Parts.Count - 1))
                {
                    return false;
                }
            }
            return true;
        }

        private ShipBlueprint Left()
        {
            return With(_ship.Parts.Where(part => !Gone.Contains(part)));
        }

        private ShipBlueprint With(IEnumerable<ShipPart> parts)
        {
            return new ShipBlueprint { Version = _ship.Version, Name = _ship.Name, Blend = _ship.Blend, Join = _ship.Join, Parts = parts.ToList() };
        }

        private static IEnumerable<ShipPart> Carried(ShipBlueprint ship, ShipPart part)
        {
            return CarryCheck.On(ship, ship.Parts.IndexOf(part)).ConvertAll(index => ship.Parts[index]);
        }
    }
}
