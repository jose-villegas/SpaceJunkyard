using SpaceJunkyard.World.Ships;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // Tries places on a ship for one more part that is tapped on the tray. A wing stands on the clay there.
    internal readonly struct SpotSearch
    {
        // Half as long as the longest part, a booster.
        private const float Room = 1.4f;

        private readonly ShipBlueprint _ship;
        private readonly string _id;
        private readonly bool _stands;
        private readonly PartStand _stand;
        // The ship as it is.
        private readonly WingClearance _wings;
        private readonly bool _openWings;

        internal SpotSearch(ShipBlueprint ship, string id, bool openWings)
        {
            _ship = ship;
            _id = id;
            _stands = PartLibrary.TryFindStand(id, out _stand) && _stand.Rig;
            _wings = new WingClearance { Field = ShipClay.Build(ship), Wings = ShipClay.Masts(ship) };
            var wings = _wings;
            _openWings = openWings && !wings.Blocked();
        }

        // Free, and with room for the solar wings.
        internal bool Fits(Vector3 spot, out Pose pose)
        {
            if (!IsFree(spot, out pose))
            {
                return false;
            }
            return !_openWings || LeavesWingsOpen(pose);
        }

        // Whether a part put here may get in the way of the wings, or a new wing in the way of anything.
        internal bool Crowds(Vector3 spot, Pose pose)
        {
            return _openWings && (_stands ? !LeavesWingsOpen(pose) : IsNearWing(spot));
        }

        private bool LeavesWingsOpen(Pose pose)
        {
            var part = new ShipPart { Id = _id, Position = pose.position, Rotation = pose.rotation, Join = _ship.Join };
            var wings = _wings;
            wings.Field.Pieces.Add(ShipClay.Alone(part).Value.Pieces[0]);
            wings.Field.Blend = part.Join == ClayJoin.Soft ? _ship.Blend : wings.Field.Blend;
            if (ShipClay.TryMount(part, out var mast))
            {
                wings.Wings.Add(mast);
            }
            return !wings.Blocked();
        }

        // Too close to a mast or to where panels turn for any part to be sure of its room. Quick, for a search of many places.
        private bool IsNearWing(Vector3 spot)
        {
            for (var i = 0; i < _wings.Wings.Length; i++)
            {
                var mast = _wings.Wings[i];
                if (Mathf.Min(mast.Distance(spot), new PanelDrum(mast).Distance(spot)) < Room)
                {
                    return true;
                }
            }
            return false;
        }

        // Away from the middles of all other parts.
        internal bool IsFree(Vector3 spot, out Pose pose)
        {
            pose = new Pose(spot, Quaternion.identity);
            if (_stands)
            {
                pose = new Footing { Clay = _wings.Field }.At(spot, pose.rotation, _stand);
            }
            foreach (var part in _ship.Parts)
            {
                // Every part sits on the hull, so its centre does not count.
                if (part.Id != ShipClay.Hull && Vector3.Distance(part.Position, pose.position) < 0.5f)
                {
                    return false;
                }
            }
            return true;
        }
    }
}
