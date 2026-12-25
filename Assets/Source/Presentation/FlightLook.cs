using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // Where the flight is seen from: a point, the way to look at it, and how far from it. It knows no ship. Whoever is
    // followed says each frame how close and how far the view may be, and where the planet is.
    internal sealed partial class FlightLook
    {
        // How quickly the view catches up with a zoom.
        private const float Catch = 16;
        // The point looked at may be this far from the one followed, as a share of the distance. From any side that one
        // stays in view.
        private const float Aside = 0.4f;
        // Seconds back to the usual angle, and to the middle for another ship, which is as long as the camera takes to it.
        private const float RestoreSeconds = 0.25f;
        private const float GlideSeconds = 1;
        // In radii of the planet. The clouds reach up to 1.08.
        private const float Clear = 1.12f;
        // Degrees a second over the planet, so that it only takes a moment to cross from above to below.
        private const float ClimbSpeed = 600;
        // Back down once nothing has been in the way for so long. At 120x a low orbit takes 8 seconds, and without the wait
        // the view would go up and down with each.
        private const float WaitSeconds = 20;
        private const float ReturnSpeed = 10;
        // Pulled this many degrees against the planet, the view goes to the other side of it.
        private const float Pull = 20;

        private readonly float _openTilt;
        private readonly float _openYaw;
        private float _yaw;
        // As chosen. Where the planet is in the way, the tilt that shows is steeper.
        private float _tilt;
        private float _goal;
        private float _near;
        private float _far = float.MaxValue;
        private bool _started;
        // From the one followed to the point looked at, for a view from a distance of one. So a zoom leaves both where they
        // are on the screen. The direction is fixed in space.
        private Vector3 _aside;
        // What is left of the way back, from one to zero, and where it began.
        private float _turning;
        private Vector2 _turnedFrom;
        private float _centring;
        private float _centringSeconds;
        private Vector3 _centredFrom;
        private bool _held;
        // The tilt goes where it is wanted at once, not after a wait.
        private bool _prompt;
        private bool _blocked;
        private float _clearFor;

        internal float Usual { get; }
        internal float Tilt { get; private set; }
        internal float Distance { get; private set; }
        internal float Scale => Distance / Usual;
        internal Quaternion Rotation => Quaternion.Euler(Tilt, _yaw, 0);
        // From the one followed to the camera.
        internal Vector3 Place => PlaceAt(Tilt);

        internal FlightLook(float tilt, float yaw, float distance)
        {
            _openTilt = tilt;
            _openYaw = yaw;
            Usual = distance;
            Reset();
        }

        internal void Reset()
        {
            _yaw = _openYaw;
            _tilt = Tilt = _openTilt;
            _goal = Distance = Usual;
            _aside = Vector3.zero;
            _turning = _centring = 0;
            _held = _prompt = false;
        }

        // A drag begins. It goes on from what shows, wherever the planet has put that.
        internal void Hold()
        {
            _held = _prompt = true;
            _turning = 0;
            _tilt = Tilt;
        }

        internal void LetGo()
        {
            _held = false;
        }

        internal void Turn(Vector2 by)
        {
            var was = _tilt;
            ViewHands.Turn(ref _yaw, ref _tilt, by);
            var side = Mathf.Sign(Tilt);
            if (!_blocked || side * _tilt < 0)
            {
                return;
            }
            var pulled = side * (Tilt - _tilt);
            if (pulled > Pull)
            {
                _tilt = -Tilt;
            }
            else if (pulled > 0 && side * (_tilt - was) > 0)
            {
                // Away from the planet it follows the finger at once.
                _tilt = Mathf.Clamp(Tilt + _tilt - was, -YardView.Steepest, YardView.Steepest);
            }
        }

        // To the right and up, as tangents of the angle from the middle of the view.
        internal void Move(Vector2 by)
        {
            _centring = 0;
            _aside = Vector3.ClampMagnitude(_aside + Rotation * by, Aside);
        }

        // Whatever is in view keeps its place on the screen.
        internal void Zoom(float factor)
        {
            _goal *= factor;
        }

        // The angle and the place, not the distance.
        internal void Restore()
        {
            _prompt = true;
            _turnedFrom = new Vector2(Mathf.DeltaAngle(_openYaw, _yaw), _tilt - _openTilt);
            _turning = 1;
            Centre(RestoreSeconds);
        }

        // An offset says something about one ship, and nothing about the next.
        internal void Centre()
        {
            Centre(GlideSeconds);
        }

        // The distance that a flight begins with and that is chosen since carries over to a refitted or another ship.
        internal void Limit(float near, float far, bool measured)
        {
            (_near, _far) = (near, far);
            if (!_started && measured)
            {
                _started = true;
                _goal = Distance = FlightView.Start(near, Usual);
            }
        }

        // The planet's centre is given from the one followed. Without a line of sight to that one, for example on the way to
        // it, only the camera itself keeps out of the planet.
        internal void Step(float seconds, Vector3 planet, float radius, bool sight)
        {
            Ease(seconds);
            if (_turning > 0)
            {
                var left = Left(ref _turning, seconds / RestoreSeconds);
                _yaw = _openYaw + left * _turnedFrom.x;
                _tilt = _openTilt + left * _turnedFrom.y;
            }
            if (_centring > 0)
            {
                _aside = Left(ref _centring, seconds / _centringSeconds) * _centredFrom;
            }
            var tilt = Climb(planet, radius * Clear, sight);
            _blocked = tilt != _tilt;
            _clearFor = _blocked ? 0 : _clearFor + seconds;
            var speed = ClimbSpeed;
            if (_prompt)
            {
                _prompt = _held || _turning > 0 || Tilt != tilt;
            }
            else if (_blocked)
            {
                // It stays as high as it had to go, and does not follow every bit of the way down.
                tilt = Mathf.Abs(tilt) > Mathf.Abs(Tilt) || tilt * Tilt < 0 ? tilt : Tilt;
            }
            else
            {
                speed = _clearFor < WaitSeconds ? 0 : ReturnSpeed;
            }
            Tilt = UiMotion.Reduced && speed == ClimbSpeed ? tilt : Mathf.MoveTowards(Tilt, tilt, speed * seconds);
        }

        private void Centre(float seconds)
        {
            _centredFrom = _aside;
            _centringSeconds = seconds;
            _centring = _aside == Vector3.zero ? 0 : 1;
        }

        private static float Left(ref float way, float step)
        {
            way = UiMotion.Reduced ? 0 : Mathf.Max(0, way - step);
            return Mathf.SmoothStep(0, 1, way);
        }

        private void Ease(float seconds)
        {
            _goal = Mathf.Clamp(_goal, _near, _far);
            Distance = Mathf.Lerp(_goal, Distance, Mathf.Exp(-Catch * seconds));
            if (Mathf.Abs(Distance - _goal) < 0.0005f * _goal)
            {
                Distance = _goal;
            }
            // Opening wings, a refit or another ship can move the limits faster than the view eases.
            Distance = Mathf.Clamp(Distance, _near, _far);
        }

        private Vector3 PlaceAt(float tilt)
        {
            return (_aside - Quaternion.Euler(tilt, _yaw, 0) * Vector3.forward) * Distance;
        }

        // The chosen tilt, or the next steeper one from which the planet is not in the way.
        private float Climb(Vector3 planet, float radius, bool sight)
        {
            if (radius <= 0 || IsClear(_tilt, planet, radius, sight))
            {
                return _tilt;
            }
            const float step = 4;
            var side = _tilt >= 0 ? 1 : -1;
            var low = Mathf.Abs(_tilt);
            while (low < YardView.Steepest)
            {
                var high = Mathf.Min(low + step, YardView.Steepest);
                if (IsClear(side * high, planet, radius, sight))
                {
                    for (var i = 0; i < 12; i++)
                    {
                        var middle = (low + high) / 2;
                        (low, high) = IsClear(side * middle, planet, radius, sight) ? (low, middle) : (middle, high);
                    }
                    return side * high;
                }
                low = high;
            }
            return side * YardView.Steepest;
        }

        private bool IsClear(float tilt, Vector3 planet, float radius, bool sight)
        {
            var eye = PlaceAt(tilt);
            var along = sight ? Mathf.Clamp01(Vector3.Dot(planet, eye) / eye.sqrMagnitude) : 1;
            return (planet - along * eye).sqrMagnitude >= radius * radius;
        }
    }
}
