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
            _gizmo.Show(_eye, part.Position, SpotOf(part), PerPoint(), _tool == Tool.Turn, _hud.Bench, DpPerPoint());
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
            PickUp();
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
            }
            if (_draft.Place(Load(), place, turn))
            {
                Reshape();
            }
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

        // A press that went nowhere chooses the part under it, unless it was meant for a handle.
        private void ChooseAt(int part, Vector2 position, bool handle)
        {
            if (handle && (part < 0 || part == _selected || _gizmo.Find(position, ExactReach) >= 0))
            {
                return;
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
            var part = _draft.Blueprint.Parts[_selected];
            var along = YardGizmo.Axes[axis] * step;
            _draft.Begin();
            PickUp();
            _draft.Place(Load(), turning ? part.Position : part.Position + along * KeyStep,
                turning ? Quaternion.AngleAxis(TurnStep, along) * part.Rotation : part.Rotation);
            if (_draft.End())
            {
                GameSound.Act(GameSound.Book.Place);
            }
            PutDown();
            _nudged = _draft.Revision;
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
