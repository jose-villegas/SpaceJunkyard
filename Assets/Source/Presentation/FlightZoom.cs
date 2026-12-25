using System;
using System.Collections.Generic;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using PointerType = UnityEngine.UIElements.PointerType;

namespace SpaceJunkyard.Presentation
{
    // Pinch, wheel and the plus and minus keys move the flight camera along its line of sight to the followed ship.
    // The tilt and the follow stay as they are, and the simulation never hears of it.
    internal sealed partial class FlightZoom : IDisposable
    {
        // Each wheel notch, and each second a key is held down.
        private const float Notch = 1.15f;
        private const float PerSecond = 2.5f;
        // How quickly the view catches up, in real time so that it moves the same when paused and at 120x.
        private const float Catch = 16;
        // How far two fingers on the controls may drift apart or together, in panel points, before they pinch.
        private const float Slop = 12;
        // Fingers in space, which only ever zoom.
        private readonly Dictionary<int, Vector2> _fingers = new();
        // Fingers on the controls. A finger landing in space takes them over, and their buttons let go unpressed.
        private readonly Dictionary<int, Vector2> _others = new();
        private readonly VisualElement[] _roots;
        private readonly VisualElement _space;
        private readonly Camera _camera;
        private readonly Transform _backdrop;
        private readonly SalvageHudSystem _bridge;
        private readonly Vector3 _sight;
        private readonly float _usual;
        private readonly float _tilt;
        // The backdrop hangs this far behind the ship and covers the same share of the view at any distance.
        private readonly float _behind;
        private readonly Vector2 _cover;
        private float _goal;
        // How far apart two fingers on the controls were when the second landed.
        private float _spread;
        private float _shown;
        private bool _started;

        // Beside its own document, the others of the flight, whose buttons a pinch must not press either.
        internal FlightZoom(VisualElement root, Camera camera, Transform backdrop, SalvageHudSystem bridge, params VisualElement[] others)
        {
            _roots = new List<VisualElement>(others) { root }.ToArray();
            _space = root.Q("space");
            _camera = camera;
            _backdrop = backdrop;
            _bridge = bridge;
            var offset = camera.transform.localPosition;
            _usual = offset.magnitude;
            _sight = offset / _usual;
            // The rig looks straight ahead and down, so the height of the line of sight gives the tilt.
            _tilt = Mathf.Asin(_sight.y) * Mathf.Rad2Deg;
            _goal = _shown = _usual;
            var depth = backdrop.localPosition.z;
            _behind = depth - _usual;
            _cover = (Vector2)backdrop.localScale / depth;
            foreach (var area in _roots)
            {
                area.RegisterCallback<PointerDownEvent>(Land, TrickleDown.TrickleDown);
                area.RegisterCallback<PointerMoveEvent>(Follow, TrickleDown.TrickleDown);
                area.RegisterCallback<PointerUpEvent>(Lift, TrickleDown.TrickleDown);
                area.RegisterCallback<PointerCancelEvent>(Lift, TrickleDown.TrickleDown);
            }
            _space.RegisterCallback<PointerDownEvent>(Press);
            _space.RegisterCallback<PointerMoveEvent>(Drag);
            _space.RegisterCallback<PointerUpEvent>(Release);
            _space.RegisterCallback<PointerCancelEvent>(Release);
            _space.RegisterCallback<PointerCaptureOutEvent>(Lose);
            _space.RegisterCallback<WheelEvent>(Scroll);
            _bridge.Updated += Update;
        }

        public void Dispose()
        {
            LetGo();
            _bridge.Updated -= Update;
            foreach (var area in _roots)
            {
                area.UnregisterCallback<PointerDownEvent>(Land, TrickleDown.TrickleDown);
                area.UnregisterCallback<PointerMoveEvent>(Follow, TrickleDown.TrickleDown);
                area.UnregisterCallback<PointerUpEvent>(Lift, TrickleDown.TrickleDown);
                area.UnregisterCallback<PointerCancelEvent>(Lift, TrickleDown.TrickleDown);
            }
            _space.UnregisterCallback<PointerDownEvent>(Press);
            _space.UnregisterCallback<PointerMoveEvent>(Drag);
            _space.UnregisterCallback<PointerUpEvent>(Release);
            _space.UnregisterCallback<PointerCancelEvent>(Release);
            _space.UnregisterCallback<PointerCaptureOutEvent>(Lose);
            _space.UnregisterCallback<WheelEvent>(Scroll);
            // A flight shown again later starts from the usual view, and so does the orbit guide.
            if (_camera != null && _backdrop != null)
            {
                Show(_usual);
            }
            _bridge.ViewScale = 1;
        }

