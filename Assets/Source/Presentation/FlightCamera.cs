using System;
using SpaceJunkyard.Tools.Camera;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // Puts the flight camera where the player's hands want it, around the ship its rig follows. In real time, so that it
    // moves the same when paused and at 120x, and the simulation never hears of it.
    internal sealed class FlightCamera : IDisposable
    {
        private readonly Camera _camera;
        private readonly CameraTracker _rig;
        private readonly SalvageHudSystem _bridge;
        private readonly FlightHands _hands;
        // The zoom limits are for this tilt, whatever the view, so that turning never zooms.
        private readonly float _tilt;
        private Entity _followed;
        private Vector3 _place;
        private Quaternion _turn;

        // Beside its own document, the others of the flight, whose buttons a pinch must not press either.
        internal FlightCamera(VisualElement root, Camera camera, SalvageHudSystem bridge, params VisualElement[] others)
        {
            _camera = camera;
            _rig = camera.GetComponentInParent<CameraTracker>();
            _bridge = bridge;
            var angles = camera.transform.localEulerAngles;
            _tilt = angles.x;
            Look = new FlightLook(angles.x, angles.y, camera.transform.localPosition.magnitude);
            _hands = new FlightHands(root, camera, Look, others);
            _bridge.Updated += Update;
        }

        internal FlightLook Look { get; }

        public void Dispose()
        {
            _hands.Dispose();
            _bridge.Updated -= Update;
            // A flight shown again later starts from the usual view, and so does the orbit guide.
            Look.Reset();
            if (_camera != null)
            {
                Show();
            }
        }

        internal void LetGo()
        {
            _hands.LetGo();
        }

        internal void Cover(bool covered)
        {
            _hands.Covered = covered;
        }

        private void Update()
        {
            var seconds = Time.unscaledDeltaTime;
            _hands.Update(seconds);
            var ship = _bridge.Selected;
            if (ship != Entity.Null)
            {
                Frame(ship);
            }
            // The rig is where the ship was a frame ago, or still on its way to another one.
            var gliding = ship != Entity.Null && _rig.Gliding;
            var sight = ship != Entity.Null && !gliding;
            var planet = sight ? _bridge.PlanetFromShip : _bridge.Planet - _rig.transform.position;
            Look.Step(seconds, planet, _bridge.PlanetRadius, sight, gliding ? _bridge.PlanetFromShip : null);
            Show();
        }

        private void Frame(Entity ship)
        {
            if (ship != _followed)
            {
                if (_followed != Entity.Null)
                {
                    Look.Centre();
                }
                _followed = ship;
            }
            var near = FlightView.Near(_bridge.ShipRadius, _camera.fieldOfView, _camera.aspect);
            var far = FlightView.Far(_bridge.Reach, _camera.fieldOfView, _camera.aspect, _tilt);
            Look.Limit(near, FlightView.Farthest(near, Look.Usual, far), _bridge.ShipRadius > 0);
        }

        private void Show()
        {
            var (place, turn) = (Look.Place, Look.Rotation);
            // Not with ==, which takes a slow turn for none.
            if (!place.Equals(_place) || !turn.Equals(_turn))
            {
                (_place, _turn) = (place, turn);
                _camera.transform.SetLocalPositionAndRotation(place, turn);
            }
            _bridge.ViewScale = Look.Scale;
        }
    }
}
