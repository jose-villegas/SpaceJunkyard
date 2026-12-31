using System.Collections;
using System.Reflection;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Tests.Clay;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.Tests.Yard.Checks;
using SpaceJunkyard.World.Ships;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace SpaceJunkyard.Tests.Screens
{
    // A ship that only waits for its clay to be built leaves as it was judged, or not at all.
    public partial class ShipyardTests
    {
        // Slid this far back, the wing runs into the booster.
        private static readonly Vector3 Back = new(0.8f, 0, 0);

        [UnityTest]
        public IEnumerator AWingMovedWhileTheLaunchWaitsIsJudgedFirst([Values] bool handle)
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            OpenDesign(ShipBlueprintTests.Mochi());
            yield return MoveWingWhileLeaving(handle, Back, () => Assert.AreEqual(0, Launches(), "Launched as held"));
            Assert.AreEqual(0, Launches(), "Launched with the wings as they were judged before");
            Assert.AreEqual(SceneNames.Shipyard, SceneManager.GetActiveScene().name);
            StringAssert.Contains("The solar wings need room to unfold", Status());
        }

        [UnityTest]
        public IEnumerator AWingMovedWhileTheRefitWaitsIsJudgedFirst([Values] bool handle)
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return MoorMochi();
            var cash = Cash(World);
            yield return OpenBay();
            SwapHold();
            using var requests = World.CreateEntityQuery(typeof(ShipRefit));
            yield return MoveWingWhileLeaving(handle, Back, () =>
            {
                Assert.IsTrue(requests.IsEmpty, "Refitted as held");
                Answer();
                Assert.AreEqual(cash, Cash(World), "Paid for as held");
            });
            Answer();
            Assert.IsTrue(requests.IsEmpty, "Refitted with the wings as they were judged before");
            Assert.AreEqual(cash, Cash(World));
            StringAssert.Contains("The solar wings need room to unfold", Status());
        }

        // Picked up and put back where it was, the wing leaves the design that was judged, and the ship leaves.
        [UnityTest]
        public IEnumerator AWingPickedUpAndPutBackStillLeaves()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            OpenDesign(ShipBlueprintTests.Mochi());
            yield return MoveWingWhileLeaving(false, Vector3.zero, () => Assert.AreEqual(0, Launches(), "Launched as held"));
            yield return Within(10, () => Launches() == 1 || SceneManager.GetActiveScene().name == SceneNames.SampleScene);
            yield return EnterOrbit();
        }

        // The lighter clay of the design before may take long. The design on the bench leaves without it, whole, and the
        // yard closes behind it without waiting either.
        [UnityTest]
        public IEnumerator AShipLeavesWhileTheLighterClayOfTheDesignBeforeIsStillMade()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            OpenDesign(ShipBlueprintTests.Mochi());
            var surface = Hidden<ClaySurface>("_surface");
            yield return Within(10, () => ClayMeshTests.Reducing(surface));
            using var held = new HeldReduction(surface);
            var design = ShipLaunchTests.Traveller();
            OpenDesign(design);
            Press("launch");
            yield return Within(10, () => Launches() == 1);
            var mesh = GameObject.Find("SDF shell").GetComponent<MeshFilter>().sharedMesh;
            ClayMeshTests.WithWhole(ShipClay.Build(design),
                whole => Assert.AreEqual(whole.vertexCount, mesh.vertexCount, "Left with other clay than the whole"));
            yield return EnterOrbit();
            Assert.IsTrue(held.Held, "The yard waited for the lighter clay of the design before");
            yield return SpaceJunkyardTests.AwaitChange(() => ClaySurface.Undelivered == 0);
            Assert.IsTrue(held.Held, "The ship's lighter clay waited for that of the design before");
            ClayMeshTests.WithLight(ShipClay.Build(design),
                light => Assert.AreEqual(BigShipTests.Fingerprint(light), BigShipTests.Fingerprint(mesh)));
        }

        [UnityTest]
        public IEnumerator ACancelledRefitDoesNotWaitForItsLighterClay()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return MoorMochi();
            yield return OpenBay();
            yield return Settle();
            SwapHold();
            var surface = Hidden<ClaySurface>("_surface");
            yield return Within(10, () => ClayMeshTests.Reducing(surface));
            using var held = new HeldReduction(surface);
            Press("cancel");
            yield return LeaveBay();
            Assert.IsTrue(held.Held, "Leaving waited for the lighter clay");
        }

        // Presses launch once the design is judged and only its clay is still being built, takes the front wing while that is
        // made, moves it by this much and holds it until it is done, checks, and lets go.
        private IEnumerator MoveWingWhileLeaving(bool handle, Vector3 by, System.Action whileHeld)
        {
            var wing = _yard.Draft.Blueprint.Parts.FindLastIndex(part => part.Id == ShipClay.Wing);
            var home = Part(wing).Position;
            Choose(home);
            if (handle)
            {
                Press("offset");
            }
            yield return Settle();
            yield return null;
            yield return null;
            var revision = _yard.Draft.Revision;
            AwaitClay();
            Press("launch");
            var surface = Hidden<ClaySurface>("_surface");
            yield return Within(10, () => ClayMeshTests.Building(surface));
            var from = handle ? Arrow(0) : Spot(home);
            var to = from + (At(home + by) - At(home));
            Touch(0, from, TouchPhase.Began);
            Touch(0, to, TouchPhase.Moved);
            if (by != Vector3.zero)
            {
                Assert.Greater(Vector3.Dot(Part(wing).Position - home, by.normalized), by.magnitude / 2, "The wing did not follow");
            }
            else
            {
                Assert.AreEqual(revision, _yard.Draft.Revision, "Taking the wing changed the design");
            }
            yield return Within(10, () => !ClayMeshTests.Building(surface));
            for (var frame = 0; frame < 10; frame++)
            {
                yield return null;
                whileHeld();
            }
            Touch(0, to, TouchPhase.Ended);
            if (by != Vector3.zero)
            {
                yield return Settle();
                yield return null;
            }
        }

        // The design passed its check, and its clay is built again, as after an edit whose check was quicker.
        private void AwaitClay()
        {
            Assert.IsTrue(_yard.Settled);
            typeof(Shipyard).GetField("_dirty", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_yard, true);
        }
    }
}
