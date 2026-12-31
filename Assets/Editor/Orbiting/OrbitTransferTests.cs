using NUnit.Framework;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Spacing;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SpaceJunkyard.Tests.Orbiting
{
    public class OrbitTransferTests
    {
        private const double Mass = 59721.68;

        [Test]
        public void ADepartureKeepsItsWindowWhenTheTurnFitsAndMovesItWhenItDoesNot()
        {
            var ship = new Orbiter(44);
            var near = new Orbiter(44, 0.6);
            var folding = OrbitTransfer.Plan(ship, near, Mass, 8, 8);
            var turning = OrbitTransfer.PlanWithTurn(ship, near, Mass, 8, 8, 0);
            Assert.AreEqual(12, turning.UntilBurn, 1e-8, "Folding and turning overlap");
            Assert.AreEqual(folding.Remaining + 4, turning.Remaining, 1e-8);
            Assert.AreEqual(folding.TotalDeltaV, turning.TotalDeltaV, 1e-10);

            var ready = OrbitTransfer.Plan(ship, near, Mass, 8, 14);
            var parallel = OrbitTransfer.PlanWithTurn(ship, near, Mass, 8, 14, 0);
            Assert.IsTrue(ready.SamePlan(parallel));
            Assert.AreEqual(ready.Remaining, parallel.Remaining);
        }

        [Test]
        public void ADescendingLegMissesAWindowTooSoonForTheTurnWithoutChangingItsFuel()
        {
            var start = new Orbiter(44);
            var end = new Orbiter(26);
            var sweep = math.PI_DBL;
            var duration = new Orbiter((start.Radius + end.Radius) / 2).Period(Mass) / 2;
            var relative = 2 * sweep * (1 / start.Period(Mass) - 1 / end.Period(Mass));
            const double WindowCenter = 14;
            var phase = sweep - 2 * sweep * duration / end.Period(Mass) + relative * WindowCenter;
            var goal = new Orbiter(end.Radius, phase);
            var old = OrbitTransfer.Plan(start, goal, Mass, 8, 8);
            var next = OrbitTransfer.PlanWithTurn(start, goal, Mass, 8, 8, 0);
            Assert.AreEqual(10, old.UntilBurn, 1e-8);
            Assert.AreEqual(2 * sweep / math.abs(relative), next.Remaining - old.Remaining, 1e-7);
            Assert.AreEqual(old.TotalDeltaV, next.TotalDeltaV, 1e-10);
        }

        [TestCase(0.6)]
        [TestCase(4.5)]
        public void BothBurnsAlignBeforeIgnitionAtFineAndFastStepsAndAfterRestore(double phase)
        {
            var ship = new Orbiter(44);
            var destination = new Orbiter(44, phase);
            var plan = OrbitTransfer.PlanWithTurn(ship, destination, Mass, 8, 0, 0);
            var windows = plan.BurnWindows();
            var inBetween = (windows.y + windows.z) / 2;
            foreach (var elapsed in new[] { windows.x + 0.01, inBetween, windows.z - 1, windows.z + 0.01, windows.w + 1 })
            {
                var fine = After(plan, ship, elapsed, 1.0 / 60);
                var fast = After(plan, ship, elapsed, 2);
                var longFrame = After(plan, ship, elapsed, 40);
                Assert.AreEqual(fine.Trim, fast.Trim, 1e-8);
                Assert.AreEqual(fine.Trim, longFrame.Trim, 1e-8);
                var restored = new OrbitTransfer(fast.Store());
                Assert.AreEqual(fast.Attitude, restored.Attitude, 1e-8);
                if (fast.Burning)
                {
                    Assert.AreEqual(fast.Impulse < 0 ? math.PI_DBL : 0, fast.Trim, 1e-8);
                }
            }
        }

        private static OrbitTransfer After(OrbitTransfer flight, Orbiter orbit, double elapsed, double step)
        {
            while (elapsed > 0)
            {
                var delta = math.min(step, elapsed);
                flight.Advance(ref orbit, Mass, delta);
                elapsed -= delta;
            }
            return flight;
        }

        [Test]
        public void GameplayScale_ShipFitsBesideStationsAndClearsEarthDuringPhasing()
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/WorldSubScene.unity");
            try
            {
                using var selection = new SerializedObject(System.Array.Find(scene.GetRootGameObjects(),
                    root => root.GetComponent<ShipSelectionAuthoring>()).GetComponent<ShipSelectionAuthoring>());
                var player = (CollectorAuthoring)selection.FindProperty("_ship").objectReferenceValue;
                var body = (GameObject)selection.FindProperty("_body").objectReferenceValue;
                var orbit = player.GetComponent<OrbiterAuthoring>();
                var ship = Diameter(player.gameObject);
                var earth = Diameter(body);
                var ring = body.GetComponent<RequestOrbitableSpaceAuthoring>().Configuration[0];
                foreach (var name in new[] { "Solar Relay", "Fuel Depot", "Habitat" })
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/{name}.prefab");
                    var station = Diameter(prefab);
                    Assert.Greater(station, 2.5f * ship, name);
                    Assert.Greater(earth, 5 * station, name);
                }

                var clearance = (earth + ship) * 0.5;
                Assert.Greater(orbit.Radius, clearance);
                // A lead of one third of a turn gives the lowest permitted phasing periapsis.
                var start = new Orbiter(ring.CenterHeight);
                var target = new Orbiter(ring.CenterHeight, 2 * math.PI_DBL / 3);
                var flight = OrbitTransfer.Plan(start, target, Mass);
                flight.Advance(ref start, Mass, flight.Remaining / 2);
                Assert.Less(start.Radius, ring.CenterHeight);
                Assert.Greater(start.Radius, clearance);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        [TestCase(10, 20, 1.25)]
        [TestCase(20, 10, 4.7)]
        [TestCase(20, 20, 0.6)]
        [TestCase(20, 20, 5.4)]
        public void Rendezvous_CrossesAngleWrapAndKeepsFormation(double start, double end, double phase)
        {
            var ship = new Orbiter(start, 6.1);
            var destination = new Orbiter(end, 6.1 + phase);
            var flight = OrbitTransfer.Plan(ship, destination, Mass);
            var elapsed = flight.Remaining + 0.137;
            Assert.Greater(flight.Remaining, 0);
            for (var i = 0; i < 177; i++)
            {
                flight.Advance(ref ship, Mass, elapsed / 177);
                destination.UpdateAngle(float3.zero, Mass, elapsed / 177);
            }
            Assert.AreEqual(0, flight.Remaining);
            Assert.AreEqual(destination.Period(Mass), ship.Period(Mass), 1e-8);
            var later = destination.Period(Mass) * 1.35;
            var point = destination.UpdateAngle(float3.zero, Mass, later);
            flight.Advance(ref ship, Mass, later);
            Assert.Less(math.distance(point, ship.CalculateCurrentEllipticalPosition(float3.zero)), 0.0001);
        }

        // The flight camera turns with it, from the moment of the plan until after the arrival.
        [TestCase(26, 44, 2, 8)]
        [TestCase(44, 26, 2, 8)]
        [TestCase(44, 44, 2.09, 8)]
        [TestCase(44, 44, 2.1, 8)]
        [TestCase(26, 44, 2, 0)]
        public void TheHeadingNeverSteps(double start, double end, double phase, double burn)
        {
            var ship = new Orbiter(start, 6.1);
            var flight = OrbitTransfer.Plan(ship, new Orbiter(end, 6.1 + phase), Mass, burn, 3);
            Assert.AreEqual(ship.CurrentAngle, flight.Heading, "Right after the plan");
            var step = (flight.Remaining + 100) / 5000;
            // At its lowest, the way round to a place far ahead on the same circle turns three times as fast as that circle.
            var most = 4 * 2 * math.PI_DBL * step / new Orbiter(math.min(start, end)).Period(Mass);
            for (var i = 0; i < 5000; i++)
            {
                var last = flight.Heading;
                flight.Advance(ref ship, Mass, step);
                Assert.Less(math.abs(System.Math.IEEERemainder(flight.Heading - last, 2 * math.PI_DBL)), most, $"Step {i}, {flight.Remaining} s left");
            }
            Assert.AreEqual(0, flight.Remaining);
        }

        [Test]
        public void Arrival_AdoptsTheMovingOrbitAndDiscardsTheTransfer()
        {
            var ship = new Orbiter(26, 0.88);
            var target = new Orbiter(44, 1.4);
            var period = target.Period(Mass);
            target.UpdateAngle(default, Mass, period * 0.37);
            var flight = OrbitTransfer.Plan(ship, target, Mass);
            var step = flight.Remaining + 0.07;
            flight.Advance(ref ship, Mass, step);
            target.UpdateAngle(default, Mass, step);
            Assert.AreEqual(target.Time, ship.Time, 1e-8, "The ship reset its clock at the second burn");
            Assert.AreEqual(0, flight.Arrival.Radius, "An old transfer is still stored after the second burn");
            for (var i = 0; i < 128; i++)
            {
                var point = target.UpdateAngle(default, Mass, period / 64);
                flight.Advance(ref ship, Mass, period / 64);
                Assert.Less(math.distance(point, ship.CalculateCurrentEllipticalPosition(default)), 0.0001);
                Assert.AreEqual(ship.CurrentAngle, flight.Heading, 1e-8);
            }
        }

        [Test]
        public void Burns_RaiseApogeeThenPerigeeAndMatchCircularSpeed()
        {
            var ship = new Orbiter(26, 0.88);
            var target = new Orbiter(44, 1.92);
            var flight = OrbitTransfer.Plan(ship, target, Mass);
            var initial = ship.CircularSpeed(Mass);
            flight.Advance(ref ship, Mass, flight.UntilBurn + 4);
            Assert.IsTrue(flight.Burning && !flight.Circularizing);
            Assert.Greater(flight.Speed, initial);
            Assert.AreEqual(initial * (math.sqrt(44.0 / 35) - 1), flight.BurnDeltaV, 1e-8);
            Assert.That(flight.Shape.High, Is.InRange(30, 37));
            Assert.AreEqual(26, flight.Shape.Low, 0.01);
            flight.Advance(ref ship, Mass, 5);
            Assert.IsFalse(flight.Burning);
            Assert.AreEqual(44, flight.Shape.High, 1e-7);
            Assert.AreEqual(26, flight.Shape.Low, 1e-7);

            var circular = target.CircularSpeed(Mass);
            flight.Advance(ref ship, Mass, flight.UntilBurn - 0.1);
            Assert.Less(flight.Speed, circular);
            flight.Advance(ref ship, Mass, 4.1);
            Assert.IsTrue(flight.Circularizing);
            Assert.AreEqual(circular * (1 - math.sqrt(26.0 / 35)), flight.BurnDeltaV, 1e-8);
            Assert.That(flight.Shape.Low, Is.InRange(31, 38));
            Assert.AreEqual(44, flight.Shape.High, 0.01);
            Assert.Less(flight.Speed, circular);
            flight.Advance(ref ship, Mass, flight.Remaining);
            Assert.IsFalse(flight.Burning);
            Assert.AreEqual(circular, flight.Speed, 1e-9);
            Assert.AreEqual(44, flight.Shape.Low, 1e-7);
        }

        [Test]
        public void Phasing_BrakesThenAcceleratesWithoutJumpingAtCutoff()
        {
            var ship = new Orbiter(44, 6);
            var target = new Orbiter(44, 0.4);
            var flight = OrbitTransfer.Plan(ship, target, Mass);
            var travel = flight.Remaining;
            flight.Advance(ref ship, Mass, 0.01);
            Assert.IsTrue(flight.Burning);
            Assert.Less(flight.BurnDeltaV, 0);
            flight.Advance(ref ship, Mass, flight.Remaining - 0.001);
            Assert.IsTrue(flight.Circularizing);
            Assert.Greater(flight.BurnDeltaV, 0);
            var position = ship.CalculateCurrentEllipticalPosition(default);
            var speed = flight.Speed;
            flight.Advance(ref ship, Mass, flight.Remaining);
            var destination = target.UpdateAngle(default, Mass, travel);
            Assert.Less(math.distance(position, destination), 0.0002);
            Assert.AreEqual(speed, flight.Speed, 0.00001);
            Assert.AreEqual(0, flight.BurnDeltaV, "Cutoff must not trigger another burn");
        }

        [Test]
        public void RaisingApogee_UsesKeplersEquationBetweenBurns()
        {
            var ship = new Orbiter(10);
            var destination = new Orbiter(20, 1.5);
            var flight = OrbitTransfer.Plan(ship, destination, Mass, 0);
            var period = new Orbiter(15).Period(Mass);
            var coast = flight.Remaining - period / 2;
            Assert.Greater(coast, 0);
            flight.Advance(ref ship, Mass, coast);
            Assert.AreEqual(10, ship.Radius, 0.00001);
            var departure = ship.CurrentAngle;
            // E = pi/2 gives r = a and mean anomaly E - e sin(E).
            var time = period * (math.PI_DBL / 2 - 1.0 / 3) / (2 * math.PI_DBL);
            flight.Advance(ref ship, Mass, time);
            Assert.AreEqual(15, ship.Radius, 0.00001);
            Assert.AreEqual(-1.0 / 3, math.cos(ship.CurrentAngle - departure), 0.00001);
            flight.Advance(ref ship, Mass, flight.Remaining);
            Assert.AreEqual(20, ship.Radius, 0.00001);
            Assert.AreEqual(-1, math.cos(ship.CurrentAngle - departure), 0.00001);
        }

        private static float Diameter(GameObject root)
        {
            var bounds = new Bounds(root.transform.position, Vector3.zero);
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
            {
                bounds.Encapsulate(renderer.bounds);
            }
            return Mathf.Max(bounds.size.x, bounds.size.z);
        }
    }
}
