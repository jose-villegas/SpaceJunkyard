using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Spacing;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator BothMeetingClocksCountDownTogetherAtEverySpeed()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit();
            var bridge = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SalvageHudSystem>();
            yield return Within(60, () => bridge.CanCollect);
            Assert.IsTrue(bridge.RequestCollection());
            yield return Within(10, () => bridge.Trip.Approaching);
            var camera = Field<FlightCamera>(Object.FindAnyObjectByType<SalvageHud>(), "_flight");
            camera.Look.Zoom(10);
            yield return Within(5, () => camera.Look.Distance > 120);
            yield return LayoutSettles();
            // Cross a minute at normal speed before advancing several seconds per frame.
            AdvanceToMeeting(bridge, World.GetComponentData<OrbitTransfer>(bridge.Selected), 600.5);
            var map = _root.Q("map-clock");
            var space = _root.Q("space");
            var capture = Time.captureDeltaTime;
            var previous = int.MaxValue;
            try
            {
                Time.captureDeltaTime = 1f / 24;
                foreach (var speed in new[] { 1, 20, 120 })
                {
                    bridge.RequestSpeed(speed);
                    yield return Within(5, () => bridge.Speed == speed);
                    var rolled = false;
                    for (var i = 0; i < 48; i++)
                    {
                        yield return null;
                        var seconds = (int)math.ceil(bridge.Trip.UntilMeeting);
                        Assert.Greater(seconds, 0);
                        Assert.LessOrEqual(seconds, previous);
                        Assert.AreEqual($"{seconds / 60}:{seconds % 60:00}", Figures(map));
                        CheckSpaceClock(space, map);
                        rolled |= Rolling(map);
                        previous = seconds;
                    }
                    Assert.AreEqual(speed == 1, rolled, $"Rolling at {speed}x");
                }
            }
            finally
            {
                Time.captureDeltaTime = capture;
                bridge.RequestSpeed(1);
            }
        }

        [UnityTest]
        public IEnumerator LosingAStationWhilePausedClearsTheTripInBothViews()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit();
            var bridge = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SalvageHudSystem>();
            yield return Within(60, () => bridge.CanCollect);
            Assert.IsTrue(bridge.RequestCollection());
            yield return Within(10, () => bridge.Trip.Approaching);
            bridge.RequestPause(true);
            yield return Within(5, () => bridge.Paused && Shown(_root.Q("map-clock")));
            var ship = bridge.Selected;
            var anchor = World.GetComponentData<Collector>(ship).Target;
            var station = World.GetComponentData<GarbageSpawnControl>(anchor).Station;
            var orbit = World.GetComponentData<Orbiter>(anchor);
            var pocket = World.GetComponentData<GarbagePatch>(anchor).PocketOrbit(orbit);
            var trip = bridge.Trip;
            Assert.IsNotEmpty(bridge.Stations);
            Assert.Less(math.distance(trip.Target.Local, pocket.CalculateCurrentEllipticalPosition(default)), 0.0001f);
            Assert.Greater(math.distance(trip.Target.Local, orbit.CalculateCurrentEllipticalPosition(default)), 1);
            var current = GameObject.Find("Current orbit").GetComponent<LineRenderer>();
            var ring = GameObject.Find("Rendezvous").GetComponent<LineRenderer>();
            var shipPath = GameObject.Find("Ship path").GetComponent<LineRenderer>();
            var targetPath = GameObject.Find("Target path").GetComponent<LineRenderer>();
            var left = trip.UntilMeeting;
            Assert.Greater(ring.positionCount, 16);
            Assert.AreEqual((Vector3)trip.Meeting.Local, ring.transform.localPosition);
            for (var i = 0; i < ring.positionCount; i++)
            {
                var vertex = ring.GetPosition(i);
                Assert.AreEqual(0, vertex.y);
                Assert.AreEqual(1, vertex.magnitude, 0.0001f);
            }
            CheckPathLine(shipPath, trip.ShipPath);
            CheckPathLine(targetPath, trip.TargetPath);
            var space = _root.Q("space");
            var camera = Field<FlightCamera>(Object.FindAnyObjectByType<SalvageHud>(), "_flight");
            camera.Look.Zoom(10);
            yield return Within(5, () => camera.Look.Distance > 120);
            yield return LayoutSettles();
            CheckSpaceClock(space, _root.Q("map-clock"));
            Assert.AreEqual(left, trip.UntilMeeting);
            World.SetEnabled(station, false);
            try
            {
                yield return Within(5, () => trip.Phase == TripPhase.Lost && !Shown(_root.Q("map-clock")));
                Assert.IsTrue(current.enabled);
                Assert.IsFalse(ring.enabled || shipPath.enabled || targetPath.enabled || Shown(_root.Q("map-burn")));
                Assert.AreEqual(left, World.GetComponentData<OrbitTransfer>(ship).UntilArrival);
                foreach (var label in space.Query<FloatingLabel>().ToList())
                {
                    Assert.IsFalse(label.ClassListContains("shown"));
                }
            }
            finally
            {
                World.SetEnabled(station, true);
                bridge.RequestPause(false);
            }
            yield return Within(5, () => trip.Approaching && ring.enabled && Shown(_root.Q("map-clock")));
            Assert.IsTrue(targetPath.enabled && shipPath.enabled);
        }

        private static void CheckSpaceClock(VisualElement space, VisualElement mapClock)
        {
            var clocks = 0;
            var targets = 0;
            foreach (var label in space.Query<FloatingLabel>(className: "shown").ToList())
            {
                Assert.AreEqual(PickingMode.Ignore, label.pickingMode);
                foreach (var bead in label.Query<Label>(className: "bead").ToList())
                {
                    if (!Shown(bead))
                    {
                        continue;
                    }
                    if (bead.text == FloatingLabel.Timer)
                    {
                        Assert.AreEqual(Figures(mapClock), Figures(label));
                        Assert.AreEqual(Rolling(mapClock), Rolling(label));
                        clocks++;
                    }
                    if (bead.text == mapClock.Q<Label>(className: "prefix").text)
                    {
                        targets++;
                    }
                }
            }
            Assert.AreEqual(1, targets);
            Assert.AreEqual(1, clocks);
        }

        private static void AdvanceToMeeting(SalvageHudSystem bridge, OrbitTransfer flight, double remaining)
        {
            var ship = bridge.Selected;
            var anchor = World.GetComponentData<Collector>(ship).Target;
            var orbit = World.GetComponentData<Orbiter>(ship);
            var target = World.GetComponentData<Orbiter>(anchor);
            var mass = World.GetComponentData<Orbitable>(World.GetComponentData<OrbiterPoint>(ship).Body).Mass;
            var delta = flight.UntilArrival - remaining;
            target.UpdateAngle(default, mass, delta);
            flight.Advance(ref orbit, mass, delta);
            World.SetComponentData(anchor, target);
            World.SetComponentData(ship, orbit);
            World.SetComponentData(ship, flight);
        }

        private static void CheckPathLine(LineRenderer line, TripPath path)
        {
            Assert.IsTrue(line.enabled);
            Assert.IsFalse(line.loop);
            Assert.AreEqual(path.Count, line.positionCount);
            Assert.AreEqual((Vector3)path[0].Local, line.GetPosition(0));
            Assert.AreEqual((Vector3)path[path.LiveIndex].Local, line.GetPosition(path.LiveIndex));
        }
    }
}
