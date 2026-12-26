#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
using System;

namespace SpaceJunkyard.Presentation
{
    internal sealed partial class FlightLook
    {
        // The view as it is before fingers land.
        internal Action Remember()
        {
            var (yaw, tilt, shown, goal, aside) = (_yaw, _tilt, Tilt, _goal, _aside);
            return () =>
            {
                (_yaw, _tilt, Tilt, _goal, _aside) = (yaw, tilt, shown, goal, aside);
                _turning = _centring = 0;
                _held = _prompt = false;
            };
        }
    }
}
#endif
