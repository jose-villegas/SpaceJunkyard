using System.Collections;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    // What happens between a tap on a card and the part on the ship.
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator TappedPartsWaitInLineAndUndoTakesTheNewestBack()
        {
            yield return OpenTapYard();
            var start = Count();
            TapOnly("tank.standard");
            TapOnly("hold.standard");
            TapOnly("frame.beam");
            Assert.AreEqual(start, Count(), "The search goes on beside the game");
            Press("undo");
            yield return Within(5, () => !_yard.Placing);
            Assert.AreEqual(start + 2, Count());
            Assert.AreEqual("tank.standard", Part(start).Id);
            Assert.AreEqual("hold.standard", Part(start + 1).Id);
            Press("undo");
            Press("undo");
            Assert.AreEqual(start, Count(), "Each is an undo step of its own");
        }

        [UnityTest]
        public IEnumerator AChangedShipIsSearchedAgainAndAnotherOneForgetsTheTap()
        {
            yield return OpenTapYard();
            var start = Count();
            TapOnly("tank.standard");
            _yard.Draft.Remove(start - 1);
            yield return Within(5, () => !_yard.Placing);
            Assert.AreEqual(start, Count());
            Assert.AreEqual("tank.standard", Part(start - 1).Id);

            TapOnly("tank.standard");
            Hands("ResetDraft");
            Assert.IsFalse(_yard.Placing);
            var left = Count();
            yield return null;
            yield return null;
            Assert.AreEqual(left, Count());
        }

        [UnityTest]
        public IEnumerator SaveWaitsForTheTappedPart()
        {
            yield return OpenTapYard();
            var start = Count();
            TapOnly("tank.standard");
            Press("save");
            yield return Within(5, () => !_yard.Placing);
            Assert.AreEqual("Design saved", Status());
            Hands("ResetDraft");
            OpenSaved();
            Assert.AreEqual(start + 1, Count());
        }

        private IEnumerator OpenTapYard()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            OpenDesign(ShipBlueprintTests.Mochi());
        }

        // As a finger does, without waiting for the part.
        private void TapOnly(string module)
        {
            var center = _root.Q(module).worldBound.center;
            Touch(0, center, TouchPhase.Began);
            Touch(0, center, TouchPhase.Ended);
            Assert.IsTrue(_yard.Placing, module);
        }
    }
}
