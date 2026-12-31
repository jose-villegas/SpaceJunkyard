using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Skin;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Flight
{
    // The ship's panel with its real sheets on screens of every size, without a flight: its one width, its tab, and the way of its clay.
    public class ShipRowTests
    {
        private static readonly Vector2[] Screens =
        {
            new(451, 254), new(483, 241), new(540, 289), new(586, 330), new(650, 301), new(845, 391), new(1013, 635), new(1600, 900)
        };
        private static readonly string[] States =
        {
            "idle", "full", "search", "wait", "collecting", "matching", "depot", "refueling", "buyer", "noEnergy", "lowBattery"
        };

        private BarePanel _panel;
        private SafeArea _area;
        private VisualElement _host;
        private Button _rocket;
        private IconToggle _toggle;
        private ShipFrame _frame;

        [UnityTest]
        public IEnumerator EverySizeIsAsWideAsItsSideAndNothingMoves()
        {
            yield return Open();
            foreach (var screen in Screens)
            {
                yield return Use(screen);
                var side = PanelFrame.LeftSide(screen);
                Assert.AreEqual(PanelSlide.Corner, _host.resolvedStyle.borderTopLeftRadius);
                var corner = _rocket.worldBound;
                Assert.AreEqual(side, _host.layout.width, 0.51f, $"{screen}: open");
                Assert.AreEqual(ShipFrame.Height(screen), _host.layout.height, 0.51f, $"{screen}: open");
                Assert.AreEqual(side - 54, _area.Q("messages").layout.width, 0.51f, $"{screen}: the messages");
                var groove = Seen(_host.Q(className: "frame-switch"));
                Assert.AreEqual((48f, side), (Mathf.Round(groove.xMin), Mathf.Round(groove.xMax)), $"{screen}: the switch fills its row");
                Assert.AreEqual(corner, _rocket.worldBound, $"{screen}: open");

                yield return Tap();
                Assert.AreEqual((side, 48f), (Mathf.Round(_host.layout.width), Mathf.Round(_host.layout.height)), $"{screen}: the row");
                Assert.AreEqual(corner, _rocket.worldBound, $"{screen}: the row");
                var buttons = _host.Query(className: "ship-command").ToList().Select(Seen).ToList();
                for (var i = 0; i < 4; i++)
                {
                    Assert.AreEqual(48 + i * (side - 48) / 4, buttons[i].xMin, 0.6f, $"{screen}: command {i}");
                    Assert.AreEqual((side - 48) / 4, buttons[i].width, 0.6f, $"{screen}: command {i}");
                }
                var tab = Seen(_host.Q("ship-head"));
                Assert.AreEqual(new Rect(48, -46, side - 48, 46), Whole(tab), $"{screen}: the tab");
                _frame.Head.ShowName("A ship whose name is far too long for any tab of any screen", null, "");
                _frame.Head.ShowState("Something else that takes a while to say", "", false);
                yield return null;
                Assert.AreEqual(tab, Seen(_host.Q("ship-head")), $"{screen}: words do not move the tab");
                Assert.AreEqual(buttons, _host.Query(className: "ship-command").ToList().Select(Seen).ToList(), $"{screen}: nor the commands");

                yield return Tap();
                Assert.AreEqual((48f, 48f), (_host.layout.width, _host.layout.height), $"{screen}: the icon");
                Assert.AreEqual(corner, _rocket.worldBound, $"{screen}: the icon");
                yield return Tap();
            }
        }

        [UnityTest]
        public IEnumerator TheTabSaysEveryStateWhole()
        {
            yield return Open();
            using var words = GameLanguage.Watch(_ => { });
            var languages = LanguageSet.Load(Resources.Load<LocalizationSettings>("GameLanguages"));
            var misfits = new List<string>();
            var smallest = new Dictionary<bool, float> { [false] = 12, [true] = 12 };
            var (state, hollow) = (_frame.Head.Words, _frame.Head.State);
            foreach (var screen in new[] { Screens[0], Screens[3], Screens[5], Screens[6] })
            {
                yield return Use(screen);
                // Small screens have a choice of their own.
                while (_toggle.Size != PanelSize.Line)
                {
                    yield return Tap();
                }
                foreach (var language in languages.All)
                {
                    GameLanguage.ApplyFont(_area, language);
                    yield return null;
                    foreach (var name in States)
                    {
                        Assert.IsTrue(language.Table.TryGet("hud." + name, out var said), $"{language.Code}: {name}");
                        said = RoleText.Bare(said);
                        _frame.Head.ShowState(said, "", false);
                        var size = state.style.fontSize.keyword == StyleKeyword.Null ? hollow.resolvedStyle.fontSize : state.style.fontSize.value.value;
                        var wide = RoleText.SizeOf(state, said).x;
                        var narrow = screen == Screens[0];
                        smallest[narrow] = Mathf.Min(smallest[narrow], size);
                        // Up to a pixel is rounding.
                        if (wide > hollow.layout.width - 15 + 0.34f)
                        {
                            misfits.Add($"{screen}, {language.Code}: '{said}' {wide:F1} at {size} in {hollow.layout.width - 15:F1}");
                        }
                    }
                    // The last one as it is really laid out.
                    yield return null;
                    Assert.LessOrEqual(state.worldBound.xMax, hollow.worldBound.xMax - 7, $"{screen}, {language.Code}");
                }
            }
            Assert.IsEmpty(misfits, string.Join("\n", misfits));
            Assert.GreaterOrEqual(smallest[false], PanelHead.LeastSize);
            Assert.GreaterOrEqual(smallest[true], PanelHead.LeastNarrow);
        }

        // Wherever the clay is when the rocket is tapped again, it goes on from there, and no step is a jump.
        [UnityTest]
        public IEnumerator AnInterruptedSlideGoesOnFromWhatIsSeen([Values(0.02f, 0.06f, 0.12f, 0.18f)] float after)
        {
            yield return Open();
            yield return Use(Screens[5]);
            var clay = _frame.Slide;
            var picture = _host.Q(className: "head-seat");
            // To the row, to the icon and open again, each cut short by the next.
            for (var i = 0; i < 6; i++)
            {
                var (seen, at) = ((clay.Width, clay.Height, clay.Rise), Centre(picture));
                var (moved, before) = (clay.Moves, _toggle.Size);
                SpaceJunkyardTests.Submit(_rocket);
                Assert.IsTrue(clay.Moves);
                if (moved)
                {
                    Assert.AreEqual(seen, (clay.Width, clay.Height, clay.Rise), $"Tap {i}");
                }
                yield return null;
                // Behind the rocket nothing of it is seen, so there it may be anywhere. A frame takes it no farther than this.
                if (before != PanelSize.Icon)
                {
                    Assert.Less(Vector2.Distance(at, Centre(picture)), 90, $"Tap {i}: the picture jumped");
                }
                clay.Pass(after);
                Assert.LessOrEqual(clay.Rise, FaceShape.Highest(clay.Width - 48, PanelSlide.Corner) + 0.01f, "The tab stays beside the rocket");
                yield return null;
            }
            yield return Settle();
            Assert.AreEqual(PanelSize.Open, _toggle.Size);
            Assert.AreEqual(new Vector2(236, 210), _host.layout.size);
        }

        // A message that leaves gives the open panel its room back, at rest or on its way.
        [UnityTest]
        public IEnumerator ThePictureIsSeenAllTheWayBackFromTheRow([Values(0, 0.04f, 0.1f)] float after)
        {
            yield return Open();
            yield return Use(Screens[4]);
            var picture = _host.Q(className: "head-seat");
            var face = _host.Q(className: "head-face");
            Assert.AreEqual(ShipFrame.OpenCorner, face.resolvedStyle.borderTopLeftRadius);
            _toggle.GiveWay(true);
            if (after > 0)
            {
                yield return null;
                _frame.Slide.Pass(after);
                yield return null;
            }
            else
            {
                yield return Settle();
                Assert.AreEqual(ShipFrame.TabCorner, face.resolvedStyle.borderTopLeftRadius);
            }
            var at = Centre(picture);
            _toggle.GiveWay(false);
            for (var i = 0; i < 40 && _frame.Slide.Moves; i++)
            {
                yield return null;
                Assert.Less(Vector2.Distance(at, Centre(picture)), 90, $"Frame {i}: the picture jumped");
                Assert.Less(-Centre(picture).y, _frame.Slide.Moves ? _frame.Slide.Height + _frame.Slide.Rise : 210, $"Frame {i}: the picture left the clay");
                at = Centre(picture);
            }
            yield return Settle();
            Assert.AreEqual(new Vector2(224, 210), _host.layout.size);
            Assert.AreEqual(ShipFrame.OpenCorner, face.resolvedStyle.borderTopLeftRadius);
        }

        // On the way to the icon the commands fade with the tab, and nothing of the row can be used any more.
        [UnityTest]
        public IEnumerator TheRowLeavesAsOne()
        {
            yield return Open();
            yield return Use(Screens[5]);
            yield return Tap();
            var (commands, head) = (_frame.Commands.Panel, _frame.Head.Panel);
            SpaceJunkyardTests.Submit(_rocket);
            Assert.AreEqual((DisplayStyle.Flex, DisplayStyle.Flex), (commands.style.display.value, head.style.display.value));
            Assert.IsFalse(commands.enabledInHierarchy || head.enabledInHierarchy, "It can still be used");
            yield return null;
            Assert.AreEqual(_frame.Slide.Rise / PanelSlide.Tab, commands.resolvedStyle.opacity, 0.001f, "Nothing dims it besides");
            var before = 1.01f;
            for (var i = 0; i < 4; i++)
            {
                _frame.Slide.Pass(0.02);
                var seen = commands.style.opacity.keyword == StyleKeyword.Null ? 1 : commands.style.opacity.value;
                Assert.AreEqual(_frame.Slide.Rise / PanelSlide.Tab, seen, 0.001f, "With the tab");
                Assert.Less(seen, before);
                before = seen;
            }
            yield return Settle();
            Assert.AreEqual((DisplayStyle.None, DisplayStyle.None), (commands.style.display.value, head.style.display.value));
            Assert.IsTrue(commands.enabledSelf && head.enabledSelf);
            Assert.AreEqual(StyleKeyword.Null, commands.style.opacity.keyword);
        }

        [UnityTest]
        public IEnumerator AtRestNothingRunsAndNothingIsLeft()
        {
            yield return Open();
            yield return Use(Screens[5]);
            var steps = 0;
            _frame.Slide.Moved += () => steps++;
            foreach (var size in new[] { PanelSize.Line, PanelSize.Icon, PanelSize.Open })
            {
                yield return Tap();
                Assert.AreEqual(size, _toggle.Size);
                Assert.Greater(steps, 0, $"{size}: it slides");
                steps = 0;
                yield return null;
                yield return null;
                yield return null;
                Assert.AreEqual(0, steps, $"{size}: it goes on at rest");
                Assert.IsFalse(_host.ClassListContains(PanelSlide.Moving), $"{size}");
                Assert.AreEqual((StyleKeyword.Null, StyleKeyword.Null), (_host.style.width.keyword, _host.style.height.keyword), $"{size}: the sheets say its size");
                Assert.AreEqual(size != PanelSize.Icon, _frame.Head.Panel.style.display == DisplayStyle.Flex, $"{size}: its head");
                Assert.AreEqual(size == PanelSize.Line ? 46 : 0, _frame.Slide.Rise, $"{size}: its tab");
            }
            var reduced = UiMotion.Reduced;
            try
            {
                UiMotion.Reduced = true;
                SpaceJunkyardTests.Submit(_rocket);
                Assert.IsFalse(_frame.Slide.Moves, "With less motion it is there at once");
            }
            finally
            {
                UiMotion.Reduced = reduced;
            }
        }

        [TearDown]
        public void Close()
        {
            _frame?.Dispose();
            _toggle?.Dispose();
            _panel?.Dispose();
            (_frame, _toggle, _panel) = (null, null, null);
        }

        private IEnumerator Open()
        {
            yield return new EnterPlayMode();
            foreach (var key in new[] { ShipFrame.Preference, "SpaceJunkyard.Panel.Row.usual", "SpaceJunkyard.Panel.Row.compact" })
            {
                Preferences.Store.Delete(key);
            }
            _panel = new BarePanel(3);
            AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/CommandBar.uxml").CloneTree(_panel.Root);
            _area = _panel.Root.Q<SafeArea>();
            _area.style.right = _area.style.bottom = StyleKeyword.Auto;
            _host = _area.Q("selection-panel");
            _host.style.display = DisplayStyle.Flex;
            _rocket = _host.Q<Button>("ship-toggle");
            _toggle = new IconToggle(_host, "Row", PanelSize.Open, true);
            _frame = new ShipFrame(_host, _toggle, new StationsAround());
            _frame.Head.ShowName("Mochi", null, "");
            _frame.Head.ShowState("Idle", "", false);
        }

        // Its size alone says which screen it is.
        private IEnumerator Use(Vector2 screen)
        {
            (_area.style.width, _area.style.height) = (screen.x, screen.y);
            yield return null;
            yield return null;
            yield return Settle();
        }

        private IEnumerator Tap()
        {
            SpaceJunkyardTests.Submit(_rocket);
            yield return Settle();
        }

        private IEnumerator Settle()
        {
            yield return null;
            for (var i = 0; i < 20 && _frame.Slide.Moves; i++)
            {
                _frame.Slide.Pass(0.05);
                yield return null;
            }
            Assert.IsFalse(_frame.Slide.Moves);
            yield return null;
        }

        // From the panel's upper left corner.
        private Rect Seen(VisualElement part)
        {
            var at = part.worldBound;
            at.position -= _host.worldBound.position;
            return at;
        }

        private Vector2 Centre(VisualElement part)
        {
            return part.worldBound.center - new Vector2(_host.worldBound.xMin, _host.worldBound.yMax);
        }

        private static Rect Whole(Rect at)
        {
            return new Rect(Mathf.Round(at.x), Mathf.Round(at.y), Mathf.Round(at.width), Mathf.Round(at.height));
        }
    }
}
