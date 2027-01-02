using System;
using System.Collections.Generic;
using System.Linq;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Labels;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Presentation.Yard.Checks;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Yard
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
        // A part beside the ship is pulled to it from this many points away, and let go a little later.
        private const float Caught = 24;
        private const float Freed = 32;
        // A second finger this many points and seconds after the first meant the view all along.
        private const float Early = 24;
        private const float EarlySeconds = 0.3f;
        // Parts with their middles farther apart than this do not come to each other's names.
        private const float Beside = 2.5f;
        // How far one step of the wheel lifts a part in hand.
        private const float Lift = 0.05f;
        // What a finger covers around its tip and the hand below it, in points, and the clay around the middle of a mark.
        private const float FingerRoom = 24;
        private const float HandRoom = 60;
        private const float MarkRoom = 0.6f;
        private const float PointResponse = 12;
        private const float PointRest = 0.25f;

        private readonly Dictionary<int, Vector2> _fingers = new();
        // The mouse pointer that pans with the right or middle button, or -1.
        private int _panner = -1;
        private Vector2 _panned;
        private DoubleTap _emptyTap;
        private VisualElement _space;
        private Tool _tool;
        // Index of a movable part, or -1. The hull can be anywhere in the list but is never selected.
        private int _selected = -1;
        // The chosen part was just placed, and nobody has tapped it on the ship yet.
        private bool _fresh;
        // The count is about the chosen part, and not about the next one.
        private bool Counted => _selected >= 0 && !_fresh;
        private (int Part, bool Fresh) Chosen
        {
            get => (_selected, _fresh);
            set => (_selected, _fresh) = value;
        }
        private bool _holding;
        // The chosen part goes the way of a finger anywhere on the bench, once that is more than a tap. From afar the finger
        // did not land on it, and only the part itself counts.
        private bool _stroke;
        private bool _afar;
        // Until when it can still be the first of two fingers. Never again once it has been too far from where it began.
        private float _early;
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
        // From the finger to where the part stands on the clay.
        private Vector3 _grabOffset;
        // Pulled out of the tray, and not on the ship yet.
        private bool _new;
        // One for the chosen part, and one for each of its copies in their order around the ship. More than are in use stay.
        private readonly List<YardHand> _hands = new();
        private int _inHand = 1;
        private Symmetry _symmetry;
        // How many of a part the list gives.
        private int _count = 1;
        // Where they show, all of them together.
        private readonly HandStay _stay = new();
        // Filled once in each stroke, one of each for every part in hand.
        private HandSeat[] _seats = Array.Empty<HandSeat>();
        private ShipLoad[] _loads = Array.Empty<ShipLoad>();
        // Room for each move to work in.
        private Held[] _places = Array.Empty<Held>();
        private Held[] _best = Array.Empty<Held>();
        private Pose[] _poses = Array.Empty<Pose>();
        private HandStop _stop;
        private readonly PartLabelPlace _tag = new();
        private LabelGrowth _growth;
        private readonly List<Rect> _neighbours = new();
        private (int Part, int Revision, Matrix4x4 Camera, Matrix4x4 Projection, Matrix4x4 Ship, Vector2 Size) _tagPointKey;
        private Vector2 _tagPoint;
        private Rect _tagOutline;
        private int _tagSpot = -1;
        private int _tagPart = LabelGrowth.Nothing;
        // From the middle of the part to the point of its name: now, and where it belongs.
        private Vector2 _tagAside;
        private Vector2 _tagAim;
        private bool _tagCarried;
        private PartLabelPlace.Hold _tagHold;
        // The outline of the part in hand, seen from its middle.
        private (string Id, Quaternion Turn, Quaternion Eye, float PerPoint) _tagShapeKey;
        private Rect _tagShape;
        private (int Part, int Revision) _tagCopiesKey = (-1, -1);
        private int _tagCopies;

        private YardHand First => _hands[0];
        // The part itself goes with a finger, not by an arrow or a ring.
        private bool Carrying => _holding && _carried && _handle < 0;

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
            var early = _holding && Time.unscaledTime < _early;
            _fingers[evt.pointerId] = evt.position;
            BeginTwo();
            if (_fingers.Count > 1)
            {
                // A second finger always moves the view or zooms. That ends what the first one did.
                DropPart(!early, early);
                _pinched = true;
                _returning = false;
                return;
            }
            _moved = _carried = false;
            _inland = true;
            _pressed = _finger = evt.position;
            // Only Place moves the part itself. Elsewhere a drag that misses the handles looks around.
            if (TakeHandle(evt.position, evt.pointerType) || _tool != Tool.Place)
            {
                return;
            }
            var ray = RayAt(evt.position);
            var part = InReach(ray);
            if (_selected >= 0)
            {
                TakeChosen(part != _selected);
            }
            else if (part >= 0)
            {
                (_selected, _fresh) = (part, false);
                _draft.Begin();
                PickUp(false);
                _holding = true;
                GameSound.Act(GameSound.Book.Pick);
                ShowDraft();
            }
        }

        // It may still be a tap, so nothing is heard yet. From afar, a part near an edge must not push the ship away either.
        private void TakeChosen(bool afar)
        {
            _draft.Begin();
            PickUp(false);
            (_holding, _stroke, _afar, _inland) = (true, true, afar, !afar);
            _early = Time.unscaledTime + EarlySeconds;
            ShowDraft();
        }

        private void TakeFromTray(string id, int pointer, Vector2 position)
        {
            LetGo();
            _draft.Begin();
            _returning = false;
            if (!_draft.TryAdd(id, Enumerable.Repeat(new Pose(Middle, Quaternion.identity), _count).ToArray()))
            {
                _draft.End();
                _hud.Notify("yard.full", MessageLevel.Warning);
                return;
            }
            (_selected, _fresh) = (_draft.Blueprint.Parts.Count - _count, true);
            // One that was just thrown away had the same number.
            _growth.Retire();
            PickUp(true);
            _holding = _moved = _carried = true;
            _inland = Push(position) == Vector2.zero;
            GameSound.Act(GameSound.Book.Pick);
            _space.CapturePointer(pointer);
            _fingers[pointer] = _finger = position;
            var held = Follow(position);
            _stay.TakeNew(TrySpread(held) ? _places : _stay.All);
            Carry(held);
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
            _fingers[evt.pointerId] = _finger = position;
            var delta = position - last;
            var still = !_moved;
            _moved |= _holding && _handle < 0 && !_stroke
                ? delta != Vector2.zero
                : Vector2.Distance(position, _pressed) > ViewHands.TapSlop;
            _carried |= _holding && Vector2.Distance(position, _pressed) > ViewHands.TapSlop;
            _early = Vector2.Distance(position, _pressed) < Early ? _early : 0;
            if (_holding && _stroke && still && _moved)
            {
                // It goes on from here, without the way that could have been a tap.
                _pressed = Vector2.MoveTowards(_pressed, position, ViewHands.TapSlop);
                GameSound.Act(GameSound.Book.Pick);
            }
            // A tap does not end the way back to the usual view, and a drag does.
            _returning &= !(still && _moved);
            if (_holding)
            {
                // With each move, as a quick finger crosses the middle between two frames.
                _inland = _inland || _moved && Push(Carried(position)) == Vector2.zero;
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
            if (!_moved)
            {
                return;
            }
            if (_handle < 0)
            {
                Carry(Follow(position));
            }
            else
            {
                PullHandle(position);
            }
        }

        // Where the part in hand goes: onto the clay under the finger, turned as that faces, and as deep as it was. Past the clay
        // it stays under the finger.
        private Held Follow(Vector2 position)
        {
            Load();
            var ray = RayAt(position);
            _points = ray.origin;
            return _seats[0].Follow(First.Held, ray.origin + _grabOffset, ray.direction, (First.Held.OnClay ? Freed : Caught) * PerPoint());
        }

        // With all its copies.
        private void Carry(in Held held)
        {
            if (TrySpread(held))
            {
                Carry();
            }
        }

        private void Carry()
        {
            var middle = _stay.Shown.Middle;
            _stay.Follow(_places);
            Tell(_stay.Waits, _finger);
            var shown = _stay.All;
            if (shown[0].Middle && !middle)
            {
                GameHaptics.Press();
            }
            for (var i = 0; i < _inHand; i++)
            {
                // One that waits does not go with the finger.
                _hands[i].Go(_places[i], shown[i], _stay.Waits ? Vector3.zero : _points - _pointed, _eye.forward, PerPoint());
                _hands[i].Merged = i > 0 && shown[0].Middle;
            }
            _pointed = _points;
            _steps = Symmetry.Step > 0 && shown[0].OnClay && !(shown[0].Middle && _inHand > 1) ? _seats[0].Steps(shown[0]) : default;
            if (_draft.Place(_loads, Poses(shown)))
            {
                Reshape();
            }
        }

        // The part in hand here, and all its copies with it. False where one has no room.
        private bool TrySpread(in Held held)
        {
            _places[0] = held;
            return _inHand == 1 || HandSeat.TryCopy(_seats, _places);
        }

        private Pose[] Poses(Held[] held)
        {
            for (var i = 0; i < held.Length; i++)
            {
                _poses[i] = held[i].Pose;
            }
            return _poses;
        }

        // Only felt. The part itself shows that it goes no farther.
        private void Tell(bool stops, Vector3 hand)
        {
            if (_stop.Tells(stops, hand))
            {
                GameHaptics.Refuse();
            }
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
            var afar = _holding && _afar;
            var tapped = !_moved && !_pinched && (handle || !_holding || _stroke);
            // Picked before a double tap turns the view.
            var part = tapped ? Pick(RayAt(evt.position)) : -1;
            if (tapped && !handle && part < 0 && _emptyTap.Tap(evt.position))
            {
                LookAtHull();
            }
            // A tap can roll across the edge of the list, and throws nothing away.
            var back = _holding && _moved && !handle && !afar && _hud.OverTray(evt.position);
            var placed = back && !_new;
            // First all of them stand where they were again. That ends it for a new one with all its copies.
            DropPart(!placed, back);
            if (placed)
            {
                RemoveCopy();
            }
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
            EndLook();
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

        // The only way to let go, whatever ends the drag. The part stays where it is, whether it holds there or not. Undone, or for
        // a new one still over the tray or only ever too deep, nothing has happened.
        private void DropPart(bool heard = true, bool undone = false)
        {
            if (!_holding)
            {
                return;
            }
            var back = _handle < 0 && _moved && _selected >= 0 && (undone || _new && (_hud.OverTray(_finger) || !_stay.Known));
            _holding = false;
            PutDown();
            var changed = false;
            if (back)
            {
                EndLook();
                _draft.Cancel();
                _selected = _new ? -1 : _selected;
                Reshape();
            }
            else
            {
                if (_selected >= 0 && _hands.Exists(hand => hand.Merged))
                {
                    EndLook();
                    var last = _selected;
                    _selected = _draft.Unite(last);
                    RenumberTag(last);
                }
                changed = _draft.End();
            }
            _lookedIn = _draft.Revision;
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

        private void Scroll(WheelEvent evt)
        {
            var step = Mathf.Clamp(evt.delta.y, -1, 1);
            if (_holding)
            {
                if (_handle < 0)
                {
                    LiftPart(evt.mousePosition, -step * Lift);
                    return;
                }
                var part = _draft.Blueprint.Parts[_selected];
                Load();
                // A ring may have turned it deeper than it was taken.
                HandSeat.Rest(_seats, Poses(_stay.All));
                var lifted = MoveTo(part.Position + Vector3.down * (0.1f * step), part.Rotation);
                _moved = true;
                Restart(evt.mousePosition);
                if (lifted)
                {
                    Reshape();
                }
                return;
            }
            Zoom(1 + 0.08f * step, evt.mousePosition);
        }

        // Out of the clay or deeper into it. Beside the clay there is no depth.
        private void LiftPart(Vector2 position, float by)
        {
            Load();
            if (First.Held.OnClay)
            {
                _moved = true;
                var (before, blocked) = (First.Held, _stay.Blocked);
                First.Held.Stance.Depth += by;
                Carry(Follow(position));
                // No deeper than it may go, so that the way back begins at once.
                First.Held = _stay.Blocked && !blocked ? before : First.Held;
            }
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
            _returnTo = _opening;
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
            _pitch = Mathf.MoveTowards(_pitch, _returnTo.x, step);
            var left = Mathf.DeltaAngle(_yaw, _returnTo.y);
            _yaw = Mathf.Abs(left) <= step ? _returnTo.y : _yaw + Mathf.Sign(left) * step;
            _returning = _pitch != _returnTo.x || _yaw != _returnTo.y;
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
            if (!_afar && _hud.OverTray(position))
            {
                return;
            }
            var push = _inland ? Push(Carried(position)) : Vector2.zero;
            if (push == Vector2.zero)
            {
                return;
            }
            var from = _pivot;
            var step = SlideSpeed * 2 * _camera.orthographicSize * Time.unscaledDeltaTime;
            LookAt(_pivot + (_eye.right * push.x + _eye.up * push.y) * step);
            var held = Follow(position);
            if (!TrySpread(held) || math.any(_places[0].Over != 0))
            {
                LookAt(from);
                return;
            }
            Carry();
        }

        // Where the part in hand shows: under the finger, or from afar the point that it stands on.
        private Vector2 Carried(Vector2 finger)
        {
            if (!_afar)
            {
                return finger;
            }
            Load();
            return SpotOf(RayAt(finger).origin + _grabOffset);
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

        // With all its copies.
        private void PickUp(bool fresh)
        {
            EndLook();
            PutDown();
            _new = fresh;
            _stroke = _afar = false;
            _early = 0;
            _stop = default;
            _pushed = default;
            _steps = default;
            var copies = _draft.Blueprint.Copies(_selected);
            var at = copies.IndexOf(_selected);
            _inHand = copies.Count;
            var slots = _draft.Blueprint.Slots(copies, out var ring);
            _symmetry = Symmetry.Around(ring, slots, at);
            for (var i = 0; i < _inHand; i++)
            {
                (i < _hands.Count ? _hands[i] : AddHand()).PickUp(_draft.Blueprint, copies[(at + i) % _inHand], copies);
            }
        }

        // The part in hand and all that hangs on it.
        private ShipLoad Load()
        {
            if (First.Load != null)
            {
                return First.Load;
            }
            if (_seats.Length != _inHand)
            {
                (_seats, _loads, _poses) = (new HandSeat[_inHand], new ShipLoad[_inHand], new Pose[_inHand]);
                (_places, _best) = (new Held[_inHand], new Held[_inHand]);
            }
            var taken = new PartSet();
            for (var i = 0; i < _inHand; i++)
            {
                taken.Add(_hands[i].Part);
            }
            for (var i = 0; i < _inHand; i++)
            {
                _hands[i].Lift(_draft.Blueprint, _new, taken);
                _loads[i] = _hands[i].Load;
                _poses[i] = _loads[i].From;
                foreach (var part in _loads[i].Parts)
                {
                    taken.Add(part);
                }
            }
            (_symmetry.Joins, _symmetry.Core) = (Array.TrueForAll(_loads, load => load.Parts.Count == 1), CoreLine.Ship);
            for (var i = 0; i < _inHand; i++)
            {
                _seats[i] = _hands[i].Sit(_draft.Blueprint, taken, _symmetry, i > 0 ? _seats[0] : default);
                if (_holding)
                {
                    _hands[i].TakeLook(_draft.Blueprint, _loose);
                }
            }
            HandSeat.Rest(_seats, _poses);
            HandSeat.Stand(_seats, _poses, _places);
            if (_holding && _handle < 0)
            {
                var ray = RayAt(_pressed);
                var held = _new ? _seats[0].New(Middle) : _seats[0].Take(ray.direction);
                (held.Check, held.Burns) = (_places[0].Check, _places[0].Burns);
                if (!_new)
                {
                    HandSeat.TakeUp(_seats, held);
                }
                _places[0] = held;
                var from = (Vector3)held.Stance.Place - ray.origin;
                _grabOffset = _new ? Vector3.zero : from - Vector3.Project(from, ray.direction);
                _pointed = ray.origin;
            }
            Put(_places);
            _stay.Take(_places);
            return First.Load;
        }

        private void PutDown()
        {
            _hands.ForEach(hand => hand.PutDown());
        }

        // A drag takes what shows, even pressed deep into the clay, or the part chosen before. Elsewhere on the hull it
        // looks around, whatever is on the far side.
        private int InReach(Ray ray)
        {
            var part = Pick(ray);
            return part < 0 || part == _selected || InSight(ray, part) ? part : -1;
        }

        private bool InSight(Ray ray, int part)
        {
            var far = _camera.farClipPlane;
            var hull = ShipClay.March(ray, ShipSolid.Hull.Distance, far);
            return ShipClay.Hit(ray, _draft.Blueprint.Parts[part], far) < hull + Buried;
        }

        // The hull does not block the ray, so with nothing chosen a tap also finds parts behind it.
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

        // Where the other parts show, as far as the name of the chosen one could come to them.
        private void FindNeighbours()
        {
            _neighbours.Clear();
            var middle = SpotOf(_draft.Blueprint.Parts[_selected].Position);
            for (var i = 0; i < _draft.Blueprint.Parts.Count; i++)
            {
                var part = _draft.Blueprint.Parts[i];
                if (i != _selected && ShipClay.IsPiece(part) && Vector2.Distance(middle, SpotOf(part.Position)) < Beside / PerPoint())
                {
                    _neighbours.Add(OutlineOf(part));
                }
            }
        }

        private Vector2 PartLabelPoint(ShipPart part, Rect outline)
        {
            var middle = SpotOf(part.Position);
            var last = _tagSpot < 0 ? middle : OutlineSpot(outline, _tagSpot);
            if (PartAt(last))
            {
                return last;
            }
            if (_tagSpot >= 0 && PartAt(middle))
            {
                _tagSpot = -1;
                return middle;
            }
            // Look for a visible piece when another part covers the centre.
            for (var i = 0; i < LabelBox.Around.Length; i++)
            {
                var point = OutlineSpot(outline, i);
                if (i != _tagSpot && PartAt(point))
                {
                    _tagSpot = i;
                    return point;
                }
            }
            return middle;
        }

        private static Vector2 OutlineSpot(Rect outline, int index)
        {
            const float Quarter = 0.25f;
            var side = LabelBox.Around[index];
            return outline.center + new Vector2(side.X * outline.width, side.Y * outline.height) * Quarter;
        }

        private bool PartAt(Vector2 point)
        {
            var ray = RayAt(point);
            return InSight(ray, _selected) && Pick(ray) == _selected;
        }

        private void ShowTag(float seconds)
        {
            // Over the list it is a card again.
            var card = Carrying && !_afar && _hud.OverTray(_finger);
            if (card)
            {
                _growth.Retire();
            }
            var named = _selected >= 0 && !card ? _selected : LabelGrowth.Nothing;
            _growth.Follow(named, seconds);
            if (_growth.Shown == LabelGrowth.Nothing)
            {
                _hud.HideTag();
                _tag.Leave();
                _tagPart = LabelGrowth.Nothing;
                return;
            }
            // On its way out it stays where it was, as its part may be gone.
            if (_growth.Shown == named)
            {
                PointTag(seconds);
            }
            _hud.GrowTag(_growth.Amount);
        }

        // The chosen part has another number now, and keeps its name.
        private void RenumberTag(int last)
        {
            _growth.Renumber(last, _selected);
            _tag.Renumber(last, _selected);
            _tagPart = _tagPart == last ? _selected : _tagPart;
        }

        private void PointTag(float seconds)
        {
            var part = _draft.Blueprint.Parts[_selected];
            if (!_hud.ShowTag(part.Id, CopiesNamed(), out var size))
            {
                return;
            }
            if (_tagPart != _selected)
            {
                _tagPart = _selected;
                _tagSpot = -1;
                _tagAside = _tagAim = default;
                _tagCarried = false;
                _tagPointKey = default;
            }
            var around = new PartLabelPlace.Surroundings { Others = _neighbours, Bench = _hud.Bench, Handles = _gizmo.LabelStrokes() };
            if (Carrying)
            {
                PointInHand(part);
                around.Hand = Rect.MinMaxRect(_finger.x - FingerRoom, _finger.y - FingerRoom, _finger.x + FingerRoom, _finger.y + HandRoom);
            }
            else
            {
                PointAtRest(part, seconds);
            }
            around.Part = _tagOutline;
            if (_ghost.MarkVisible)
            {
                var room = Vector2.one * (MarkRoom / PerPoint());
                around.Blocked = new Rect(SpotOf(_ghost.MarkPlace) - room, 2 * room);
            }
            var placed = _tag.Follow(_selected, _tagPoint, size, _hud.TagHead, around, seconds, out _, _tagHold);
            if (_tag.Changed || !_hud.TagPlaced)
            {
                _hud.PlaceTag(_tag.Bead, _tagPoint, _tag.Left, placed ? _tag.Opacity : 0, _tag.Fold);
            }
        }

        private int CopiesNamed()
        {
            if (Carrying)
            {
                // In the middle all of them are one.
                return _inHand > 1 && _hands[1].Merged ? 1 : _inHand;
            }
            var copiesKey = (_selected, _draft.Revision);
            if (_tagCopiesKey != copiesKey)
            {
                _tagCopies = _draft.Blueprint.Copies(_selected).Count;
                _tagCopiesKey = copiesKey;
            }
            return _tagCopies;
        }

        // The point stays fixed on the part, without looking for one in sight. That and all that is near wait until it rests.
        private void PointInHand(ShipPart part)
        {
            if (!_tagCarried)
            {
                _tagCarried = true;
                _tagHold = PartLabelPlace.Hold.Carried;
                _neighbours.Clear();
            }
            var spot = SpotOf(part.Position);
            var shape = (part.Id, part.Rotation, _eye.rotation, PerPoint());
            if (!_tagShapeKey.Equals(shape))
            {
                _tagShapeKey = shape;
                _tagShape = OutlineOf(part);
                _tagShape.position -= spot;
            }
            _tagOutline = new Rect(_tagShape.position + spot, _tagShape.size);
            _tagPoint = spot + _tagAside;
        }

        private void PointAtRest(ShipPart part, float seconds)
        {
            var key = (_selected, _draft.Revision, _camera.worldToCameraMatrix, _camera.projectionMatrix,
                _ship.localToWorldMatrix, PanelSize());
            var changed = !_tagPointKey.Equals(key) || _tagCarried;
            if (changed)
            {
                // Put down, the name stays as it is, and its point goes softly to where the part is in sight.
                var glides = _tagCarried || _tagAside != _tagAim;
                _tagHold = _tagCarried ? PartLabelPlace.Hold.Kept : PartLabelPlace.Hold.Free;
                _tagCarried = false;
                _tagOutline = OutlineOf(part);
                _tagAim = PartLabelPoint(part, _tagOutline) - SpotOf(part.Position);
                _tagAside = glides && !UiMotion.Reduced ? _tagAside : _tagAim;
                FindNeighbours();
                _tagPointKey = key;
            }
            if (changed || _tagAside != _tagAim)
            {
                var next = Vector2.Lerp(_tagAim, _tagAside, Mathf.Exp(-PointResponse * seconds));
                _tagAside = Vector2.Distance(next, _tagAim) < PointRest ? _tagAim : next;
                _tagPoint = SpotOf(part.Position) + _tagAside;
            }
        }
    }
}
