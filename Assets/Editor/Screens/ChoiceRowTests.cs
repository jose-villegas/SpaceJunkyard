using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.Menu;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Skin;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Tests.UI.Skin;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Tests.Screens
{
    // One lump lies under the choice of each row and slides to the next one, while the choice itself counts at once.
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator Yard_TheLumpSlidesToTheChosenTool()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var hud = Hidden<ShipyardHud>("_hud");
            var row = new LumpRow(Field<ChoiceRow>(hud, "_tools"), _root.Q("modes"), true, Modes);
            Assert.IsFalse(row.Choice.Running, "A yard that opens shows its tool without motion");
            yield return LayoutSettles();
            row.CheckRest(0, "opened");
            row.CheckWays();

            Listen();
            var moves = 0;
            foreach (var part in row.Buttons.Append(row.Element))
            {
                part.RegisterCallback<GeometryChangedEvent>(_ => moves++);
            }
            Tap("turn");
            AssertMode("turn");
            Assert.AreEqual(1, Count("Tap"), "Heard at once");
            Assert.IsTrue(row.Choice.Running, "Only the lump is on its way");
            yield return Within(5, () => !row.Choice.Running);
            Assert.AreEqual(0, moves, "No layout on the way");
            yield return LayoutSettles();
            row.CheckRest(2, "slid");
            Tap("turn");
            Assert.IsFalse(row.Choice.Running, "Already there");
            yield return Within(5, () => row.Buttons[2].style.scale.keyword != StyleKeyword.Null);
            yield return PressRested(row, 2);
            row.CheckRest(2, "tapped again");
            yield return CheckPresses(row, 2, 0);

            hud.Lock(true);
            yield return Seconds(0.4f);
            row.CheckLocked();
            hud.Lock(false);
            yield return Seconds(0.4f);

            UiMotion.Reduced = true;
            try
            {
                Press("place");
                Assert.IsFalse(row.Choice.Running, "Less motion");
                yield return LayoutSettles();
                row.CheckRest(0, "less motion");
            }
            finally
            {
                UiMotion.Reduced = false;
            }
        }

        [UnityTest]
        public IEnumerator Flight_TheLumpSlidesToTheChosenSpeed_AlsoWhileTimeStandsStill()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit(false);
            var row = SpeedRow();
            Assert.IsFalse(row.Choice.Running, "A flight that opens shows its speed without motion");
            yield return OpenTime();
            yield return LayoutSettles();
            row.CheckRest(1, "opened");
            row.CheckWays();

            Tap("speed-20");
            yield return Within(5, () => row.Buttons[2].ClassListContains("chosen"));
            Assert.IsTrue(row.Choice.Running, "Only the lump is on its way");
            yield return Within(5, () => !row.Choice.Running);
            yield return LayoutSettles();
            row.CheckRest(2, "faster");
            Time.timeScale = 0;
            try
            {
                Tap("pause");
                yield return Within(5, () => row.Buttons[0].ClassListContains("chosen"));
                Assert.IsTrue(row.Choice.Running);
                yield return Within(5, () => !row.Choice.Running);
            }
            finally
            {
                Time.timeScale = 1;
            }
            yield return LayoutSettles();
            row.CheckRest(0, "stopped");
            yield return CheckPresses(row, 0, 3);
            _root.Q("simulation-panel").SetEnabled(false);
            yield return Seconds(0.3f);
            row.CheckLocked();
            _root.Q("simulation-panel").SetEnabled(true);

            // The number keys work while the strip is closed.
            var bridge = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SalvageHudSystem>();
            yield return OpenTime(false);
            bridge.RequestSpeed(120);
            yield return Within(5, () => row.Buttons[3].ClassListContains("chosen"));
            Assert.IsFalse(row.Choice.Running, "Nobody sees it");
            yield return OpenTime();
            Assert.IsFalse(row.Choice.Running, "Nothing to catch up with");
            yield return LayoutSettles();
            row.CheckRest(3, "opened again");

            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            try
            {
                yield return UseFlightScreen(("Small Android", 1280, 720, 320, 0, 130), resources);
                yield return OpenTime();
                yield return LayoutSettles();
                row.CheckRest(3, "another size");
                row.CheckWays();
            }
            finally
            {
                GameObject.Find("Commands").GetComponent<UIDocument>().panelSettings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(null);
            }
        }

        // The ring around the speed that a stopped time goes on with.
        [UnityTest]
        public IEnumerator Flight_TheRingKeepsClearOfTheLump()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit(false);
            yield return OpenTime();
            var row = SpeedRow();
            for (var speed = 1; speed < row.Buttons.Length; speed++)
            {
                Tap(row.Buttons[speed].name);
                yield return Within(5, () => row.Buttons[speed].ClassListContains("chosen"));
                yield return Within(5, () => !row.Choice.Running);
                Tap("pause");
                yield return CheckRing(row, speed, 0);
                Tap(row.Buttons[speed].name);
                yield return CheckRing(row, speed, speed);
                Tap("pause");
                yield return CheckRing(row, speed, 0);
                // Over it to a faster one, or from the fastest to one before it.
                var other = speed == row.Buttons.Length - 1 ? 1 : speed + 1;
                Tap(row.Buttons[other].name);
                yield return CheckRing(row, speed, other);
            }

            var bridge = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SalvageHudSystem>();
            yield return OpenTime(false);
            bridge.RequestPause(true);
            yield return Within(5, () => row.Buttons[0].ClassListContains("chosen"));
            yield return Pass(0.3f);
            SpaceJunkyardTests.Submit(_root.Q<Button>("time-toggle"));
            yield return null;
            yield return null;
            Assert.AreEqual(1, row.Ring(1), "It just stands there when the speeds open");
            yield return CheckRingFade(row.Element);
        }

        // Until the lump lies on the chosen place, and the ring around another is there or gone.
        private static IEnumerator CheckRing(LumpRow row, int place, int chosen)
        {
            var name = $"{row.Buttons[place].name} with {row.Buttons[chosen].name} chosen";
            var comes = chosen == 0;
            yield return Within(5, () => row.Buttons[chosen].ClassListContains("chosen"));
            Assert.AreEqual(comes, row.Buttons[place].ClassListContains("next"), $"{name}: known at once");
            var last = row.Ring(place);
            var first = true;
            var patience = new Patience(5);
            while (row.Choice.Running || !Mathf.Approximately(row.Ring(place), comes ? 1 : 0))
            {
                patience.Check(name);
                var before = Time.realtimeSinceStartupAsDouble;
                yield return null;
                var seen = row.Ring(place);
                Assert.IsTrue(seen <= 0 || !row.LiesOver(place), $"{name}: across the lump");
                if (comes)
                {
                    Assert.GreaterOrEqual(seen, last, $"{name}: comes once");
                    if (first && Time.realtimeSinceStartupAsDouble - before < 0.1)
                    {
                        Assert.LessOrEqual(seen, 0.99f, $"{name}: pops up");
                    }
                    first &= seen <= 0;
                }
                else
                {
                    Assert.LessOrEqual(seen, last, $"{name}: goes once");
                }
                last = seen;
            }
        }

        private static IEnumerator CheckRingFade(VisualElement row)
        {
            // Without the lump changing its visibility, the ring's opacity must transition even if no intermediate frame is drawn.
            var host = new VisualElement();
            host.style.position = Position.Absolute;
            var ring = new VisualElement();
            ring.AddToClassList("next-ring");
            host.Add(ring);
            row.Add(host);
            var fading = false;
            ring.RegisterCallback<TransitionRunEvent>(evt => fading |= evt.stylePropertyNames.Contains(new StylePropertyName("opacity")));
            yield return null;
            yield return null;
            Assert.AreEqual(0, ring.resolvedStyle.opacity);
            host.AddToClassList("next");
            yield return Within(5, () => fading && ring.resolvedStyle.opacity == 1);
            host.RemoveFromHierarchy();
        }

        [UnityTest]
        public IEnumerator Settings_TheLumpGoesOnWhileItsChoiceLaysTheScreenOutAnew()
        {
            yield return new EnterPlayMode();
            yield return OpenMenu();
            try
            {
                SpaceJunkyardTests.Submit(_root.Q<Button>("settings"));
                yield return LayoutSettles();
                var launcher = Object.FindAnyObjectByType<Launcher>();
                var row = new LumpRow(Field<ChoiceRow>(Field<SettingsScreen>(launcher, "_settingsScreen"), "_size"), _root.Q("sizes"), false,
                    UiSize.Choices.Select(percent => $"size-{percent}").ToArray());
                Assert.IsFalse(row.Choice.Running, "Settings that open show the size without motion");
                row.CheckRest(0, "opened");
                row.CheckWays();
                yield return CheckPresses(row, 0, 1);

                var wide = row.Buttons[0].layout.width;
                Tap("size-130");
                Assert.IsTrue(row.Buttons[2].ClassListContains("selected"));
                Assert.IsTrue(row.Choice.Running, "Only the lump is on its way");
                var last = row.Middle;
                var frames = 0;
                while (row.Choice.Running)
                {
                    yield return null;
                    Assert.Less(++frames, 1000);
                    Assert.GreaterOrEqual(row.Middle, last - 0.01f, "It never jumps back, also in the new size");
                    row.CheckInside("on its way");
                    last = row.Middle;
                }
                yield return LayoutSettles();
                Assert.AreNotEqual(wide, row.Buttons[0].layout.width, "The screen is laid out anew");
                row.CheckRest(2, "slid");
            }
            finally
            {
                LeavePhone(null);
            }
        }

        [UnityTest]
        public IEnumerator Leaving_WhileTheLumpIsOnItsWay_LeavesNothingListening()
        {
            yield return new EnterPlayMode();
            for (var time = 0; time < 2; time++)
            {
                yield return FlyWithOrbit(false);
                Assert.Positive(RowsListening(), "The flight's rows");
                yield return OpenTime();
                var row = SpeedRow();
                row.Choice.Choose(3);
                Assert.IsTrue(row.Choice.Running);
                yield return OpenMenu();
                Assert.IsFalse(row.Choice.Running, "Gone with its flight");
                Assert.AreEqual(1, RowsListening(), "Only the menu's row");
            }
        }

        // A finger that only rests on another place chooses nothing. On the chosen one it bends the lump.
        private IEnumerator CheckPresses(LumpRow row, int chosen, int other)
        {
            Touch(0, row.Buttons[other].worldBound.center, TouchPhase.Began);
            yield return Pass(0.2f);
            Assert.AreNotEqual(StyleKeyword.Null, row.Buttons[other].style.scale.keyword, "The empty place gives way");
            row.CheckRest(chosen, "while another place is pressed");
            Touch(0, row.Buttons[other].worldBound.center, TouchPhase.Canceled);
            yield return PressRested(row, other);
            row.CheckRest(chosen, "nothing chosen");

            Touch(0, row.Buttons[chosen].worldBound.center, TouchPhase.Began);
            yield return Pass(0.2f);
            Assert.AreNotEqual(StyleKeyword.Null, row.Lump.style.scale.keyword, "The lump gives way");
            Assert.AreEqual(row.Buttons[chosen].style.scale.value, row.Lump.style.scale.value, "with its button");
            Assert.AreEqual(row.Buttons[chosen].style.transformOrigin.value, row.Lump.style.transformOrigin.value);
            Touch(0, row.Buttons[chosen].worldBound.center, TouchPhase.Canceled);
            yield return PressRested(row, chosen);
            row.CheckRest(chosen, "let go");
        }

        private static IEnumerator PressRested(LumpRow row, int pressed)
        {
            return Within(5, () => row.Buttons[pressed].style.scale.keyword == StyleKeyword.Null &&
                row.Lump.style.scale.keyword == StyleKeyword.Null);
        }

        private LumpRow SpeedRow()
        {
            var time = Field<TimeControls>(Object.FindAnyObjectByType<SalvageHud>(), "_time");
            return new LumpRow(Field<ChoiceRow>(time, "_choice"), _root.Q("speeds"), false,
                GameDynamics.Speeds.Select(speed => $"speed-{speed}").Prepend("pause").ToArray());
        }

        private IEnumerator OpenMenu()
        {
            var load = SceneManager.LoadSceneAsync(SceneNames.Launcher);
            yield return Within(60, () => load.isDone);
            _root = GameObject.Find("Launcher").GetComponent<UIDocument>().rootVisualElement;
            yield return Within(30, () => _root.Q("play").enabledInHierarchy);
        }

        private static int RowsListening()
        {
            var gave = typeof(ClayTouch).GetField("Gave", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(gave);
            return ((Delegate)gave.GetValue(null))?.GetInvocationList().Length ?? 0;
        }

        private static T Field<T>(object owner, string name)
        {
            var field = owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, name);
            return (T)field.GetValue(owner);
        }

        // One of the rows, as it is seen.
        private sealed class LumpRow
        {
            private const float Step = 0.01f;
            // From one frame to the next at this step, for each point of the way and each point of the lump's width.
            private const float FastestWay = 0.11f;
            private const float FastestStretch = 0.05f;

            internal readonly ChoiceRow Choice;
            internal readonly VisualElement Element;
            internal readonly Button[] Buttons;
            internal readonly VisualElement Lump;
            private readonly VisualElement _slide;
            // Whether its signs are pictures rather than words.
            private readonly bool _pictures;

            internal float Middle => (Seen.Left + Seen.Right) / 2 / Element.layout.width;

            // Where the lump's edges are in the row and how high it is, worked out from what it was told.
            private (float Left, float Right, float Height) Seen
            {
                get
                {
                    var style = _slide.style;
                    var width = style.width.value.value;
                    var middle = style.left.value.value + width / 2;
                    if (style.translate.keyword != StyleKeyword.Null)
                    {
                        middle += style.translate.value.x.value;
                    }
                    var scale = style.scale.keyword == StyleKeyword.Null ? Vector3.one : style.scale.value.value;
                    return (middle - width * scale.x / 2, middle + width * scale.x / 2, scale.y);
                }
            }

            internal LumpRow(ChoiceRow choice, VisualElement element, bool pictures, string[] names)
            {
                Choice = choice;
                Element = element;
                Buttons = names.Select(name => element.Q<Button>(name)).ToArray();
                CollectionAssert.AllItemsAreNotNull(Buttons);
                _slide = element.Q(className: "choice-slide");
                Lump = element.Q(className: "choice-lump");
                _pictures = pictures;
                Assert.AreEqual(0, element.IndexOf(_slide), "It lies under the signs");
            }

            // How much of the ring around a speed is seen.
            internal float Ring(int place)
            {
                var ring = Buttons[place].Q(className: "next-ring").resolvedStyle;
                return ring.visibility == Visibility.Visible ? ring.opacity : 0;
            }

            internal bool LiesOver(int place)
            {
                var button = Buttons[place].layout;
                return Mathf.Min(Seen.Right, button.xMax) - Mathf.Max(Seen.Left, button.xMin) > 0.2f;
            }

            // On the chosen button, with nothing left that was set by hand and every sign as easy to read as it was.
            internal void CheckRest(int chosen, string where)
            {
                Assert.IsFalse(Choice.Running, $"{where}: asks for frames");
                var place = Buttons[chosen].layout;
                foreach (var (expected, actual) in new[]
                         {
                             (place.xMin, _slide.layout.xMin), (place.xMax, _slide.layout.xMax), (place.yMin, _slide.layout.yMin),
                             (place.yMax, _slide.layout.yMax)
                         })
                {
                    Assert.AreEqual(expected, actual, 0.1f, $"{where}: not on its button");
                }
                Assert.AreEqual((StyleKeyword.Null, StyleKeyword.Null), (_slide.style.translate.keyword, _slide.style.scale.keyword), where);
                Assert.AreEqual(StyleKeyword.Null, Lump.style.scale.keyword, where);
                foreach (var button in Buttons)
                {
                    Assert.AreEqual((StyleKeyword.Null, StyleKeyword.Null),
                        (button.style.color.keyword, button.style.unityBackgroundImageTintColor.keyword), $"{where}: {button.name}");
                    var on = button == Buttons[chosen];
                    Assert.AreEqual((Color32)(on ? Lump : Element).resolvedStyle.color, (Color32)Sign(button), $"{where}: {button.name}");
                }
                Assert.Less(PaletteTests.Face(Buttons[chosen]).a, 0.01f, $"{where}: a face over the lump");
                Assert.Greater(Contrast(Sign(Buttons[chosen]), PaletteTests.Face(Lump)), 4.5f, $"{where}: hard to read");
            }

            internal void CheckInside(string where)
            {
                Assert.GreaterOrEqual(Seen.Left, Buttons[0].layout.xMin - 0.1f, $"{where}: out on the left");
                Assert.LessOrEqual(Seen.Right, Buttons[^1].layout.xMax + 0.1f, $"{where}: out on the right");
                Assert.That(Seen.Height, Is.InRange(0.88f, 1.04f), where);
            }

            // Under a panel that dims as one, the row looks as ever.
            internal void CheckLocked()
            {
                Assert.IsFalse(Lump.enabledInHierarchy);
                AssertColour(PaletteTests.Named("chosen"), PaletteTests.Face(Lump), "The lump");
                foreach (var button in Buttons)
                {
                    Assert.AreEqual(1, button.resolvedStyle.opacity, 0.01f, button.name);
                    if (button.ClassListContains("under-lump"))
                    {
                        AssertColour(PaletteTests.Named("chosen-ink"), Sign(button), button.name);
                    }
                }
            }

            // From every place to every other, also turned round on the way, all within one frame of the game.
            internal void CheckWays()
            {
                var own = Array.FindIndex(Buttons, button => Mathf.Abs(button.layout.xMin - Seen.Left) < 0.1f);
                for (var from = 0; from < Buttons.Length; from++)
                {
                    for (var to = 0; to < Buttons.Length; to++)
                    {
                        if (from == to)
                        {
                            continue;
                        }
                        Put(from);
                        CheckWay(from, to);
                        for (var next = 0; next < Buttons.Length; next++)
                        {
                            if (next != to)
                            {
                                CheckTurn(from, to, next);
                            }
                        }
                    }
                }
                Put(own);
            }

            private void CheckWay(int from, int to)
            {
                var where = $"{Buttons[from].name} to {Buttons[to].name}";
                Start(to, where);
                Assert.AreEqual((Color32)Lump.resolvedStyle.color, (Color32)Buttons[from].style.color.value, $"{where}: still covered");
                Assert.AreEqual((Color32)Element.resolvedStyle.color, (Color32)Buttons[to].style.color.value, $"{where}: still bare");
                Finish(to, where);
                Put(from);
                Start(to, where);
                for (var slow = 0; slow < 3; slow++)
                {
                    Choice.Pass(10);
                    Assert.IsTrue(Choice.Running, $"{where}: a slow frame skips the way");
                }
            }

            private void CheckTurn(int from, int to, int next)
            {
                foreach (var after in new[] { 3, 8, 21 })
                {
                    var where = $"{Buttons[from].name} to {Buttons[to].name}, then {Buttons[next].name} after {after}";
                    Put(from);
                    Choice.Choose(to);
                    for (var i = 0; i < after; i++)
                    {
                        Choice.Pass(Step);
                    }
                    Start(next, where);
                    Finish(next, where);
                }
            }

            private void Start(int to, string where)
            {
                var before = Seen;
                Choice.Choose(to);
                Assert.IsTrue(Choice.Running, where);
                AssertNear(before, 0.1f, $"{where}: starts from what is seen");
            }

            private void Finish(int to, string where)
            {
                var way = Mathf.Max(Mathf.Abs(Buttons[to].layout.xMin - Seen.Left), Mathf.Abs(Buttons[to].layout.xMax - Seen.Right));
                var most = FastestWay * way + FastestStretch * Buttons[to].layout.width + 0.1f;
                for (var step = 0; Choice.Running; step++)
                {
                    Assert.Less(step, 26, $"{where}: too slow");
                    var before = Seen;
                    Choice.Pass(Step);
                    AssertNear(before, most, $"{where}, step {step}: jumps");
                    CheckInside($"{where}, step {step}");
                }
                var place = Buttons[to].layout;
                Assert.AreEqual((place.xMin, place.xMax, 1f), Seen, where);
                Assert.IsTrue(Buttons.All(button => button.style.color.keyword == StyleKeyword.Null), $"{where}: a colour is left");
            }

            private void Put(int place)
            {
                Choice.Choose(place);
                for (var i = 0; i < 6; i++)
                {
                    Choice.Pass(1);
                }
                Assert.IsFalse(Choice.Running);
            }

            private void AssertNear((float Left, float Right, float Height) before, float most, string where)
            {
                Assert.AreEqual(before.Left, Seen.Left, most, where);
                Assert.AreEqual(before.Right, Seen.Right, most, where);
                Assert.AreEqual(before.Height, Seen.Height, 0.03f, where);
            }

            private Color Sign(VisualElement button)
            {
                return _pictures ? button.resolvedStyle.unityBackgroundImageTintColor : button.resolvedStyle.color;
            }

            private static float Contrast(Color one, Color other)
            {
                var (a, b) = (Light(one), Light(other));
                return (Mathf.Max(a, b) + 0.05f) / (Mathf.Min(a, b) + 0.05f);
            }

            private static float Light(Color color)
            {
                var linear = color.linear;
                return 0.2126f * linear.r + 0.7152f * linear.g + 0.0722f * linear.b;
            }
        }
    }
}
