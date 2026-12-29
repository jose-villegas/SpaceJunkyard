using System;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // The arrows and rings of the selected part, by finger, mouse and keyboard. They follow the axes of the ship.
    internal sealed partial class Shipyard
    {
        private const float FingerReach = 35;
        private const float MouseReach = 14;
        // About as thick as a handle looks.
        private const float ExactReach = 10;
        // Where handles cross, the first this many points of the drag choose between them.
        private const float SteerReach = 12;
        private const float MoveStep = 0.25f;
        private const float TurnStep = 15;
        private const float KeyStep = 0.05f;

        private YardGizmo _gizmo;
        // The axis of the handle in hand, or -1.
        private int _handle = -1;
        // The handle in hand was one of several under the pointer. Nothing moves until the drag has chosen.
        private bool _steering;
        private float _reach;
        private Vector3 _fromPlace;
        private Quaternion _fromTurn;
        // Where the selected part touches the clay, seen from the part, and what that was found for.
        private Vector3 _foot;
        private (ShipDraft Draft, int Revision, int Part) _footed;
        // Made once, for each push against clay.
        private Func<Pose, Held[], bool> _standAt;
        // What the last key left. Keys in a row are one push for the hand.
        private (int Revision, int Part) _pushed;

        // A part on its way across the bench needs no handles. Asked again wherever it matters, since a key, an undo
        // or a tap can change it within one frame.
        private bool HasHandles()
        {
            return _selected >= 0 && _tool != Tool.Place && !Closed && !(_holding && _handle < 0);
        }

        private void AimGizmo()
        {
            if (!HasHandles())
            {
                _gizmo.Hide();
                return;
            }
            var part = _draft.Blueprint.Parts[_selected];
            var foot = part.Position + part.Rotation * Foot();
            _gizmo.Show(_eye, foot, SpotOf(foot), PerPoint(), _tool == Tool.Turn, _hud.Bench, DpPerPoint());
        }

        // The handles stand here, and the part turns about it, so a turn never tears it off. It stays the same point of the
        // part for as long as that is in hand.
        private Vector3 Foot()
        {
            var now = (_draft, _draft.Revision, _selected);
            if (_holding || now == _footed)
            {
                return _foot;
            }
            _footed = now;
            var part = _draft.Blueprint.Parts[_selected];
            var pose = new Pose(part.Position, part.Rotation);
            var load = new ShipLoad(_draft.Blueprint, _selected, new CarryCheck(_draft.Blueprint, _selected).Finish(_draft.Blueprint));
            var ground = Ground(load.Parts);
            PartLibrary.TryFindStand(part.Id, out var stand);
            if (ground.TryTouch(pose, stand, out var foot))
            {
                return _foot = foot;
            }
            // Neither its pivot nor an end is in the clay. A part that holds nowhere turns about its middle.
            var shared = Seat.Shared(ground.Clay, ShipClay.Alone(part).Value.Pieces[0]) ?? part.Position;
            return _foot = Quaternion.Inverse(part.Rotation) * ((Vector3)shared - part.Position);
        }

        // Turns the selected part about its foot. Its middle moves along, and a turn that would lead that or anything it
        // carries past the edge does not happen: pushed back in, the part could come loose.
        private bool TurnTo(Vector3 place, Quaternion from, Quaternion to)
        {
            place += from * _foot - to * _foot;
            var known = _footed == (_draft, _draft.Revision, _selected);
            if (!Stays(Load(), new Pose(place, to)) || !MoveTo(place, to))
            {
                return false;
            }
            // That stays where it is, so the next turn is about it too. Looked for anew it can be another one, and then the
            // way back leads elsewhere.
            _footed = known ? (_draft, _draft.Revision, _selected) : _footed;
            return true;
        }

        // The part here, and each copy where the same move takes it, mirrored or turned around the ship. False where one has no
        // room.
        private bool StandAt(Pose first, Held[] held)
        {
            _poses[0] = first;
            for (var i = 1; i < _inHand; i++)
            {
                _poses[i] = _symmetry.Move(_loads[0].From, first, _loads[i].From, _symmetry.Number(i), _foot);
                if (!Stays(_loads[i], _poses[i]))
                {
                    return false;
                }
            }
            HandSeat.Stand(_seats, _poses, held);
            return true;
        }

        private void Put(Held[] held)
        {
            for (var i = 0; i < held.Length; i++)
            {
                _hands[i].Put(held[i]);
            }
        }

        private static bool Stays(ShipLoad load, Pose pose)
        {
            return load.TryKeep(pose.position, pose.rotation, out var kept) && ShipLoad.IsSame(kept, pose.position);
        }

        // World units for each point of the panel.
        private float PerPoint()
        {
            return 2 * _camera.orthographicSize / PanelSize().y;
        }

        // How big a point of the panel is on a touch screen, in dp, or 0 on a desktop.
        private float DpPerPoint()
        {
            var dpi = UiSize.TouchDpi;
            return dpi > 0 ? _camera.pixelHeight / PanelSize().y * 160 / dpi : 0;
        }

        private bool TakeHandle(Vector2 position, string pointer)
        {
            AimGizmo();
            _reach = pointer == UnityEngine.UIElements.PointerType.mouse ? MouseReach : FingerReach;
            _handle = _gizmo.Find(position, _reach);
            if (_handle < 0)
            {
                return false;
            }
            _steering = _gizmo.Crowded(position, _reach);
            var part = _draft.Blueprint.Parts[_selected];
            _fromPlace = part.Position;
            _fromTurn = part.Rotation;
            _gizmo.Hold(_handle, position);
            _draft.Begin();
            PickUp(false);
            _holding = true;
            _hud.Show(_draft, _inspection, _selected, _holding);
            return true;
        }

        // Of crossing handles, the one the finger keeps to once it has gone a little way. It then turns from where the
        // finger landed.
        private bool Steer(Vector2 position)
        {
            if (!_steering)
            {
                return true;
            }
            if (Vector2.Distance(position, _pressed) < SteerReach)
            {
                return false;
            }
            _steering = false;
            var chosen = _gizmo.Steer(_pressed, position, _reach);
            if (chosen >= 0 && chosen != _handle)
            {
                _handle = chosen;
                _gizmo.Hold(chosen, _pressed);
            }
            return true;
        }

        private void PullHandle(Vector2 position)
        {
            if (!Steer(position))
            {
                return;
            }
            var pull = _gizmo.Pull(position);
            var place = _fromPlace;
            var turn = _fromTurn;
            if (_tool == Tool.Offset)
            {
                var rest = Mathf.Min(0.04f, 4 * _gizmo.PerPoint);
                place[_handle] = LightSnap.Settle(LightSnap.Release(place[_handle], MoveStep, rest) + pull, MoveStep, rest);
            }
            else
            {
                // How far the part is already turned around this axis.
                var angle = 2 * Mathf.Atan2(turn[_handle], turn.w) * Mathf.Rad2Deg;
                var goal = LightSnap.Settle(LightSnap.Release(angle, TurnStep, 3) + pull, TurnStep, 3);
                turn = Quaternion.AngleAxis(goal - angle, YardGizmo.Axes[_handle]) * turn;
                if (TurnTo(_fromPlace, _fromTurn, turn))
                {
                    Reshape();
                }
                return;
            }
            if (MoveTo(place, turn))
            {
                Reshape();
            }
        }

        // By an arrow, a ring, a key or the wheel, whether it holds there or not. It stops where it would be too deep in other
        // clay. One that is already may go farther out, but no deeper than it was taken. False if it stays where it is.
        private bool MoveTo(Vector3 place, Quaternion turn)
        {
            // One alone goes on along the edge of the build area. Of copies none does, or they would no longer be alike.
            if (!Load().TryKeep(place, turn, out var kept) || _inHand > 1 && !ShipLoad.IsSame(kept, place) || !StandAt(new Pose(kept, turn), _places))
            {
                return false;
            }
            var next = _places;
            var stops = HandStay.Stops(next, _stay.All);
            var held = First.Held.Pose;
            // A key has no finger, so there the way of the part counts, and by a point beside its middle also a turn.
            Tell(stops, _holding ? _finger : (held.position + held.rotation * (0.5f * Vector3.one)) / PerPoint());
            if (stops)
            {
                _standAt ??= StandAt;
                next = ShipLoad.IsSame((Quaternion)held.rotation, turn) && HandSeat.TryPush(_stay.All, _best, _places, _places[0].Pose, _standAt)
                    ? _best : _stay.All;
            }
            if (!_draft.Place(_loads, Poses(next)))
            {
                return false;
            }
            Put(next);
            _stay.Take(next);
            return true;
        }

        // After the wheel the held handle goes on from where the part is now, and from where the pointer is.
        private void Restart(Vector2 position)
        {
            var part = _draft.Blueprint.Parts[_selected];
            _fromPlace = part.Position;
            _fromTurn = part.Rotation;
            _steering = false;
            _gizmo.Hold(_handle, position);
        }

        // A press that went nowhere chooses the part under it or none, unless it was meant for a handle.
        private void ChooseAt(int part, Vector2 position, bool handle)
        {
            if (handle && (part < 0 || part == _selected || _gizmo.Find(position, ExactReach) >= 0))
            {
                return;
            }
            // Wherever it lands, it lets the chosen part go. Zoomed in there may be no free space. Only another one in sight
            // takes over.
            if (part >= 0 && _selected >= 0 && (part == _selected || !InSight(RayAt(position), part)))
            {
                part = -1;
            }
            _selected = part;
            if (part >= 0)
            {
                GameSound.Act(GameSound.Book.Pick);
            }
        }

        // One step of a handle. The arrow keys follow the screen, Page Up and Page Down do what is left: up and down, or
        // near level, away and closer.
        private bool Nudge(KeyCode key)
        {
            if (!HasHandles())
            {
                return false;
            }
            var side = Mathf.Abs(_eye.right.x) >= Mathf.Abs(_eye.right.z) ? 0 : 2;
            var ahead = 2 - side;
            var right = Mathf.Sign(_eye.right[side]);
            var away = Mathf.Sign(_eye.up[ahead]);
            var turning = _tool == Tool.Turn;
            var (up, lift) = (1, 1f);
            if (YardView.IsShallow(_eye.forward))
            {
                away = Mathf.Sign(_eye.forward[ahead]);
                if (!turning)
                {
                    (ahead, away, up, lift) = (up, lift, ahead, away);
                }
            }
            var (axis, step) = key switch
            {
                KeyCode.RightArrow => turning ? (1, -1) : (side, right),
                KeyCode.LeftArrow => turning ? (1, 1) : (side, -right),
                KeyCode.UpArrow => turning ? (side, right) : (ahead, away),
                KeyCode.DownArrow => turning ? (side, -right) : (ahead, -away),
                KeyCode.PageUp => turning ? (ahead, away) : (up, lift),
                KeyCode.PageDown => turning ? (ahead, -away) : (up, -lift),
                _ => (-1, 0f)
            };
            if (axis < 0)
            {
                return false;
            }
            LetGo();
            Foot();
            var part = _draft.Blueprint.Parts[_selected];
            var along = YardGizmo.Axes[axis] * step;
            _draft.Begin();
            var stop = _pushed == (_draft.Revision, _selected) ? _stop : default;
            PickUp(false);
            _stop = stop;
            if (turning)
            {
                TurnTo(part.Position, part.Rotation, Quaternion.AngleAxis(TurnStep, along) * part.Rotation);
            }
            else
            {
                MoveTo(part.Position + along * KeyStep, part.Rotation);
            }
            if (_draft.End())
            {
                GameSound.Act(GameSound.Book.Place);
            }
            PutDown();
            _nudged = _draft.Revision;
            _pushed = (_nudged, _selected);
            Refresh();
            return true;
        }

        // The same keys would also move the focus from button to button.
        private void KeepFocus(NavigationMoveEvent evt)
        {
            if (HasHandles() && evt.direction is not (NavigationMoveEvent.Direction.Next or NavigationMoveEvent.Direction.Previous))
            {
                evt.StopPropagation();
                _space.focusController.IgnoreEvent(evt);
            }
        }
    }
}
