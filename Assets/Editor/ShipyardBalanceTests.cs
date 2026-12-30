using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator TappingTheBalanceErrorRevealsAndHidesMarksInOff()
        {
            yield return new EnterPlayMode();
            var old = YardBalanceMode.Read();
            var reduced = UiMotion.Reduced;
            try
            {
                YardBalanceMode.Store(YardBalanceMode.Visibility.Off);
                UiMotion.Reduced = true;
                yield return OpenYard();
                var design = ShipBlueprintTests.Mochi();
                design.Parts.RemoveAt(2);
                OpenDesign(design);
                yield return Settle();
                var marks = Hidden<YardBalanceMarks>("_balanceMarks").Root;
                var error = _root.Q(className: "message-focus");
                Assert.IsNotNull(error);
                Assert.IsFalse(marks.activeSelf);

                Press("launch");
                yield return null;
                yield return null;
                var at = error.worldBound.center;
                Assert.IsTrue(error.Contains(_root.panel.Pick(at)));
                Touch(0, at, TouchPhase.Began);
                Touch(0, at, TouchPhase.Ended);
                yield return null;
                Assert.IsTrue(marks.activeSelf);
                Assert.AreEqual(YardBalanceMode.Visibility.Off, YardBalanceMode.Read());
                SubmitBalanceError(error);
                yield return null;
                Assert.IsFalse(marks.activeSelf);

                Press("balance");
                yield return null;
                Assert.IsTrue(marks.activeSelf, "Tools mode holds the picture while the error stands");
            }
            finally
            {
                UiMotion.Reduced = reduced;
                YardBalanceMode.Store(old);
            }
        }

        private static void SubmitBalanceError(VisualElement error)
        {
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = error;
            error.SendEvent(submit);
        }

        [UnityTest]
        public IEnumerator BalanceButtonCyclesAndDoesNotCatchTheBench()
        {
            yield return new EnterPlayMode();
            var old = YardBalanceMode.Read();
            var reduced = UiMotion.Reduced;
            try
            {
                YardBalanceMode.Store(YardBalanceMode.Visibility.Tools);
                UiMotion.Reduced = true;
                yield return OpenYard();
                LoadMochi();
                yield return Settle();

                var button = _root.Q<Button>("balance");
                var marks = Hidden<YardBalanceMarks>("_balanceMarks").Root;
                var sign = _root.Q(className: "balance-picture");
                Assert.IsFalse(marks.activeSelf);
                Assert.AreEqual("Balance: when using tools", button.tooltip);
                Press("balance");
                Assert.AreEqual("Balance: always", button.tooltip);
                Assert.AreEqual(button.tooltip, _root.Q<Label>("name-tip").text);
                Assert.IsNotNull(button.Q(className: "balance-always"));
                Assert.AreSame(sign, button.Q(className: "balance-picture"));
                yield return null;
                Assert.IsTrue(marks.activeSelf);
                Assert.IsNull(marks.GetComponentInChildren<Collider>());
                Assert.AreSame(_root.Q("space"), _root.panel.Pick(At(marks.transform.localPosition)));

                Press("balance");
                Assert.AreEqual("Balance: off", button.tooltip);
                Choose(Part(1).Position);
                yield return null;
                Assert.IsFalse(marks.activeSelf, "Off even with a part selected");
                Press("balance");
                Assert.AreEqual("Balance: when using tools", button.tooltip);
                yield return null;
                Assert.IsTrue(marks.activeSelf, "Tools mode sees the selection");
                Press("offset");
                yield return null;
                Assert.IsTrue(Hidden<YardGizmo>("_gizmo").Visible);
                Assert.IsTrue(marks.activeSelf, "The handles and marks are drawn together");
            }
            finally
            {
                UiMotion.Reduced = reduced;
                YardBalanceMode.Store(old);
            }
        }
    }
}
