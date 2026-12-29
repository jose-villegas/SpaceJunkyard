using System;
using SpaceJunkyard.Tools.Camera;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // Puts the flight camera where the player's hands want it, around the ship its rig follows. In real time, so that it
    // moves the same when paused and at 120x, and the simulation never hears of it. The look is all in the
    // frame of the rig, which is fixed in space, and turns with the ship once hands turned or moved the view.
    internal sealed partial class FlightCamera : IDisposable
    {
        private readonly Camera _camera;
        private readonly CameraTracker _rig;
        private readonly SalvageHudSystem _bridge;
        private readonly FlightHands _hands;
        private readonly SpaceMarks _marks;
        private readonly LabelTaps _labels;
        // The zoom limits are for this tilt, whatever the view, so that turning never zooms.
        private readonly float _tilt;
        private Entity _followed;
        // The chosen ship, and whether hands held the view since then, before it could be followed.
        private Entity _chosen;
        private bool _held;
        private Vector3 _place;
        private Quaternion _turn;

        // Beside its own document, the others of the flight, whose buttons a pinch must not press either.
        internal FlightCamera(VisualElement root, Camera camera, SalvageHudSystem bridge, OrbitMap map,
            params VisualElement[] others)
        {
            _camera = camera;
            _rig = camera.GetComponentInParent<CameraTracker>();
            _bridge = bridge;
            var angles = camera.transform.localEulerAngles;
            _tilt = angles.x;
            Look = new FlightLook(angles.x, angles.y, camera.transform.localPosition.magnitude);
            _marks = new SpaceMarks(root, others, camera, bridge, map.Meeting);
            _labels = new LabelTaps(root, map, _marks, bridge);
            _hands = new FlightHands(root, camera, Look, others, _labels);
            _bridge.Updated += Update;
        }

        internal FlightLook Look { get; }

        public void Dispose()
        {
            _hands.Dispose();
            _labels.Dispose();
            _marks.Dispose();
            _bridge.Updated -= Update;
            // A flight shown again later starts from the usual view, and so does the orbit guide.
            Look.Reset();
            if (_camera != null)
            {
                _rig.Ride(false);
                Show();
            }
        }

        // As two taps in open space do.
        internal void Restore()
        {
            _hands.Drop();
            Look.Restore();
        }

        internal void LetGo()
        {
            _hands.LetGo();
        }

        internal void Cover(bool covered)
        {
            _hands.Covered = covered;
        }

        internal Rect? ShipBounds(VisualElement area)
        {
            var screen = area.panel.visualTree.layout.size;
            var radius = _bridge.ShipRadius;
            if (_rig.Gliding || !(radius > 0))
            {
                return null;
            }
            var view = _camera.transform;
            var centre = _rig.transform.position;
            var low = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var high = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            for (var corner = 0; corner < 8; corner++)
            {
                var world = centre + radius * (((corner & 1) == 0 ? -view.right : view.right) +
                    ((corner & 2) == 0 ? -view.up : view.up) + ((corner & 4) == 0 ? -view.forward : view.forward));
                var point = _camera.WorldToViewportPoint(world);
                if (point.z <= 0)
                {
                    return null;
                }
                var at = new Vector2(point.x, 1 - point.y) * screen;
                low = Vector2.Min(low, at);
                high = Vector2.Max(high, at);
            }
            return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
        }

        private void Update()
        {
            var seconds = Time.unscaledDeltaTime;
            _hands.Update(seconds);
            var ship = _bridge.Selected;
            if (ship != _chosen)
            {
                (_chosen, _held) = (ship, false);
            }
            if (ship != Entity.Null)
            {
                Frame(ship);
            }
            // Otherwise the rig is on its way to another ship, or rides along with the planet.
            var there = ship != Entity.Null && ship == _followed && !_rig.Gliding;
            var planet = there ? _bridge.PlanetFromShip : -_rig.FromHome;
            if (_rig.Rides != Look.ByHand)
            {
                Look.Reframe(_rig.Ride(Look.ByHand));
            }
            var turn = _rig.transform.rotation;
            Look.Step(seconds, Quaternion.Inverse(turn) * planet, _bridge.PlanetRadius);
            Show();
            _marks.Project(planet - turn * _place);
            _labels.Update();
        }

        private void Frame(Entity ship)
        {
            var near = FlightView.Near(_bridge.ShipRadius, _camera.fieldOfView, _camera.aspect);
            var far = FlightView.Far(_bridge.Reach, _camera.fieldOfView, _camera.aspect, _tilt);
            Look.Limit(near, FlightView.Farthest(near, Look.Usual, far), _bridge.ShipRadius > 0);
            _held |= ship != _followed && _hands.Busy;
            // Whether the next ship has room before the planet is known once it is measured, at most a frame later.
            if (ship != _followed && _bridge.ShipRadius > 0)
            {
                if (_followed != Entity.Null)
                {
                    _hands.Drop();
                    Look.Arrive(_rig.ToShip * _bridge.PlanetFromShip, _bridge.PlanetRadius, _held);
                }
                _followed = ship;
            }
        }

        private void Show()
        {
            var (place, turn, scale) = (Look.Place, Look.Rotation, Look.Scale);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            (place, turn, scale) = Crowd.CrowdFlight.Active
                ? Crowd.CrowdFlight.Frame(Look, _camera, _bridge, -_rig.FromHome) : (place, turn, scale);
#endif
            // Not with ==, which takes a slow turn for none.
            if (!place.Equals(_place) || !turn.Equals(_turn))
            {
                (_place, _turn) = (place, turn);
                _camera.transform.SetLocalPositionAndRotation(place, turn);
            }
            _bridge.ViewScale = scale;
        }
    }
}
