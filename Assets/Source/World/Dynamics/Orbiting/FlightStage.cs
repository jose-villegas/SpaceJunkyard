using Unity.Mathematics;

namespace SpaceJunkyard.World.Dynamics.Orbiting
{
    // How a ship flies, whatever its order is. In the order of a trip, so a later stage is a larger number. A long step can skip
    // any of them, and a ship with nothing to fold or turn is never preparing.
    internal enum FlightStage : byte
    {
        Orbit,
        Wait,
        PrepareDeparture,
        Departure,
        Coast,
        PrepareArrival,
        Arrival
    }

    // Where a ship is in its trip. The one answer for everybody who shows it: worked out from what the ship has, never stored.
    internal readonly struct ShipFlight
    {
        // Folding and turning end at ignition, and so do the seconds until then. They only differ by rounding.
        private const double Rounding = 1e-6;

        internal readonly FlightStage Stage;
        // Until the next ignition, or until cutoff while the engines burn. Zero without a trip.
        internal readonly double Seconds;
        // The change of speed by the burn that is next or under way, all of it. Negative against the direction of travel.
        internal readonly double Push;
        // Until the middle of the same burn. Below zero once that is behind the ship.
        internal readonly double UntilMiddle;
        // Until the ship begins to fold or turn for it. Zero from then on.
        internal readonly double UntilPreparing;
        // Effects start at ignition, even when the compass has already reached it within rounding.
        internal readonly FlightStage Burn;
        internal bool Burning => Burn != FlightStage.Orbit;
        internal double Countdown => Stage is FlightStage.Departure or FlightStage.Arrival ? 0 : Seconds;
        internal bool BeforeDeparture => Stage is FlightStage.Wait or FlightStage.PrepareDeparture ||
            Stage == FlightStage.Departure && !Burning;

        private ShipFlight(FlightStage stage, double seconds, double push, double untilMiddle, double untilPreparing, bool burning = false)
        {
            Stage = stage;
            Seconds = seconds;
            Push = push;
            UntilMiddle = untilMiddle;
            UntilPreparing = untilPreparing;
            Burn = burning ? stage : FlightStage.Orbit;
        }

        // Both as they are after the same step.
        internal static ShipFlight Of(in OrbitTransfer flight, in ShipEnergy energy)
        {
            if (flight.Remaining <= 0)
            {
                return default;
            }
            var windows = flight.BurnWindows();
            var departing = windows.y > 0;
            var (ignition, cutoff) = departing ? (windows.x, windows.y) : (windows.z, windows.w);
            var push = flight.Push;
            var middle = (ignition + cutoff) / 2;
            // A step can end right at ignition.
            if (ignition <= Rounding)
            {
                return new ShipFlight(departing ? FlightStage.Departure : FlightStage.Arrival, cutoff, push, middle, 0, ignition <= 0);
            }
            // The wings need as long to fold as they took to open.
            var needed = math.max(ShipTurn.Seconds(flight.Trim, ShipTurn.ForImpulse(push)), energy.OpenSeconds);
            var preparing = ignition <= needed + Rounding;
            var stage = departing
                ? preparing ? FlightStage.PrepareDeparture : FlightStage.Wait
                : preparing ? FlightStage.PrepareArrival : FlightStage.Coast;
            return new ShipFlight(stage, ignition, push, middle, preparing ? 0 : ignition - needed);
        }
    }
}
