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
        // Revision of the design that was refused with blocked panels.
        private int _refused = -1;

        private void ShowPanelSpace()
        {
            var wings = Wings(out var held);
            // First take what the last look found, so that the next one starts in the same frame.
            _ghost.Update(wings, Time.unscaledTime, Time.unscaledDeltaTime);
            if (_holding && _moved && _selected >= 0)
            {
                var part = _draft.Blueprint.Parts[_selected];
                if (held < 0)
                {
                    _ghost.Follow(ShipClay.Alone(part).Value, wings, held, new Pose(part.Position, part.Rotation));
                }
                else
                {
                    // The wings move, the clay that they run into stays.
                    _ghost.Follow(_field, wings, held, Pose.identity);
                }
            }
            else if (_draft.Revision != _refused)
            {
                _ghost.Forget();
            }
        }

        private void ShowBlockedPanels()
        {
            _refused = _draft.Revision;
            _ghost.Refuse(_field, Wings(out _));
        }

        // Every set of wings, and which of them is selected, or -1.
        private FixedList4096Bytes<ClayPiece> Wings(out int selected)
        {
            var wings = new FixedList4096Bytes<ClayPiece>();
            selected = -1;
            for (var i = 0; i < _draft.Blueprint.Parts.Count; i++)
            {
                if (_draft.Blueprint.Parts[i].Id == ShipClay.Wings)
                {
                    selected = i == _selected ? wings.Length : selected;
                    wings.Add(ShipClay.Mount(_draft.Blueprint.Parts[i]));
                }
            }
            return wings;
        }
    }
}
