using NUnit.Framework;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.World.Dynamics.Orbiting;
using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.Tests.Flight
{
    public class TripPredictionTests
    {
        private const double Mass = 59721.68;
        private const float Tolerance = 0.0001f;
        private static readonly Entity Body = new() { Index = 10, Version = 1 };

        [TestCase(26, 44, 1.48, 8)]
        [TestCase(44, 26, -2.06, 8)]
        [TestCase(44, 44, 1.6, 8)]
        [TestCase(44, 44, 3.2, 8)]
        [TestCase(26, 44, 1.48, 0)]
        public void CachedPointsFollowAdvanceAcrossWrapAndBothBurns(double from, double to, double gap, double burn)
        {
            var trip = Plan(from, to, gap, burn);
            var view = new TripPrediction();
            var before = trip.Flight.Remaining;
            var angle = trip.Orbit.CurrentAngle;
            view.Update(trip);
            Assert.AreEqual(before, trip.Flight.Remaining);
            Assert.AreEqual(angle, trip.Orbit.CurrentAngle);
            Assert.AreEqual(TripPhase.OnTheWay, view.Phase);
            Assert.AreEqual(from == to, view.OneOrbit);
            Assert.AreEqual(trip.Flight.UntilBurn, view.UntilBurn);
            CheckAt(trip, view, view.UntilMeeting * 0.23);
            CheckPath(view.ShipPath, trip, true);
            CheckPath(view.TargetPath, trip, false);
            Assert.AreEqual(view.ShipPath[0].Local, view.TargetPath[0].Local);
            CheckPoint(view.Meeting, trip.Flight.Arrival);
            var windows = trip.Flight.BurnWindows();
            Assert.AreEqual(math.ceil(windows.z), view.MeetingSeconds, "To the second ignition");
            var middle = trip;
            Step(ref middle, (windows.x + windows.y) / 2);
            Assert.IsTrue(view.BeforeDeparture);
            Assert.Less(math.distance(view.Departure, middle.Orbit.CalculateCurrentEllipticalPosition(default)), 0.03f, "Where the ship is in the middle of its burn");
            if (burn > 0)
            {
                CheckSample(view.ShipPath, trip, windows.x + (windows.y - windows.x) * 0.4);
                CheckSample(view.ShipPath, trip, windows.z + (trip.Flight.UntilArrival - windows.z) / 3);
            }
        }

        [Test]
        public void MeetingRetiresThePathsButDoesNotJoinBeforeCutoff()
        {
            var trip = Plan();
            var view = new TripPrediction();
            view.Update(trip);
            var meeting = view.Meeting;
            var cached = view.ShipPath[80];
            Step(ref trip, trip.Flight.UntilBurn + 0.1);
            view.Update(trip);
            Assert.AreEqual((TripPhase.OnTheWay, FlightStage.Departure), (view.Phase, view.Burn));
            Assert.IsFalse(view.Changed);
            Assert.AreEqual(0, view.UntilBurn);
            Assert.AreEqual(7.9, view.ToCutoff, 1e-8);
            Assert.IsTrue(view.BeforeDeparture, "The engines are on, but the ship is not in the ring yet");
            Step(ref trip, 4);
            view.Update(trip);
            Assert.AreEqual((FlightStage.Departure, false), (view.Burn, view.BeforeDeparture));
            Step(ref trip, 4);
            view.Update(trip);
            Assert.AreEqual((FlightStage.Orbit, 0.0), (view.Burn, view.ToCutoff), "Coasting");
            Assert.AreEqual(cached.Local, view.ShipPath[80].Local);
            CheckAt(trip, view, view.UntilMeeting * 0.23);
            Step(ref trip, trip.Flight.UntilBurn + 1);
            view.Update(trip);
            Assert.AreEqual(FlightStage.Arrival, view.Burn);
            Assert.AreEqual(meeting.Local, view.Meeting.Local);
            Assert.AreEqual(3, view.UntilMeeting, 1e-8);
            Assert.AreEqual(7, view.ToCutoff, 1e-8);
            Assert.AreEqual(0, view.MeetingSeconds);
            Step(ref trip, trip.Flight.UntilArrival);
            view.Update(trip);
            Assert.AreEqual(FlightStage.Arrival, view.Burn);
            Assert.AreEqual(0, view.UntilMeeting);
            Assert.AreEqual(4, view.ToCutoff, 1e-8);
            Assert.AreEqual(0, view.ShipPath.Count);
            Assert.AreEqual(0, view.TargetPath.Count);
            Assert.AreEqual(Entity.Null, view.Meeting.Body);
            CheckPoint(view.Target, trip.Destination);
            Step(ref trip, trip.Flight.Remaining);
            view.Update(trip);
            Assert.AreEqual(TripPhase.Arrived, view.Phase);
            Assert.IsFalse(view.Changed);
            Assert.AreEqual(0, view.ToCutoff);
            CheckPoint(view.Ship, trip.Destination);
            trip.Anchor = Entity.Null;
            view.Update(trip);
            Assert.AreEqual(TripPhase.None, view.Phase);
            Assert.AreEqual(Entity.Null, view.Target.Body);
        }

        [TestCase(26, 44)]
        [TestCase(44, 26)]
        [TestCase(44, 44)]
        public void At120xEachLiveEndFollowsItsOrbitUntilTheSameFrame(double from, double to)
        {
            var trip = Plan(from, to);
            var view = new TripPrediction();
            view.Update(trip);
            var meeting = view.Meeting;
            while (trip.Flight.Remaining > 0)
            {
                Step(ref trip, 120.0 / 30);
                view.Update(trip);
                Assert.IsFalse(view.Changed);
                if (trip.Flight.UntilArrival > 0)
                {
                    Assert.AreEqual(meeting.Local, view.Meeting.Local);
                    CheckPoint(view.ShipPath[view.ShipPath.LiveIndex], trip.Orbit);
                    CheckPoint(view.TargetPath[view.TargetPath.LiveIndex], trip.Destination);
                }
                else
                {
                    Assert.AreEqual(0, view.ShipPath.Count);
                    Assert.AreEqual(0, view.TargetPath.Count);
                }
            }
            Assert.AreEqual(TripPhase.Arrived, view.Phase);
        }

        [Test]
        public void ExtraLapsStayWholeUntilTheFinalPassWithoutAChordAcrossTheCircle()
        {
            var trip = Plan(44, 44.1, 2.4);
            var view = new TripPrediction();
            var period = trip.Orbit.Period(Mass);
            Assert.Greater(trip.Flight.UntilBurn, period * 10);
            view.Update(trip);
            CheckLoop(view.ShipPath, trip.Orbit);
            CheckLoop(view.TargetPath, trip.Destination);
            Step(ref trip, trip.Flight.UntilBurn - period * 1.01);
            view.Update(trip);
            CheckLoop(view.ShipPath, trip.Orbit);
            CheckLoop(view.TargetPath, trip.Destination);
            Step(ref trip, period * 0.1);
            view.Update(trip);
            Assert.AreEqual(view.ShipPath.Count - 1, view.ShipPath.LiveIndex);
            CheckLoop(view.TargetPath, trip.Destination);
            Step(ref trip, trip.Flight.UntilBurn);
            view.Update(trip);
            Assert.AreEqual(view.TargetPath.Count - 1, view.TargetPath.LiveIndex);
            CheckPath(view.ShipPath, trip, true);
        }

        [TestCase(1.6)]
        [TestCase(4.0)]
        public void EqualRadiiKeepTheDetourEvenWhenTheEndsNearlyOverlap(double gap)
        {
            var trip = Plan(44, 44, gap);
            var view = new TripPrediction();
            view.Update(trip);
            Assert.Greater(view.UntilBurn, 0);
            var farthest = 0f;
            for (var i = 0; i < view.ShipPath.Count; i++)
            {
                farthest = math.max(farthest, math.distance(view.ShipPath[i].Local, view.Ship.Local));
            }
            Assert.Greater(farthest, 60);
        }

        [TestCase(0)]
        [TestCase(8)]
        public void OneStepMaySkipBothBurnsAndStillMatchTheMovingBerth(double burn)
        {
            var trip = Plan(burn: burn);
            var view = new TripPrediction();
            view.Update(trip);
            Step(ref trip, trip.Flight.Remaining + 103.5);
            view.Update(trip);
            Assert.AreEqual(TripPhase.Arrived, view.Phase);
            Assert.AreEqual(0, view.ShipPath.Count);
            Assert.AreEqual(Entity.Null, view.ShipMark.Body);
            CheckPoint(view.Target, trip.Orbit);
            trip.Destination = trip.Destination.Offset(0.1);
            view.Update(trip);
            Assert.AreEqual(TripPhase.Lost, view.Phase);
        }

        [Test]
        public void LostOrMovedDestinationClearsEveryMarkDuringACommittedBurn()
        {
            var trip = Plan();
            Step(ref trip, trip.Flight.UntilBurn + 2);
            var view = new TripPrediction();
            view.Update(trip);
            Assert.AreEqual(FlightStage.Departure, view.Burn);
            var lost = trip;
            lost.Destination = default;
            CheckLost(view, lost);
            lost = trip;
            lost.Anchor = Entity.Null;
            CheckLost(view, lost);
            lost = trip;
            lost.TargetBody.Version++;
            CheckLost(view, lost);
            lost = trip;
            lost.Destination = lost.Destination.Offset(0.05);
            CheckLost(view, lost);
            view.Update(trip);
            Assert.IsTrue(view.Changed);
            CheckPoint(view.Target, trip.Destination);
        }

        [Test]
        public void ANewParkingOrbitResetsTheRadiusColumnsOnlyOnce()
        {
            var trip = Plan();
            trip.Anchor = Entity.Null;
            trip.Destination = default;
            trip.Flight = default;
            var view = new TripPrediction();
            view.Update(trip);
            Assert.AreEqual(TripPhase.None, view.Phase);
            trip.Orbit.UpdateAngle(default, trip.Mass, 1);
            view.Update(trip);
            Assert.IsFalse(view.Changed);
            trip.Orbit = new Orbiter(101);
            view.Update(trip);
            Assert.IsTrue(view.Changed);
            view.Update(trip);
            Assert.IsFalse(view.Changed);
        }

        [Test]
        public void PausedSelectionBodyAndBerthChangesReplaceTheTripImmediately()
        {
            var trip = Plan();
            var view = new TripPrediction();
            view.Update(trip);
            var meeting = view.Meeting;
            view.Update(trip);
            Assert.IsFalse(view.Changed);
            trip.Ship.Version++;
            view.Update(trip);
            Assert.IsTrue(view.Changed);
            trip.Body.Index++;
            trip.TargetBody = trip.Body;
            view.Update(trip);
            Assert.IsTrue(view.Changed);
            Assert.AreEqual(trip.Body, view.Meeting.Body);
            Assert.AreEqual(trip.Body, view.TargetPath[2].Body);
            trip.Anchor.Version++;
            view.Update(trip);
            Assert.IsTrue(view.Changed);
            trip.Destination = trip.Destination.Offset(-0.2);
            trip.Flight = OrbitTransfer.Plan(trip.Orbit, trip.Destination, trip.Mass);
            view.Update(trip);
            Assert.IsTrue(view.Changed);
            Assert.Greater(math.distance(meeting.Local, view.Meeting.Local), 1);
            Assert.AreEqual(TripPhase.OnTheWay, view.Phase);
            Assert.Greater(view.UntilBurn, 0);
        }

        [Test]
        public void ANewBerthAtTheSameStationDuringServiceIsANewSubject()
        {
            var trip = Plan();
            Step(ref trip, trip.Flight.Remaining);
            var view = new TripPrediction();
            view.Update(trip);
            Step(ref trip, 5);
            view.Update(trip);
            Assert.IsFalse(view.Changed);
            trip.Destination = trip.Destination.Offset(0.01);
            trip.Orbit = trip.Destination;
            view.Update(trip);
            Assert.AreEqual(TripPhase.Arrived, view.Phase);
            Assert.IsTrue(view.Changed);
        }

        [Test]
        public void NoPlanWhenAlreadyInFormationAndNoOrdersOnAnEmptyView()
        {
            var view = new TripPrediction();
            view.Update(default);
            Assert.AreEqual(TripPhase.None, view.Phase);
            var trip = Plan(44, 44, 0);
            view.Update(trip);
            Assert.AreEqual(TripPhase.Arrived, view.Phase);
            Assert.AreEqual(0, view.ShipPath.Count);
            Assert.AreEqual(0, view.UntilMeeting);
            CheckPoint(view.Target, trip.Orbit);
        }

        [Test]
        public void NewViewDuringSecondBurnAndRewindRecoverFromTheCurrentSnapshot()
        {
            var trip = Plan();
            var first = trip;
            Step(ref trip, trip.Flight.UntilArrival - 2);
            var view = new TripPrediction();
            view.Update(trip);
            Assert.AreEqual(FlightStage.Arrival, view.Burn);
            CheckPath(view.ShipPath, trip, true);
            view.Update(first);
            Assert.IsTrue(view.Changed);
            CheckPath(view.ShipPath, first, true);
        }

        [Test]
        public void AStillTripReusesItsSamplesUntilTheLightOrBodiesChange()
        {
            var trip = Plan();
            var view = new TripPrediction();
            var exposure = new OrbitExposure();
            view.Update(trip);
            SampleSun(exposure, view, trip);
            var first = exposure.SampleRevision;
            view.Update(trip);
            SampleSun(exposure, view, trip);
            Assert.AreEqual(first, exposure.SampleRevision);
            var sun = new float3(0, 0, 1000);
            exposure.Begin(trip.Flight.Shape, sun, 1100);
            exposure.Include(default, 9);
            exposure.Include(new float3(16, 0, 44), 2);
            exposure.Sample(view);
            Assert.AreEqual(first + 1, exposure.SampleRevision);
            exposure.Begin(trip.Flight.Shape, sun, 1100);
            exposure.Sample(view);
            Assert.AreEqual(first + 2, exposure.SampleRevision);
            exposure.Begin(trip.Flight.Shape, -sun, 1100);
            exposure.Sample(view);
            Assert.AreEqual(first + 3, exposure.SampleRevision);
            Step(ref trip, 1);
            view.Update(trip);
            exposure.Begin(trip.Flight.Shape, -sun, 1100);
            exposure.Sample(view);
            Assert.AreEqual(first + 4, exposure.SampleRevision);
        }

        [Test]
        public void AShadowBeyondTheParkingOrbitStillFallsOnThePlannedRoute()
        {
            var trip = Plan();
            var view = new TripPrediction();
            view.Update(trip);
            var exposure = new OrbitExposure();
            var sun = new float3(0, 1000, 0);
            exposure.Begin(trip.Flight.Shape, sun, 1100);
            exposure.Include(default, 9);
            exposure.Include(view.Meeting.Local * 0.99f + sun * 0.01f, 4);
            exposure.Sample(view);
            Assert.AreEqual(2, exposure.Bodies.Count);
            Assert.That(exposure.Light, Is.All.EqualTo(byte.MaxValue));
            Assert.AreEqual(0, exposure.Planned[0]);
            Assert.AreEqual(byte.MaxValue, exposure.Planned[OrbitExposure.Samples - 1]);
            Assert.AreEqual(view.Meeting.Local, exposure.Route[0]);
            var first = exposure.TripRevision;
            exposure.Begin(trip.Flight.Shape, sun, 1100);
            exposure.Sample(view);
            Assert.Greater(exposure.TripRevision, first);
            Assert.That(exposure.Planned, Is.All.EqualTo(byte.MaxValue));
            Assert.AreEqual(0, exposure.Bodies.Count);
        }

        [TestCase(26, 44)]
        [TestCase(44, 26)]
        [TestCase(44, 44)]
        public void AfterTheWaitTheLitPathShortensFromTheShipEnd(double from, double to)
        {
            var trip = Plan(from, to);
            var view = new TripPrediction();
            var exposure = new OrbitExposure();
            Step(ref trip, trip.Flight.UntilBurn);
            var length = float.PositiveInfinity;
            var step = trip.Flight.UntilArrival / 100;
            for (var i = 0; i < 100; i++)
            {
                view.Update(trip);
                exposure.Begin(trip.Flight.Shape, default, 0);
                exposure.Sample(view);
                Assert.Less(exposure.Length, length);
                length = exposure.Length;
                Assert.Less(math.distance(view.Ship.Local, exposure.Route[OrbitExposure.Samples - 1]), Tolerance);
                Assert.Less(math.distance(view.Meeting.Local, exposure.Route[0]), Tolerance);
                Step(ref trip, step);
            }
        }

        [TestCase(26, -2.06)]
        [TestCase(44, 3.2)]
        public void MapScaleFollowsTheSecondBurnAcrossTheMeeting(double radius, double gap)
        {
            var trip = Plan(44, radius, gap);
            var view = new TripPrediction();
            view.Update(trip);
            Step(ref trip, trip.Flight.UntilArrival - 4.5);
            view.Update(trip);
            var scale = 1 / math.max(view.PlannedReach, trip.Flight.Shape.High);
            Assert.Greater(1 / scale, radius + 1);
            for (var i = 0; i < 540; i++)
            {
                Step(ref trip, 1.0 / 60);
                view.Update(trip);
                var next = 1 / math.max(view.PlannedReach, trip.Flight.Shape.High);
                Assert.That(next / scale, Is.InRange(0.995, 1.005), $"Frame {i}");
                scale = next;
            }
            Assert.AreEqual(radius, 1 / scale, Tolerance);
        }

        [Test]
        public void SixHundredMovingFramesReuseBothPathsWithoutAllocating()
        {
            var trip = Plan();
            var view = new TripPrediction();
            var exposure = new OrbitExposure();
            view.Update(trip);
            SampleSun(exposure, view, trip);
            var step = trip.Flight.Remaining / 601;
            NoGarbage.InFrames(600, _ =>
            {
                Step(ref trip, step);
                view.Update(trip);
                SampleSun(exposure, view, trip);
            });
        }

        // Planned anew in every frame, but traced only once, and never away from where a fresh one would be.
        [TestCase(26, 44, 1.48, 0.02)]
        [TestCase(26, 44, 1.48, 2)]
        [TestCase(44, 44, 1.6, 0.02)]
        [TestCase(44, 44, 3.2, 2)]
        public void AWayThatIsOnlyLookedAtKeepsItsPaths(double from, double to, double gap, double step)
        {
            var trip = Plan(from, to, gap);
            trip.Previewed = true;
            var view = new TripPrediction();
            view.Update(trip);
            var samples = (TripPoint[])typeof(TripPath).GetField("_samples", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).GetValue(view.ShipPath);
            var traced = samples[100].Local;
            // From another ring only until its window.
            var frames = from == to ? 100 : (int)math.min(100, (trip.Flight.UntilBurn - 8) / step);
            Assert.Greater(frames, 3);
            for (var i = 0; i < frames; i++)
            {
                trip.Orbit.UpdateAngle(default, Mass, step);
                trip.Destination.UpdateAngle(default, Mass, step);
                trip.Flight = OrbitTransfer.Plan(trip.Orbit, trip.Destination, Mass, 8, 8);
                view.Update(trip);
                Assert.IsFalse(view.Changed);
                Assert.AreEqual(trip.Flight.UntilArrival, view.UntilMeeting, "The time is of now");
                CheckPoint(view.Ship, trip.Orbit);
                var fresh = new TripPrediction();
                fresh.Update(trip);
                for (var place = 0; place < 150; place++)
                {
                    Assert.Less(math.distance(fresh.ShipPath[place].Local, view.ShipPath[place].Local), 0.02f, $"Frame {i}, point {place}");
                }
                Assert.Less(math.distance(fresh.TargetPath[0].Local, view.TargetPath[0].Local), 0.02f);
            }
            Assert.AreEqual(traced, samples[100].Local, "Traced once");
        }

        internal static TripSnapshot Plan(double from = 26, double to = 44, double gap = 1.48, double burn = 8,
            double preparation = 8)
        {
            var ship = new Orbiter(from, 6.1);
            var goal = new Orbiter(to, 6.1 + gap);
            return new TripSnapshot
            {
                Ship = new Entity { Index = 1, Version = 1 }, Body = Body, Mass = Mass, Orbit = ship,
                Anchor = new Entity { Index = 2, Version = 1 }, TargetBody = Body, Goal = TripGoal.Depot,
                Destination = goal, Flight = OrbitTransfer.Plan(ship, goal, Mass, burn, preparation)
            };
        }

        internal static void Step(ref TripSnapshot trip, double seconds)
        {
            trip.Flight.Advance(ref trip.Orbit, trip.Mass, seconds);
            trip.Destination.UpdateAngle(default, trip.Mass, seconds);
        }

        private static void SampleSun(OrbitExposure exposure, TripPrediction view, in TripSnapshot trip)
        {
            exposure.Begin(trip.Flight.Shape, new float3(0, 0, 1000), 1100);
            exposure.Include(default, 9);
            exposure.Include(new float3(16, 0, 45), 2);
            exposure.Sample(view);
        }

        private static void CheckLost(TripPrediction view, TripSnapshot trip)
        {
            view.Update(trip);
            Assert.AreEqual(TripPhase.Lost, view.Phase);
            Assert.AreEqual(0, view.ShipPath.Count);
            Assert.AreEqual(0, view.TargetPath.Count);
            Assert.AreEqual(0, view.UntilMeeting);
            Assert.AreEqual(Entity.Null, view.Target.Body);
            Assert.AreEqual(Entity.Null, view.Meeting.Body);
            Assert.AreEqual(Entity.Null, view.TargetMark.Body);
            CheckPoint(view.Ship, trip.Orbit);
        }

        private static void CheckLoop(TripPath path, Orbiter live)
        {
            Assert.Less(path.LiveIndex, path.Count - 1);
            CheckPoint(path[path.LiveIndex], live);
            for (var i = 1; i < path.Count; i++)
            {
                Assert.Less(math.distance(path[i - 1].Local, path[i].Local), 4, $"Segment {i}");
            }
        }

        private static void CheckPath(TripPath path, TripSnapshot trip, bool ship)
        {
            Assert.That(path.Count, Is.InRange(2, 256));
            CheckPoint(path[path.LiveIndex], ship ? trip.Orbit : trip.Destination);
            for (var i = 1; i < path.Count; i++)
            {
                var sample = path[i];
                var copy = trip;
                Step(ref copy, trip.Flight.UntilArrival - sample.UntilMeeting);
                CheckPoint(sample, ship ? copy.Orbit : copy.Destination);
            }
        }

        private static void CheckSample(TripPath path, TripSnapshot trip, double time)
        {
            for (var i = 0; i < path.Count; i++)
            {
                if (math.abs(trip.Flight.UntilArrival - path[i].UntilMeeting - time) < 1e-7)
                {
                    Step(ref trip, time);
                    CheckPoint(path[i], trip.Orbit);
                    return;
                }
            }
            Assert.Fail("No sample inside the powered arc");
        }

        private static void CheckAt(TripSnapshot trip, TripPrediction view, double time)
        {
            Step(ref trip, time);
            CheckPoint(view.ShipMark, trip.Orbit);
            CheckPoint(view.TargetMark, trip.Destination);
            Assert.AreEqual(trip.Flight.Heading, view.ShipHeading, 1e-8);
            Assert.AreEqual(trip.Destination.CurrentAngle, view.TargetHeading, 1e-8);
        }

        private static void CheckPoint(TripPoint point, Orbiter expected)
        {
            Assert.AreEqual(Body, point.Body);
            Assert.Less(math.distance(point.Local, expected.CalculateCurrentEllipticalPosition(default)), Tolerance);
        }
    }
}
