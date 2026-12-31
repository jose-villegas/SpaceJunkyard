using System;
using System.Collections.Generic;
using SpaceJunkyard.Presentation.UI.Controls;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using PointerType = UnityEngine.UIElements.PointerType;

namespace SpaceJunkyard.Presentation.Flight
{
    // One finger or the left button in open space turns the flight view, two fingers move and zoom it, and two taps bring the
    // usual one back. The other buttons move, and the wheel and the plus and minus keys zoom.
    internal sealed class FlightHands : IDisposable
    {
        // Each wheel notch, and each second a key is held down.
        private const float Notch = 1.15f;
        private const float PerSecond = 2.5f;
        // How far two fingers on the controls may drift apart or together, in panel points, before they pinch.
        private const float Slop = 12;
        // Fingers in space, and the mouse with its left button down.
        private readonly Dictionary<int, Vector2> _fingers = new();
        // Fingers on the controls. A finger landing in space takes them over, and their buttons let go unpressed.
        private readonly Dictionary<int, Vector2> _others = new();
        private readonly VisualElement[] _roots;
        private readonly VisualElement _space;
        private readonly Camera _camera;
        private readonly FlightLook _look;
        private readonly LabelTaps _labels;
        // How far apart two fingers on the controls were when the second landed.
        private float _spread;
        private Vector2 _pressed;
        private bool _turning;
        private bool _covered;
        // There were two fingers since the first one landed. What is left of them does nothing.
        private bool _pinched;
        private TwoFingers _two;
        // The last thing the hands did was a move.
        private bool _settles;
        // The mouse pointer that moves the view with the right or middle button, or -1.
        private int _mover = -1;
        private Vector2 _moved;
        private DoubleTap _tap;
        // The pointers that the devices last reported as down, one bit for each.
        private int _down;

        // A turn or a pinch is going on.
        internal bool Busy => _turning || _fingers.Count > 1;

        internal FlightHands(VisualElement root, Camera camera, FlightLook look, VisualElement[] others, LabelTaps labels)
        {
            _roots = new List<VisualElement>(others) { root }.ToArray();
            _space = root.Q("space");
            _camera = camera;
            _look = look;
            _labels = labels;
            foreach (var area in _roots)
            {
                area.RegisterCallback<PointerDownEvent>(Land, TrickleDown.TrickleDown);
                area.RegisterCallback<PointerUpEvent>(Lift, TrickleDown.TrickleDown);
                area.RegisterCallback<PointerCancelEvent>(Lift, TrickleDown.TrickleDown);
            }
            _space.RegisterCallback<PointerDownEvent>(Press);
            _space.RegisterCallback<PointerMoveEvent>(Drag);
            _space.RegisterCallback<PointerUpEvent>(Release);
            _space.RegisterCallback<PointerCancelEvent>(Release);
            _space.RegisterCallback<PointerCaptureOutEvent>(Lose);
            _space.RegisterCallback<WheelEvent>(Scroll);
        }

        public void Dispose()
        {
            LetGo();
            foreach (var area in _roots)
            {
                area.UnregisterCallback<PointerDownEvent>(Land, TrickleDown.TrickleDown);
                area.UnregisterCallback<PointerUpEvent>(Lift, TrickleDown.TrickleDown);
                area.UnregisterCallback<PointerCancelEvent>(Lift, TrickleDown.TrickleDown);
            }
            _space.UnregisterCallback<PointerDownEvent>(Press);
            _space.UnregisterCallback<PointerMoveEvent>(Drag);
            _space.UnregisterCallback<PointerUpEvent>(Release);
            _space.UnregisterCallback<PointerCancelEvent>(Release);
            _space.UnregisterCallback<PointerCaptureOutEvent>(Lose);
            _space.UnregisterCallback<WheelEvent>(Scroll);
        }

        // Something lies over the whole flight, whose fingers and keys are not for it.
        internal bool Covered
        {
            set
            {
                _covered = value;
                if (value)
                {
                    LetGo();
                }
            }
        }

        // Whatever covers the flight takes the fingers too. It never hears of them again.
        internal void LetGo()
        {
            _labels.Close();
            _others.Clear();
            while (_fingers.Count > 0)
            {
                var pointer = 0;
                foreach (var finger in _fingers.Keys)
                {
                    pointer = finger;
                    break;
                }
                Forget(pointer);
                _space.ReleasePointer(pointer);
            }
            Drop();
            if (_mover >= 0)
            {
                _space.ReleasePointer(_mover);
                _mover = -1;
            }
        }

