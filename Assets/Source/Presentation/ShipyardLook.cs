using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // Shows the part in hand: on its way where its place leaps, and off the ship with a sign where it may not stay.
    internal sealed partial class Shipyard
    {
        // The outline is as round as this many corners make it.
        private const int Corners = 64;
        // Between the part and the line around it, in points.
        private const float OutlineGap = 2;

        [SerializeField] private Material _handDepth;

        private readonly HandLook _look = new();
        private readonly float[] _reaches = new float[Corners];
        private HandClay _handClay;
        // The clay of the ship as it is drawn. Everything but the picture goes by the field itself.
        private ClayField _drawn;
        // The part in hand is off that clay and drawn by its own.
        private bool _off;
        // The edit of the clay that has it again. Its own clay shows until that one is drawn.
        private int _joins = -1;
        // The part that is seen, and the draft as it was let go in.
        private int _lookedAt;
        private int _lookedIn = -1;
        // Where the finger points, now and as the part was last carried.
        private Vector3 _points;
        private Vector3 _pointed;
        private Vector2 _finger;
        private PlaceFault _fault;
        private SignSpot _signSpot;

        // Something is still on its way to where it stands in the design.
        private bool Looking => _look.Moving || _handClay.Shown;

        private void TakeLook(ShipLoad load)
        {
            _look.Take(_draft.Blueprint, load.Parts);
            _handClay.Take(_draft.Blueprint, load.Parts);
            _lookedAt = load.Part;
            _signSpot = default;
        }

        private void ShowHand(float seconds)
        {
            _handClay.Update();
            if (!_look.Any)
            {
                return;
            }
            var held = _holding && _handle < 0;
            if (!held && _draft.Revision != _lookedIn)
            {
                EndLook();
                return;
            }
            _look.Frame(held || _look.Returning ? _held.Pose : PoseOf(_lookedAt), !held || _held.Fits, seconds);
            if (!_look.Any)
            {
                ClearLook();
                return;
            }
            if (!held && !Looking)
            {
                EndLook();
                return;
            }
            _off = _look.Loose && (_off || _handClay.Ready);
            if (_off || _handClay.Shown)
            {
                _handClay.Show(_look.Seen, _look.Cover);
            }
            Redraw();
            ShowSign(held);
        }

        // Once the clay of the ship was updated. Without a moment with both, the part would be gone for a frame or two.
        private void JoinHand()
        {
            if (_off || !_handClay.Shown)
            {
                _joins = -1;
                return;
            }
            if (_joins < 0 && !_dirty)
            {
                _joins = _surface.Edit;
            }
            if (_joins >= 0 && _surface.DrawnEdit >= _joins)
            {
                _handClay.Hide();
            }
        }

        // At once, as the design is about to change or leave.
        private void EndLook()
        {
            if (!_look.Any)
            {
                return;
            }
            _look.End();
            ClearLook();
        }

        // Nothing of it shows any more, whether it was ended or has come to its own end.
        private void ClearLook()
        {
            _handClay.Hide();
            _off = false;
            _hud.Sign.Show(PlaceFault.None, Vector2.zero, 0);
            Redraw();
        }

        private void ReturnHand()
        {
            var home = _look.From;
            if (_new)
            {
                var ray = RayAt(_hud.NearList(SpotOf(_look.Seen.position)));
                home = new Pose(ray.GetPoint(Vector3.Dot(_look.Seen.position - ray.origin, ray.direction)), _look.Seen.rotation);
            }
            _look.Return(home, _new);
        }

        private Pose PoseOf(int part)
        {
            return new Pose(_draft.Blueprint.Parts[part].Position, _draft.Blueprint.Parts[part].Rotation);
        }

        private void Redraw()
        {
            var field = _look.Field(_field, _off);
            // A rebuild already waiting for the workers must still happen.
            _dirty |= field.Blend != _drawn.Blend || field.Pieces != _drawn.Pieces;
            _drawn = field;
            HangWings();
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
                _wings[count].gameObject.SetActive(!(hand && _off));
                ShipClay.Hang(_wings[count], mast);
                count++;
            }
            for (; count < _wings.Count; count++)
            {
                _wings[count].gameObject.SetActive(false);
            }
        }

        private void ShowSign(bool held)
        {
            foreach (var finger in _fingers.Values)
            {
                _finger = finger;
            }
            if (held && _held.Fault != PlaceFault.None)
            {
                _fault = _held.Fault;
            }
            var sign = _hud.Sign;
            // Dropped on the list, it goes back there, and nothing is wrong with that.
            var share = held && !_afar && _hud.OverTray(_finger) ? 0 : _look.Told;
            if (share <= 0)
            {
                sign.Show(PlaceFault.None, Vector2.zero, 0);
                return;
            }
            var around = Outline(sign);
            sign.Side.Clear();
            if (_fault == PlaceFault.Outside)
            {
                MarkSide(sign);
            }
            sign.Show(_fault, _signSpot.Follow(around, _hud.Bench, _hud.Actions, _finger), share);
        }

        // The line around all that is in hand, and the box around that.
        private Rect Outline(PlaceSign sign)
        {
            var perPoint = PerPoint();
            for (var i = 0; i < Corners / 2; i++)
            {
                var angle = 2 * Mathf.PI * i / Corners;
                var way = _eye.right * Mathf.Cos(angle) + _eye.up * Mathf.Sin(angle);
                var span = new float2(float.MaxValue, float.MinValue);
                foreach (var part in _look.Parts)
                {
                    var reach = ShipClay.Span(part, way);
                    span = new float2(math.min(span.x, reach.x), math.max(span.y, reach.y));
                }
                _reaches[i] = span.y / perPoint + OutlineGap;
                _reaches[i + Corners / 2] = OutlineGap - span.x / perPoint;
            }
            DashedLine.Around(_reaches, sign.Outline);
            var middle = SpotOf(Vector3.zero);
            for (var i = 0; i < Corners; i++)
            {
                sign.Outline[i] = middle + new Vector2(sign.Outline[i].x, -sign.Outline[i].y);
            }
            return Rect.MinMaxRect(middle.x - _reaches[Corners / 2], middle.y - _reaches[Corners / 4], middle.x + _reaches[0],
                middle.y + _reaches[3 * Corners / 4]);
        }

        private void MarkSide(PlaceSign sign)
        {
            var (axis, side) = _look.Edge();
            var corner = ShipBlueprint.Reach;
            corner[axis] *= side;
            var (one, other) = ((axis + 1) % 3, (axis + 2) % 3);
            for (var i = 0; i < 4; i++)
            {
                sign.Side.Add(SpotOf(corner));
                corner[i % 2 == 0 ? one : other] *= -1;
            }
        }
    }
}
