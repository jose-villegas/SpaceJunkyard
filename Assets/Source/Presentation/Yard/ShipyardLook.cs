using System.Linq;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Yard
{
    // Shows the part in hand on its way where its place leaps, and every part that does not hold: off the ship and see-through.
    internal sealed partial class Shipyard
    {
        [SerializeField] private Material _handDepth;

        private StrayClay _strays;
        private RingDots _dots;
        // Where the part in hand and its copies can stand, or none.
        private FixedList512Bytes<float4> _steps;
        // The clay of the ship as it is drawn. Everything but the picture goes by the field itself.
        private ClayField _drawn;
        // The parts that are neither in that clay nor in hand.
        private PartSet _away;
        // The edit of the clay that has parts again that strayed. Their own clay shows until that one is drawn.
        private int _returns = -1;
        // The draft as the parts in hand were let go in.
        private int _lookedIn = -1;
        // The parts that do not hold on to the ship, and the draft that they were looked up in.
        private PartSet _loose;
        private int _placed = -1;
        // Where the finger points, now and as the part was last carried.
        private Vector3 _points;
        private Vector3 _pointed;
        private Vector2 _finger;

        // Something is not yet seen as it stands in the design.
        private bool Looking => _strays.Waits || _hands.Exists(hand => hand.Look.Moving || hand.Clay.Shown);

        private HandClay ClayInHand()
        {
            return new HandClay(_handDepth, _shell.GetComponent<MeshRenderer>(), _wingPrefab);
        }

        private YardHand AddHand()
        {
            var hand = new YardHand(ClayInHand());
            MoveToYard(hand.Clay.Root);
            _guides = _guides.Append(hand.Clay.Root.transform).ToArray();
            _hands.Add(hand);
            return hand;
        }

        private void ShowHands(float seconds)
        {
            _dots.Show(_holding && _carried && _handle < 0 ? _steps : default, _ship.InverseTransformDirection(_eye.forward), PerPoint());
            _hands.ForEach(hand => hand.Clay.Update());
            if (!_holding && _draft.Revision != _lookedIn)
            {
                EndLook();
            }
            foreach (var hand in _hands)
            {
                if (hand.Look.Any)
                {
                    hand.Look.Frame(_holding ? hand.Shown.Pose : PoseOf(hand.Part), _holding ? hand.Shown.Holds : !_loose.Contains(hand.Part),
                        seconds);
                }
            }
            ShowStrays();
            var strays = _strays.Shown(_draft.Blueprint);
            var any = false;
            foreach (var hand in _hands)
            {
                if (!hand.Look.Any)
                {
                    continue;
                }
                any = true;
                ShowHand(hand, strays.Contains(hand.Part));
            }
            if (any)
            {
                Redraw();
            }
        }

        private void ShowHand(YardHand hand, bool stray)
        {
            if (!_holding && (stray && !_strays.Waits || !hand.Look.Moving && !hand.Clay.Shown))
            {
                hand.EndLook();
            }
            else if (hand.Merged)
            {
                hand.Clay.Hide();
            }
            else
            {
                hand.Show(stray);
            }
        }

        // Neither a part taken from among them nor one that holds again may be gone for a frame: their old clay shows until the
        // new one is there.
        private void ShowStrays()
        {
            _strays.Update();
            var shown = _strays.Shown(_draft.Blueprint);
            var held = new PartSet();
            var taken = true;
            foreach (var hand in _hands)
            {
                if (_holding && hand.Look.Any)
                {
                    held |= hand.Look.Load;
                    taken &= hand.Clay.Ready || !shown.Contains(hand.Part);
                }
            }
            _strays.Want(_draft.Blueprint, _loose & ~held);
            if (!_strays.Waits)
            {
                _returns = -1;
                return;
            }
            Redraw();
            var returned = (shown & ~_loose).IsEmpty || Joined(ref _returns);
            if (returned && _strays.Ready && taken)
            {
                _strays.Swap(_draft.Blueprint);
                Redraw();
            }
        }

        // Once the clay of the ship was updated.
        private void JoinHands()
        {
            foreach (var hand in _hands)
            {
                hand.Join(_dirty ? -1 : _surface.Edit, _surface.DrawnEdit);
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
            if (!_hands.Exists(hand => hand.Look.Any))
            {
                return;
            }
            _hands.ForEach(hand => hand.EndLook());
            Redraw();
        }

        private Pose PoseOf(int part)
        {
            return new Pose(_draft.Blueprint.Parts[part].Position, _draft.Blueprint.Parts[part].Rotation);
        }

        private void Redraw()
        {
            _away = _strays.Shown(_draft.Blueprint) & _loose;
            var (field, gone) = (_field, PiecesOf(_away));
            foreach (var hand in _hands)
            {
                if (hand.Off || hand.Merged)
                {
                    gone |= hand.Look.Pieces;
                }
                else
                {
                    hand.Look.Put(ref field);
                }
            }
            field = gone.IsEmpty ? field : field.Subset(~gone, false);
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
                var part = _draft.Blueprint.Parts[i];
                var off = _away.Contains(i);
                foreach (var hand in _hands)
                {
                    if (hand.Look.TryFind(i, out var seen))
                    {
                        part = seen;
                        off |= hand.Off || hand.Merged;
                    }
                }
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
                _wings[count].gameObject.SetActive(!off);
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