        // What is left of a move. Nothing of it goes on when the hands are taken away or the view goes elsewhere.
        internal void Drop()
        {
            _two.CatchUp(float.PositiveInfinity);
            _settles = false;
        }

        internal void Update(float seconds)
        {
            DropLost();
            FollowOthers();
            Follow();
            Move(_two.CatchUp(seconds));
            if (_settles && _fingers.Count == 0 && _mover < 0 && !_two.Late)
            {
                _settles = false;
                _look.Settle(PointSize());
            }
            ReadKeys(seconds);
        }

        // The end of a touch or a press can get lost, for example while the game is out of focus. What was down and is not any
        // more is let go here, or one finger would count as two from then on. A button keeps the end of a finger on it to itself,
        // and a quick tap on one may be over before it was ever seen down, so those on the controls only have to be up.
        private void DropLost()
        {
            for (var pointer = PointerId.mousePointerId; pointer < PointerId.touchPointerIdBase + PointerId.touchPointerCount; pointer++)
            {
                var bit = 1 << pointer;
                if (ViewHands.IsDown(pointer))
                {
                    _down |= bit;
                    continue;
                }
                Leave(pointer);
                if ((_down & bit) != 0)
                {
                    _down &= ~bit;
                    Drop(pointer);
                }
            }
        }

        private void Drop(int pointer)
        {
            if (_mover == pointer)
            {
                _mover = -1;
                _space.ReleasePointer(pointer);
            }
            if (Forget(pointer))
            {
                _space.ReleasePointer(pointer);
            }
        }

        private void ReadKeys(float seconds)
        {
            var keys = Keyboard.current;
            if (keys == null || _covered || !_space.enabledInHierarchy)
            {
                return;
            }
            if (keys.homeKey.wasPressedThisFrame)
            {
                Drop();
                _look.Restore();
            }
            var closer = keys.equalsKey.isPressed || keys.numpadPlusKey.isPressed;
            var further = keys.minusKey.isPressed || keys.numpadMinusKey.isPressed;
            if (closer != further)
            {
                _look.Zoom(Mathf.Pow(PerSecond, closer ? -seconds : seconds));
            }
        }

        private void Scroll(WheelEvent evt)
        {
            _look.Zoom(Mathf.Pow(Notch, Mathf.Clamp(evt.delta.y, -1, 1)));
            evt.StopPropagation();
        }

        // Every finger passes here first, before any button sees it.
        private void Land(PointerDownEvent evt)
        {
            _labels.Elsewhere(evt.target as VisualElement);
            if (_covered || evt.target == _space || evt.pointerType != PointerType.touch)
            {
                return;
            }
            if (_fingers.Count > 0)
            {
                // Beside a pinch, a finger joins it wherever it lands.
                Hold(evt.pointerId, evt.position);
                evt.StopPropagation();
                return;
            }
            _others[evt.pointerId] = evt.position;
            _spread = Spread();
        }

        // A button keeps the moves of a finger on it to itself too, so they are read from the screen.
        private void FollowOthers()
        {
            for (var finger = 0; finger < PointerId.touchPointerCount && _others.Count > 0; finger++)
            {
                var pointer = PointerId.touchPointerIdBase + finger;
                if (_others.TryGetValue(pointer, out var was))
                {
                    var place = Touchscreen.current.touches[finger].position.ReadValue();
                    var now = RuntimePanelUtils.ScreenToPanel(_space.panel, new Vector2(place.x, Screen.height - place.y));
                    // Not while it rests, or a panel that folds away under it would leave it in space.
                    if (Vector2.Distance(was, now) > 0.1f)
                    {
                        Follow(pointer, now);
                    }
                }
            }
        }

        private void Follow(int pointer, Vector2 now)
        {
            _others[pointer] = now;
            // Two fingers on the controls that spread, close or carry one out into space make a pinch, before either
            // button can let go.
            if (_others.Count == 2 && (Mathf.Abs(Spread() - _spread) > Slop || _space.panel.Pick(now) == _space))
            {
                foreach (var other in _others)
                {
                    Hold(other.Key, other.Value);
                }
                _others.Clear();
            }
        }

        // How far apart the fingers on the controls are, when there are two.
        private float Spread()
        {
            if (_others.Count != 2)
            {
                return 0;
            }
            var first = Vector2.zero;
            var spread = 0f;
            var seen = false;
            foreach (var other in _others)
            {
                if (seen)
                {
                    spread = (other.Value - first).magnitude;
                }
                first = other.Value;
                seen = true;
            }
            return spread;
        }

