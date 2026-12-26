using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // Where the flight is seen from: a point, the way to look at it, and how far from it. It knows no ship. Whoever is
    // followed says each frame how close and how far the view may be, and where the planet is. Only a finger ever turns the
    // view. Where the planet comes between the ship and the camera, the turn grows heavier while the camera slides along the
    // planet to the ship. Without a finger the planet may hide the ship, and the camera keeps its distance from both.
    internal sealed partial class FlightLook
    {
        // How quickly the view catches up with a zoom.
        private const float Catch = 16;
        // The point looked at may be this far from the one followed, as a share of the distance. From any side that one
        // stays in view.
        private const float Aside = 0.4f;
        // Seconds back to the usual angle, and to the middle for another ship. The camera is almost there by then, though its
        // glide round the planet can last up to 2.5.
        private const float RestoreSeconds = 0.25f;
        private const float GlideSeconds = 1;
        // As near as the camera may come to the planet's centre: in its radii, and this far above the ground. That is room for
        // the highest clouds and for the corners of what the camera cuts off before it.
        private const float ClearRadii = 1.15f;
        private const float ClearHeight = 2.55f;
        // From here a camera beyond the planet looks at it. It shows both edges, and the fingerprints in its clay stay sharp.
        private const float WholeRadii = 1.65f;
        private const float WholeHeight = 11;
        // Beyond the planet the camera is as far as that this many degrees after it left the usual view.
        private const float WholeWithin = 40;
        // The gentlest slide along the planet: 3 percent for each degree. In a low orbit it is steeper.
        private const float Slope = 0.03f * Mathf.Rad2Deg;
        // The most that the slide to the ship changes the distance, on the scale of a zoom: for each degree of the finger, and
        // in each second. The finger turns the view less where that would be more.
        private const float PerDegree = 0.05f;
        private const float PerSecond = 5.4f;
        // How quickly it gains and loses that speed when the ship, not the finger, brings the planet.
        private const float Rise = 108;
        // It begins and ends with this share of that, and has all of it after so much of the way.
        private const float Least = 0.2f;
        private const float Onset = 0.15f;
        // The finger's way is walked in strides of this many degrees, or longer ones when it is fast.
        private const float Stride = 0.5f;
        private const int MostStrides = 8;
        // Long enough for a glide to any ship.
        private const float ReturnSeconds = 3;
        // How softly the camera meets the planet, on the scale of a zoom.
        private const float Soft = 0.06f;

        private readonly float _openTilt;
        private readonly float _openYaw;
        private float _yaw;
        private float _goal;
        // On its way to the goal. The planet may hold the camera elsewhere.
        private float _zoom;
        // The camera is beyond the planet with 1, before it with -1, and it is nowhere near with 0.
        private float _side;
        // How far the fingers dragged since the last step.
        private Vector2 _drag;
        // The camera waits closer than the chosen zoom for the next turn.
        private bool _held;
        // While this lasts, it goes back to that by itself.
        private float _returning;
        // How fast the camera slides, on the scale of a zoom. Away from the ship it is positive.
        private float _speed;
        private Vector3 _planet;
        // Zero without a planet.
        private float _clear;
        private float _whole;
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

        internal float Usual { get; }
        internal float Tilt { get; private set; }
        internal float Distance { get; private set; }
        internal float Scale => Distance / Usual;
        internal Quaternion Rotation => Quaternion.Euler(Tilt, _yaw, 0);
        // From the one followed to the camera. When the ship is so fast that the camera comes late, it goes round the planet.
        internal Vector3 Place
        {
            get
            {
                var place = Way * Distance;
                var high = place - _planet;
                return high.magnitude < _clear ? _planet + _clear * high.normalized : place;
            }
        }
        // The same from a distance of one.
        private Vector3 Way => _aside - Rotation * Vector3.forward;
        // Of the view, from the direction of the planet's centre.
        private float Angle => Vector3.Angle(Way, _planet);
        // Within this angle the planet is in the way.
        private float Edge => Mathf.Asin(_clear / _planet.magnitude) * Mathf.Rad2Deg;
        // The camera's distance where the way from the ship only touches the planet.
        private float Touch => Mathf.Sqrt(_planet.sqrMagnitude - _clear * _clear) / Way.magnitude;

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
            Tilt = _openTilt;
            _goal = _zoom = Distance = Usual;
            _aside = Vector3.zero;
            _turning = _centring = _returning = _speed = _side = 0;
            _drag = Vector2.zero;
            _held = false;
        }

        // A drag begins. It goes on from what shows.
        internal void Hold()
        {
            _turning = 0;
        }

        internal void Turn(Vector2 by)
        {
            _drag += by;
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
            if (_held)
            {
                _goal = _zoom = Distance;
                _held = false;
            }
            _goal *= factor;
        }

        // The angle and the place, not the distance. Like a drag, it goes on from what shows.
        internal void Restore()
        {
            _turnedFrom = new Vector2(Mathf.DeltaAngle(_openYaw, _yaw), Tilt - _openTilt);
            _turning = 1;
            _drag = Vector2.zero;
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
                _goal = _zoom = Distance = FlightView.Start(near, Usual);
            }
        }

        // The planet's centre is given from the point followed.
        internal void Step(float seconds, Vector3 planet, float radius)
        {
            if (_turning > 0)
            {
                var left = Left(ref _turning, seconds / RestoreSeconds);
                _yaw = _openYaw + left * _turnedFrom.x;
                Tilt = _openTilt + left * _turnedFrom.y;
            }
            if (_centring > 0)
            {
                _aside = Left(ref _centring, seconds / _centringSeconds) * _centredFrom;
            }
            _returning = Mathf.Max(0, _returning - seconds);
            _planet = planet;
            var clear = Mathf.Max(ClearRadii * radius, radius + ClearHeight);
            _clear = radius > 0 && planet.magnitude > clear ? clear : 0;
            if (_clear == 0)
            {
                _side = 0;
            }
            _whole = planet.magnitude + Mathf.Max(WholeRadii * radius, radius + WholeHeight);
            var zoom = _zoom;
            Ease(seconds);
            var dragged = _drag != Vector2.zero;
            Drag(seconds);
            Follow(seconds, Mathf.Abs(Mathf.Log(_zoom / zoom)), dragged);
        }

        private void Centre(float seconds)
        {
            _centredFrom = _aside;
            _centringSeconds = seconds;
            _returning = ReturnSeconds;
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
            _zoom = Mathf.Lerp(_goal, _zoom, Mathf.Exp(-Catch * seconds));
            if (Mathf.Abs(_zoom - _goal) < 0.0005f * _goal)
            {
                _zoom = _goal;
            }
            // Opening wings, a refit or another ship can move the limits faster than the view eases.
            _zoom = Mathf.Clamp(_zoom, _near, _far);
        }

        private void Drag(float seconds)
        {
            var by = _drag;
            _drag = Vector2.zero;
            var degrees = by.magnitude * ViewHands.DegreesPerPoint;
            // A finger that turns the view towards the planet brings the camera to the ship, unless the planet hides it already.
            if (degrees > 0 && _side >= 0 && Fits() && Angle > Edge && Approaches(by))
            {
                _side = -1;
            }
            if (_side >= 0)
            {
                Turn(_yaw, Tilt, by);
                return;
            }
            var strides = Mathf.Min(MostStrides, Mathf.CeilToInt(degrees / Stride));
            for (var i = 0; i < strides; i++)
            {
                Rub(by / strides, Mathf.Min(PerDegree * degrees, PerSecond * seconds) / strides);
            }
        }

        // One stride of the finger, or as much of it as the slide allows. That hangs on the place alone, so the same way leads
        // back.
        private void Rub(Vector2 by, float most)
        {
            var (yaw, tilt, from) = (_yaw, Tilt, Beside(-1));
            most *= Mathf.Clamp(Mathf.Sqrt(Mathf.Abs(Mathf.Log(_zoom / from)) / Onset), Least, 1);
            var (low, high, share) = (0f, 1f, 1f);
            for (var i = 0; i < 9; i++)
            {
                Turn(yaw, tilt, by * share);
                if (Mathf.Abs(Mathf.Log(Beside(-1) / from)) > most)
                {
                    high = share;
                }
                else if (share == 1)
                {
                    return;
                }
                else
                {
                    low = share;
                }
                share = (low + high) / 2;
            }
        }

        private void Turn(float yaw, float tilt, Vector2 by)
        {
            ViewHands.Turn(ref yaw, ref tilt, by);
            (_yaw, Tilt) = (yaw, tilt);
        }

        private bool Approaches(Vector2 by)
        {
            var (yaw, tilt, angle) = (_yaw, Tilt, Angle);
            Turn(yaw, tilt, by / by.magnitude);
            var closer = Angle < angle;
            (_yaw, Tilt) = (yaw, tilt);
            return closer;
        }

        // Whether the ship has room before the planet, and the zoom is not so far that the planet changes nothing.
        private bool Fits()
        {
            return _clear > 0 && _planet.magnitude - _clear >= _near * Way.magnitude && _zoom * Way.magnitude < _whole;
        }

        // Brings the camera to where it belongs, but no faster than it may slide. A zoom is as fast as it is.
        private void Follow(float seconds, float zoomed, bool dragged)
        {
            if (_clear == 0 || Angle >= _openTilt)
            {
                _side = 0;
            }
            else if (_side == 0)
            {
                _side = Distance > Touch ? 1 : -1;
            }
            var to = _side == 0 ? _zoom : Beside(_side);
            var left = Mathf.Log(to / Distance);
            var (way, sign) = (Mathf.Abs(left), Mathf.Sign(left));
            var speed = Mathf.Max(0, sign * _speed) + Rise * seconds;
            var most = Mathf.Min(Mathf.Min(speed, PerSecond), Mathf.Sqrt(2 * Rise * way)) * seconds;
            // Once at the ship, only the player's hands take it away again. The next ship to come by would bring it back.
            if (left > 0 && _side <= 0 && !dragged && _returning <= 0)
            {
                most = 0;
            }
            _speed = seconds > 0 ? sign * Mathf.Min(way, most) / seconds : 0;
            most += zoomed + 1e-4f;
            _held = _side <= 0 && left > most + 0.01f;
            Distance = way > most ? Distance * Mathf.Exp(sign * most) : to;
        }

        // A line from the ship that goes through the planet enters and leaves it equally far, on the scale of a zoom, from the
        // length of the line that only touches it. So the camera slides along both sides alike.
        private float Beside(float side)
        {
            var angle = Angle;
            if (angle >= _openTilt)
            {
                return _zoom;
            }
            var touch = Touch;
            var zoom = side * Mathf.Log(_zoom / touch);
            // A zoom to the other side is reached in the usual view.
            var over = Mathf.Max(0, -zoom);
            var room = Room(angle * Mathf.Deg2Rad, over);
            var shown = touch * Mathf.Exp(side * Larger(zoom, room, room + over));
            var far = _whole / Way.magnitude;
            if (side < 0 || _zoom >= far)
            {
                return shown;
            }
            var more = Mathf.SmoothStep(0, 1, (_openTilt - angle) / WholeWithin) * Mathf.Log(far / _zoom);
            return _zoom * Mathf.Exp(Larger(Mathf.Log(shown / _zoom), more, more));
        }

        // How far from that length the camera has to be when it is this far from the direction of the planet's centre. The edge
        // of a ball is as steep as a wall, so near it this goes on evenly and begins earlier, but never in the usual view, which
        // is at least its tilt away from the planet. There it is this far over on the other side.
        private float Room(float angle, float over)
        {
            var away = _planet.magnitude;
            var touch = Mathf.Sqrt(away * away - _clear * _clear);
            float At(float x, float slope)
            {
                var even = Mathf.Asin(_clear / away * slope / Mathf.Sqrt(1 + slope * slope));
                var middle = away * Mathf.Cos(Mathf.Min(x, even)) / touch;
                return Mathf.Log(middle + Mathf.Sqrt(Mathf.Max(0, middle * middle - 1))) - slope * Mathf.Max(0, x - even);
            }
            var usual = _openTilt * Mathf.Deg2Rad;
            var (low, high) = (Slope, Slope);
            while (high < 1000 && At(usual, high) > -over)
            {
                (low, high) = (high, 2 * high);
            }
            for (var i = 0; i < 9 && high > low; i++)
            {
                var slope = (low + high) / 2;
                (low, high) = At(usual, slope) > -over ? (slope, high) : (low, slope);
            }
            return At(angle, high);
        }

        // The larger of the two, and a little more where they are about the same.
        private static float Larger(float a, float b, float soft)
        {
            soft = Mathf.Min(Soft, soft);
            var near = Mathf.Max(0, soft - Mathf.Abs(a - b));
            return Mathf.Max(a, b) + (near > 0 ? near * near / (4 * soft) : 0);
        }
    }
}
