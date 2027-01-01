using System;
using System.Collections.Generic;
using System.Linq;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Yard.Checks
{
    // What another count makes of a part on the ship. That part stays. A copy stays with what hangs on it where the new ring has a
    // place for it, and all others go with what hangs on them. With the same count only the gaps are filled.
    internal sealed class CopyPlan
    {
        // A copy this near to a place of the new ring has that place.
        private const float Near = 0.1f;
        private const float NearAngle = 4;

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
            var ring = plan.Standing(count);
            foreach (var copy in plan._copies.Where(copy => !ring.Contains(copy)))
            {
                plan.Gone.UnionWith(Carried(plan.Left(), copy).Append(copy));
            }
            if (!plan.Fill(ring))
            {
                return null;
            }
            plan.Others.AddRange(ring.Skip(1));
            return plan;
        }

        // The new ring from the part on, with the copies that have their place already and null where one is missing.
        private ShipPart[] Standing(int count)
        {
            var ring = new ShipPart[count];
            ring[0] = _part;
            for (var number = 1; number < count; number++)
            {
                var at = _copies.FindIndex(copy => !ring.Contains(copy) && Has(copy, number, count));
                ring[number] = at < 0 ? null : _copies[at];
            }
            return ring;
        }

        // In the same ring its number says it. Of two the other is the exact mirror image. In a larger ring each one stands on clay of its
        // own, so there only the place along the ship and the angle around it count.
        private bool Has(ShipPart copy, int number, int count)
        {
            if (count == _ring)
            {
                return _numbers[_copies.IndexOf(copy)] == number;
            }
            if (count == 2)
            {
                return Vector3.Distance(Vector3.Scale(_part.Position, new Vector3(1, 1, -1)), copy.Position) < Near;
            }
            var line = CoreLine.Ship.At(_part.Position);
            var off = math.rotate(new Symmetry { Count = count }.Round(line, number), line.Off(_part.Position));
            return math.abs(copy.Position.x - _part.Position.x) < Near && Vector3.Angle(off, line.Off(copy.Position)) < NearAngle;
        }

        // Only what is left counts, for the limit as for the clay. What hangs on the copies must not be in the way of those themselves,
        // but new ones may be too deep in it.
        private bool Fill(ShipPart[] ring)
        {
            var missing = ring.Count(part => part == null);
            var left = Left();
            if (missing == 0 || left.Parts.Count + missing > ShipBlueprint.MaxParts)
            {
                return missing == 0;
            }
            var hung = ring.Skip(1).Where(copy => copy != null).SelectMany(copy => Carried(left, copy)).ToHashSet();
            var bare = With(left.Parts.Where(part => !hung.Contains(part)));
            var standing = Array.ConvertAll(ring, part => part == null ? (Pose?)null : new Pose(part.Position, part.Rotation));
            if (!HandSeat.TryCopies(bare, bare.Parts.IndexOf(_part), standing, out var places))
            {
                return false;
            }
            foreach (var place in places)
            {
                var copy = New(place);
                ring[Array.IndexOf(ring, null)] = copy;
                left.Parts.Add(copy);
                if (!HandSeat.HasRoom(left, left.Parts.Count - 1))
                {
                    return false;
                }
            }
            return true;
        }

        private ShipPart New(Pose place)
        {
            var copy = _part.Copy();
            (copy.Position, copy.Rotation) = (place.position, place.rotation);
            return copy;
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
