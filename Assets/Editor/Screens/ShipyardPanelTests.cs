using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Presentation.Yard.Checks;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using UnityEngine.UIElements;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace SpaceJunkyard.Tests.Screens
{
    // The panels of the yard, each of which shrinks to its icon.
    public partial class ShipyardTests
    {
        private static readonly string[] YardPanels = { "parts", "edit", "tools", "design", "messages", "launch" };

        // With the widths of the two sides and the space between two rows.
        private static readonly (string Name, int Width, int Height, float Dpi, int Size, float Left, float Right, float Gap)[] PanelScreens =
        {
            ("Smallest", 1280, 720, 320, 130, 184, 184, 4), ("Pixel", 2074, 960, 360, 100, 206, 216, 6), ("Tablet", 2360, 1640, 264, 100, 214, 264, 6)
        };

        [UnityTest]
        public IEnumerator EveryPanelShrinksToItsIconWhichNeverMoves()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            try
            {
                foreach (var screen in PanelScreens)
                {
                    UiSize.Choose(screen.Size);
                    yield return UseScreen(screen.Width, screen.Height, screen.Dpi);
                    Assert.AreEqual(screen.Name != "Smallest", IsOpen("design"), $"{screen.Name}: only the smallest starts without Design");
                    yield return Open("design");
                    var icons = IconPlaces();
                    foreach (var side in new[] { YardPanels.Take(3), YardPanels.Skip(3) })
                    {
                        var rows = side.Select(name => _root.Q(name + "-place").worldBound).ToArray();
                        Assert.IsTrue(rows.All(row => Mathf.Abs(row.width - (side.First() == "parts" ? screen.Left : screen.Right)) < 0.6f), $"{screen.Name}: one width");
                        for (var i = 1; i < rows.Length; i++)
                        {
                            Assert.AreEqual(screen.Gap, rows[i].yMin - rows[i - 1].yMax, 0.6f, screen.Name);
                        }
                    }
                    foreach (var name in YardPanels)
                    {
                        var panel = _root.Q(name + "-toggle").parent;
                        Assert.Less(Vector2.Distance(_root.Q(name + "-place").worldBound.size, panel.worldBound.size), 1, $"{screen.Name}: {name} fills its place");
                        yield return Shut(name);
                        Assert.Less(Vector2.Distance(Vector2.one * PanelFrame.Icon, panel.layout.size), 0.6f, $"{screen.Name}: {name} is its icon");
                        Assert.IsFalse(Shown(panel.Q(className: "frame-body")), $"{screen.Name}: nothing of {name} is left");
                        CollectionAssert.AreEqual(icons, IconPlaces(), $"{screen.Name}: {name} moved an icon");
                    }
                    foreach (var name in YardPanels)
                    {
                        yield return Open(name);
                        Assert.AreEqual(StyleKeyword.Null, _root.Q(name + "-toggle").parent.Q(className: "frame-body").style.opacity.keyword, name);
                    }
                    CollectionAssert.AreEqual(icons, IconPlaces(), $"{screen.Name}: all open again");
                }
            }
            finally
            {
                LeavePhone(null);
            }
        }

        // On its way out it can be seen but no longer used, and it turns round from where it is.
        [UnityTest]
        public IEnumerator WhatLiesOnAPanelLeavesWithTheClay()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var body = _root.Q("edit").Q(className: "frame-body");
            Press("edit-toggle");
            yield return Within(2, () => body.resolvedStyle.opacity < 1);
            Assert.IsTrue(Shown(body));
            Assert.IsFalse(body.enabledSelf);
            var width = _root.Q("edit").layout.width;
            Press("edit-toggle");
            Assert.IsTrue(body.enabledSelf);
            yield return null;
            Assert.GreaterOrEqual(_root.Q("edit").layout.width, width - 1, "It turned round");
            yield return Open("edit");
            Assert.AreEqual((1f, _root.Q("edit-place").layout.width), (body.resolvedStyle.opacity, _root.Q("edit").layout.width));
        }

        [UnityTest]
        public IEnumerator AShutPanelLeavesItsRoomToTheShipAndStaysShut()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            try
            {
                yield return UseScreen(2074, 960, 360);
                var narrow = Bench();
                yield return Shut("parts");
                yield return Shut("design");
                yield return Shut("edit");
                Assert.Greater(Bench().width, narrow.width + 100, "The ship has the middle between the icons");
                yield return Open("parts");
                LeavePhone(null);
                yield return OpenYard();
                yield return UseScreen(2074, 960, 360);
                CollectionAssert.AreEqual(new[] { "parts", "tools", "messages", "launch" }, YardPanels.Where(IsOpen), "As the player left it");
                Assert.AreEqual("$1000", _root.Q("design").Q<Label>(className: "fold-value").text);
            }
            finally
            {
                LeavePhone(null);
            }
        }

        [UnityTest]
        public IEnumerator TheRocketOnlyChangesTheSizeOfItsPanel()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return Settle();
            Assert.IsFalse(Shown(_root.Q("launch-state")), "Its word says it");
            yield return Shut("launch");
            Assert.IsTrue(Shown(_root.Q("launch-state")), "Ready to go");
            yield return Open("launch");
            Assert.AreEqual(0, Launches());
            yield return StartOver();
            yield return Settle();
            yield return Shut("launch");
            Assert.IsFalse(Shown(_root.Q("launch-state")), "The messages say what is missing");
        }

        // The most important stands last, beside the icon. A phone shows that one, and a large screen up to four.
        [UnityTest]
        public IEnumerator MessagesGrowUpwardsFromTheirIcon()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            try
            {
                // A new ship lacks more than there is room for. The list begins with that, whole, and the hint comes after it.
                var status = _root.Q<ScrollView>("status");
                foreach (var (width, height, dpi, size) in new[] { (2360, 1640, 264f, 100), (2074, 960, 360f, 100), (1280, 720, 320f, 130) })
                {
                    UiSize.Choose(size);
                    yield return UseScreen(width, height, dpi);
                    yield return Open("messages");
                    yield return LayoutSettles();
                    Assert.AreEqual("info warning", Levels());
                    Assert.Greater(Reach(status.contentContainer), status.contentViewport.layout.height, $"{width}");
                    Assert.AreEqual(0, status.scrollOffset.y, $"{width}");
                }
                UiSize.Choose(100);

                LoadMochi();
                yield return Settle();
                foreach (var (width, height, dpi, rows) in new[] { (2360, 1640, 264f, 3), (2074, 960, 360f, 2), (1280, 720, 320f, 1) })
                {
                    yield return UseScreen(width, height, dpi);
                    Judge(new ShipInspection { Missing = ShipNeeds.Balance, WingsBlocked = true, Over = 150 });
                    yield return LayoutSettles();
                    Assert.AreEqual("error error warning", Levels());
                    Assert.AreEqual(rows * PanelFrame.Icon, _root.Q("messages").layout.height, 1, $"{width}");
                    var last = _root.Q("status").Query(className: "message").ToList().Last(Shown);
                    Assert.IsTrue(last.ClassListContains("error"));
                    AssertBeginsClear($"{width}");
                    // Where it is alone, it may have a second line that scrolls.
                    Assert.IsTrue(rows == 1 || Inside(Grown(_root.Q("news").worldBound, 1), last.worldBound), $"{width}: {last.worldBound} in {_root.Q("news").worldBound}");
                    Assert.AreEqual(_root.Q("messages").worldBound.yMax, _root.Q("messages-toggle").worldBound.yMax, 1, "Beside the lowest");
                    status.scrollOffset = Vector2.zero;
                    Judge(new ShipInspection { Missing = ShipNeeds.Balance, WingsBlocked = true, Over = 150 });
                    yield return LayoutSettles();
                    Assert.AreEqual(0, status.scrollOffset.y, $"{width}: the same again stays where the player has it");
                }
                Judge(new ShipInspection());
                yield return null;
                yield return null;
                Assert.IsFalse(Shown(_root.Q("messages")), "Nothing to say");
            }
            finally
            {
                LeavePhone(null);
            }
        }

        // In every language, whether the messages were there before or the refusal comes after Launch was pressed.
        [UnityTest]
        public IEnumerator MessagesBeginClearOfTheSoftEdge()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return Settle();
            var text = (Localizer)LocalizerHost.Current;
            var hud = Hidden<ShipyardHud>("_hud");
            try
            {
                foreach (var size in new[] { 100, 130 })
                {
                    UiSize.Choose(size);
                    yield return UseScreen(1280, 720, 320);
                    yield return Open("messages");
                    foreach (var language in text.Set.All)
                    {
                        text.Use(language);
                        Judge(new ShipInspection { WingsBlocked = true, Over = 150 });
                        yield return LayoutSettles();
                        AssertBeginsClear($"{language.Code} at {size} %");
                    }
                    Judge(new ShipInspection { Checking = true });
                    yield return Shut("messages");
                    hud.ShowReasons();
                    Judge(new ShipInspection { WingsBlocked = true, Over = 150 });
                    yield return Open("messages");
                    yield return LayoutSettles();
                    AssertBeginsClear($"refused at {size} %");
                }
            }
            finally
            {
                text.Use(text.Source);
                LeavePhone(null);
            }
        }

        // The first line that can be read is whole, between the soft edges.
        private void AssertBeginsClear(string where)
        {
            var status = _root.Q<ScrollView>("status");
            var clear = status.contentViewport.worldBound;
            var (top, bottom) = (status.Q(className: "fade-top"), status.Q(className: "fade-bottom"));
            clear.yMin = top.ClassListContains("shown") ? top.worldBound.yMax : clear.yMin;
            clear.yMax = bottom.ClassListContains("shown") ? bottom.worldBound.yMin : clear.yMax;
            var words = status.Query(className: "message").ToList().First(row => Shown(row) && row.worldBound.yMax > clear.yMin + 1)
                .Q<Label>(className: "words");
            var line = RoleText.SizeOf(words, "A").y;
            Assert.GreaterOrEqual(words.worldBound.yMin, clear.yMin - 0.5f, $"{where}: '{words.text}' {words.worldBound} in {clear}");
            Assert.LessOrEqual(words.worldBound.yMin + line, clear.yMax + 0.5f, $"{where}: '{words.text}' {words.worldBound} in {clear}");
        }

        // The ship is framed every frame, also while nothing happens.
        [UnityTest]
        public IEnumerator FramingTheShipMakesNoGarbage()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return Settle();
            var hud = Hidden<ShipyardHud>("_hud");
            var frame = (Action)Delegate.CreateDelegate(typeof(Action), _yard,
                typeof(Shipyard).GetMethod("MakeRoom", BindingFlags.Instance | BindingFlags.NonPublic));
            yield return Shut("parts");
            frame();
            Assert.That(() => frame(), Is.Not.AllocatingGCMemory());
            var before = hud.Bench;
            Press("design-toggle");
            var after = before;
            Assert.That(() => { after = hud.Bench; }, Is.Not.AllocatingGCMemory());
            Assert.AreNotEqual(before, after, "Worked out again, at once");
        }

        // Whole cards, and on the smallest phones nothing of the next row, at either end of the list.
        [UnityTest]
        public IEnumerator TheListShowsWholeCards()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var slide = (Action<float>)Delegate.CreateDelegate(typeof(Action<float>), Hidden<ShipyardHud>("_hud"),
                typeof(ShipyardHud).GetMethod("Slide", BindingFlags.Instance | BindingFlags.NonPublic));
            try
            {
                foreach (var (width, height, dpi, size, count) in new[]
                         {
                             (2360, 1640, 264f, 100, 6), (2360, 1640, 264f, 130, 6), (2074, 960, 360f, 100, 4), (2074, 960, 360f, 130, 2),
                             (1334, 750, 326f, 130, 2), (1280, 720, 320f, 130, 2)
                         })
                {
                    UiSize.Choose(size);
                    yield return UseScreen(width, height, dpi);
                    yield return Open("parts");
                    yield return LayoutSettles();
                    var where = $"{width} at {size} %";
                    slide(-1000);
                    CheckCardsInSight(count, where);
                    slide(1000);
                    yield return LayoutSettles();
                    CheckCardsInSight(0, where + ", at the end");
                    var last = _root.Q("modules").Children().Last(Shown);
                    Assert.IsTrue(Inside(Grown(_root.Q("shelf").worldBound, 1), last.worldBound), where);
                }
            }
            finally
            {
                LeavePhone(null);
            }
        }

        private void CheckCardsInSight(int count, string where)
        {
            var window = _root.Q("shelf").worldBound;
            var seen = _root.Q("modules").Children().Where(card => Shown(card) && card.worldBound.yMax > window.yMin + 0.5f &&
                card.worldBound.yMin < window.yMax - 0.5f).ToList();
            var whole = seen.Where(card => Inside(Grown(window, 1), card.worldBound)).ToList();
            Assert.GreaterOrEqual(whole.Count, count, where);
            Assert.IsTrue(!_root.Q("yard").ClassListContains("narrow") || whole.Count == seen.Count, $"{where}: a row peeks out");
        }

        // With everything open nothing is free, so it stands over the messages, and their icon stays within reach.
        [UnityTest]
        public IEnumerator TheAnswerOfSculptHasAPlaceOnTheSmallestPhone()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var text = (Localizer)LocalizerHost.Current;
            var sculpt = _root.Q("sculpt");
            try
            {
                UiSize.Choose(130);
                yield return UseScreen(1280, 720, 320);
                foreach (var name in YardPanels)
                {
                    yield return Open(name);
                }
                Tap(sculpt.worldBound.center);
                foreach (var language in text.Set.All)
                {
                    text.Use(language);
                    Hidden<ShipyardHud>("_hud").ExplainLocked(sculpt);
                    yield return LayoutSettles();
                    Assert.AreEqual(text.Get("yard.sculptSoon"), Toast(), language.Code);
                    var toast = _root.Q("screen-toast");
                    var icon = _root.Q("messages-toggle");
                    Assert.IsTrue(Inside(Grown(_root.Q("messages").worldBound, 1), Box(toast)), $"{language.Code}: {Box(toast)} over {_root.Q("messages").worldBound}");
                    Assert.IsTrue(Inside(Grown(Box(toast), 1), toast.Q<Label>(className: "words").worldBound), language.Code);
                    CheckFit(toast, language.Code);
                    Assert.IsFalse(Box(toast).Overlaps(icon.worldBound), language.Code);
                    var found = _root.panel.Pick(icon.worldBound.center);
                    Assert.IsTrue(found == icon || icon.Contains(found), $"{language.Code}: {found} is over the icon");
                }
            }
            finally
            {
                text.Use(text.Source);
                LeavePhone(null);
            }
        }

        [UnityTest]
        public IEnumerator WhatIsGreyInTheYardSaysWhy()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var text = LocalizerHost.Current;
            foreach (var (name, key) in new[]
                     {
                         ("sculpt", "sculptSoon"), ("reset", "nothingToReset"), ("undo", "nothingToUndo"), ("remove", "chooseFirst"), ("blend", "chooseFirst")
                     })
            {
                Tap(_root.Q(name).worldBound.center);
                yield return null;
                Assert.AreEqual(text.Get("yard." + key), Toast(), name);
            }
            Assert.AreEqual(1, Count());
            Assert.IsFalse(Shown(_root.Q("ask")), "Nothing to ask about");
        }

        // Only a new name is nothing to reset. Parts that still look for a place come first, so one Undo brings all of it back.
        [UnityTest]
        public IEnumerator ResetWaitsForTappedParts()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            _root.Q<TextField>("ship-name").value = "Dumpling";
            yield return null;
            Assert.IsFalse(_root.Q("reset").enabledSelf, "A new ship keeps its name");
            Tap("tank.standard");
            Tap("drive.booster");
            Press("reset");
            yield return Within(30, () => Shown(_root.Q("ask")));
            Assert.AreEqual(3, Count(), "Both have their place");
            yield return Seconds(Question.SettleSeconds);
            Press("ask-yes");
            yield return Within(2, () => !Shown(_root.Q("ask")));
            Assert.AreEqual(1, Count());
            Assert.IsFalse(_root.Q("reset").enabledSelf);
            Press("undo");
            Assert.AreEqual(3, Count());
        }

        private Rect[] IconPlaces()
        {
            return YardPanels.Select(name => Box(_root.Q(name + "-toggle")))
                .Select(box => new Rect(Mathf.Round(box.x), Mathf.Round(box.y), Mathf.Round(box.width), Mathf.Round(box.height))).ToArray();
        }
    }
}
