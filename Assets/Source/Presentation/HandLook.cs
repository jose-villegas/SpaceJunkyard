using System.Collections.Generic;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // How a part in hand and all that hangs on it are seen, and for a moment after they were let go. Where they may stay they
    // are clay of the ship. Elsewhere they come off it and one can see through them.
    internal sealed class HandLook
    {
        // How much of what is behind them they hide off the ship.
        private const float Clear = 0.5f;

        // As they are seen, the part in hand first.
        private readonly List<ShipPart> _parts = new();
        private readonly List<Pose> _from = new();
        private readonly List<int> _indices = new();
        // Their places among the pieces of the field, and all of those as a set.
        private readonly List<int> _places = new();
        private PartSet _pieces;
        private HandGlide _glide;
        private Pose _seen;
        // On the way back to where it was picked up, or to the list, where it is no more.
        private Pose _left;
        private Pose _home;
        private float _leftShare;
        private float _gone;
        private bool _ends;

        internal bool Any => _parts.Count > 0;
        // As a list, since these are gone through many times a frame.
        internal List<ShipPart> Parts => _parts;
        internal Pose From => _from[0];
        internal Pose Seen => _seen;
        // How far they are off the ship, from 0 to 1.
        internal float Share { get; private set; }
        internal bool Returning { get; private set; }
        // They may not stay where they are, or have only just come to where they may.
        internal bool Loose { get; private set; }
        internal bool Moving => Any && (Returning || Loose || _glide.Moving);
        // Of what is behind them, how much they hide.
        internal float Cover => Mathf.Lerp(1, Clear, Share) * (Returning && _ends ? 1 - _gone : 1);

        // How much the sign shows that tells why.
        internal float Told => Returning && _ends ? Share * (1 - _gone) : Share;

        internal void Take(ShipBlueprint ship, IReadOnlyList<int> load)
        {
            End();
            foreach (var index in load)
            {
                var part = ship.Parts[index];
                _parts.Add(new ShipPart { Id = part.Id, Position = part.Position, Rotation = part.Rotation, Join = part.Join });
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
            _seen = From;
        }

        internal void Follow(Pose from, Pose to, float3 finger, float3 sight, float perPoint)
        {
            if (!UiMotion.Reduced)
            {
                _glide.Follow(from, to, finger, sight, perPoint);
            }
        }

        // The part in hand is here now, and may stay there or not.
        internal void Frame(Pose place, bool fits, float seconds)
        {
            _glide.Pass(seconds);
            if (Returning)
            {
                GoBack(seconds);
            }
            else
            {
                Share = Mathf.MoveTowards(Share, fits ? 0 : 1, seconds / UiMotion.Short);
                Loose = !fits || Share > 0;
                _seen = _glide.Seen(place);
            }
            if (!Any)
            {
                return;
            }
            var swing = math.mul(_seen.rotation, math.conjugate(math.normalize(From.rotation)));
            for (var i = 0; i < _parts.Count; i++)
            {
                _parts[i].Position = (float3)_seen.position + math.rotate(swing, _from[i].position - From.position);
                _parts[i].Rotation = math.normalize(math.mul(swing, _from[i].rotation));
            }
        }

        // It was let go where it may not stay. A new part goes to the list, and ends there.
        internal void Return(Pose home, bool ends)
        {
            (_left, _home, _leftShare, _ends, _gone) = (_seen, UiMotion.Reduced && ends ? _seen : home, Share, ends, 0);
            _glide = default;
            Returning = Loose = true;
            if (ends)
            {
                // The ship has none of it any more.
                _pieces = default;
                _places.Clear();
                _indices.Clear();
            }
        }

        internal void End()
        {
            _parts.Clear();
            _from.Clear();
            _indices.Clear();
            _places.Clear();
            _pieces = default;
            _glide = default;
            Share = 0;
            Returning = Loose = false;
        }

        // The clay of the ship as it is seen: without them, or with them on their way.
        internal ClayField Field(in ClayField ship, bool off)
        {
            if (off)
            {
                return ship.Subset(~_pieces, false);
            }
            var field = ship;
            for (var i = 0; i < _places.Count && Moving; i++)
            {
                ref var piece = ref field.Pieces.ElementAt(_places[i]);
                piece.Center = math.clamp(_parts[i].Position, -ShipBlueprint.Reach, ShipBlueprint.Reach);
                piece.Rotation = _parts[i].Rotation;
            }
            return field;
        }

        // A part of the ship as it is seen, if it is one of them.
        internal bool TryFind(int index, out ShipPart part)
        {
            var at = _indices.IndexOf(index);
            part = at >= 0 ? _parts[at] : null;
            return at >= 0;
        }

        // The side of the build area that one of them is the farthest past, as an axis and a direction.
        internal (int Axis, float Side) Edge()
        {
            var (axis, side, most) = (0, 1f, float.MinValue);
            foreach (var part in _parts)
            {
                for (var i = 0; i < 3; i++)
                {
                    var past = math.abs(part.Position[i]) - ShipBlueprint.Reach[i];
                    (axis, side, most) = past > most ? (i, math.sign(part.Position[i]), past) : (axis, side, most);
                }
            }
            return (axis, side);
        }

        private void GoBack(float seconds)
        {
            _gone = Mathf.Min(_gone + seconds / UiMotion.Middle, 1);
            var way = 1 - (1 - _gone) * (1 - _gone);
            _seen = new Pose(math.lerp(_left.position, _home.position, way), math.slerp(_left.rotation, _home.rotation, way));
            Share = _ends ? _leftShare : _leftShare * (1 - _gone);
            if (_gone < 1)
            {
                return;
            }
            Returning = Loose = false;
            if (_ends)
            {
                End();
            }
        }
    }
}