        private void Update()
        {
            var seconds = Time.unscaledDeltaTime;
            if (!_space.enabledInHierarchy && _fingers.Count + _others.Count > 0)
            {
                // The yard is opening over the flight.
                LetGo();
            }
            if (_bridge.Selected == Entity.Null)
            {
                // Nothing to frame, or the ship is switched off. The chosen distance waits for the next one.
                return;
            }
            if (_space.enabledInHierarchy)
            {
                ReadKeys(seconds);
            }
            var near = FlightView.Near(_bridge.ShipRadius, _camera.fieldOfView, _camera.aspect);
            if (!_started && _bridge.ShipRadius > 0)
            {
                _started = true;
                _goal = _shown = FlightView.Start(near, _usual);
            }
            var far = FlightView.Farthest(near, _usual,
                FlightView.Far(_bridge.Reach, _camera.fieldOfView, _camera.aspect, _tilt));
            // Kept clamped, so that the chosen distance carries over to a refitted or another ship.
            _goal = Mathf.Clamp(_goal, near, far);
            _shown = Mathf.Lerp(_goal, _shown, Mathf.Exp(-Catch * seconds));
            if (Mathf.Abs(_shown - _goal) < 0.0005f * _goal)
            {
                _shown = _goal;
            }
            // Opening wings, a refit or another ship can move the limits faster than the view eases.
            _shown = Mathf.Clamp(_shown, near, far);
            Show(_shown);
        }

        private void Show(float distance)
        {
            var camera = _camera.transform;
            var place = _sight * distance;
            if (camera.localPosition == place)
            {
                return;
            }
            camera.localPosition = place;
            var depth = distance + _behind;
            _backdrop.localPosition = new Vector3(0, 0, depth);
            _backdrop.localScale = new Vector3(_cover.x * depth, _cover.y * depth, 1);
            _bridge.ViewScale = distance / _usual;
        }

        private void Zoom(float factor)
        {
            _goal *= factor;
        }

        private void ReadKeys(float seconds)
        {
            var keys = Keyboard.current;
            if (keys == null)
            {
                return;
            }
            var closer = keys.equalsKey.isPressed || keys.numpadPlusKey.isPressed;
            var further = keys.minusKey.isPressed || keys.numpadMinusKey.isPressed;
            if (closer != further)
            {
                Zoom(Mathf.Pow(PerSecond, closer ? -seconds : seconds));
            }
        }

        private void Scroll(WheelEvent evt)
        {
            Zoom(Mathf.Pow(Notch, Mathf.Clamp(evt.delta.y, -1, 1)));
            evt.StopPropagation();
        }

        // Every finger passes here first, before any button sees it.
        private void Land(PointerDownEvent evt)
        {
            if (evt.target == _space || evt.pointerType != PointerType.touch)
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

        private void Follow(PointerMoveEvent evt)
        {
            if (!_others.ContainsKey(evt.pointerId))
            {
                return;
            }
            _others[evt.pointerId] = evt.position;
            // Two fingers on the controls that spread, close or carry one out into space make a pinch, before either
            // button can let go.
            if (_others.Count == 2 && (Mathf.Abs(Spread() - _spread) > Slop || _space.panel.Pick(evt.position) == _space))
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
            _others.Remove(((IPointerEvent)evt).pointerId);
        }

        private void Press(PointerDownEvent evt)
        {
            if (evt.pointerType != PointerType.touch)
            {
                return;
            }
            Hold(evt.pointerId, evt.position);
            foreach (var other in _others)
            {
                Hold(other.Key, other.Value);
            }
            _others.Clear();
        }

        private void Hold(int pointer, Vector2 position)
        {
            _fingers[pointer] = position;
            _space.CapturePointer(pointer);
        }

        private void Drag(PointerMoveEvent evt)
        {
            if (!_fingers.TryGetValue(evt.pointerId, out var was))
            {
                return;
            }
            Vector2 now = evt.position;
            _fingers[evt.pointerId] = now;
            if (_fingers.Count != 2)
            {
                return;
            }
            foreach (var finger in _fingers)
            {
                if (finger.Key == evt.pointerId)
                {
                    continue;
                }
                var spread = (now - finger.Value).magnitude;
                var previous = (was - finger.Value).magnitude;
                if (Mathf.Min(spread, previous) > 1)
                {
                    Zoom(previous / spread);
                }
            }
        }

        private void Release(EventBase evt)
        {
            var pointer = ((IPointerEvent)evt).pointerId;
            if (_fingers.Remove(pointer))
            {
                _space.ReleasePointer(pointer);
            }
        }

        // The system took the finger, for example for a notification shade.
        private void Lose(PointerCaptureOutEvent evt)
        {
            _fingers.Remove(evt.pointerId);
        }

        private void LetGo()
        {
            _others.Clear();
            while (_fingers.Count > 0)
            {
                var pointer = 0;
                foreach (var finger in _fingers.Keys)
                {
                    pointer = finger;
                    break;
                }
                _fingers.Remove(pointer);
                _space.ReleasePointer(pointer);
            }
        }
    }
}
