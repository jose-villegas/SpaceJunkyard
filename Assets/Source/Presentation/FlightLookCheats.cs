#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
using System;

namespace SpaceJunkyard.Presentation
{
    internal sealed partial class FlightLook
    {
        // The view as it is before fingers land.
        internal Action Remember()
        {
            var (yaw, tilt, goal, zoom, side, aside) = (_yaw, Tilt, _goal, _zoom, _side, _aside);
            return () =>
            {
                (_yaw, Tilt, _goal, _zoom, _side, _aside) = (yaw, tilt, goal, zoom, side, aside);
                _turning = _centring = 0;
            };
        }
    }
}
#endif
