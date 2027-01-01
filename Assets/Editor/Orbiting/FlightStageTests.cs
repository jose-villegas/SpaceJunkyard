using System.Collections.Generic;
using NUnit.Framework;
using SpaceJunkyard.World.Dynamics.Orbiting;
using Unity.Mathematics;
using static SpaceJunkyard.World.Dynamics.Orbiting.FlightStage;

namespace SpaceJunkyard.Tests.Orbiting
{
    public class FlightStageTests
    {
        private const double Mass = 59721.68;
        private const double Fold = 8;
        private const double Fine = 1.0 / 60;

        // Up, down, and to a place ahead on the same ring on either way round, which turns once before a burn.
        private static readonly (double From, double To, double Ahead)[] Trips = { (26, 44, 0.6), (44, 26, 0.6), (44, 44, 0.6), (44, 44, 4.5) };

        [Test]
        public void ATripPassesItsStagesInOrderAtEveryStep([ValueSource(nameof(Trips))] (double, double, double) trip,
            [Values(0.031, 2, 4, 40)] double step)
        {
            var (flight, orbit, energy) = Leave(trip, Fold);
            var before = Wait;
            while (flight.Remaining > step)
            {
                var (wings, trim) = (energy.OpenSeconds, flight.Trim);
                Step(ref flight, ref orbit, ref energy, step);
                var now = ShipFlight.Of(flight, energy);
                Assert.GreaterOrEqual(now.Stage, before, "Never back");
                Assert.AreEqual(!flight.Burning ? Orbit : flight.Circularizing ? Arrival : Departure, now.Burn);
                Assert.AreEqual(flight.Coasting, now.BeforeDeparture);
                Assert.IsFalse(now.Stage is Wait or Coast && energy.OpenSeconds < wings, "Folding is preparing");
                // Only a stage that was the same before the step: a burn within it turns the ship too.
                Assert.IsFalse(now.Stage is Wait or Coast && before == now.Stage && flight.Trim != trim, "So is turning");
                before = now.Stage;
            }
            Step(ref flight, ref orbit, ref energy, step);
            Assert.AreEqual((Orbit, 0.0, 0.0), Told(ShipFlight.Of(flight, energy)));
        }

