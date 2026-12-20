using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // Mouse and touch arrive as the same panel pointers, so buttons and the workspace can never both react.
    internal sealed partial class Shipyard
    {
        private enum Tool
        {
            Place,
            Offset,
            Turn
        }

        private const float DegreesPerPoint = 0.5f;
        // A finger that stays within this many points only tapped.
        private const float TapSlop = 4;

        private readonly Dictionary<int, Vector2> _fingers = new();
        private VisualElement _space;
        private Tool _tool;
        // Index of a movable part, or -1. The hull can be anywhere in the list but is never selected.
        private int _selected = -1;
        private bool _holding;
        private bool _pinched;
        private bool _moved;
        private Vector2 _pressed;
        private Vector3 _grabOffset;

        private void ListenForHands()
        {
            _space = _hud.Space;
            _space.RegisterCallback<PointerDownEvent>(Press);
            _space.RegisterCallback<PointerMoveEvent>(Drag);
            _space.RegisterCallback<PointerUpEvent>(Release);
            _space.RegisterCallback<PointerCancelEvent>(evt => _space.ReleasePointer(evt.pointerId));
            _space.RegisterCallback<PointerCaptureOutEvent>(Interrupt);
            _space.RegisterCallback<WheelEvent>(Scroll);
            _space.RegisterCallback<KeyDownEvent>(ReadKey);
            _space.RegisterCallback<NavigationMoveEvent>(KeepFocus);
            _hud.On("place", () => Choose(Tool.Place));
            _hud.On("offset", () => Choose(Tool.Offset));
            _hud.On("turn", () => Choose(Tool.Turn));
            UseTool(_tool);
        }

        // The keys go to the bench again, wherever the button was chosen from.
        private void Choose(Tool tool)
        {
            LetGo();
            UseTool(tool);
            _space.Focus();
        }

        private void UseTool(Tool tool)
        {
            _tool = tool;
            _hud.MarkTool(tool.ToString().ToLowerInvariant());
        }

        private void Press(PointerDownEvent evt)
        {
            if (evt.button != 0)
            {
                return;
            }
            // Grabbing a part redraws the name, so keep what was typed as a separate step.
            _hud.CommitName();
            _space.CapturePointer(evt.pointerId);
            _fingers[evt.pointerId] = evt.position;
            if (_fingers.Count > 1)
            {
                // A second finger always zooms. Keep what the first one did so far.
                DropPart();
                _pinched = true;
                return;
            }
            _moved = false;
            _pressed = evt.position;
            // Only Place takes hold of the part itself. Elsewhere a drag that misses the handles looks around.
            if (TakeHandle(evt.position, evt.pointerType) || _tool != Tool.Place)
            {
                return;
            }
            var ray = RayAt(evt.position);
            var part = Pick(ray);
            if (part >= 0)
            {
                _selected = part;
                Grab(ray);
                GameSound.Act(GameSound.Book.Pick);
                _hud.Show(_draft, _inspection, _selected);
            }
        }

        private void TakeFromTray(string id, int pointer, Vector2 position)
        {
            LetGo();
            _draft.Begin();
            var spot = FreeSpot(id);
            if (!_draft.TryAdd(id, PointAt(RayAt(position), spot.y)))
            {
                _draft.End();
                _hud.NotifyFull();
                return;
            }
            _selected = _draft.Blueprint.Parts.Count - 1;
            _holding = _moved = true;
            _grabOffset = Vector3.zero;
            GameSound.Act(GameSound.Book.Pick);
            _space.CapturePointer(pointer);
            _fingers[pointer] = position;
            Refresh();
        }

        private void Drag(PointerMoveEvent evt)
        {
            if (!_fingers.TryGetValue(evt.pointerId, out var last))
            {
                return;
            }
            Vector2 position = evt.position;
            _fingers[evt.pointerId] = position;
            var delta = position - last;
            _moved |= _holding && _handle < 0
                ? delta != Vector2.zero
                : Vector2.Distance(position, _pressed) > TapSlop;
            if (_fingers.Count == 2)
            {
                Pinch(evt.pointerId, last, position);
            }
            else if (_holding)
            {
                Work(position);
            }
            else if (!_pinched)
            {
                _yaw += delta.x * DegreesPerPoint;
                // Stay above the bench, where a drag maps to a sensible distance.
                _pitch = Mathf.Clamp(_pitch + delta.y * DegreesPerPoint, 20, 88);
                FrameShip();
            }
        }

        private void Pinch(int pointer, Vector2 last, Vector2 position)
        {
            foreach (var finger in _fingers)
            {
                if (finger.Key != pointer)
                {
                    var before = Vector2.Distance(last, finger.Value);
                    var after = Vector2.Distance(position, finger.Value);
                    if (before > 1 && after > 1)
                    {
                        Zoom(before / after);
                    }
                }
            }
        }

        private void Work(Vector2 position)
        {
            if (_handle < 0)
            {
                var part = _draft.Blueprint.Parts[_selected];
                _draft.Place(_selected, PointAt(RayAt(position), part.Position.y) + _grabOffset, part.Rotation);
                Reshape();
            }
            else if (_moved)
            {
                PullHandle(position);
            }
        }

        private void Release(PointerUpEvent evt)
        {
            if (!_fingers.Remove(evt.pointerId))
            {
                return;
            }
            _space.ReleasePointer(evt.pointerId);
            var handle = _handle >= 0;
            var tapped = !_moved && !_pinched && (handle || !_holding);
            if (_holding && !handle && _hud.OverTray(evt.position))
            {
                _draft.Remove(_selected);
                _selected = -1;
            }
            DropPart();
            if (tapped)
            {
                ChooseAt(evt.position, handle);
            }
            _pinched &= _fingers.Count > 0;
            Refresh();
        }

        private void Interrupt(PointerCaptureOutEvent evt)
        {
            // The system took the pointer, for example for a notification shade.
            if (_fingers.Remove(evt.pointerId))
            {
                DropPart();
                _pinched &= _fingers.Count > 0;
                Refresh();
            }
        }

        // Another press ends the drag, and only that press is heard.
        private void LetGo()
        {
            DropPart(false);
            foreach (var pointer in new List<int>(_fingers.Keys))
            {
                _fingers.Remove(pointer);
                _space.ReleasePointer(pointer);
            }
            _pinched = false;
        }

        private void DropPart(bool heard = true)
        {
            if (_holding)
            {
                _holding = false;
                var changed = _draft.End();
                // Back on the tray there is nothing selected. A part that never moved was only looked at.
                if (heard && (_selected < 0 || (_handle < 0 ? _moved : changed)))
                {
                    GameSound.Act(_selected < 0 ? GameSound.Book.Remove : GameSound.Book.Place);
                }
                _handle = -1;
                _gizmo.Drop();
                // The finished drag can be undone now, and the moved part needs a check even if a pinch follows.
                Inspect();
            }
        }

        private void Scroll(WheelEvent evt)
        {
            var step = Mathf.Clamp(evt.delta.y, -1, 1);
            if (_holding)
            {
                var part = _draft.Blueprint.Parts[_selected];
                var lifted = _draft.Place(_selected, part.Position + Vector3.down * (0.1f * step), part.Rotation);
                _moved = true;
                if (_handle >= 0)
                {
                    Restart(evt.mousePosition);
                }
                else
                {
                    // The drag plane moved with the part. Keep the same point under the cursor.
                    Grab(RayAt(evt.mousePosition));
                }
                if (lifted)
                {
                    Reshape();
                }
                return;
            }
            Zoom(1 + 0.08f * step);
        }

        private void ReadKey(KeyDownEvent evt)
        {
            if (evt.keyCode == KeyCode.Delete || evt.keyCode == KeyCode.Backspace)
            {
                RemoveSelected();
            }
            else if (evt.keyCode == KeyCode.Z && evt.actionKey)
            {
                Undo();
            }
            else if (Nudge(evt.keyCode))
            {
                evt.StopPropagation();
            }
        }

        private void Zoom(float factor)
        {
            _zoom = Mathf.Clamp(_zoom * factor, 0.5f, 1.6f);
        }

        private void Grab(Ray ray)
        {
            if (!_holding)
            {
                _draft.Begin();
                _holding = true;
            }
            var place = _draft.Blueprint.Parts[_selected].Position;
            _grabOffset = place - PointAt(ray, place.y);
        }

        // The hull does not block the ray, so parts pressed deep into the clay stay within reach.
        private int Pick(Ray ray)
        {
            var found = -1;
            var nearest = _camera.farClipPlane;
            for (var i = 0; i < _draft.Blueprint.Parts.Count; i++)
            {
                var depth = ShipClay.Hit(ray, _draft.Blueprint.Parts[i], nearest);
                if (depth < nearest)
                {
                    nearest = depth;
                    found = i;
                }
            }
            return found;
        }

        private static Vector3 PointAt(Ray ray, float height)
        {
            return ray.GetPoint((height - ray.origin.y) / ray.direction.y);
        }

        private Vector2 PanelSize()
        {
            return _space.panel.visualTree.layout.size;
        }

        private Ray RayAt(Vector2 position)
        {
            var size = PanelSize();
            return _camera.ViewportPointToRay(new Vector3(position.x / size.x, 1 - position.y / size.y));
        }

        private void ShowTag()
        {
            if (_selected >= 0)
            {
                var part = _draft.Blueprint.Parts[_selected];
                var point = _camera.WorldToViewportPoint(part.Position);
                _hud.ShowTag(part.Id, new Vector2(point.x, 1 - point.y) * PanelSize());
            }
            else
            {
                _hud.HideTag();
            }
        }
    }
}
