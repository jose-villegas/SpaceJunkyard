using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace SpaceJunkyard.Tests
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
            var mesh = GameObject.Find("SDF shell").GetComponent<MeshFilter>().sharedMesh;
            var light = mesh.vertexCount;
            var home = Part(1).Position;
            var goal = home + new Vector3(-0.3f, 0, 0.2f);
            HoldAndMove(home, goal);
            yield return SpaceJunkyardTests.AwaitChange(() => mesh.vertexCount > 2 * light);

            // Held still for longer than the yard ever rests.
            var until = Time.realtimeSinceStartup + 4 * ClaySurface.Rest;
            for (var frames = 0; frames < 10 || Time.realtimeSinceStartup < until; frames++)
            {
                Assert.Greater(mesh.vertexCount, 2 * light, $"Made lighter while held, after {frames} frames");
                yield return null;
            }
            var further = goal + new Vector3(0, 0, 0.2f);
            Touch(0, At(further), TouchPhase.Moved);
            yield return null;
            yield return null;
            Assert.Greater(mesh.vertexCount, 2 * light);

            Touch(0, At(further), TouchPhase.Ended);
            yield return Settle();
            Assert.Less(mesh.vertexCount, 2 * light);
            ClayMeshTests.WithLight(ShipClay.Build(_yard.Draft.Blueprint),
                fresh => Assert.AreEqual(BigShipTests.Fingerprint(fresh), BigShipTests.Fingerprint(mesh)));
        }

        // The ship leaves with the lighter clay of its last edit, made while the yard keeps drawing frames.
        [UnityTest]
        public IEnumerator LaunchRightAfterAnEditWaitsForItsClayWithoutStoppingTheYard()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            var design = ShipLaunchTests.Traveller();
            OpenDesign(design);
            var mesh = GameObject.Find("SDF shell").GetComponent<MeshFilter>().sharedMesh;
            Press("launch");
            Press("launch");
            var start = Time.realtimeSinceStartup;
            var last = start;
            var longest = 0f;
            var frames = 0;
            while (Launches() == 0)
            {
                Assert.Less(Time.realtimeSinceStartup - start, 30, "Never launched");
                yield return null;
                frames++;
                longest = Mathf.Max(longest, Time.realtimeSinceStartup - last);
                last = Time.realtimeSinceStartup;
            }
            Assert.AreEqual(1, Launches(), "Paid once");
            Assert.Greater(frames, 1);
            Assert.Less(longest, 0.25f, "A frame waited for the clay");
            ClayMeshTests.WithLight(ShipClay.Build(design),
                fresh => Assert.AreEqual(BigShipTests.Fingerprint(fresh), BigShipTests.Fingerprint(mesh)));
        }
    }
}
