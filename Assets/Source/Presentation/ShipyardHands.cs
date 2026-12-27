using System.Collections.Generic;
using System.Linq;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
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

        private const float ClosestZoom = 0.5f;
        // A part carried this close to the edge of the free space, in halves of the screen's height, slides the view
        // along, by up to this many view heights a second.
        private const float EdgeBand = 0.15f;
        private const float SlideSpeed = 0.75f;
        // Degrees a second on the way back to the usual view.
        private const float ReturnSpeed = 400;
        // Parts can be dragged from this deep in the hull.
        private const float Buried = 0.6f;
        // How far the middle of a part from the tray stays in front of the clay it lands on. Every part still touches it.
        private const float Proud = 0.1f;

        private readonly Dictionary<int, Vector2> _fingers = new();
        // The mouse pointer that pans with the right or middle button, or -1.
        private int _panner = -1;
        private Vector2 _panned;
        private DoubleTap _emptyTap;
        private VisualElement _space;
        private Tool _tool;
        // Index of a movable part, or -1. The hull can be anywhere in the list but is never selected.
        private int _selected = -1;
        private bool _holding;
        private bool _pinched;
        private TwoFingers _two;
        // The pivot when they began.
        private Vector3 _twoFrom;
        private bool _moved;
        // A held part is carried once the finger moves farther than a tap, or at once when it came from the tray. Only a
        // carried part slides the view.
        private bool _carried;
        // It has been clear of the edges. A part from the tray comes in over one, and must not push the ship away.
        private bool _inland;
        private Vector2 _pressed;
        private Vector3 _grabOffset;
        // The wing in hand stands on the side of the ship that faces away, and stays there.
        private bool _behind;
        private CarryCheck _carry;
        // Not known before the part first moves.
        private ShipLoad _load;
        // What the part in hand moves along.
        private Plane _bench;
        // A part from the tray, seen from the side: it lands on the clay under the finger.
        private bool _landing;
        private readonly YardTag _tag = new();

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
            // Its size is known only now, and it has not been drawn yet.
            _hud.TagMeasured += () => ShowTag(0);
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
            if (evt.button is 1 or 2 && _fingers.Count == 0)
            {
                _space.CapturePointer(evt.pointerId);
                _panner = evt.pointerId;
                _panned = evt.position;
                return;
            }
            if (evt.button != 0)
            {
                return;
            }
            // Grabbing a part redraws the name, so keep what was typed as a separate step.
            _hud.CommitName();
            _space.CapturePointer(evt.pointerId);
            EndTwo();
            _fingers[evt.pointerId] = evt.position;
            BeginTwo();
            if (_fingers.Count > 1)
            {
                // A second finger always moves the view or zooms. Keep what the first one did so far.
                DropPart();
                _pinched = true;
                _returning = false;
                return;
            }
            _moved = _carried = _landing = false;
            _inland = true;
            _pressed = evt.position;
            // Only Place takes hold of the part itself. Elsewhere a drag that misses the handles looks around.
            if (TakeHandle(evt.position, evt.pointerType) || _tool != Tool.Place)
            {
                return;
            }
            var ray = RayAt(evt.position);
            var part = InReach(ray);
            if (part >= 0)
            {
                _selected = part;
                Grab(ray);
                GameSound.Act(GameSound.Book.Pick);
                _hud.Show(_draft, _inspection, _selected, _holding);
            }
        }

        private void TakeFromTray(string id, int pointer, Vector2 position)
        {
            LetGo();
            _draft.Begin();
            _returning = false;
            var spot = FreeSpot(id).position;
            _landing = YardView.IsShallow(_eye.forward);
            if (_landing)
            {
                // Level with the middle, until the finger first comes over clay.
                spot = Middle;
            }
            else if (_eye.forward.y > 0 && !YardView.IsShallow(_eye.forward))
            {
                // Seen from below, any higher it would vanish in the hull.
                spot.y = Underneath;
            }
            _bench = YardView.DragPlane(_eye.rotation, spot);
            _grabOffset = Vector3.zero;
            _behind = false;
            if (!_draft.TryAdd(id, SpotAt(position)))
            {
                _draft.End();
                _hud.NotifyFull();
                return;
            }
            _selected = _draft.Blueprint.Parts.Count - 1;
            // Nothing hangs on a new part, not even what was loose where it comes by.
            _load = new ShipLoad(_draft.Blueprint, _selected);
            _holding = _moved = _carried = true;
            _inland = Push(position) == Vector2.zero;
            GameSound.Act(GameSound.Book.Pick);
            _space.CapturePointer(pointer);
            _fingers[pointer] = position;
            Refresh();
        }

        private void Drag(PointerMoveEvent evt)
        {
            if (evt.pointerId == _panner)
            {
                Pan((Vector2)evt.position - _panned);
                _panned = evt.position;
                return;
            }
            if (!_fingers.TryGetValue(evt.pointerId, out var last))
            {
                return;
            }
            Vector2 position = evt.position;
            _fingers[evt.pointerId] = position;
            var delta = position - last;
            var still = !_moved;
            _moved |= _holding && _handle < 0
                ? delta != Vector2.zero
                : Vector2.Distance(position, _pressed) > ViewHands.TapSlop;
            _carried |= _holding && Vector2.Distance(position, _pressed) > ViewHands.TapSlop;
            // A tap does not end the way back to the usual view, and a drag does.
            _returning &= !(still && _moved);
            if (_holding)
            {
                // With each move, as a quick finger crosses the middle between two frames.
                _inland = _inland || Push(position) == Vector2.zero;
                Work(position);
            }
            else if (!_pinched)
            {
                ViewHands.Turn(ref _yaw, ref _pitch, delta);
                FrameShip();
            }
        }

        // Once a frame, when both fingers have been heard: they tell of their moves one after the other. A zoom keeps what
        // was between them as they began where it was, wherever they drift, and the same way back leads to the same view. At a
        // limit the way back begins at once.
        private void FollowTwo(float seconds)
        {
            var (zoom, change, move) = _two.Follow(_fingers);
            if (change != 1)
            {
                (_zoom, _pivot) = (_two.From, _twoFrom);
                Zoom(zoom / _two.From, _two.Between);
                _two.Stop(_zoom);
            }
            Pan(move);
            Pan(_two.CatchUp(seconds));
        }

        // The view stands still under the next finger.
        private void EndTwo()
        {
            FollowTwo(0);
            _two.CatchUp(float.PositiveInfinity);
        }

        // The view first follows as far as the finger came.
        private bool Forget(int pointer)
        {
            if (!_fingers.ContainsKey(pointer))
            {
                return false;
            }
            FollowTwo(0);
            _fingers.Remove(pointer);
            BeginTwo();
            return true;
        }

        private void BeginTwo()
        {
            _two.Begin(_fingers, _zoom);
            _twoFrom = _pivot;
        }

        private void Work(Vector2 position)
        {
            if (_handle < 0)
            {
                var pose = PoseAt(position);
                _draft.Place(Load(), pose.position, pose.rotation);
                Reshape();
            }
            else if (_moved)
            {
                PullHandle(position);
            }
        }

        // Where the part in hand goes, and how it turns: a wing stands on the clay under it. Past the clay it keeps its turn.
        private Pose PoseAt(Vector2 position)
        {
            var part = _draft.Blueprint.Parts[_selected];
            if (!PartLibrary.TryFindStand(part.Id, out var stand) || !stand.Rig)
            {
                return new Pose(SpotAt(position), part.Rotation);
            }
            if (!_moved)
            {
                return new Pose(part.Position, part.Rotation);
            }
            var ray = RayAt(position);
            var far = _camera.farClipPlane;
            var over = new Ray(ray.origin + _grabOffset, ray.direction);
            over = _behind ? new Ray(over.GetPoint(far), -over.direction) : over;
            var footing = Ground(Load().Parts);
            var depth = footing.Depth(over, far);
            if (depth >= far)
            {
                return new Pose(YardView.PointAt(ray, _bench) + _grabOffset, part.Rotation);
            }
            var pose = footing.At(over.GetPoint(depth), part.Rotation, stand);
            _bench = YardView.DragPlane(_eye.rotation, pose.position - _grabOffset);
            return pose;
        }

        // The clay without a part and what hangs on it.
        private Footing Ground(IReadOnlyList<int> without)
        {
            var footing = new Footing { Clay = new ClayField { Blend = _field.Blend } };
            var piece = 0;
            for (var i = 0; i < _draft.Blueprint.Parts.Count; i++)
            {
                if (_draft.Blueprint.Parts[i].Id == ShipClay.Hull)
                {
                    continue;
                }
                if (piece < _field.Pieces.Length && !without.Contains(i))
                {
                    footing.Clay.Pieces.Add(_field.Pieces[piece]);
                }
                piece++;
            }
            return footing;
        }

        // Where a part goes that lies any way round. One from the tray that is seen from the side keeps to the front of the
        // clay under the finger, or it would vanish in or behind the ship. Past the clay it stays as near as it was there,
        // which helps to hang it beside another part.
        private Vector3 SpotAt(Vector2 position)
        {
            var ray = RayAt(position);
            var far = _camera.farClipPlane;
            var clay = _landing ? ClayAt(ray, far) : far;
            if (clay < far)
            {
                _bench = YardView.DragPlane(_eye.rotation, ray.GetPoint(clay - Proud));
            }
            return YardView.PointAt(ray, _bench) + _grabOffset;
        }

        // Depth to the hull, its cabin and fin, and all clay parts but the one in hand.
        private float ClayAt(Ray ray, float far)
        {
            var depth = ShipClay.March(ray, ShipSolid.Hull.Distance, far);
            // Nothing behind the nearest clay so far matters.
            depth = ShipClay.March(ray, ShipSolid.Deck.Distance, depth);
            depth = ShipClay.March(ray, ShipSolid.Fin.Distance, depth);
            var parts = _draft.Blueprint.Parts;
            for (var i = 0; i < parts.Count; i++)
            {
                if (!(_holding && i == _selected))
                {
                    depth = ShipClay.Hit(ray, parts[i], depth);
                }
            }
            return depth;
        }

        private void Release(PointerUpEvent evt)
        {
            if (evt.pointerId == _panner)
            {
                _panner = -1;
                _space.ReleasePointer(evt.pointerId);
                return;
            }
            if (!Forget(evt.pointerId))
            {
                return;
            }
            _space.ReleasePointer(evt.pointerId);
            var handle = _handle >= 0;
            var tapped = !_moved && !_pinched && (handle || !_holding);
            // Picked before a double tap turns the view.
            var part = tapped ? Pick(RayAt(evt.position)) : -1;
            if (tapped && !handle && part < 0 && _emptyTap.Tap(evt.position))
            {
                LookAtHull();
            }
            if (_holding && !handle && _hud.OverTray(evt.position))
            {
                // What hangs on it stays where it was.
                _draft.Place(Load(), Load().From.position, Load().From.rotation);
                _draft.Remove(_selected);
                _selected = -1;
            }
            DropPart();
            if (tapped)
            {
                ChooseAt(part, evt.position, handle);
            }
            _pinched &= _fingers.Count > 0;
            Refresh();
        }

        private void Interrupt(PointerCaptureOutEvent evt)
        {
            // The system took the pointer, for example for a notification shade.
            if (evt.pointerId == _panner)
            {
                _panner = -1;
            }
            if (Forget(evt.pointerId))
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
            EndTwo();
            foreach (var pointer in new List<int>(_fingers.Keys))
            {
                _fingers.Remove(pointer);
                _space.ReleasePointer(pointer);
            }
            if (_panner >= 0)
            {
                _space.ReleasePointer(_panner);
                _panner = -1;
            }
            _pinched = false;
        }

        private void DropPart(bool heard = true)
        {
            if (_holding)
            {
                _holding = false;
                PutDown();
                var changed = _draft.End();
                NoteDrag(changed);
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
                var lifted = _draft.Place(Load(), part.Position + Vector3.down * (0.1f * step), part.Rotation);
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
            Zoom(1 + 0.08f * step, evt.mousePosition);
        }

        private void ReadKey(KeyDownEvent evt)
        {
            if (evt.keyCode == KeyCode.Delete || evt.keyCode == KeyCode.Backspace)
            {
                RemoveSelected();
            }
            else if (evt.keyCode == KeyCode.Home)
            {
                LookAtHull();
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

        // What is under this point of the screen stays there.
        private void Zoom(float factor, Vector2 about)
        {
            var from = _zoom * Unzoomed();
            _zoom = Mathf.Clamp(_zoom * factor, ClosestZoom, FarthestZoom());
            LookAt(YardView.Zoom(_pivot, Across(about), from, _zoom * Unzoomed()));
        }

        // How far a point of the screen is from where the pivot shows, for a view one unit high.
        private Vector3 Across(Vector2 position)
        {
            var size = PanelSize();
            var from = (position - size / 2) / (size.y / 2) - new Vector2(_aim.x, -_aim.y);
            return _eye.right * from.x - _eye.up * from.y;
        }

        // Carries the view along with a pointer that moved this many points.
        private void Pan(Vector2 by)
        {
            if (by == Vector2.zero)
            {
                return;
            }
            var scale = _camera.orthographicSize / (PanelSize().y / 2);
            LookAt(_pivot - (_eye.right * by.x - _eye.up * by.y) * scale);
        }

        private void LookAt(Vector3 point)
        {
            _pivot = point;
            FrameShip();
        }

        // Everything about the view goes back to how the yard opened. The ship turns there within moments.
        private void LookAtHull()
        {
            _two.CatchUp(float.PositiveInfinity);
            _zoom = 1;
            _returning = true;
            LookAt(Middle);
        }

        private void TurnBack()
        {
            // It waits for fingers, so a part in hand stays under them.
            if (!_returning || _fingers.Count > 0)
            {
                return;
            }
            var step = ReturnSpeed * Time.unscaledDeltaTime;
            _pitch = Mathf.MoveTowards(_pitch, _opening.x, step);
            var left = Mathf.DeltaAngle(_yaw, _opening.y);
            _yaw = Mathf.Abs(left) <= step ? _opening.y : _yaw + Mathf.Sign(left) * step;
            _returning = _pitch != _opening.x || _yaw != _opening.y;
        }

        // A part carried to the edge of the free space slides the view that way, as long as the part can follow.
        // One from the tray does so once it has been in the middle.
        private void Slide()
        {
            if (!_holding || !_carried || _handle >= 0 || _fingers.Count != 1)
            {
                return;
            }
            var position = Vector2.zero;
            foreach (var finger in _fingers.Values)
            {
                position = finger;
            }
            if (_hud.OverTray(position))
            {
                return;
            }
            var push = _inland ? Push(position) : Vector2.zero;
            if (push == Vector2.zero)
            {
                return;
            }
            var from = _pivot;
            var step = SlideSpeed * 2 * _camera.orthographicSize * Time.unscaledDeltaTime;
            LookAt(_pivot + (_eye.right * push.x + _eye.up * push.y) * step);
            var pose = PoseAt(position);
            if (!Load().TryKeep(pose.position, pose.rotation, out var kept) || (Vector3)kept != pose.position)
            {
                LookAt(from);
                return;
            }
            Work(position);
        }

        // Which way a part carried here slides the view, and how fast. Zero when it is clear of the edges.
        private Vector2 Push(Vector2 position)
        {
            var size = PanelSize();
            var at = new Vector2(position.x - size.x / 2, size.y / 2 - position.y) / (size.y / 2);
            var free = _hud.FreeSpace();
            return new Vector2(Edge(at.x, free.xMin, free.xMax), Edge(at.y, free.yMin, free.yMax));
        }

        // How far into the band along one edge or the other, from -1 to 1.
        private static float Edge(float at, float low, float high)
        {
            return Mathf.Clamp01((at - high + EdgeBand) / EdgeBand) - Mathf.Clamp01((low + EdgeBand - at) / EdgeBand);
        }

        // What the part carries is looked up while the finger has not moved yet.
        private void PickUp()
        {
            PutDown();
            _carry = new CarryCheck(_draft.Blueprint, _selected);
        }

        // The part in hand and all that hangs on it.
        private ShipLoad Load()
        {
            return _load ??= new ShipLoad(_draft.Blueprint, _selected, _carry.Finish(_draft.Blueprint));
        }

        private void PutDown()
        {
            _carry.Dispose();
            _load = null;
        }

        private void Grab(Ray ray)
        {
            if (!_holding)
            {
                _draft.Begin();
                PickUp();
                _holding = true;
            }
            var part = _draft.Blueprint.Parts[_selected];
            var place = part.Position;
            _behind = ShipClay.TryMount(part, out var mast) && math.dot(math.rotate(mast.Hinge.rot, math.forward()), _eye.forward) > 0;
            _bench = YardView.DragPlane(_eye.rotation, place);
            _grabOffset = place - YardView.PointAt(ray, _bench);
        }

        // A drag takes what shows, even pressed deep into the clay, or the part chosen before. Elsewhere on the hull it
        // looks around, whatever is on the far side.
        private int InReach(Ray ray)
        {
            var part = Pick(ray);
            if (part < 0 || part == _selected)
            {
                return part;
            }
            var far = _camera.farClipPlane;
            var hull = ShipClay.March(ray, ShipSolid.Hull.Distance, far);
            return ShipClay.Hit(ray, _draft.Blueprint.Parts[part], far) < hull + Buried ? part : -1;
        }

        // The hull does not block the ray, so a tap also chooses parts behind it.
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

        private Vector2 PanelSize()
        {
            return _space.panel.visualTree.layout.size;
        }

        // From the eye to the ship, like all places of parts.
        private Ray RayAt(Vector2 position)
        {
            var size = PanelSize();
            var ray = _camera.ViewportPointToRay(new Vector3(position.x / size.x, 1 - position.y / size.y));
            return new Ray(_ship.InverseTransformPoint(ray.origin), _ship.InverseTransformDirection(ray.direction));
        }

        // Where a place on the ship shows on the panel.
        private Vector2 SpotOf(Vector3 place)
        {
            var point = _camera.WorldToViewportPoint(_ship.TransformPoint(place));
            return new Vector2(point.x, 1 - point.y) * PanelSize();
        }

        // What a part takes of the panel, from side to side and from top to bottom.
        private Rect OutlineOf(ShipPart part)
        {
            var spot = SpotOf(part.Position);
            var across = (ShipClay.Span(part, _eye.right) - Vector3.Dot(part.Position, _eye.right)) / PerPoint();
            var along = (ShipClay.Span(part, _eye.up) - Vector3.Dot(part.Position, _eye.up)) / PerPoint();
            return Rect.MinMaxRect(spot.x + across.x, spot.y - along.y, spot.x + across.y, spot.y - along.x);
        }

        private void ShowTag(float seconds)
        {
            // The name would cover the mark on blocked clay, and where a part in hand goes.
            if (_selected >= 0 && !_ghost.MarkVisible && !(_holding && _carried && _handle < 0))
            {
                var part = _draft.Blueprint.Parts[_selected];
                if (_hud.ShowTag(part.Id, out var size))
                {
                    var around = new YardTag.Surroundings
                    {
                        Part = OutlineOf(part), Bench = _hud.Bench, Actions = _hud.Actions, Handles = _gizmo.Center,
                        Arrow = _gizmo.ArrowRoom, Ring = _gizmo.RingRoom
                    };
                    _hud.PlaceTag(_tag.Follow(_selected, _hud.Layout, size, around, seconds));
                }
            }
            else
            {
                _hud.HideTag();
                _tag.Leave();
            }
        }
    }
}