        // The longer of the two begins it: 8 seconds of folding, or 12 for half a turn.
        [TestCase(26, 44, 0.6, 8, 8)]
        [TestCase(44, 26, 0.6, 12, 8)]
        [TestCase(44, 44, 0.6, 12, 12)]
        [TestCase(44, 44, 4.5, 8, 12)]
        public void ItPreparesFromTheFirstFoldOrTurnUntilIgnition(double from, double to, double ahead, double leaving, double arriving)
        {
            var (flight, orbit, energy) = Leave((from, to, ahead), Fold);
            var windows = flight.BurnWindows();
            var planned = flight.Store();
            var begins = ShipFlight.Of(flight, energy).UntilPreparing;
            var saw = new Dictionary<FlightStage, (double First, double Last)>();
            for (var time = 0.0; flight.Remaining > 0; time += Fine)
            {
                var now = ShipFlight.Of(flight, energy);
                saw[now.Stage] = (saw.TryGetValue(now.Stage, out var known) ? known.First : time, time);
                Assert.AreEqual((now.Stage <= Departure ? windows.x : windows.z) + (now.Stage is Departure or Arrival ? windows.y - windows.x : 0) - time,
                    now.Seconds, 1e-6);
                Assert.AreEqual(now.Stage <= Departure ? math.sign(to == from ? ahead - math.PI_DBL : to - from) : math.sign(to == from ? math.PI_DBL - ahead : to - from),
                    math.sign(now.Push), $"{now.Stage}");
                var impulse = (double)(now.Stage <= Departure ? planned.FirstImpulse : planned.SecondImpulse);
                Assert.AreEqual(impulse, now.Push, $"{now.Stage}");
                Assert.AreEqual((now.Stage <= Departure ? windows.x + windows.y : windows.z + windows.w) / 2 - time, now.UntilMiddle, 1e-6);
                Assert.AreEqual(now.Stage is Wait or Coast, now.UntilPreparing > 0);
                Step(ref flight, ref orbit, ref energy, Fine);
            }
            Assert.AreEqual(math.max(0, windows.x - leaving), saw[PrepareDeparture].First, 2 * Fine);
            Assert.AreEqual(windows.x, saw[Departure].First, 2 * Fine);
            Assert.AreEqual(math.max(0, windows.x - leaving), begins, 2 * Fine, "Known from the start");
            Assert.AreEqual(windows.z - arriving, saw[PrepareArrival].First, 2 * Fine);
            Assert.AreEqual(windows.z, saw[Arrival].First, 2 * Fine);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CompassRoundsToIgnitionWithoutStartingEffectsEarly(bool arriving)
        {
            const double JustBefore = 0.0000005;
            var (flight, orbit, energy) = Leave(Trips[0], Fold);
            var windows = flight.BurnWindows();
            Step(ref flight, ref orbit, ref energy, (arriving ? windows.z : windows.x) - JustBefore);
            var now = ShipFlight.Of(flight, energy);
            Assert.AreEqual((arriving ? Arrival : Departure, Orbit, 0.0), (now.Stage, now.Burn, now.Countdown));
            Assert.AreEqual(flight.Coasting, now.BeforeDeparture);
            Step(ref flight, ref orbit, ref energy, 2 * JustBefore);
            Assert.AreEqual(arriving ? Arrival : Departure, ShipFlight.Of(flight, energy).Burn);
        }

        [Test]
        public void AStepThatEndsRightAtIgnitionDoesNotFallBack([ValueSource(nameof(Trips))] (double, double, double) trip, [Values] bool arriving)
        {
            var (flight, orbit, energy) = Leave(trip, Fold);
            var windows = flight.BurnWindows();
            var ignition = arriving ? windows.z : windows.x;
            Step(ref flight, ref orbit, ref energy, ignition - 1);
            Assert.AreEqual(arriving ? PrepareArrival : PrepareDeparture, ShipFlight.Of(flight, energy).Stage);
            for (var i = 0; i < 10; i++)
            {
                Step(ref flight, ref orbit, ref energy, 0.1);
            }
            Assert.AreEqual(arriving ? Arrival : Departure, ShipFlight.Of(flight, energy).Stage);
        }

        [Test]
        public void WithNothingToFoldOrTurnItBurnsWithoutPreparing()
        {
            var (flight, _, energy) = Leave((44, 44, 4.5), 0);
            Assert.AreEqual(Departure, ShipFlight.Of(flight, energy).Stage, "It leaves at once");
            (flight, _, energy) = Leave((26, 44, 0.6), 0);
            Assert.AreEqual(Wait, ShipFlight.Of(flight, energy).Stage);
        }

        [Test]
        public void AMissedDepartureIsNoTripAndAPauseOrASaveChangesNothing()
        {
            var (flight, orbit, energy) = Leave((44, 26, 0.6), Fold);
            Step(ref flight, ref orbit, ref energy, flight.UntilBurn - 3);
            var told = Told(ShipFlight.Of(flight, energy));
            Assert.AreEqual(PrepareDeparture, told.Stage);
            Step(ref flight, ref orbit, ref energy, 0);
            Assert.AreEqual(told, Told(ShipFlight.Of(flight, energy)));
            Assert.AreEqual(told, Told(ShipFlight.Of(new OrbitTransfer(flight.Store()), energy)));
            Assert.AreEqual((Orbit, 0.0, 0.0), Told(ShipFlight.Of(flight.MissIgnition(3), energy)));
        }

        private static (FlightStage Stage, double Seconds, double Push) Told(ShipFlight flight)
        {
            return (flight.Stage, flight.Seconds, flight.Push);
        }

        private static (OrbitTransfer Flight, Orbiter Orbit, ShipEnergy Energy) Leave((double From, double To, double Ahead) trip, double fold)
        {
            var orbit = new Orbiter(trip.From);
            var energy = new ShipEnergy(1e6, 2, 1, fold);
            return (OrbitTransfer.PlanWithTurn(orbit, new Orbiter(trip.To, trip.Ahead), Mass, 8, energy.OpenSeconds, 0), orbit, energy);
        }

        // In the order of the systems: the battery reads the trip as it was before the step.
        private static void Step(ref OrbitTransfer flight, ref Orbiter orbit, ref ShipEnergy energy, double seconds)
        {
            energy.Advance(0, seconds, flight.BurnWindows());
            flight.Advance(ref orbit, Mass, seconds);
        }
    }
}
