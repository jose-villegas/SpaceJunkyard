using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Tests.Clay;
using SpaceJunkyard.Tests.Yard.Checks;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // The yard's clay: the whole surface while a part is in hand, the lighter one once it is let go or the ship leaves.
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator APartHeldStillIsMadeLighterOnlyOnceLetGo()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            Tap("drive.booster");
            yield return Settle();
            var shell = GameObject.Find("SDF shell");
            var mesh = shell.GetComponent<MeshFilter>().sharedMesh;
            var surface = Hidden<ClaySurface>("_surface");
            var light = mesh.vertexCount;
            var home = Part(1).Position;
            var goal = home + new Vector3(-0.3f, 0, 0.2f);
            HoldAndMove(home, goal);
            yield return SpaceJunkyardTests.AwaitChange(() => ClayMeshTests.ShownVertices(surface, mesh) > 2 * light);
            Assert.IsTrue(shell.GetComponent<MeshRenderer>().forceRenderingOff, "The shell is drawn under the units");

            // Held still for longer than the yard ever rests.
            var until = Time.realtimeSinceStartup + 4 * ClaySurface.Rest;
            for (var frames = 0; frames < 10 || Time.realtimeSinceStartup < until; frames++)
            {
                Assert.Greater(ClayMeshTests.ShownVertices(surface, mesh), 2 * light, $"Made lighter while held, after {frames} frames");
                yield return null;
            }
            var further = goal + new Vector3(0, 0, 0.2f);
            var before = ClayMeshTests.Shown(surface, mesh);
            Touch(0, At(further), TouchPhase.Moved);
            yield return SpaceJunkyardTests.AwaitChange(() => ClayMeshTests.Shown(surface, mesh) != before);
            Assert.Greater(ClayMeshTests.ShownVertices(surface, mesh), 2 * light);
            // Around the tail it glides from step to step, and that is part of the move.
            yield return Within(3, () => !FirstHand.Look.Moving && surface.Drawn && !Waiting());

            Touch(0, At(further), TouchPhase.Ended);
            // Let go, it is made lighter at once: only a key, which may repeat, waits for the yard to rest.
            var released = Time.realtimeSinceStartup;
            while (!ClayMeshTests.Reducing(surface) && !surface.Light)
            {
                // Within a frame or two. Waiting for the yard to rest since the last move would take most of a fifth.
                Assert.Less(Time.realtimeSinceStartup - released, ClaySurface.Rest / 4, "Waited for the yard to rest");
                yield return null;
            }
            TestContext.WriteLine($"Made lighter {(Time.realtimeSinceStartup - released) * 1000:0} ms after letting go");
            yield return Settle();
            Assert.Less(mesh.vertexCount, 2 * light);
            Assert.IsFalse(surface.ShowingUnits);
            Assert.IsFalse(shell.GetComponent<MeshRenderer>().forceRenderingOff, "The shell is drawn again once light");
            ClayMeshTests.WithLight(ShipClay.Build(_yard.Draft.Blueprint),
                fresh => Assert.AreEqual(BigShipTests.Fingerprint(fresh), BigShipTests.Fingerprint(mesh)));
        }

        // Keys repeat, so the clay rests a moment after a nudge. An edit of another kind does not wait for that.
        [UnityTest]
        public IEnumerator OnlyKeyNudgesWaitForTheYardToRest()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            Tap("drive.booster");
            Press("offset");
            yield return Settle();
            var surface = Hidden<ClaySurface>("_surface");
            _root.Q("space").Focus();
            foreach (var nudge in new[] { false, false, true, false })
            {
                if (nudge)
                {
                    Key(KeyCode.RightArrow);
                    yield return null;
                    Key(KeyCode.RightArrow);
                }
                else
                {
                    Press("blend");
                }
                yield return SpaceJunkyardTests.AwaitChange(() => !surface.Light);
                yield return SpaceJunkyardTests.AwaitChange(() => !ClayMeshTests.Building(surface));
                var built = Time.realtimeSinceStartup;
                while (!ClayMeshTests.Reducing(surface) && !surface.Light)
                {
                    var waited = Time.realtimeSinceStartup - built;
                    Assert.IsTrue(nudge || waited < ClaySurface.Rest / 4, $"Waited {waited:0.000} s for the yard to rest");
                    yield return null;
                }
                Assert.IsTrue(!nudge || Time.realtimeSinceStartup - built > ClaySurface.Rest / 4, "A nudge did not wait");
                yield return Settle();
            }
        }

        // The ship leaves with the whole clay of its last edit as soon as that is built, while the yard keeps drawing
        // frames. The lighter clay replaces it on the ship once made, after the yard is gone.
        [UnityTest]
        public IEnumerator LaunchRightAfterAnEditLeavesWithItsClayAndLightensItOnTheWay()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            // Warm the editor's first picture, which can compile shaders. On the Pixel 9 Pro it took 24 ms.
            LoadMochi();
            yield return Settle();
            Object.DestroyImmediate(TakePhoto());
            var design = ShipLaunchTests.Traveller();
            OpenDesign(design);
            var mesh = GameObject.Find("SDF shell").GetComponent<MeshFilter>().sharedMesh;
            var whole = 0;
            var light = "";
            var lightCount = 0;
            ClayMeshTests.WithWhole(ShipClay.Build(design), fresh => whole = fresh.vertexCount);
            ClayMeshTests.WithLight(ShipClay.Build(design), fresh =>
            {
                light = BigShipTests.Fingerprint(fresh);
                lightCount = fresh.vertexCount;
            });
            Press("launch");
            Press("launch");
            var start = Time.realtimeSinceStartup;
            var last = start;
            var longest = 0f;
            var frames = 0;
            var launch = new Patience(30);
            while (Launches() == 0)
            {
                launch.Check("Never launched");
                yield return null;
                frames++;
                longest = Mathf.Max(longest, Time.realtimeSinceStartup - last);
                last = Time.realtimeSinceStartup;
            }
            Assert.AreEqual(1, Launches(), "Paid once");
            Assert.Greater(frames, 1);
            Assert.Less(longest, 0.25f, "A frame waited for the clay");
            Assert.Greater(whole, lightCount);
            // Quick workers may have the lighter clay done before the launch is seen. That it never waits for one has a test
            // of its own.
            Assert.That(mesh.vertexCount, Is.EqualTo(whole).Or.EqualTo(lightCount), "Left with other clay than that of the last edit");

            var delivery = new Patience(30);
            while (true)
            {
                Assert.IsTrue(mesh != null, "The ship's clay is gone");
                if (BigShipTests.Fingerprint(mesh) == light)
                {
                    break;
                }
                delivery.Check("The lighter clay never reached the ship");
                yield return null;
            }
            TestContext.WriteLine($"Lighter clay on the ship {Time.realtimeSinceStartup - last:0.000} s after leaving");
        }
    }
}
