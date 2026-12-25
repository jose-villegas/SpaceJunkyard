#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
using System;

namespace SpaceJunkyard.Presentation
{
    internal sealed partial class FlightZoom
    {
        internal Action Remember()
        {
            var goal = _goal;
            return () => _goal = goal;
        }
    }
}
#endif
