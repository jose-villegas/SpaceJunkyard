#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
using System;

namespace SpaceJunkyard.Presentation.Flight
{
    internal sealed partial class FlightLook
    {
        // The view as it is before fingers land.
        internal Action Remember()
        {
            var (yaw, tilt, goal, zoom, distance, side, aside, hand) = (_yaw, Tilt, _goal, _zoom, Distance, _side, _aside, ByHand);
            return () =>
            {
                (_yaw, Tilt, _goal, _zoom, Distance, _side, _aside, ByHand) = (yaw, tilt, goal, zoom, distance, side, aside, hand);
                _turning = _centring = 0;
                _drag = default;
            };
        }
    }

    internal sealed partial class FlightCamera
    {
        // Together with what the view is fixed to.
        internal Action Remember()
        {
            var (back, rides) = (Look.Remember(), _rig.Rides);
            return () =>
            {
                _rig.Ride(rides);
                back();
            };
        }
    }
}
#endif
