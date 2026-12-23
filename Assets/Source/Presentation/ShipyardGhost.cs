using SpaceJunkyard.World.Ships;
using Unity.Collections;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // Shows where solar panels need room, but only while something is about to get in their way.
    internal sealed partial class Shipyard
    {
        [SerializeField] private Material _ghostClay;

        private PanelGhost _ghost;
        // Revision of the design that the ghost is about, because a part in hand moved or a launch was refused.
        private int _haunted = -1;
        // Where every set of wings is mounted, and in which revision.
        private FixedList4096Bytes<ClayPiece> _mounts;
        private int _mounted = -1;

        private void ShowPanelSpace(float now, float step)
        {
            FindMounts();
            var inHand = _holding && _moved && _selected >= 0;
            var changed = _draft.Revision != _haunted;
            _haunted = _draft.Revision;
            // Before any answer is taken, which may be about the design as it was.
            if (changed && inHand)
            {
                _ghost.Release();
            }
            else if (changed)
            {
                _ghost.Forget(_mounts);
            }
            else if (inHand)
            {
                _ghost.Stay(now);
            }
            // First take what the last look found, so that the next one starts in the same frame.
            _ghost.Update(_mounts, now, step);
            _ghost.Cover(_surface);
            if (changed && inHand)
            {
                FollowHand();
            }
            _ghost.Look();
        }

        private void FollowHand()
        {
            var part = _draft.Blueprint.Parts[_selected];
            var wings = part.Id == ShipClay.Wings;
            // Wings and pieces of clay are in the same order as their parts.
            var index = 0;
            for (var i = 0; i < _selected; i++)
            {
                var id = _draft.Blueprint.Parts[i].Id;
                index += id != ShipClay.Hull && id == ShipClay.Wings == wings ? 1 : 0;
            }
            // Wings move, but the clay that they run into stays.
            var grip = wings ? Pose.identity : new Pose(part.Position, part.Rotation);
            _ghost.Follow(_field, _mounts, wings ? index : -1, wings ? -1 : index, grip);
        }

        private void ShowBlockedPanels()
        {
            FindMounts();
            if (_draft.Revision != _haunted)
            {
                _ghost.Forget(_mounts);
            }
            _haunted = _draft.Revision;
            _ghost.Refuse(_field, _mounts);
        }

        private void FindMounts()
        {
            if (_mounted == _draft.Revision)
            {
                return;
            }
            _mounted = _draft.Revision;
            _mounts.Clear();
            foreach (var part in _draft.Blueprint.Parts)
            {
                if (part.Id == ShipClay.Wings)
                {
                    _mounts.Add(ShipClay.Mount(part));
                }
            }
        }
    }
}
