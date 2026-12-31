using Unity.Mathematics;

namespace SpaceJunkyard.World.Dynamics.Orbiting
{
    // The built-in turn stands in for thrusters. Angles are measured from the direction of travel.
    internal static class ShipTurn
    {
        private const double HalfTurnSeconds = 12;

        internal static double ForImpulse(double impulse)
        {
            return impulse < 0 ? math.PI_DBL : 0;
        }

        internal static double Seconds(double from, double to)
        {
            return math.abs(to - from) * HalfTurnSeconds / math.PI_DBL;
        }

        internal static double Move(double from, double to, double seconds)
        {
            var turn = math.min(math.abs(to - from), math.max(0, seconds) * math.PI_DBL / HalfTurnSeconds);
            return from + math.sign(to - from) * turn;
        }
    }
}
