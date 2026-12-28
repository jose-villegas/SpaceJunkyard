using SpaceJunkyard.World.Ships;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // Shows the part in hand on its way where its place leaps, and every part that does not hold: off the ship and see-through.
    internal sealed partial class Shipyard
    {
        [SerializeField] private Material _handDepth;

        private readonly HandLook _look = new();
        private readonly YardPlaces _places = new();
        private HandClay _handClay;
        private StrayClay _strays;
        // The clay of the ship as it is drawn. Everything but the picture goes by the field itself.
        private ClayField _drawn;
        // The parts that are neither in that clay nor in hand.
        private PartSet _away;
        // The part in hand is off that clay and drawn by its own.
        private bool _off;
        // The edit of the clay that has it again. Its own clay shows until that one is drawn. The same for parts that strayed.
        private int _joins = -1;
        private int _returns = -1;
        // The part that is seen, and the draft as it was let go in.
        private int _lookedAt;
        private int _lookedIn = -1;
        // The draft that the places were judged in.
        private int _placed = -1;
        // Where the finger points, now and as the part was last carried.
        private Vector3 _points;
        private Vector3 _pointed;
        private Vector2 _finger;

        // Something is not yet seen as it stands in the design.
        private bool Looking => _look.Moving || _handClay.Shown || _strays.Waits;

        private void TakeLook(ShipLoad load)
        {
            _look.Take(_draft.Blueprint, load.Parts, _places.Off.Contains(load.Part));
            _handClay.Take(_draft.Blueprint, load.Parts);
            _lookedAt = load.Part;
        }

        private void ShowHand(float seconds)
        {
            _handClay.Update();
            if (!_holding && _draft.Revision != _lookedIn)
            {
                EndLook();
            }
            if (_look.Any)
            {
                _look.Frame(_holding ? _stay.Shown.Pose : PoseOf(_lookedAt),
                    _holding ? _stay.Shown.Fits : !_places.Off.Contains(_lookedAt), seconds);
            }
            ShowStrays();
            if (!_look.Any)
            {
                return;
            }
            var stray = _strays.Shown(_draft.Blueprint).Contains(_lookedAt);
            if (!_holding && (stray && !_strays.Waits || !_look.Moving && !_handClay.Shown))
            {
                EndLook();
                return;
            }
            _off = _look.Loose && (_off || _handClay.Ready && !stray);
            if (_off || _handClay.Shown)
            {
                _handClay.Show(_look.Seen, _look.Cover);
            }
            Redraw();
        }

        // Neither a part taken from among them nor one that holds again may be gone for a frame: their old clay shows until the
        // new one is there.
        private void ShowStrays()
        {
            _strays.Update();
            _strays.Want(_draft.Blueprint, _holding ? _places.Off & ~_look.Load : _places.Off);
            if (!_strays.Waits)
            {
                _returns = -1;
                return;
            }
            Redraw();
            var shown = _strays.Shown(_draft.Blueprint);
            var taken = _holding && _look.Any && shown.Contains(_lookedAt);
            var returned = (shown & ~_places.Off).IsEmpty || Joined(ref _returns);
            if (returned && _strays.Ready && (!taken || _handClay.Ready))
            {
                _strays.Swap(_draft.Blueprint);
                Redraw();
            }
        }

        // Once the clay of the ship was updated. Without a moment with both, the part would be gone for a frame or two.
        private void JoinHand()
        {
            if (_off || !_handClay.Shown)
            {
                _joins = -1;
            }
            else if (Joined(ref _joins))
            {
                _handClay.Hide();
            }
        }

        // The clay of the ship is drawn as it was when this was first asked, or later.
        private bool Joined(ref int edit)
        {
            if (edit < 0 && !_dirty)
            {
                edit = _surface.Edit;
            }
            return edit >= 0 && _surface.DrawnEdit >= edit;
        }

        // At once, as the design is about to change or leave, or as other clay shows the part.
        private void EndLook()
        {
            if (!_look.Any)
            {
                return;
            }
            _look.End();
            _handClay.Hide();
            _off = false;
            Redraw();
        }

        private Pose PoseOf(int part)
        {
            return new Pose(_draft.Blueprint.Parts[part].Position, _draft.Blueprint.Parts[part].Rotation);
        }

        private void Redraw()
        {
            _away = _strays.Shown(_draft.Blueprint) & _places.Off;
            var field = _look.Field(_field, _off, PiecesOf(_away));
            // A rebuild already waiting for the workers must still happen.
            _dirty |= field.Blend != _drawn.Blend || field.Pieces != _drawn.Pieces;
            _drawn = field;
            HangWings();
        }

        private PartSet PiecesOf(in PartSet parts)
        {
            var (pieces, piece) = (new PartSet(), 0);
            for (var i = 0; i < _draft.Blueprint.Parts.Count && !parts.IsEmpty; i++)
            {
                if (ShipClay.IsPiece(_draft.Blueprint.Parts[i]))
                {
                    if (parts.Contains(i))
                    {
                        pieces.Add(piece);
                    }
                    piece++;
                }
            }
            return pieces;
        }

        private void HangWings()
        {
            var count = 0;
            for (var i = 0; i < _draft.Blueprint.Parts.Count; i++)
            {
                var hand = _look.TryFind(i, out var part);
                part ??= _draft.Blueprint.Parts[i];
                if (!ShipClay.TryMount(part, out var mast))
                {
                    continue;
                }
                if (count == _wings.Count)
                {
                    var wing = Instantiate(_wingPrefab, _ship).transform;
                    MoveToYard(wing.gameObject);
                    _wings.Add(wing);
                }
                _wings[count].gameObject.SetActive(!(hand && _off) && !_away.Contains(i));
                ShipClay.Hang(_wings[count], mast);
                count++;
            }
            for (; count < _wings.Count; count++)
            {
                _wings[count].gameObject.SetActive(false);
            }
        }
    }
}
