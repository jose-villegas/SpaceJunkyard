using System.Collections;
using System.Reflection;
using NUnit.Framework;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Presentation.Yard.Checks;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.World.Ships;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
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
                yield return Within(3, () => CommonArrowDrawn(screen, image));
                Assert.IsTrue(BalanceMark("shaft").GetComponent<Renderer>().enabled);
                // It has its colour before it has grown to its length.
                yield return Within(3, () => BalanceMark("tip").localPosition.magnitude + BalanceMark("tip").localScale.x / 2 -
                    YardBalanceMarks.BallSize / 2 > YardBalanceMarks.BallSize);

                var opposed = ShipBlueprintTests.Mochi();
                opposed.Parts[2].Rotation = Quaternion.Euler(0, 180, 0) * opposed.Parts[2].Rotation;
                OpenDesign(opposed);
                yield return Settle();
                yield return Within(3, () => OpposingArrowDrawn(screen, image));
            }
            finally
            {
                PutPhoneAway(screen);
                UnityEngine.Object.Destroy(screen);
                UnityEngine.Object.Destroy(image);
                YardBalanceMode.Store(old);
            }
        }

        private bool CommonArrowDrawn(RenderTexture screen, Texture2D image)
        {
            ReadBalanceScreen(screen, image);
            return IsMint(MarkPixel(image, BalanceMark("shaft").position)) &&
                IsMint(MarkPixel(image, BalanceMark("tip").position));
        }

        private bool OpposingArrowDrawn(RenderTexture screen, Texture2D image)
        {
            var opposing = BalanceMark("Unbalanced thrust");
            if (!opposing.gameObject.activeSelf)
            {
                return false;
            }
            var vertices = opposing.GetComponent<MeshFilter>().sharedMesh.vertices;
            if (vertices.Length < 8)
            {
                return false;
            }
            ReadBalanceScreen(screen, image);
            var shaft = opposing.TransformPoint((vertices[0] + vertices[2]) / 2);
            var tip = opposing.TransformPoint((vertices[4] + vertices[6]) / 2);
            return IsCoral(MarkPixel(image, shaft)) && IsCoral(MarkPixel(image, tip));
        }

        private Color MarkPixel(Texture2D picture, Vector3 world)
        {
            var point = _camera.WorldToViewportPoint(world);
            return picture.GetPixel(Mathf.RoundToInt(point.x * picture.width), Mathf.RoundToInt(point.y * picture.height));
        }

        private static bool IsMint(Color pixel) => pixel.g > 0.62f && pixel.b > 0.55f && pixel.r < 0.50f;
        private static bool IsCoral(Color pixel) => pixel.r > 0.72f && pixel.g > 0.32f && pixel.g < 0.63f && pixel.b > 0.37f;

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

                SubmitBalanceError(error);
                Press("balance");
                yield return null;
                Assert.IsTrue(marks.activeSelf, "Tools mode holds the picture while the error stands");
                Press("balance");
                Press("balance");
                yield return null;
                Assert.IsFalse(marks.activeSelf, "Off after cycling clears the override");
                SubmitBalanceError(error);
                yield return null;
                Assert.IsTrue(marks.activeSelf);
                SelectPart("drive.booster");
                Press("remove");
                yield return Settle();
                yield return null;
                Assert.IsFalse(marks.activeSelf, "The balance error ended when the last engine was removed");
            }
            finally
            {
                UiMotion.Reduced = reduced;
                YardBalanceMode.Store(old);
            }
        }

        [UnityTest]
        public IEnumerator ReplacingAndUndoingADesignNeverShowsTheEarlierBalanceWhileChecking()
        {
            yield return new EnterPlayMode();
            var old = YardBalanceMode.Read();
            try
            {
                YardBalanceMode.Store(YardBalanceMode.Visibility.Always);
                yield return OpenYard();
                LoadMochi();
                yield return Settle();
                var preview = Hidden<YardBalancePreview>("_balancePreview");
                Assert.IsTrue(preview.HasAnswer && preview.Balance.Flies);
                var gate = HoldCheck(true);
                var engineLess = ShipBlueprintTests.Mochi();
                engineLess.Parts.RemoveAll(part => part.Id == "drive.booster");
                OpenDesign(engineLess);
                yield return null;
                AssertSameCheck(gate);
                Assert.IsFalse(preview.HasAnswer, "An old answer cannot draw through the new ball");
                Assert.IsFalse(BalanceMark("shaft").GetComponent<Renderer>().enabled);
                Press("undo");
                yield return null;
                AssertSameCheck(gate);
                Assert.IsFalse(preview.HasAnswer, "Undo still needs the current draft's check");
                Assert.IsFalse(BalanceMark("shaft").GetComponent<Renderer>().enabled, "The push of the other ship is gone");
                Gate.Set();
                yield return Settle();
                Assert.IsTrue(preview.HasAnswer && preview.Balance.Flies);
            }
            finally
            {
                Gate.Set();
                YardBalanceMode.Store(old);
            }
        }

        [UnityTest]
        public IEnumerator DraggingAPartNeverDropsTheArrow()
        {
            yield return new EnterPlayMode();
            var old = YardBalanceMode.Read();
            var reduced = UiMotion.Reduced;
            var holding = typeof(Shipyard).GetField("_holding", BindingFlags.Instance | BindingFlags.NonPublic);
            try
            {
                YardBalanceMode.Store(YardBalanceMode.Visibility.Always);
                yield return OpenYard();
                LoadMochi();
                yield return Settle();
                var preview = Hidden<YardBalancePreview>("_balancePreview");
                var draft = _yard.Draft;
                var tank = draft.Blueprint.Parts.FindIndex(part => part.Id == "tank.standard");
                var from = draft.Blueprint.Parts[tank].Position;
                var rotation = draft.Blueprint.Parts[tank].Rotation;
                holding.SetValue(_yard, true);
                draft.Begin();
                foreach (var still in new[] { false, true })
                {
                    UiMotion.Reduced = still;
                    for (var move = 0; move < 6; move++)
                    {
                        // Far enough each time for the last answer not to fit any more.
                        draft.Place(tank, from + Vector3.down * (0.3f * (1 + move % 2)), rotation);
                        var end = Time.realtimeSinceStartup + 5;
                        for (var frame = 0; frame == 0 || !preview.HasAnswer; frame++)
                        {
                            yield return null;
                            Assert.IsTrue(frame > 0 || !preview.HasAnswer, $"Move {move} needs a new answer");
                            Assert.Less(Time.realtimeSinceStartup, end, $"No answer for move {move}");
                            Assert.IsTrue(BalanceMark("shaft").GetComponent<Renderer>().enabled, $"Gone in frame {frame} of move {move}, still {still}");
                            Assert.Greater(BalanceMark("tip").localPosition.magnitude, YardBalanceMarks.BallSize, $"Short in frame {frame}");
                        }
                    }
                }
            }
            finally
            {
                if (_yard != null)
                {
                    holding.SetValue(_yard, false);
                }
                UiMotion.Reduced = reduced;
                YardBalanceMode.Store(old);
            }
        }

        [Test]
        public void ADragDiscardsTheAnswerForAnEarlierBalancedPose()
        {
            var catalog = ShipBlueprintTests.Catalog();
            var draft = new ShipDraft(catalog, ShipBlueprintTests.Mochi());
            using var preview = new YardBalancePreview(catalog);
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var worker = typeof(YardBalancePreview).GetField("_worker", hidden);
            var blocked = default(JobHandle);
            Gate.Reset();
            try
            {
                preview.Show(draft, default, true, true, null);
                blocked = new GateJob().Schedule((JobHandle)worker.GetValue(preview));
                worker.SetValue(preview, blocked);
                JobHandle.ScheduleBatchedJobs();
                var engine = draft.Blueprint.Parts[2];
                draft.Begin();
                draft.Place(2, engine.Position, Quaternion.Euler(0, 180, 0) * engine.Rotation);
                preview.Show(draft, default, true, false, null);
                Assert.IsFalse(preview.HasAnswer);
                Gate.Set();
                blocked.Complete();
                preview.Show(draft, default, true, false, null);
                Assert.IsFalse(preview.HasAnswer, "The finished search was for the pre-drag engines");
                Assert.IsFalse(preview.Balance.Flies);
            }
            finally
            {
                Gate.Set();
                blocked.Complete();
            }
        }

        private static void SubmitBalanceError(VisualElement error)
        {
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = error;
            error.SendEvent(submit);
        }

        [UnityTest]
        public IEnumerator LiveHoldAtTheBalanceLimitDoesNotDismissTheErrorOverride()
        {
            yield return new EnterPlayMode();
            var old = YardBalanceMode.Read();
            var reduced = UiMotion.Reduced;
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var holding = typeof(Shipyard).GetField("_holding", hidden);
            try
            {
                YardBalanceMode.Store(YardBalanceMode.Visibility.Off);
                UiMotion.Reduced = true;
                yield return OpenYard();
                var design = ShipBlueprintTests.Mochi("hold.large");
                design.Parts.RemoveAt(2);
                design.Parts[1].Position = new Vector3(1.74f, -0.20f, -0.22f);
                var good = new Vector3(1.43f, -0.14f, 0.82f);
                var bad = good + Vector3.forward * 0.035f;
                design.Parts[^1].Position = bad + Vector3.forward * 0.1f;
                OpenDesign(design);
                yield return Settle();
                Assert.IsTrue(Hidden<ShipInspection>("_inspection").Unbalanced);
                var error = _root.Q(className: "message-focus");
                Assert.IsNotNull(error);
                SubmitBalanceError(error);
                yield return null;

                var preview = Hidden<YardBalancePreview>("_balancePreview");
                var draft = _yard.Draft;
                var hold = draft.Blueprint.Parts.Count - 1;
                var rotation = draft.Blueprint.Parts[hold].Rotation;
                holding.SetValue(_yard, true);
                draft.Begin();
                Assert.IsTrue(draft.Place(hold, good, rotation));
                yield return Within(3, () => preview.HasAnswer && preview.Balance.Flies);
                var balanced = preview.Mass;
                Assert.IsTrue(draft.Place(hold, bad, rotation));
                yield return null;
                Assert.IsFalse(preview.Mass.ShiftedFrom(balanced, 0.02), "The move crosses the limit within the drawing tolerance");
                Assert.IsTrue(preview.HasAnswer && preview.Balance.Flies, "The nearby live result can still be drawn");
                Assert.IsTrue(Hidden<bool>("_balanceOverride"), "A live result must not end the temporary reveal");
                Assert.IsTrue(BalanceMark("ball").gameObject.activeInHierarchy);

                draft.End();
                holding.SetValue(_yard, false);
                typeof(Shipyard).GetMethod("Refresh", hidden).Invoke(_yard, null);
                yield return Settle();
                Assert.IsTrue(Hidden<ShipInspection>("_inspection").Unbalanced);
                Assert.IsTrue(Hidden<bool>("_balanceOverride"), "The settled error keeps its reveal");

                draft.Begin();
                Assert.IsTrue(draft.Place(hold, good, rotation));
                draft.End();
                typeof(Shipyard).GetMethod("Refresh", hidden).Invoke(_yard, null);
                yield return Settle();
                Assert.IsFalse(Hidden<ShipInspection>("_inspection").Unbalanced);
                Assert.IsFalse(Hidden<bool>("_balanceOverride"), "A settled successful repair ends the reveal");
            }
            finally
            {
                if (_yard != null)
                {
                    holding.SetValue(_yard, false);
                }
                UiMotion.Reduced = reduced;
                YardBalanceMode.Store(old);
            }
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
                Assert.AreEqual(button.tooltip, _root.Q<Label>("name-tip").text);
                Choose(Part(1).Position);
                yield return null;
                Assert.IsFalse(marks.activeSelf, "Off even with a part selected");
                Press("balance");
                Assert.AreEqual("Balance: when using tools", button.tooltip);
                Assert.AreEqual(button.tooltip, _root.Q<Label>("name-tip").text);
                yield return null;
                Assert.IsTrue(marks.activeSelf, "Tools mode sees the selection");
                Press("offset");
                yield return null;
                Assert.IsTrue(Hidden<YardGizmo>("_gizmo").Visible);
                Assert.IsTrue(marks.activeSelf, "The handles and marks are drawn together");

                // Each state was named once.
                var tip = _root.Q("name-tip");
                yield return Within(5, () => !tip.ClassListContains("shown"));
                for (var state = 0; state < 3; state++)
                {
                    Press("balance");
                    Assert.IsFalse(tip.ClassListContains("shown"), button.tooltip);
                }
                // Whoever asked for the name and then presses never reads the state that is over.
                for (var state = 0; state < 3; state++)
                {
                    KeysTo(button);
                    Assert.IsTrue(tip.ClassListContains("shown"));
                    Press("balance");
                    Assert.IsTrue(!tip.ClassListContains("shown") || ((Label)tip).text == button.tooltip, $"{((Label)tip).text} beside {button.tooltip}");
                }
            }
            finally
            {
                UiMotion.Reduced = reduced;
                YardBalanceMode.Store(old);
            }
        }
    }
}
