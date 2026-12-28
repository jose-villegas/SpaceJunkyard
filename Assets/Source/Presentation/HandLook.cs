using System.Collections.Generic;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // How a part in hand and all that hangs on it are seen, and for a moment after they were let go. Where they hold they are
    // clay of the ship. Elsewhere they come off it and one can see through them.
    internal sealed class HandLook
    {
        // How much of what is behind them they hide off the ship.
        internal const float Clear = 0.5f;

        // As they are seen, the part in hand first.
        private readonly List<ShipPart> _parts = new();
        private readonly List<Pose> _from = new();
        private readonly List<int> _indices = new();
        // Their places among the pieces of the field, and all of those as a set.
        private readonly List<int> _places = new();
        private PartSet _pieces;
        private HandGlide _glide;
        private Pose _seen;

        internal bool Any => _parts.Count > 0;
        // Their places in the list of parts.
        internal PartSet Load { get; private set; }
        internal Pose Seen => _seen;
        // How far they are off the ship, from 0 to 1.
        internal float Share { get; private set; }
        // They do not hold where they are, or have only just come to where they do.
        internal bool Loose { get; private set; }
        internal bool Moving => Any && (Loose || _glide.Moving);
        // Of what is behind them, how much they hide.
        internal float Cover => Mathf.Lerp(1, Clear, Share);

        internal void Take(ShipBlueprint ship, IReadOnlyList<int> load, bool misplaced = false)
        {
            End();
            Share = misplaced ? 1 : 0;
            Loose = misplaced;
            var set = new PartSet();
            foreach (var index in load)
            {
                set.Add(index);
                var part = ship.Parts[index];
                _parts.Add(part.Copy());
                _from.Add(new Pose(part.Position, part.Rotation));
                _indices.Add(index);
                var place = 0;
                for (var i = 0; i < index; i++)
                {
                    place += ShipClay.IsPiece(ship.Parts[i]) ? 1 : 0;
                }
                _places.Add(place);
                _pieces.Add(place);
            }
            Load = set;
            _seen = _from[0];
        }

        internal void Follow(Pose from, Pose to, float3 finger, float3 sight, float perPoint)
        {
            if (!UiMotion.Reduced)
            {
                _glide.Follow(from, to, finger, sight, perPoint);
            }
        }

        // The part in hand is here now, and holds there or not.
        internal void Frame(Pose place, bool fits, float seconds)
        {
            _glide.Pass(seconds);
            Share = Mathf.MoveTowards(Share, fits ? 0 : 1, seconds / UiMotion.Short);
            Loose = !fits || Share > 0;
            _seen = _glide.Seen(place);
            var from = _from[0];
            var swing = math.mul(_seen.rotation, math.conjugate(math.normalize(from.rotation)));
            for (var i = 0; i < _parts.Count; i++)
            {
                _parts[i].Position = (float3)_seen.position + math.rotate(swing, _from[i].position - from.position);
                _parts[i].Rotation = math.normalize(math.mul(swing, _from[i].rotation));
            }
        }

        internal void End()
        {
            _parts.Clear();
            _from.Clear();
            _indices.Clear();
            _places.Clear();
            _pieces = default;
            Load = default;
            _glide = default;
            Share = 0;
            Loose = false;
        }

        // The clay of the ship as it is seen: without them, or with them on their way. Always without the pieces that stray.
        internal ClayField Field(in ClayField ship, bool off, in PartSet strays = default)
        {
            var field = ship;
            for (var i = 0; i < _places.Count && Moving && !off; i++)
            {
                ref var piece = ref field.Pieces.ElementAt(_places[i]);
                piece.Center = math.clamp(_parts[i].Position, -ShipBlueprint.Reach, ShipBlueprint.Reach);
                piece.Rotation = _parts[i].Rotation;
            }
            var gone = off ? strays | _pieces : strays;
            return gone.IsEmpty ? field : field.Subset(~gone, false);
        }

        // A part of the ship as it is seen, if it is one of them.
        internal bool TryFind(int index, out ShipPart part)
        {
            var at = _indices.IndexOf(index);
            part = at >= 0 ? _parts[at] : null;
            return at >= 0;
        }
    }
}
