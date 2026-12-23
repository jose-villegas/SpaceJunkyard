using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace SpaceJunkyard.Tests
{
    public class PanelSpaceTests
    {
        [TestCase(0, 0)]
        [TestCase(15, 40)]
        [TestCase(45, 0)]
        [TestCase(75, 120)]
        public void EveryPoseOfThePanelsStaysInTheSpace(float lean, float heading)
        {
            var wing = ShipClay.Mount(ShipLaunchTests.Part("solar.wings", new Vector3(0, 0.3f, 0),
                Quaternion.Euler(0, heading, 0) * Quaternion.Euler(0, 0, lean)));
            // Clay at the hinge, so that the space is drawn.
            var hinge = PanelSpace.Mount(wing, 0);
            Look(ClayField.Lone(new ClayPiece { Center = hinge.pos, Rotation = quaternion.identity }), wing, space =>
            {
                Assert.AreEqual(0, space.Found.Value.Side);
                var random = new Unity.Mathematics.Random(3);
                for (var i = 0; i < 20000; i++)
                {
                    var sun = random.NextFloat(2 * math.PI);
                    var light = math.rotate(math.conjugate(hinge.rot), new float3(math.sin(sun), 0, math.cos(sun)));
                    var deployment = random.NextFloat();
                    var leaf = new SolarLeaf { Index = random.NextInt(SolarLeaf.Count), Pitch = SolarLeaf.DefaultPitch }
                        .Pose(deployment, SolarAim.Tilt(light, deployment));
                    var point = leaf.Position + math.rotate(leaf.Rotation, random.NextFloat3(-1, 1) * SolarLeaf.Size);
                    // The closest direction on the map can be half a cell away.
                    var reach = 0f;
                    for (var node = 0; node < space.Surface.Length; node++)
                    {
                        var place = space.Surface[node].Place;
                        reach = math.dot(math.normalize(place), math.normalizesafe(point)) > 0.995f ? math.max(reach, math.length(place)) : reach;
                    }
                    Assert.Greater(reach, math.length(point) - 0.1f, $"{point} at {deployment}");
                }
            });
        }

        // The same spots as in the launch check: clear, about to touch, in the way.
        [TestCase(-2.8f, -2.6f, false, false)]
        [TestCase(-1.6f, -2.6f, true, false)]
        [TestCase(-1.2f, -3.2f, true, true)]
        [TestCase(1.6f, -3.2f, true, false)]
        public void OnlyClayThatIsAboutToTouchTheSpaceIsFound(float x, float z, bool near, bool inside)
        {
            var ship = ShipBlueprintTests.Mochi();
            var tank = ShipLaunchTests.Part("tank.standard", new Vector3(x, -0.2f, z));
            var wings = ShipClay.Mount(ship.Parts.Find(part => part.Id == ShipClay.Wings));
            Look(ShipClay.Alone(tank).Value, wings, space =>
            {
                Assert.AreEqual(near ? 1 : -1, space.Found.Value.Side);
                Assert.AreEqual(inside, space.Found.Value.Inside);
            });
            ship.Parts.Add(tank);
            Assert.AreEqual(inside, ShipLaunchTests.Inspect(ship).WingsBlocked, "The launch check agrees");
        }

        [Test]
        public void TheFirstShipHasNothingToShow()
        {
            var ship = ShipBlueprintTests.Mochi();
            var wings = ShipClay.Mount(ship.Parts.Find(part => part.Id == ShipClay.Wings));
            Look(ShipClay.Build(ship), wings, space => Assert.AreEqual(-1, space.Found.Value.Side));
        }

        private static void Look(ClayField clay, ClayPiece wing, System.Action<PanelSpace> judge)
        {
            const int count = PanelSpace.Nodes * PanelSpace.Nodes;
            var space = new PanelSpace
            {
                Clay = clay, Held = -1, Reach = new NativeArray<float>(count, Allocator.TempJob),
                Pole = new NativeReference<float3>(Allocator.TempJob),
                Found = new NativeReference<PanelSpace.Finding>(Allocator.TempJob),
                Surface = new NativeArray<PanelSpace.Point>(count, Allocator.TempJob),
                Map = new NativeArray<half>(count, Allocator.TempJob)
            };
            space.Wings.Add(wing);
            try
            {
                space.Run();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                space.Run();
                var again = clock.Elapsed.TotalMilliseconds;
                space.Pole.Value = default;
                clock.Restart();
                space.Run();
                TestContext.WriteLine($"{again:F2} ms, {clock.Elapsed.TotalMilliseconds:F2} ms for another mounting");
                judge(space);
            }
            finally
            {
                space.Reach.Dispose();
                space.Pole.Dispose();
                space.Found.Dispose();
                space.Surface.Dispose();
                space.Map.Dispose();
            }
        }
    }

    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator PanelSpaceShowsOnlyWhereAPartGetsInTheWay()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            LoadMochi();
            Tap("tank.standard");
            yield return Settle();
            var spare = Count() - 1;
            var height = Part(spare).Position.y;
            Touch(0, At(Part(spare).Position), TouchPhase.Began);
            Touch(0, At(new Vector3(-2.8f, height, -2.6f)), TouchPhase.Moved);
            var until = Time.realtimeSinceStartup + 1;
            while (Time.realtimeSinceStartup < until)
            {
                Assert.IsFalse(Shows("Space") || Shows("Blocked clay"), "Nothing to see in free space");
                yield return null;
            }
            Touch(0, At(new Vector3(-1.6f, height, -2.6f)), TouchPhase.Moved);
            yield return SpaceJunkyardTests.AwaitChange(() => Shows("Space"));
            Assert.IsFalse(Shows("Blocked clay"), "It does not touch yet");
            Touch(0, At(new Vector3(-1.2f, height, -3.2f)), TouchPhase.Moved);
            yield return SpaceJunkyardTests.AwaitChange(() => Shows("Blocked clay"));
            Touch(0, At(new Vector3(-1.2f, height, -3.2f)), TouchPhase.Ended);
            yield return SpaceJunkyardTests.AwaitChange(() => !Shows("Space") && !Shows("Blocked clay"));

            yield return Settle();
            Press("launch");
            yield return SpaceJunkyardTests.AwaitChange(() => Shows("Space") && Shows("Blocked clay"));
            yield return SpaceJunkyardTests.AwaitChange(() => !Shows("Space"));
            Assert.IsTrue(Shows("Blocked clay"), "The mark stays until something changes");
            Press("undo");
            yield return SpaceJunkyardTests.AwaitChange(() => !Shows("Blocked clay"));
        }

        // Finds only what is switched on.
        private static bool Shows(string name)
        {
            return GameObject.Find("Panel space/" + name) != null;
        }
    }
}
