using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using Shared.Localization;
using Shared.Press;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    public partial class ShipyardTests
    {
        [Test]
        public void PartFilterHasSpaceForAnEighthChoice()
        {
            foreach (var room in new[] { 236, 246, 280, 340, 418, 520 })
            {
                const int Height = 135;
                foreach (var count in new[] { 7, 8 })
                {
                    var grid = FilterGrid.Fit(room, Height, count);
                    Assert.LessOrEqual(grid.Width + 46, room);
                    Assert.GreaterOrEqual(grid.Step - grid.Gap, UiSize.SmallestButton);
                    Assert.LessOrEqual(grid.Height + 6, Height);
                    Assert.LessOrEqual(grid.Height, 104);
                    Assert.GreaterOrEqual(grid.Columns * (grid.Height / 52), count);
                }
            }
            Assert.AreEqual(7, FilterGrid.Fit(418, 213, 7).Columns);
        }

        [Test]
        public void PartFilterOmitsEmptyKindsAndIgnoresModuleNames()
        {
            var root = new VisualElement { name = "root" };
            root.Add(new VisualElement { name = "yard" });
            root.Add(new VisualElement { name = "tray" });
            root.Add(new VisualElement { name = "design" });
            root.Add(new VisualElement { name = "included" });
            var cards = new[]
            {
                (new ShipModule { Id = "unrelated", Kind = PartKind.Holds }, new Button()),
                (new ShipModule { Id = "other", Kind = PartKind.Holds }, new Button())
            };
            _ = new PartsFilter(root, cards, () => { }, () => { });
            var options = root.Query<Button>(className: "filter-choice").ToList();
            CollectionAssert.AreEqual(new[] { "filter-all", "filter-holds" }, options.Select(option => option.name));
        }

        [Test]
        public void PartFilterCoversEverySelectableModule()
        {
            var modules = ShipBlueprintTests.Catalog().Modules.ToArray();
            foreach (var module in modules.Where(item => !item.Root))
            {
                Assert.AreNotEqual(PartKind.None, module.Kind, module.Id);
                Assert.IsTrue(Enum.IsDefined(typeof(PartKind), module.Kind), module.Id);
            }
            Assert.AreEqual(2, modules.Count(item => item.Kind == PartKind.Holds));
        }

        [UnityTest]
        public IEnumerator PartFilterWrapsEightOptionsAndFadesOnlyOverflow()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            // Exercise the real wrapping and scroll viewport with one extra, test-only kind.
            var sample = _yard.GetComponent<UIDocument>().visualTreeAsset.Instantiate();
            sample.style.position = Position.Absolute;
            sample.style.width = 600;
            sample.style.height = 337;
            sample.Q("design").style.display = DisplayStyle.None;
            var cards = Enumerable.Range(1, 7).Select(i => (new ShipModule { Kind = (PartKind)i }, new Button())).ToArray();
            _ = new PartsFilter(sample, cards, () => { }, () => { });
            _root.Add(sample);
            try
            {
                yield return null;
                yield return null;
                SpaceJunkyardTests.Submit(sample.Q<Button>("parts-filter"));
                yield return null;
                yield return null;
                var options = sample.Q<ScrollView>("filter-options");
                var choices = options.Query<Button>(className: "filter-choice").ToList();
                Assert.AreEqual(8, choices.Count);
                Assert.AreEqual(choices[0].worldBound.y, choices[3].worldBound.y, 0.5f);
                Assert.AreEqual(choices[4].worldBound.y, choices[7].worldBound.y, 0.5f);
                Assert.Greater(choices[4].worldBound.y, choices[0].worldBound.yMax);
                Assert.IsTrue(choices.All(choice => Inside(options.contentViewport.worldBound, choice.worldBound)));
                var tray = sample.Q("tray");
                foreach (var height in new[] { 135, 120, 90 })
                {
                    tray.style.maxHeight = height;
                    yield return null;
                    yield return null;
                    Assert.AreEqual(0, choices.Last().resolvedStyle.marginBottom, $"Last row, height {height}");
                    var reach = Reach(options.contentContainer);
                    Assert.AreEqual(height == 90, reach > options.contentViewport.layout.height + 0.5f,
                        $"Tray {tray.layout}, viewport {options.contentViewport.layout}, content reaches {reach}");
                    yield return CheckFades(options, () => options.scrollOffset.y, y => options.scrollOffset = new Vector2(0, y),
                        options.contentViewport, options.contentContainer, $"Eight options, height {height}");
                }
            }
            finally
            {
                sample.RemoveFromHierarchy();
            }
        }

        [UnityTest]
        public IEnumerator PartFilterUsesTheCatalogueAndClears()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                foreach (var size in new[] { 100, 130 })
                {
                    UiSize.Choose(size);
                    yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                    yield return Open("tray");
                    yield return CheckFilterKinds();
                }
            }
            finally
            {
                LeavePhone(saved);
            }
        }

        private IEnumerator CheckFilterKinds()
        {
            var modules = ShipBlueprintTests.Catalog().Modules.ToArray().Where(item => !item.Root).ToArray();
            var kinds = modules.Select(item => item.Kind).Distinct().ToArray();
            var face = _root.Q("filter-face");
            AssertFilterTab(face, false);
            foreach (var kind in kinds.Append(PartKind.None))
            {
                Press("parts-filter");
                yield return null;
                var options = _root.Q("filter-options");
                Assert.AreEqual(kinds.Length + 1, options.Query<Button>(className: "filter-choice").ToList().Count);
                Press(kind == PartKind.None ? "filter-all" : "filter-" + kind.ToString().ToLowerInvariant());
                yield return null;
                yield return null;
                Assert.IsFalse(Shown(options));
                AssertFilterTab(face, kind != PartKind.None);
                Assert.AreEqual(kind == PartKind.None, Shown(_root.Q("included")));
                CollectionAssert.AreEqual(modules.Where(item => kind == PartKind.None || item.Kind == kind).Select(item => item.Id),
                    Cards().Where(Shown).Select(card => card.name));
                Assert.AreSame(_root.Q("parts-filter"), _root.focusController.focusedElement);
                Assert.AreEqual(1, Count());
            }
        }

        [UnityTest]
        public IEnumerator PartFilterShowsTheFocusMarkOnlyForNavigation()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            var tab = _root.Q("parts-filter");
            var face = tab.Q("filter-face");
            var all = _root.Q("filter-all");
            var holds = _root.Q("filter-holds");
            var gold = new Color32(255, 198, 93, 255);
            Tap("parts-filter");
            yield return null;
            yield return PressesRest();
            AssertFocusOnFilter("filter-all");
            Assert.AreNotEqual(gold, (Color32)all.resolvedStyle.borderBottomColor);
            foreach (var escape in new[] { true, false })
            {
                if (escape)
                {
                    Key(KeyCode.Escape);
                }
                else
                {
                    using var cancel = NavigationCancelEvent.GetPooled();
                    cancel.target = all;
                    all.SendEvent(cancel);
                }
                yield return PressesRest();
                AssertFocusOnFilter("parts-filter");
                Assert.AreNotEqual(gold, (Color32)face.resolvedStyle.borderBottomColor, escape ? "Escape" : "Cancel");
                Tap("parts-filter");
                yield return null;
                yield return null;
            }
            Tap("filter-holds");
            yield return null;
            yield return PressesRest();
            Assert.AreNotEqual(gold, (Color32)face.resolvedStyle.borderBottomColor);
            AssertFilterTab(face, true);
            Press("parts-filter");
            yield return null;
            yield return PressesRest();
            AssertFocusOnFilter("filter-holds");
            AssertFilterTab(face, true);
            Assert.AreEqual(face.resolvedStyle.backgroundColor, holds.resolvedStyle.backgroundColor);
            Assert.AreEqual(gold, (Color32)holds.resolvedStyle.borderBottomColor);
            ClayTouchTests.AssertCorners(_root);
            Press("filter-holds");
            yield return null;
            yield return PressesRest();
            Assert.AreEqual(gold, (Color32)face.resolvedStyle.borderBottomColor);
            ClayTouchTests.AssertCorners(_root);
            Point(EventType.MouseDown, tab.worldBound.center);
            Point(EventType.MouseUp, tab.worldBound.center);
            yield return null;
            yield return PressesRest();
            AssertFocusOnFilter("filter-holds");
            Assert.AreNotEqual(gold, (Color32)holds.resolvedStyle.borderBottomColor);
            MoveFilterFocus(NavigationMoveEvent.Direction.Right);
            yield return null;
            Assert.AreEqual(gold, (Color32)_root.Q("filter-beam").resolvedStyle.borderBottomColor);
        }

        [UnityTest]
        public IEnumerator PartFilterDismissesWithoutPickingAndKeepsFocus()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            var tab = _root.Q<Button>("parts-filter");
            Assert.IsNotNull(tab);
            var options = _root.Q<ScrollView>("filter-options");
            var finger = new Vector2(tab.worldBound.xMax - 2, tab.worldBound.center.y);
            var rotation = _camera.transform.rotation;
            Drag(finger, Bench().center);
            yield return null;
            Assert.IsFalse(Shown(options));
            Assert.AreEqual(rotation, _camera.transform.rotation);
            Tap(finger);
            yield return null;
            yield return null;
            Assert.IsTrue(Shown(options));
            AssertFocusOnFilter("filter-all");
            Drag(options.worldBound.center, options.worldBound.center + Vector2.down * 120);
            Assert.AreEqual(1, Count());
            _root.Q("filter-all").Focus();
            MoveFilterFocus(NavigationMoveEvent.Direction.Right);
            AssertFocusOnFilter("filter-drive");
            Key(KeyCode.Escape);
            yield return null;
            Assert.IsFalse(Shown(options));
            AssertFocusOnFilter("parts-filter");
            Press("parts-filter");
            yield return null;
            using (var cancel = NavigationCancelEvent.GetPooled())
            {
                _root.panel.visualTree.SendEvent(cancel);
            }
            yield return null;
            Assert.IsFalse(Shown(options));
            foreach (var point in new[] { Bench().center, _root.Q("tank.standard").worldBound.center })
            {
                Press("parts-filter");
                yield return null;
                Drag(point, point + Vector2.right * 180);
                yield return null;
                Assert.IsFalse(Shown(options));
                Assert.AreEqual(rotation, _camera.transform.rotation);
                Assert.AreEqual(1, Count());
            }
            Press("parts-filter");
            yield return null;
            Tap("filter-holds");
            yield return null;
            yield return null;
            MoveFilterFocus(NavigationMoveEvent.Direction.Down);
            AssertFocusOnFilter("hold.standard");
            MoveFilterFocus(NavigationMoveEvent.Direction.Up);
            AssertFocusOnFilter("parts-filter");
            Assert.IsFalse(_root.Q("tank.standard").focusable);
            Press("open");
            yield return null;
            Assert.IsTrue(Shown(_root.Q("designs")));
            Press("parts-filter");
            yield return null;
            Assert.IsFalse(Shown(_root.Q("designs")));
            Assert.IsTrue(Shown(options));
            Press("parts-filter");
            yield return null;
            Assert.IsFalse(Shown(options));
            Point(EventType.MouseDown, finger);
            Point(EventType.MouseUp, finger);
            yield return null;
            Assert.IsTrue(Shown(options));
            Tap("parts-filter");
            yield return null;
            Assert.IsFalse(Shown(options));
        }

        [UnityTest]
        public IEnumerator PartFilterDismissalCannotResumeAnOldTraySlide()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                UiSize.Choose(130);
                yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                var shelf = _root.Q("shelf").worldBound;
                var stock = _root.Q("stock");
                var from = _root.Q("drive.booster").worldBound.center;
                Drag(from, new Vector2(from.x, shelf.yMin + 4));
                yield return null;
                var slid = stock.resolvedStyle.translate.y;
                Assert.Less(slid, -20);
                Tap("parts-filter");
                yield return null;
                yield return null;
                Assert.IsTrue(Shown(_root.Q("filter-options")));
                var lower = _root.Q("solar.wings").worldBound.center;
                Assert.IsTrue(shelf.Contains(lower));
                Drag(lower, lower + Vector2.down * 3);
                yield return null;
                Assert.IsFalse(Shown(_root.Q("filter-options")));
                Assert.AreEqual(slid, stock.resolvedStyle.translate.y, 0.1f, Strokes());
                Assert.AreEqual(1, Count());
            }
            finally
            {
                LeavePhone(saved);
            }
        }

        [UnityTest]
        public IEnumerator PartFilterSurvivesFoldingAndDraggingWithinOneVisit()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                UiSize.Choose(130);
                yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                var tab = _root.Q("parts-filter");
                Assert.IsNotNull(tab);
                _root.Q("frame.beam").Focus();
                yield return null;
                Press("parts-filter");
                yield return null;
                Press("filter-tanks");
                yield return null;
                yield return null;
                Assert.IsTrue(Inside(_root.Q("shelf").worldBound, _root.Q("tank.standard").worldBound));
                Assert.IsTrue(tab.ClassListContains("active"));
                foreach (var button in new[] { "tray-toggle", "design-toggle" })
                {
                    Press("parts-filter");
                    yield return null;
                    Press(button);
                    yield return null;
                    Assert.IsFalse(Shown(tab));
                    yield return Open("tray");
                    Assert.IsFalse(Shown(_root.Q("filter-options")));
                    CollectionAssert.AreEqual(new[] { "tank.standard" }, Cards().Where(Shown).Select(card => card.name));
                }
                var card = _root.Q("tank.standard").worldBound.center;
                Touch(0, card, TouchPhase.Began);
                Touch(0, Bench().center, TouchPhase.Moved);
                Assert.AreEqual(2, Count());
                Listen();
                Tap("parts-filter", 1);
                yield return null;
                Assert.IsFalse(Shown(_root.Q("filter-options")));
                Assert.AreEqual(0, Count("Tap"), "A blocked filter press is silent");
                Touch(0, card, TouchPhase.Ended);
                Assert.AreEqual(1, Count());
                Tap("tank.standard");
                Assert.AreEqual(2, Count());
                Assert.AreEqual("tank.standard", Part(1).Id);
            }
            finally
            {
                LeavePhone(saved);
            }
        }

        [UnityTest]
        public IEnumerator PartFilterStartsOnAllOnReturnFromFlight()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            LoadMochi();
            Press("parts-filter");
            yield return null;
            Press("filter-beam");
            yield return null;
            yield return null;
            Assert.AreEqual(1, Cards().Count(Shown));
            AssertFilterTab(_root.Q("filter-face"), true);
            Press("launch");
            yield return EnterFlight();
            yield return Sell(Ship(World), 20);
            yield return OpenBay();
            Assert.IsFalse(_root.Q("parts-filter").ClassListContains("active"));
            AssertFilterTab(_root.Q("filter-face"), false);
            Assert.IsTrue(Cards().All(Shown));
            Press("cancel");
            yield return LeaveBay();
        }

        [UnityTest]
        public IEnumerator PartFilterFitsSafeAreasAndAllLanguages()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var text = (Localizer)LocalizerHost.Current;
            try
            {
                var screens = Phones.Append(("Pixel safe area", 2032, 960, 360f))
                    .Append(("Pixel both panels", 2044, 960, 360f)).Append(("Desktop", 1600, 900, 96f));
                foreach (var (name, width, height, dpi) in screens)
                {
                    foreach (var size in UiSize.Choices)
                    {
                        UiSize.Choose(size);
                        yield return UseScreen(width, height, dpi);
                        yield return Open("design");
                        yield return Open("tray");
                        if (width == 2044 && size == 130)
                        {
                            Assert.IsTrue(Shown(_root.Q("design")), "Both panels at the 640-point threshold");
                        }
                        yield return CheckFilterLayout($"{name} {size}", text);
                    }
                }
            }
            finally
            {
                text.Use(text.Source);
                LeavePhone(saved);
            }
        }

        private IEnumerator CheckFilterLayout(string where, Localizer text)
        {
            var tab = _root.Q("parts-filter");
            Assert.IsNotNull(tab);
            var options = _root.Q<ScrollView>("filter-options");
            Assert.AreEqual(44, tab.layout.width, 1, where);
            Assert.AreEqual(44, tab.layout.height, 1, where);
            CheckFilterRoom(tab, where);
            Press("parts-filter");
            yield return null;
            yield return PressesRest();
            CheckFilterRoom(tab, where);
            CheckFilterRoom(options, where);
            // Each is rounded to screen pixels by itself.
            Assert.LessOrEqual(tab.worldBound.xMax, options.worldBound.xMin + 1f / tab.panel.scaledPixelsPerPoint + 0.01f, where);
            if (Shown(_root.Q("design")))
            {
                // Two more points of surface after the options, then the usual six between panels.
                Assert.GreaterOrEqual(_root.Q("design").worldBound.xMin - options.worldBound.xMax, 7.5f, where);
            }
            var choices = options.Query<Button>(className: "filter-choice").ToList();
            Assert.IsFalse(Shown(options.verticalScroller) || Shown(options.horizontalScroller), where);
            Assert.IsFalse(options.Q(className: "fade-bottom").ClassListContains("shown"), where);
            Assert.AreEqual(choices[1].worldBound.xMin - choices[0].worldBound.xMax,
                choices[0].worldBound.xMin - tab.Q("filter-face").worldBound.xMax, 1, where);
            foreach (var choice in choices)
            {
                Assert.IsTrue(Inside(options.worldBound, choice.worldBound), $"{where} {choice.name} {choice.worldBound} in {options.worldBound}");
                Assert.IsFalse(choices.Any(other => other != choice && other.worldBound.Overlaps(choice.worldBound)), where);
            }
            foreach (var language in text.Set.All)
            {
                text.Use(language);
                yield return null;
                yield return null;
                foreach (var choice in choices)
                {
                    var key = choice.name.Replace("filter-", "filter.");
                    var label = choice.Q<Label>();
                    Assert.AreEqual(text.Get(key), label.text, $"{where} {language.Code} {key}");
                    Assert.IsTrue(Inside(choice.worldBound, label.worldBound), $"{where} {language.Code} {label.text}");
                }
                CheckFit(options, $"{where} {language.Code}");
                CheckFingers(options, where);
            }
            Press("filter-all");
            yield return PressesRest();
        }

        // Pressed clay is flatter and wider than it lies.
        private IEnumerator PressesRest()
        {
            yield return Within(5, () => _root.Query<Button>().ToList().All(button =>
                button.style.scale.keyword == StyleKeyword.Null && button.Query(className: Presses.FaceClass).ToList()
                    .All(face => face.style.scale.keyword == StyleKeyword.Null)));
        }

        private void CheckFilterRoom(VisualElement control, string where)
        {
            var area = control.worldBound;
            Assert.IsTrue(Inside(_root.Q("yard").worldBound, area), $"{where} {control.name} {area}");
            // A shared edge can differ by a few floating-point units in world coordinates.
            area.xMin += 0.01f;
            foreach (var other in new[] { "tray", "design", "build", "history", "modes", "launch" }.Select(name => _root.Q(name)).Where(Shown))
            {
                Assert.IsFalse(area.Overlaps(other.worldBound), $"{where} {control.name} {area} covers {other.name} {other.worldBound}");
            }
        }

        private static void AssertFilterTab(VisualElement face, bool filtered)
        {
            var dot = face.Q("filter-dot");
            Assert.IsNotNull(dot);
            Assert.AreEqual(filtered, Shown(dot));
            var icon = face.Q<FilterIcon>();
            var center = face.LocalToWorld(face.contentRect.center);
            // UI Toolkit rounds the face and the glyph to screen pixels independently.
            var pixel = 1f / face.panel.scaledPixelsPerPoint;
            Assert.AreEqual(center.x, icon.worldBound.center.x, pixel);
            if (!filtered)
            {
                Assert.AreEqual(center.y, icon.worldBound.center.y, pixel);
                return;
            }
            Assert.AreEqual(new Color32(137, 235, 222, 255), (Color32)face.resolvedStyle.backgroundColor);
            Assert.AreEqual(new Color32(17, 22, 52, 255), (Color32)dot.resolvedStyle.backgroundColor);
            Assert.AreEqual(new Color32(255, 242, 204, 255), (Color32)dot[0].resolvedStyle.backgroundColor);
            Assert.AreEqual(center.x, dot.worldBound.center.x, pixel);
            Assert.AreEqual(dot.layout.width, dot.layout.height, 0.01f);
            Assert.Greater(dot.worldBound.yMin, face.worldBound.yMin);
            Assert.Less(dot.worldBound.yMax, icon.worldBound.yMin);
            Assert.Greater(icon.worldBound.center.y, center.y);
            Assert.AreSame(face.parent, face.panel.Pick(dot.worldBound.center));
            Assert.IsFalse(dot.focusable || dot[0].focusable);
        }

        private void AssertFocusOnFilter(string name)
        {
            Assert.AreSame(_root.Q(name), _root.focusController.focusedElement, name);
        }

        private void MoveFilterFocus(NavigationMoveEvent.Direction direction)
        {
            var focused = (VisualElement)_root.focusController.focusedElement;
            using var move = NavigationMoveEvent.GetPooled(direction);
            move.target = focused;
            focused.SendEvent(move);
        }
    }
}
