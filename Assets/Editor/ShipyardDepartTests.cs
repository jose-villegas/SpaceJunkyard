using System.Collections;
using System.Reflection;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Ships;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace SpaceJunkyard.Tests
{
    // A ship that only waits for its lighter clay leaves as it was judged, or not at all.
    public partial class ShipyardTests
    {
        // Slid sideways, the wings no longer have room to unfold. Wings are not clay, so the clay does not change.
        private static readonly Vector3 Sideways = new(0, 0, 0.6f);

        [UnityTest]
        public IEnumerator AWingMovedWhileTheLaunchWaitsIsJudgedFirst([Values] bool handle)
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            OpenDesign(ShipBlueprintTests.Mochi());
            yield return MoveWingsWhileLeaving(handle, Sideways, () => Assert.AreEqual(0, Launches(), "Launched as held"));
            Assert.AreEqual(0, Launches(), "Launched with the wings as they were judged before");
            Assert.AreEqual("Shipyard", SceneManager.GetActiveScene().name);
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
            yield return MoveWingsWhileLeaving(handle, Sideways, () =>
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

        // Picked up and put back where they were, the wings are the design that was judged, and the ship leaves.
        [UnityTest]
        public IEnumerator AWingPickedUpAndPutBackStillLeaves()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            OpenDesign(ShipBlueprintTests.Mochi());
            yield return MoveWingsWhileLeaving(false, Vector3.zero, () => Assert.AreEqual(0, Launches(), "Launched as held"));
            yield return Within(10, () => Launches() == 1 || SceneManager.GetActiveScene().name == "SampleScene");
        }

        // Presses launch once the design is judged and only its lighter clay is still to come, takes the wings while
        // that is made, moves them by this much and holds them until it is done, checks, and lets go.
        private IEnumerator MoveWingsWhileLeaving(bool handle, Vector3 by, System.Action whileHeld)
        {
            var wings = _yard.Draft.Blueprint.Parts.FindIndex(part => part.Id == ShipClay.Wings);
            var home = Part(wings).Position;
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
            yield return Within(10, () => ClayMeshTests.Reducing(surface));
            var from = handle ? Arrow(2) : Spot(home);
            var to = from + (At(home + by) - At(home));
            Touch(0, from, TouchPhase.Began);
            Touch(0, to, TouchPhase.Moved);
            if (by != Vector3.zero)
            {
                Assert.Greater(Vector3.Dot(Part(wings).Position - home, by.normalized), by.magnitude / 2, "The wings did not follow");
            }
            else
            {
                Assert.AreEqual(revision, _yard.Draft.Revision, "Taking the wings changed the design");
            }
            yield return Within(10, () => !ClayMeshTests.Reducing(surface));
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
