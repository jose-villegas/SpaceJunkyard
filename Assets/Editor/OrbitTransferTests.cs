using NUnit.Framework;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Spacing;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    public class OrbitTransferTests
    {
        private const double Mass = 59721.68;

        [Test]
        public void GameplayScale_ShipFitsBesideStationsAndClearsEarthDuringPhasing()
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/WorldSubScene.unity");
            try
            {
                var player = System.Array.Find(scene.GetRootGameObjects(), root => root.GetComponent<CollectorAuthoring>());
                var orbit = player.GetComponent<OrbiterAuthoring>();
                var ship = Diameter(player);
                var earth = Diameter(orbit.Body);
                var ring = orbit.Body.GetComponent<RequestOrbitableSpaceAuthoring>().Configuration[0];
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

        [Test]
        public void RaisingApogee_UsesKeplersEquationBetweenBurns()
        {
            var ship = new Orbiter(10);
            var destination = new Orbiter(20, 1.5);
            var flight = OrbitTransfer.Plan(ship, destination, Mass);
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
