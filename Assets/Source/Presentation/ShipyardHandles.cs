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
        private const float MoveStep = 0.25f;
        private const float TurnStep = 15;
        private const float KeyStep = 0.05f;

        private YardGizmo _gizmo;
        // The axis of the handle in hand, or -1.
        private int _handle = -1;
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
            _gizmo.Show(_camera, _draft.Blueprint.Parts[_selected].Position, _tool == Tool.Turn, PanelSize(), _hud.Bench);
        }

        private bool TakeHandle(Vector2 position, string pointer)
        {
            AimGizmo();
            _handle = _gizmo.Find(position, pointer == UnityEngine.UIElements.PointerType.mouse ? MouseReach : FingerReach);
            if (_handle < 0)
            {
                return false;
            }
            var part = _draft.Blueprint.Parts[_selected];
            _fromPlace = part.Position;
            _fromTurn = part.Rotation;
            _gizmo.Hold(_handle, position);
            _draft.Begin();
            _holding = true;
            return true;
        }

        private void PullHandle(Vector2 position)
        {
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
            if (_draft.Place(_selected, place, turn))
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
            _gizmo.Hold(_handle, position);
        }

        // A press that went nowhere chooses the part under it, unless it was meant for a handle.
        private void ChooseAt(Vector2 position, bool handle)
        {
            var part = Pick(RayAt(position));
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

        // One step of a handle. The arrow keys follow the screen, Page Up and Page Down do what is left.
        private bool Nudge(KeyCode key)
        {
            if (!HasHandles())
            {
                return false;
            }
            var side = Mathf.Abs(transform.right.x) >= Mathf.Abs(transform.right.z) ? 0 : 2;
            var ahead = 2 - side;
            var right = Mathf.Sign(transform.right[side]);
            var away = Mathf.Sign(transform.up[ahead]);
            var turning = _tool == Tool.Turn;
            var (axis, step) = key switch
            {
                KeyCode.RightArrow => turning ? (1, -1) : (side, right),
                KeyCode.LeftArrow => turning ? (1, 1) : (side, -right),
                KeyCode.UpArrow => turning ? (side, right) : (ahead, away),
                KeyCode.DownArrow => turning ? (side, -right) : (ahead, -away),
                KeyCode.PageUp => turning ? (ahead, away) : (1, 1),
                KeyCode.PageDown => turning ? (ahead, -away) : (1, -1),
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
            _draft.Place(_selected, turning ? part.Position : part.Position + along * KeyStep,
                turning ? Quaternion.AngleAxis(TurnStep, along) * part.Rotation : part.Rotation);
            if (_draft.End())
            {
                GameSound.Act(GameSound.Book.Place);
            }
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
