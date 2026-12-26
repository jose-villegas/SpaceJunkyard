#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
using System;

namespace SpaceJunkyard.Presentation
{
    internal sealed partial class FlightLook
    {
        // The view as it is before fingers land.
        internal Action Remember()
        {
            var (yaw, tilt, goal, zoom, distance, side, aside) = (_yaw, Tilt, _goal, _zoom, Distance, _side, _aside);
            return () =>
            {
                (_yaw, Tilt, _goal, _zoom, Distance, _side, _aside) = (yaw, tilt, goal, zoom, distance, side, aside);
                _turning = _centring = 0;
                _drag = default;
            };
        }
    }
}
#endif
