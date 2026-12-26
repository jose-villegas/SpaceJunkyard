using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // Where the flight is seen from: a point, the way to look at it, and how far from it. It knows no ship. Whoever is
    // followed says each frame how close and how far the view may be, and where the planet is. The angle is the player's
    // alone. Only the camera itself keeps out of the planet, which may well hide the ship.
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
        // In radii of the planet. The clouds reach up to 1.08.
        private const float Clear = 1.12f;
        // The most that a turn changes the distance along the planet: 3 percent for each degree. In a very low orbit it is more.
        private const float Slope = 0.03f * Mathf.Rad2Deg;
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
        // From the one followed to the camera.
        internal Vector3 Place => Way * Distance;
        // The same from a distance of one.
        private Vector3 Way => _aside - Rotation * Vector3.forward;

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
            _turning = _centring = _side = 0;
        }

        // A drag begins. It goes on from what shows.
        internal void Hold()
        {
            _turning = 0;
        }

        internal void Turn(Vector2 by)
        {
            var tilt = Tilt;
            ViewHands.Turn(ref _yaw, ref tilt, by);
            Tilt = tilt;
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

        // The angle and the place, not the distance. Like a drag, it goes on from what shows.
        internal void Restore()
        {
            _turnedFrom = new Vector2(Mathf.DeltaAngle(_openYaw, _yaw), Tilt - _openTilt);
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
            Ease(seconds);
            Distance = Beside(planet, radius * Clear);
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
            _zoom = Mathf.Lerp(_goal, _zoom, Mathf.Exp(-Catch * seconds));
            if (Mathf.Abs(_zoom - _goal) < 0.0005f * _goal)
            {
                _zoom = _goal;
            }
            // Opening wings, a refit or another ship can move the limits faster than the view eases.
            _zoom = Mathf.Clamp(_zoom, _near, _far);
        }

        // A line from the ship that goes through the planet enters and leaves it equally far, on the scale of a zoom, from the
        // length of the line that only touches it. So the camera slides along both sides alike, and never through.
        private float Beside(Vector3 planet, float radius)
        {
            var away = planet.magnitude;
            var way = Way;
            var room = radius > 0 && away > radius ? Room(Vector3.Angle(way, planet) * Mathf.Deg2Rad, away, radius, _openTilt * Mathf.Deg2Rad) : 0;
            if (room <= 0)
            {
                _side = 0;
                return _zoom;
            }
            var touch = Mathf.Sqrt(away * away - radius * radius) / way.magnitude;
            if (_side == 0)
            {
                _side = Mathf.Sign(_zoom - touch);
            }
            // A zoom to the other side waits until the way there is clear.
            _zoom = _side > 0 ? Mathf.Max(_zoom, touch) : Mathf.Min(_zoom, touch);
            return touch * Mathf.Exp(_side * Larger(_side * Mathf.Log(_zoom / touch), room));
        }

        // How far from that length the camera has to be when it is this far from the direction of the planet's centre. The edge
        // of a ball is as steep as a wall, so near it this goes on evenly and begins earlier, but never in the usual view, which
        // is at least its tilt away from the planet. The closer the edge is to that, the steeper.
        private static float Room(float angle, float away, float radius, float usual)
        {
            var touch = Mathf.Sqrt(away * away - radius * radius);
            // Close to the edge the room grows with the root of the angle. An even line begins this far outside of it.
            var left = Mathf.Max(Mathf.Deg2Rad, usual - Mathf.Asin(radius / away));
            var slope = Mathf.Max(Slope, Mathf.Sqrt(radius / touch / (2 * left)));
            var even = Mathf.Asin(radius / away * slope / Mathf.Sqrt(1 + slope * slope));
            var middle = away * Mathf.Cos(Mathf.Min(angle, even)) / touch;
            return Mathf.Log(middle + Mathf.Sqrt(Mathf.Max(0, middle * middle - 1))) - slope * Mathf.Max(0, angle - even);
        }

        // The larger of the two, and a little more where they are about the same.
        private static float Larger(float zoom, float room)
        {
            var soft = Mathf.Min(Soft, room);
            var near = Mathf.Max(0, soft - Mathf.Abs(zoom - room));
            return Mathf.Max(zoom, room) + near * near / (4 * soft);
        }
    }
}