        private void Lift(EventBase evt)
        {
            Leave(((IPointerEvent)evt).pointerId);
        }

        // Two that are left of three begin anew, however far apart they are.
        private void Leave(int pointer)
        {
            if (_others.Remove(pointer))
            {
                _spread = Spread();
            }
        }

        private void Press(PointerDownEvent evt)
        {
            if (evt.button is 1 or 2 && _fingers.Count == 0)
            {
                TakeHold();
                _mover = evt.pointerId;
                _moved = evt.position;
                _space.CapturePointer(evt.pointerId);
            }
            if (evt.button != 0)
            {
                return;
            }
            // It may have tapped a button earlier in this frame, and so may others that are up again.
            Leave(evt.pointerId);
            Hold(evt.pointerId, evt.position);
            foreach (var other in _others)
            {
                if (ViewHands.IsDown(other.Key))
                {
                    Hold(other.Key, other.Value);
                }
            }
            _others.Clear();
        }

        private void Hold(int pointer, Vector2 position)
        {
            Follow();
            Drop();
            TakeHold();
            _fingers[pointer] = position;
            _pinched = _fingers.Count > 1;
            if (_pinched)
            {
                _labels.Cancel();
                _look.Hold();
            }
            else if (_labels.Begin(position))
            {
                _tap = default;
            }
            _pressed = position;
            Rest();
            _space.CapturePointer(pointer);
        }

        private void TakeHold()
        {
            _settles = false;
            _look.Stay();
        }

        // A finger came or went. Whatever they do next begins anew.
        private void Rest()
        {
            _turning = false;
            _look.Begin(ref _two, _fingers);
        }

        private void Drag(PointerMoveEvent evt)
        {
            Vector2 now = evt.position;
            if (evt.pointerId == _mover)
            {
                _settles |= now != _moved;
                Move(now - _moved);
                _moved = now;
                return;
            }
            if (!_fingers.TryGetValue(evt.pointerId, out var was))
            {
                return;
            }
            _fingers[evt.pointerId] = now;
            if (!_pinched)
            {
                Turn(was, now);
            }
        }

        private void Turn(Vector2 was, Vector2 now)
        {
            if (!_turning && Vector2.Distance(now, _pressed) > _labels.Slop)
            {
                _labels.Cancel();
                _turning = true;
                _look.Hold();
            }
            if (_turning)
            {
                _look.Turn(now - was);
            }
        }

        // Once a frame, when both fingers have been heard: they tell of their moves one after the other.
        private void Follow()
        {
            var move = _look.Follow(ref _two, _fingers);
            _settles |= _two.Moving;
            Move(move);
        }

        // Carries the view along with a pointer that moved this many points.
        private void Move(Vector2 by)
        {
            if (by == Vector2.zero)
            {
                return;
            }
            _look.Move(new Vector2(-by.x, by.y) * PointSize());
        }

        // As a tangent of the angle from the middle of the view.
        private float PointSize()
        {
            return 2 * Mathf.Tan(0.5f * _camera.fieldOfView * Mathf.Deg2Rad) / _space.panel.visualTree.layout.height;
        }

        private void Release(EventBase evt)
        {
            var pointer = (IPointerEvent)evt;
            if (pointer.pointerId == _mover)
            {
                _mover = -1;
                _space.ReleasePointer(pointer.pointerId);
                return;
            }
            if (!_fingers.ContainsKey(pointer.pointerId))
            {
                return;
            }
            var tapped = evt is PointerUpEvent && !_turning && !_pinched &&
                !_labels.Release(Vector2.Distance(pointer.position, _pressed), pointer.pointerType == PointerType.touch);
            Forget(pointer.pointerId);
            _space.ReleasePointer(pointer.pointerId);
            if (tapped && _tap.Tap(pointer.position))
            {
                _look.Restore();
            }
        }

        // The system took the finger, for example for a notification shade.
        private void Lose(PointerCaptureOutEvent evt)
        {
            if (evt.pointerId == _mover)
            {
                _mover = -1;
            }
            Forget(evt.pointerId);
        }

        private bool Forget(int pointer)
        {
            if (!_fingers.ContainsKey(pointer))
            {
                return false;
            }
            Follow();
            _fingers.Remove(pointer);
            _labels.Cancel();
            Rest();
            return true;
        }
    }
}
