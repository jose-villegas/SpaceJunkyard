using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Controls
{
    // What one finger does to a view, the same in the yard and in flight.
    internal static class ViewHands
    {
        // A finger that stays within this many points only tapped.
        internal const float TapSlop = 4;
        internal const float DegreesPerPoint = 0.5f;
        // Straight up or down, a turn would no longer tell left from right.
        internal const float Steepest = 88;

        internal static void Turn(ref float yaw, ref float pitch, Vector2 by)
        {
            yaw += by.x * DegreesPerPoint;
            pitch = Mathf.Clamp(pitch + by.y * DegreesPerPoint, -Steepest, Steepest);
        }

        // Whether the device says that this finger, or any button of the mouse, is down.
        internal static bool IsDown(int pointer)
        {
            if (pointer == PointerId.mousePointerId)
            {
                var mouse = Mouse.current;
                return mouse != null && (mouse.leftButton.isPressed || mouse.rightButton.isPressed || mouse.middleButton.isPressed);
            }
            // The panel numbers fingers by their place on the touch screen.
            var finger = pointer - PointerId.touchPointerIdBase;
            var screen = Touchscreen.current;
            return screen != null && finger < screen.touches.Count && screen.touches[finger].isInProgress;
        }
    }

    // Two fingers either zoom or move, whichever they do more of, until one of them lifts.
    internal struct TwoFingers
    {
        // This many points further apart or closer together, and it is a zoom.
        private const float Zooms = 24;
        // This many points to one side for the point between them, and it is a move. A thumb that rests takes that point half
        // as far as the other finger goes, so the way to the side has to be this much longer than the way apart.
        private const float Moves = 12;
        private const float Longer = 1.5f;
        // How quickly the view catches up with the way before that was known.
        private const float Catch = 16;

        // The zoom of the view when they began.
        internal float From { get; private set; }
        // The point between them then.
        internal Vector2 Between { get; private set; }
        private Vector2 _across;
        private float _apart;
        private float _zoomed;
        private bool _zooming;
        private bool _moving;
        private Vector2 _moved;
        private Vector2 _late;

        // The view still has to catch up.
        internal bool Late => _late != Vector2.zero;
        internal bool Zooming => _zooming;
        internal bool Moving => _moving;

        // Whenever a finger comes or goes. Unless two are left, nothing follows.
        internal void Begin(Dictionary<int, Vector2> fingers, float zoom)
        {
            (Between, _across) = Measure(fingers);
            _apart = Length(_across);
            (From, _zoomed, _zooming, _moving) = (zoom, 1, false, false);
            if (fingers.Count == 2)
            {
                _late = Vector2.zero;
            }
        }

        // The zoom now, and by how much it and the place changed since the last time. It zooms at once, and goes back to where
        // it began if it is a move. A view at its limit went only part of the way there, so the change alone will not do.
        internal (float Zoom, float Change, Vector2 Move) Follow(Dictionary<int, Vector2> fingers)
        {
            if (fingers.Count != 2)
            {
                return (From, 1, Vector2.zero);
            }
            var (between, across) = Measure(fingers);
            var apart = Length(across);
            var aside = between - Between;
            var spread = Mathf.Abs(apart - _apart);
            var slides = aside.magnitude > Longer * spread;
            if (!_zooming && !_moving)
            {
                // Two quick fingers can do enough for both in one frame. That is a move if neither of them rests.
                var half = (across - _across) / 2;
                var both = Mathf.Min((aside + half).magnitude, (aside - half).magnitude) >= Moves;
                _zooming = spread >= Zooms && !(slides && both);
                _moving = !_zooming && slides && aside.magnitude >= Moves;
                if (_moving)
                {
                    (_moved, _late) = (aside, _late + aside);
                }
            }
            var zoom = _zooming || !_moving && !slides ? _apart / apart : 1;
            var step = (From * zoom, zoom / _zoomed, _moving ? aside - _moved : Vector2.zero);
            (_zoomed, _moved) = (zoom, aside);
            return step;
        }

        // The view zoomed only this far. The way back begins at once.
        internal void Stop(float zoom)
        {
            if (_zooming)
            {
                _apart *= zoom / (From * _zoomed);
                _zoomed = zoom / From;
            }
        }

        private static (Vector2 Between, Vector2 Across) Measure(Dictionary<int, Vector2> fingers)
        {
            if (fingers.Count != 2)
            {
                return default;
            }
            using var each = fingers.Values.GetEnumerator();
            each.MoveNext();
            var one = each.Current;
            each.MoveNext();
            return ((one + each.Current) / 2, one - each.Current);
        }

        private static float Length(Vector2 across) => Mathf.Max(1, across.magnitude);

        // What is still to move, softly, also after the fingers are gone.
        internal Vector2 CatchUp(float seconds)
        {
            var step = _late.magnitude < 0.5f ? _late : (1 - Mathf.Exp(-Catch * seconds)) * _late;
            _late -= step;
            return step;
        }
    }

    // Two taps this close in time and place bring the usual view back.
    internal struct DoubleTap
    {
        private const float Seconds = 0.4f;
        private const float Points = 40;

        private Vector2 _position;
        private float _until;

        // Returns true for the second one.
        internal bool Tap(Vector2 position)
        {
            var now = Time.unscaledTime;
            var second = now < _until && Vector2.Distance(position, _position) < Points;
            _until = second ? 0 : now + Seconds;
            _position = position;
            return second;
        }
    }
}
