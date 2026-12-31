using System.Collections.Generic;
using SpaceJunkyard.Presentation.UI.Controls;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Flight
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
        // A move that ends with the ship this close to the middle, in points on the glass, goes on to it in so many seconds.
        private const float SettlePoints = 24;
        private const float SettleSeconds = 0.2f;
        // As near as the camera may come to the planet's centre: in its radii, and this far above the ground. That is room for
        // the highest clouds and for the corners of what the camera cuts off before it.
        private const float ClearRadii = 1.15f;
        private const float ClearHeight = 2.55f;
        // A camera beyond the planet keeps this far from it. It sees both edges, and the fingerprints in the clay stay sharp.
        private const float WholeRadii = 1.65f;
        private const float WholeHeight = 11;
        // From this share of the farthest place beyond the planet on, a zoom is so far that the camera only stays there.
        private const float Far = 0.95f;
        // The gentlest slide along the planet: 3 percent for each degree. In a low orbit it is steeper.
        private const float Slope = 0.03f * Mathf.Rad2Deg;
        // The most that the slide to the ship changes the distance, on the scale of a zoom: for each degree of the finger, and
        // in each second. The finger turns the view less where that would be more.
        private const float PerDegree = 0.05f;
        private const float PerSecond = 5.4f;
        // The same without a finger, where the planet makes the camera draw back. More only where it would be too late, for
        // large ships from close in the lowest orbits.
        private const float Calm = 3.3f;
        private const float Hurry = 10;
        // It begins and ends with this share of that, and has all of it after so much of the way.
        private const float Least = 0.2f;
        private const float Onset = 0.15f;
        // The finger's way is walked in strides of this many degrees, or longer ones when it is fast.
        private const float Stride = 0.5f;
        private const int MostStrides = 8;
        // Long enough for a glide to any ship.
        private const float ReturnSeconds = 3;
        // A zoom that rests for so many seconds is over.
        private const float Pause = 0.3f;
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
        // The side of the planet that it goes round on, from the planet's centre. It keeps to that one while the planet comes in
        // the way. Zero when it is not on its way.
        private Vector3 _round;
        // The zoom that the fingers gave up when they began from what shows, and the distance that was.
        private (float Zoom, float Distance) _kept;
        // How far the fingers dragged since the last step.
        private Vector2 _drag;
        // While this lasts, the next zoom goes on from the last one.
        private float _zooming;
        // While this lasts, the camera goes back to the chosen zoom by itself.
        private float _returning;
        private Vector3 _planet;
        // Zero without a planet.
        private float _clear;
        private float _whole;
        private float _slope;
        private float _near;
        private float _far = float.MaxValue;
        private bool _started;
        // From the one followed to the point looked at, for a view from a distance of one. So a zoom leaves both where they
        // are on the screen. The view does not turn it.
        private Vector3 _aside;
        // What is left of the way back, from one to zero, and where it began.
        private float _turning;
        private Vector2 _turnedFrom;
        private float _centring;
        private float _centringSeconds;
        private Vector3 _centredFrom;

        internal float Usual { get; }
        // Hands turned or moved the view since it was the usual one. A zoom does not count.
        internal bool ByHand { get; private set; }
        internal float Tilt { get; private set; }
        internal float Distance { get; private set; }
        internal float Scale => Distance / Usual;
        internal Quaternion Rotation => Quaternion.Euler(Tilt, _yaw, 0);
        // From the one followed to the camera. While that is on its way past the planet, it goes round it.
        internal Vector3 Place
        {
            get
            {
                if (!Passes(out var room, out var past) || _round == Vector3.zero)
                {
                    return Way * Distance;
                }
                var over = _clear * _round;
                var end = Way * (Touch * Mathf.Exp(past < 0 ? -room : room)) - _planet;
                return _planet + Vector3.Slerp(over, end, Mathf.Abs(past) / room);
            }
        }
        // By the planet, elsewhere than the zoom.
        private bool Held => Mathf.Abs(Mathf.Log(Distance / _zoom)) > 0.001f;
        // The same from a distance of one.
        private Vector3 Way => _aside - Rotation * Vector3.forward;
        // Of the view, from the direction of the planet's centre.
        private float Angle => Vector3.Angle(Way, _planet);
        // Within this angle the planet is in the way.
        private float Edge => Mathf.Asin(_clear / _planet.magnitude) * Mathf.Rad2Deg;
        // The camera's distance where the way from the ship only touches the planet.
        private float Touch => Mathf.Sqrt(_planet.sqrMagnitude - _clear * _clear) / Way.magnitude;
        // Straight beyond the planet, from the ship.
        private float Farthest => _planet.magnitude + _whole;

        internal FlightLook(float tilt, float yaw, float distance)
        {
            _openTilt = tilt;
            _openYaw = yaw;
            Usual = distance;
            Reset();
        }

        internal void Frame(float distance, float tilt, Vector3 focus) =>
            (_goal, _zoom, Distance, Tilt, _aside, _started, ByHand) = (distance, distance, distance, tilt, focus / distance, true, true);

        internal void Reset()
        {
            _yaw = _openYaw;
            Tilt = _openTilt;
            _goal = _zoom = Distance = Usual;
            _aside = Vector3.zero;
            _turning = _centring = _returning = _side = 0;
            _drag = Vector2.zero;
            ByHand = false;
        }

        // What is around the view turned by so many degrees, and the view goes along, so that the picture stays. This may
        // come right after Restore, but not on the way back.
        internal void Reframe(float degrees)
        {
            var turn = Quaternion.Euler(0, degrees, 0);
            _yaw += degrees;
            (_aside, _centredFrom, _round, _planet) = (turn * _aside, turn * _centredFrom, turn * _round, turn * _planet);
            _turnedFrom.x = Mathf.DeltaAngle(_openYaw, _yaw);
        }

        // A drag begins. It goes on from what shows.
        internal void Hold()
        {
            _turning = 0;
        }

        internal void Turn(Vector2 by)
        {
            _turning = 0;
            _drag += by;
            ByHand = true;
        }

        // To the right and up, as tangents of the angle from the middle of the view.
        internal void Move(Vector2 by)
        {
            _turning = _centring = 0;
            ByHand = true;
            _aside = Vector3.ClampMagnitude(_aside + Rotation * by, Aside);
        }

        // Whenever a finger comes or goes.
        internal void Begin(ref TwoFingers two, Dictionary<int, Vector2> fingers)
        {
            two.Begin(fingers, _goal);
            _kept = default;
        }

        // Two fingers zoom, or else this returns the points that they move the view by.
        internal Vector2 Follow(ref TwoFingers two, Dictionary<int, Vector2> fingers)
        {
            var (zoom, change, move) = two.Follow(fingers);
            if (change != 1 && zoom == two.From && !two.Zooming)
            {
                // It was no zoom, so nothing is left of it.
                (_goal, _zooming) = (zoom, 0);
                if (_kept.Zoom > 0)
                {
                    Distance *= _kept.Distance / _zoom;
                    _zoom = _kept.Zoom;
                    _kept = default;
                }
            }
            else if (change != 1)
            {
                Zoom(change);
            }
            return move;
        }

        // Whatever is in view keeps its place on the screen.
        internal void Zoom(float factor)
        {
            // A pinch begins from what shows, though the planet may hold the camera elsewhere than the zoom.
            if (_zooming <= 0 && Held)
            {
                _kept = (_zoom, Distance);
                _goal = _zoom = Distance;
            }
            _zooming = Pause;
            _goal *= factor;
        }

        // The angle and the place, not the distance. Like a drag, it goes on from what shows.
        internal void Restore()
        {
            _turnedFrom = new Vector2(Mathf.DeltaAngle(_openYaw, _yaw), Tilt - _openTilt);
            _turning = 1;
            _drag = Vector2.zero;
            ByHand = false;
            _returning = ReturnSeconds;
            Centre(RestoreSeconds);
        }

        // The view goes to another ship, with the planet there, and keeps its angle. If that would leave the ship behind the
        // planet, it turns to the usual one, but never against hands that hold the view.
        internal void Arrive(Vector3 planet, float radius, bool held)
        {
            if (held || Shows(planet, radius))
            {
                Centre();
            }
            else
            {
                Restore();
            }
        }

        private bool Shows(Vector3 planet, float radius)
        {
            var clear = Clearance(radius);
            if (radius <= 0 || planet.magnitude <= clear ||
                Vector3.Angle(planet, Rotation * Vector3.back) * Mathf.Deg2Rad >= Mathf.Asin(clear / planet.magnitude))
            {
                return true;
            }
            // The planet is in the way, unless the camera is before it or near enough to come there.
            var distance = Mathf.Max(Distance, _goal);
            return planet.magnitude - clear >= _near && (_side < 0 || distance * distance < planet.sqrMagnitude - clear * clear);
        }

        internal static float Clearance(float radius) => Mathf.Max(ClearRadii * radius, radius + ClearHeight);

        // An offset says something about one ship, and nothing about the next.
        internal void Centre()
        {
            _returning = ReturnSeconds;
            Centre(GlideSeconds);
        }

        // The hands let go after a move. A point is this large, as a tangent.
        internal void Settle(float point)
        {
            var seen = Quaternion.Inverse(Rotation) * _aside;
            var closer = 1 - seen.z;
            if (new Vector2(seen.x, seen.y).magnitude >= SettlePoints * point * closer)
            {
                return;
            }
            // What an older move left along the view, before a turn, becomes distance, as far as the zoom goes. That looks the
            // same.
            var part = Mathf.Clamp(closer * _zoom, _near, _far) / _zoom;
            _aside = Rotation * new Vector3(seen.x, seen.y, part - closer) / part;
            (_goal, _zoom, Distance) = (part * _goal, part * _zoom, part * Distance);
            Centre(SettleSeconds);
        }

        // Hands take hold of the view again.
        internal void Stay()
        {
            if (_centringSeconds == SettleSeconds)
            {
                _centring = 0;
            }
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
            _zooming -= seconds;
            var angle = Angle;
            _planet = planet;
            var clear = Clearance(radius);
            _clear = radius > 0 && planet.magnitude > clear ? clear : 0;
            if (_clear == 0)
            {
                _side = 0;
            }
            _whole = Mathf.Max(WholeRadii * radius, radius + WholeHeight);
            var zoom = _zoom;
            Ease(seconds);
            _slope = _clear > 0 ? Gentlest() : 0;
            var dragged = _drag != Vector2.zero;
            Drag(seconds);
            Follow(seconds, Mathf.Abs(Mathf.Log(_zoom / zoom)), dragged, Calmly(seconds, angle, radius));
            GoRound(angle);
        }

        // The nearest side at first, or over the top if the planet is right in the middle. As that leaves, the camera turns to
        // the side that is nearest then, and is there when the way is clear.
        private void GoRound(float angle)
        {
            if (!Passes(out _, out _))
            {
                _round = Vector3.zero;
                return;
            }
            var nearest = Vector3.ProjectOnPlane(0.001f * (Rotation * Vector3.up) - _planet, Way).normalized;
            var round = _round == Vector3.zero ? nearest : Vector3.ProjectOnPlane(_round, Way).normalized;
            var share = Mathf.Clamp01((Angle - angle) / (Edge - angle));
            _round = Quaternion.AngleAxis(share * Vector3.SignedAngle(round, nearest, Way), Way) * round;
        }

        // Whether the camera is on its way past the planet: how far from the middle of that way it begins and ends, and how far
        // from there the camera is.
        private bool Passes(out float room, out float past)
        {
            room = _clear > 0 && Angle < Edge ? Through(Angle * Mathf.Deg2Rad) : 0;
            past = _clear > 0 ? Mathf.Log(Distance / Touch) : 0;
            return Mathf.Abs(past) < room;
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

        private void Drag(float seconds)
        {
            var by = _drag;
            _drag = Vector2.zero;
            var degrees = by.magnitude * ViewHands.DegreesPerPoint;
            // A finger that turns the view towards the planet brings the camera to the ship, unless the planet hides it already.
            if (degrees > 0 && _side >= 0 && Fits() && _zoom * Way.magnitude < Far * Farthest && Angle > Edge && Approaches(by))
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
            var (yaw, tilt, from) = (_yaw, Tilt, Before());
            most *= Mathf.Clamp(Mathf.Sqrt(Mathf.Abs(Mathf.Log(_zoom / from)) / Onset), Least, 1);
            var (low, high, share) = (0f, 1f, 1f);
            for (var i = 0; i < 9; i++)
            {
                Turn(yaw, tilt, by * share);
                if (Mathf.Abs(Mathf.Log(Before() / from)) > most)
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

        // Whether the camera has room before the planet, at this ship and in this orbit.
        private bool Fits()
        {
            return _clear > 0 && _planet.magnitude - _clear >= _near * Way.magnitude;
        }

        // Brings the camera to where it belongs, but no faster than it may slide. A zoom is as fast as it is.
        private void Follow(float seconds, float zoomed, bool dragged, float calmly)
        {
            if (_clear == 0 || Angle >= _openTilt)
            {
                _side = 0;
            }
            else if (_side == 0)
            {
                _side = Distance > Touch || !Fits() ? 1 : -1;
            }
            // A lower orbit or a larger ship may leave no room before the planet.
            if (_side < 0 && Before() < 0.98f * _near)
            {
                _side = 1;
            }
            var to = _side == 0 ? _zoom : _side < 0 ? Before() : Beyond();
            var left = Mathf.Log(to / Distance);
            // Once at the ship, only the player's hands take it away again. The next ship to come by would bring it back.
            var waits = left > 1e-5f && _side <= 0 && !dragged && _returning <= 0;
            var slide = dragged || _returning > 0 || _side < 0 ? PerSecond * seconds : calmly;
            var most = zoomed + (waits ? 0 : slide);
            Distance = Mathf.Abs(left) > most ? Distance * Mathf.Exp(Mathf.Clamp(left, -most, most)) : to;
        }

        // How much the distance may change in this step without a finger. The camera has to be far enough from the planet once
        // that hides the ship. If the planet comes on as fast as since the last step, that is an even share of what is left.
        private float Calmly(float seconds, float angle, float radius)
        {
            var (calm, closer) = (Calm * seconds, angle - Angle);
            var hides = Mathf.Asin(radius / _planet.magnitude) * Mathf.Rad2Deg;
            // Once it hides the ship there is no hurry any more.
            if (_clear == 0 || closer <= 0 || angle <= hides)
            {
                return calm;
            }
            var left = Mathf.Log(Whole(Mathf.Min(Angle, hides)) / Distance);
            return Mathf.Clamp(left * closer / (Mathf.Max(0, Angle - hides) + closer), calm, Hurry * seconds);
        }

        // The zoom, or as much of it as there is room for before the planet.
        private float Before()
        {
            if (Angle >= _openTilt)
            {
                return _zoom;
            }
            var zoom = Mathf.Log(Touch / _zoom);
            var room = Room(Angle * Mathf.Deg2Rad, _slope);
            return Touch * Mathf.Exp(-Larger(zoom, room, room - Mathf.Min(0, zoom)));
        }

        // The zoom, or far enough beyond the planet to see it whole. It is there once the planet touches the way to the ship.
        private float Beyond()
        {
            var whole = Whole(Mathf.Min(Angle, Edge));
            var share = Mathf.SmoothStep(0, 1, (_openTilt - Angle) / Mathf.Max(1, _openTilt - Edge));
            return _zoom * Mathf.Exp(share * Mathf.Max(0, Mathf.Log(whole / _zoom)));
        }

        // The distance beyond the planet from which it shows whole, at this angle.
        private float Whole(float degrees)
        {
            var angle = degrees * Mathf.Deg2Rad;
            var (along, aside) = (_planet.magnitude * Mathf.Cos(angle), _planet.magnitude * Mathf.Sin(angle));
            return (along + Mathf.Sqrt(_whole * _whole - aside * aside)) / Way.magnitude;
        }

        // A line from the ship that goes through the planet enters and leaves it equally far, on the scale of a zoom, from the
        // length of the line that only touches it. This is how far, for an angle from the direction of the planet's centre.
        private float Through(float angle)
        {
            var middle = _planet.magnitude * Mathf.Cos(angle) / (Touch * Way.magnitude);
            return Mathf.Log(middle + Mathf.Sqrt(Mathf.Max(0, middle * middle - 1)));
        }

        // The edge of a ball is as steep as a wall, so near it the room before it goes on evenly and begins earlier.
        private float Room(float angle, float slope)
        {
            var even = Mathf.Asin(_clear / _planet.magnitude * slope / Mathf.Sqrt(1 + slope * slope));
            return Through(Mathf.Min(angle, even)) - slope * Mathf.Max(0, angle - even);
        }

        // The slope that begins no earlier than in the usual view, which is at least its tilt away from the planet.
        private float Gentlest()
        {
            var over = Mathf.Max(0, Mathf.Log(_zoom / Touch));
            var usual = _openTilt * Mathf.Deg2Rad;
            var (low, high) = (Slope, Slope);
            while (high < 1000 && Room(usual, high) > -over)
            {
                (low, high) = (high, 2 * high);
            }
            for (var i = 0; i < 12 && high > low; i++)
            {
                var slope = (low + high) / 2;
                (low, high) = Room(usual, slope) > -over ? (slope, high) : (low, slope);
            }
            return high;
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
