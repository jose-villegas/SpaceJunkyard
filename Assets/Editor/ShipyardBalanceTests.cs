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
        public IEnumerator AlwaysDrawsBalancedMarksWithoutASelection()
        {
            yield return new EnterPlayMode();
            var old = YardBalanceMode.Read();
            var screen = new RenderTexture(900, 506, 24);
            var image = new Texture2D(screen.width, screen.height, TextureFormat.RGB24, false);
            try
            {
                YardBalanceMode.Store(YardBalanceMode.Visibility.Always);
                yield return OpenYard();
                yield return UsePhone(screen);
                LoadMochi();
                yield return Settle();
                var preview = Hidden<YardBalancePreview>("_balancePreview");
                Assert.AreEqual(-1, Hidden<int>("_selected"));
                Assert.IsTrue(preview.HasAnswer && preview.Balance.Flies);
                Assert.IsNotNull(BalanceMark("ball").GetComponent<Renderer>().sharedMaterial.mainTexture);
                yield return Within(3, () => HasBalancePixels(screen, image));
                Assert.IsTrue(BalanceMark("shaft").GetComponent<Renderer>().enabled);
                var reach = BalanceMark("tip").localPosition.magnitude + BalanceMark("tip").localScale.x / 2;
                Assert.Greater(reach - YardBalanceMarks.BallSize / 2, YardBalanceMarks.BallSize);
            }
            finally
            {
                PutPhoneAway(screen);
                UnityEngine.Object.Destroy(screen);
                UnityEngine.Object.Destroy(image);
                YardBalanceMode.Store(old);
            }
        }

        private Transform BalanceMark(string name)
        {
            return Hidden<YardBalanceMarks>("_balanceMarks").Root.transform.Find(name);
        }

        // Sample well inside each quadrant, away from the rim and the dot/cross at the middle.
        private bool HasBalancePixels(RenderTexture screen, Texture2D image)
        {
            var ball = BalanceMark("ball");
            if (!ball.gameObject.activeInHierarchy)
            {
                return false;
            }
            var point = _camera.WorldToViewportPoint(ball.position);
            var center = new Vector2(point.x * screen.width, point.y * screen.height);
            var step = Mathf.RoundToInt(ball.lossyScale.x * screen.height / (8 * _camera.orthographicSize));
            if (point.z <= 0 || step < 1 || center.x < step || center.y < step ||
                center.x + step >= screen.width || center.y + step >= screen.height)
            {
                return false;
            }
            ReadBalanceScreen(screen, image);
            var (x, y) = (Mathf.RoundToInt(center.x), Mathf.RoundToInt(center.y));
            var dark = new Vector2(image.GetPixel(x + step, y + step).grayscale, image.GetPixel(x - step, y - step).grayscale);
            var light = new Vector2(image.GetPixel(x - step, y + step).grayscale, image.GetPixel(x + step, y - step).grayscale);
            return IsQuartered(dark, light) || IsQuartered(light, dark);
        }

        private static bool IsQuartered(Vector2 dark, Vector2 light)
        {
            return Mathf.Max(dark.x, dark.y) < 0.33f && Mathf.Min(light.x, light.y) > 0.55f;
        }

        private static void ReadBalanceScreen(RenderTexture screen, Texture2D image)
        {
            var active = RenderTexture.active;
            try
            {
                RenderTexture.active = screen;
                image.ReadPixels(new Rect(0, 0, screen.width, screen.height), 0, 0);
            }
            finally
            {
                RenderTexture.active = active;
            }
        }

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
