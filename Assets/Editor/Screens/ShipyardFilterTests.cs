using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using Shared.Press;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Skin;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.Tests.UI.Skin;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    public partial class ShipyardTests
    {
        // Three to a row in every width of the panel, whole fingers wide, and never past its end.
        [Test]
        public void PartFilterHasSpaceForAnEighthChoice()
        {
            foreach (var width in new[] { 184, 206, 214 })
            {
                foreach (var height in new[] { 123, 157, 200, 451 })
                {
                    foreach (var count in new[] { 6, 7, 8 })
                    {
                        var grid = FilterGrid.Fit(width, height, count);
                        var rows = (count + 2) / 3;
                        Assert.LessOrEqual(grid.Width, width - 12);
                        Assert.GreaterOrEqual(grid.Button, UiSize.SmallestButton);
                        Assert.That(grid.Row, Is.InRange(FilterGrid.Lowest, FilterGrid.Highest));
                        Assert.AreEqual(Mathf.Min(rows * (grid.Row + 4) - 4, height), grid.Height);
                        Assert.AreEqual(height - grid.Room < 40, grid.Covers, $"{count} in {width} x {height}");
                        Assert.AreEqual(rows * 48 - 4 > height, grid.Scrolls, $"{count} in {width} x {height}");
                    }
                }
            }
            Assert.AreEqual(170, FilterGrid.Fit(184, 123, 6).Width);
            Assert.AreEqual(188, FilterGrid.Fit(214, 451, 6).Width);
        }

        // Sideways the keys go through every choice, up and down along the columns, and they stop at the first and last row.
        [Test]
        public void PartFilterKeysFollowTheGrid()
        {
            foreach (var (from, direction, to) in new[]
                     {
                         (0, NavigationMoveEvent.Direction.Right, 1), (2, NavigationMoveEvent.Direction.Right, 3),
                         (6, NavigationMoveEvent.Direction.Right, 0), (0, NavigationMoveEvent.Direction.Left, 6),
                         (1, NavigationMoveEvent.Direction.Up, 1), (4, NavigationMoveEvent.Direction.Up, 1),
                         (1, NavigationMoveEvent.Direction.Down, 4), (5, NavigationMoveEvent.Direction.Down, 6),
                         (6, NavigationMoveEvent.Direction.Down, 6)
                     })
            {
                Assert.AreEqual(to, FilterGrid.Next(from, 7, direction), $"{direction} from {from}");
            }
            Assert.AreEqual(4, FilterGrid.Next(4, 6, NavigationMoveEvent.Direction.Down), "The last row is full");
        }

        [Test]
        public void PartFilterOmitsEmptyKindsAndIgnoresModuleNames()
        {
            var root = new VisualElement { name = "root" };
            foreach (var name in new[] { "parts", "tray", "shelf", "included" })
            {
                root.Add(new VisualElement { name = name });
            }
            var filter = new Button { name = "parts-filter" };
            var face = new VisualElement();
            face.AddToClassList(Presses.FaceClass);
            filter.Add(face);
            root.Add(filter);
            root.Add(new ScrollView { name = "filter-options" });
            var cards = new[]
            {
                (new ShipModule { Id = "unrelated", Kind = PartKind.Holds }, new Button()),
                (new ShipModule { Id = "other", Kind = PartKind.Holds }, new Button())
            };
            _ = new PartsFilter(root, cards, Choice(root, (_, _) => { }), () => { });
            var options = root.Query<Button>(className: "filter-choice").ToList();
            CollectionAssert.AreEqual(new[] { "filter-holds" }, options.Select(option => option.name));
        }

        private static TrayChoice Choice(VisualElement root, Action<Button, Action> connect)
        {
            return new TrayChoice(root, new CardShelf(root), "parts-filter", "filter-options", connect, () => { }, _ => { }, () => { });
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

        // One kind more than today gives a third row. Where the panel is too low for it, the choices scroll.
        [UnityTest]
        public IEnumerator PartFilterWrapsSevenOptionsAndFadesOnlyOverflow()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            // Exercise the real wrapping and scroll viewport with one extra, test-only kind.
            var sample = _yard.GetComponent<UIDocument>().visualTreeAsset.Instantiate();
            sample.style.position = Position.Absolute;
            sample.style.width = 600;
            sample.style.height = 400;
            sample.Q("parts").AddToClassList("open");
            sample.Q("side-right").style.display = DisplayStyle.None;
            var cards = Enumerable.Range(1, 7).Select(i => (new ShipModule { Kind = (PartKind)i }, new Button())).ToArray();
            _ = new PartsFilter(sample, cards, Choice(sample, (button, pressed) => button.clicked += pressed), () => { });
            _root.Add(sample);
            try
            {
                yield return null;
                yield return null;
                SpaceJunkyardTests.Submit(sample.Q<Button>("parts-filter"));
                yield return Rested();
                var options = sample.Q<ScrollView>("filter-options");
                var choices = options.Query<Button>(className: "filter-choice").ToList();
                Assert.AreEqual(7, choices.Count);
                Assert.AreEqual(choices[0].worldBound.y, choices[2].worldBound.y, 0.5f);
                Assert.AreEqual(choices[3].worldBound.y, choices[5].worldBound.y, 0.5f);
                Assert.Greater(choices[3].worldBound.y, choices[0].worldBound.yMax);
                Assert.Greater(choices[6].worldBound.y, choices[3].worldBound.yMax);
                Assert.AreEqual(choices[0].worldBound.x, choices[6].worldBound.x, 0.5f);
                Assert.IsTrue(choices.All(choice => Inside(options.contentViewport.worldBound, choice.worldBound)));
                var tray = sample.Q("tray");
                foreach (var height in new[] { 177, 152, 123 })
                {
                    tray.style.maxHeight = height;
                    yield return null;
                    yield return null;
                    var reach = Reach(options.contentContainer);
                    Assert.AreEqual(height == 123, reach > options.contentViewport.layout.height + 0.5f,
                        $"Tray {tray.layout}, viewport {options.contentViewport.layout}, content reaches {reach}");
                    yield return CheckFades(options, () => options.scrollOffset.y, y => options.scrollOffset = new Vector2(0, y),
                        options.contentViewport, options.contentContainer, $"Seven options, height {height}");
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
                    yield return Open("parts");
                    yield return CheckFilterKinds();
                }
            }
            finally
            {
                LeavePhone(saved);
            }
        }

        // Each kind in turn, then the last one again, which shows everything.
        private IEnumerator CheckFilterKinds()
        {
            var modules = ShipBlueprintTests.Catalog().Modules.ToArray().Where(item => !item.Root).ToArray();
            var kinds = modules.Select(item => item.Kind).Distinct().ToArray();
            AssertFilterButton(PartKind.None);
            for (var i = 0; i <= kinds.Length; i++)
            {
                var kind = i < kinds.Length ? kinds[i] : PartKind.None;
                Press("parts-filter");
                yield return null;
                var options = _root.Q("filter-options");
                Assert.AreEqual(kinds.Length, options.Query<Button>(className: "filter-choice").ToList().Count);
                Press("filter-" + kinds[Mathf.Min(i, kinds.Length - 1)].ToString().ToLowerInvariant());
                yield return Rested();
                yield return PressesRest();
                Assert.IsFalse(Shown(options));
                AssertFilterButton(kind);
                CollectionAssert.AreEqual(kind == PartKind.None ? Array.Empty<string>() : new[] { "filter-" + kind.ToString().ToLowerInvariant() },
                    options.Query<Button>(className: "active").ToList().Select(choice => choice.name));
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
            var button = _root.Q("parts-filter");
            var names = _root.Q("filter-options").Query<Button>(className: "filter-choice").ToList().Select(choice => choice.name).ToArray();
            var first = _root.Q(names[0]);
            var holds = _root.Q("filter-holds");
            Tap("parts-filter");
            yield return Rested();
            yield return PressesRest();
            AssertFocusOnFilter(names[0]);
            AssertMarked(first, false);
            foreach (var escape in new[] { true, false })
            {
                if (escape)
                {
                    Key(KeyCode.Escape);
                }
                else
                {
                    using var cancel = NavigationCancelEvent.GetPooled();
                    cancel.target = first;
                    first.SendEvent(cancel);
                }
                yield return Rested();
                yield return PressesRest();
                AssertFocusOnFilter("parts-filter");
                AssertMarked(button, false, escape ? "Escape" : "Cancel");
                Tap("parts-filter");
                yield return Rested();
            }
            Tap("filter-holds");
            yield return Rested();
            yield return PressesRest();
            AssertMarked(button, false);
            AssertFilterButton(PartKind.Holds);
            Press("parts-filter");
            yield return Rested();
            yield return PressesRest();
            AssertFocusOnFilter("filter-holds");
            AssertMarked(holds, true);
            Key(KeyCode.Escape);
            yield return Rested();
            AssertMarked(button, true, "The keys opened it");
            Point(EventType.MouseDown, button.worldBound.center);
            Point(EventType.MouseUp, button.worldBound.center);
            yield return Rested();
            yield return PressesRest();
            AssertFocusOnFilter("filter-holds");
            AssertMarked(holds, false);
            MoveFilterFocus(NavigationMoveEvent.Direction.Right);
            yield return null;
            AssertMarked(_root.Q(names[(Array.IndexOf(names, "filter-holds") + 1) % names.Length]), true);
            Key(KeyCode.Escape);
            yield return Rested();
            _root.Q("parts-count").Focus();
            yield return null;
            AssertMarked(_root.Q("parts-count"), true);
            AssertMarked(button, false, "The next one has it");
        }

        // Rows that do not fit scroll, and never get too low for a finger.
        [UnityTest]
        public IEnumerator ChoicesKeepTheSizeOfAFingerOnTheSmallestPhone()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            ChoicesTakeNoTime();
            try
            {
                UiSize.Choose(130);
                yield return UseScreen(1280, 720, 320);
                yield return Open("parts");
                foreach (var (handle, name) in new[] { ("parts-filter", "filter-options"), ("parts-count", "count-options") })
                {
                    Press(handle);
                    yield return Rested();
                    yield return PressesRest();
                    var options = _root.Q<ScrollView>(name);
                    CheckFingers(options, name);
                    var last = options.Query<Button>().ToList().Last();
                    options.ScrollTo(last);
                    yield return LayoutSettles();
                    Assert.IsTrue(Inside(Grown(options.contentViewport.worldBound, 1), last.worldBound), $"{last.name} {last.worldBound} in {options.contentViewport.worldBound}");
                    Key(KeyCode.Escape);
                    yield return Rested();
                }
            }
            finally
            {
                LeavePhone(null);
            }
        }

        private static void AssertMarked(VisualElement button, bool marked, string when = "")
        {
            var focus = PaletteTests.Named("focus");
            // The ring is drawn with the clay.
            var clay = button.Q(className: "cell-face") ?? button;
            Assert.IsNotNull(ClayFaces.Colour(clay), $"{button.name} {when}");
            var ringed = clay.customStyle.TryGetValue(FocusRing.Ink, out var ring) && focus.Equals((Color32)ring);
            Assert.AreEqual(marked, ringed, $"{button.name} {when}");
        }

        [UnityTest]
        public IEnumerator PartFilterDismissesWithoutPickingAndKeepsFocus()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            var button = _root.Q<Button>("parts-filter");
            var options = _root.Q<ScrollView>("filter-options");
            var names = _root.Q("filter-options").Query<Button>(className: "filter-choice").ToList().Select(choice => choice.name).ToArray();
            var finger = new Vector2(button.worldBound.xMax - 2, button.worldBound.center.y);
            var rotation = Eye.rotation;
            Drag(finger, Bench().center);
            yield return Rested();
            Assert.IsFalse(Shown(options));
            Assert.AreEqual(rotation, Eye.rotation);
            Tap(finger);
            yield return Rested();
            Assert.IsTrue(Shown(options));
            AssertFocusOnFilter(names[0]);
            // Whatever closes it takes the name of the button away.
            _root.Q("name-tip").AddToClassList("shown");
            Key(KeyCode.Escape);
            Assert.IsFalse(_root.Q("name-tip").ClassListContains("shown"));
            Press("parts-filter");
            yield return Rested();
            Drag(options.worldBound.center, options.worldBound.center + Vector2.down * 120);
            Assert.AreEqual(1, Count());
            _root.Q(names[0]).Focus();
            MoveFilterFocus(NavigationMoveEvent.Direction.Right);
            AssertFocusOnFilter(names[1]);
            MoveFilterFocus(NavigationMoveEvent.Direction.Down);
            AssertFocusOnFilter(names[4]);
            MoveFilterFocus(NavigationMoveEvent.Direction.Up);
            MoveFilterFocus(NavigationMoveEvent.Direction.Up);
            AssertFocusOnFilter(names[1]);
            Key(KeyCode.Escape);
            yield return Rested();
            Assert.IsFalse(Shown(options));
            AssertFocusOnFilter("parts-filter");
            Press("parts-filter");
            yield return Rested();
            using (var cancel = NavigationCancelEvent.GetPooled())
            {
                _root.panel.visualTree.SendEvent(cancel);
            }
            yield return Rested();
            Assert.IsFalse(Shown(options));
            foreach (var place in new Func<Vector2>[] { () => Bench().center, () => _root.Q("tank.standard").worldBound.center,
                         () => _root.Q("parts").worldBound.max + new Vector2(-4, -2) })
            {
                Press("parts-filter");
                yield return Rested();
                var point = place();
                Drag(point, point + Vector2.right * 180);
                yield return Rested();
                Assert.IsFalse(Shown(options));
                Assert.AreEqual(rotation, Eye.rotation);
                Assert.AreEqual(1, Count());
            }
            Press("parts-filter");
            yield return Rested();
            Tap("filter-holds");
            yield return Rested();
            MoveFilterFocus(NavigationMoveEvent.Direction.Down);
            AssertFocusOnFilter("hold.standard");
            MoveFilterFocus(NavigationMoveEvent.Direction.Up);
            AssertFocusOnFilter("parts-filter");
            Assert.IsFalse(_root.Q("tank.standard").focusable);
            Press("open");
            yield return null;
            Assert.IsTrue(Shown(_root.Q("designs")));
            Press("parts-filter");
            yield return Rested();
            Assert.IsFalse(Shown(_root.Q("designs")));
            Assert.IsTrue(Shown(options));
            Press("open");
            yield return Rested();
            Assert.IsFalse(Shown(options), "Only one of them is open");
            Press("parts-filter");
            yield return Rested();
            Press("parts-filter");
            yield return Rested();
            Assert.IsFalse(Shown(options));
            Point(EventType.MouseDown, finger);
            Point(EventType.MouseUp, finger);
            yield return Rested();
            Assert.IsTrue(Shown(options));
            Tap("parts-filter");
            yield return Rested();
            Assert.IsFalse(Shown(options));
        }

        // A tap on the cards only closes the filter, and closing without a choice keeps the cards where they were slid to. At
        // the largest size the choices take their place, and the tap goes beside the choices.
        [UnityTest]
        public IEnumerator PartFilterDismissalCannotResumeAnOldTraySlide([Values(100, 130)] int size)
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                UiSize.Choose(size);
                yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                var shelf = _root.Q("shelf");
                var stock = _root.Q("stock");
                var from = _root.Q("drive.booster").worldBound.center;
                Drag(from, new Vector2(from.x, shelf.worldBound.yMin + 4));
                yield return null;
                var slid = stock.resolvedStyle.translate.y;
                Assert.Less(slid, -20);
                Tap("parts-filter");
                yield return Rested();
                Assert.IsTrue(Shown(_root.Q("filter-options")));
                Assert.AreEqual(size < 130, Shown(shelf));
                var lower = Shown(shelf) ? Cards().Select(card => card.worldBound.center).First(shelf.worldBound.Contains)
                    : new Vector2(_root.Q("parts").worldBound.xMin + 3, shelf.worldBound.center.y);
                Drag(lower, lower + Vector2.down * 3);
                yield return Rested();
                Assert.IsFalse(Shown(_root.Q("filter-options")));
                Assert.AreEqual(slid, stock.resolvedStyle.translate.y, 0.1f, Strokes());
                Assert.AreEqual(1, Count());
                Tap("parts-filter");
                yield return Rested();
                Press("filter-drive");
                yield return Rested();
                Assert.AreEqual(0, stock.resolvedStyle.translate.y, 0.1f, "A choice starts from the top");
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
                Press("parts-filter");
                yield return null;
                yield return Shut("parts");
                Assert.IsFalse(Shown(tab));
                Assert.IsFalse(tab.ClassListContains("open"));
                yield return Open("parts");
                yield return Rested();
                Assert.IsFalse(Shown(_root.Q("filter-options")));
                CollectionAssert.AreEqual(new[] { "tank.standard" }, Cards().Where(Shown).Select(card => card.name));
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
            yield return Rested();
            yield return PressesRest();
            Assert.AreEqual(1, Cards().Count(Shown));
            AssertFilterButton(PartKind.Beam);
            Press("launch");
            yield return EnterFlight();
            yield return Sell(Ship(World), 20);
            yield return OpenBay();
            AssertFilterButton(PartKind.None);
            Assert.IsTrue(Cards().All(Shown));
            Press("cancel");
            yield return LeaveBay();
        }

        [UnityTest]
        public IEnumerator PartFilterFitsSafeAreasAndAllLanguages()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            ChoicesTakeNoTime();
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
                        yield return Open("parts");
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
            var button = _root.Q("parts-filter");
            var options = _root.Q<ScrollView>("filter-options");
            Assert.GreaterOrEqual(button.layout.width, UiSize.SmallestButton - 0.5f, where);
            Assert.AreEqual(48, button.layout.height, 1, where);
            CheckFilterRoom(button, where);
            Press("parts-filter");
            yield return Rested();
            yield return PressesRest();
            CheckFilterRoom(button, where);
            CheckFilterRoom(options, where);
            var choices = options.Query<Button>(className: "filter-choice").ToList();
            Assert.IsFalse(Shown(options.verticalScroller) || Shown(options.horizontalScroller), where);
            Assert.IsFalse(options.Q(className: "fade-bottom").ClassListContains("shown"), where);
            Assert.AreEqual(choices[0].worldBound.y, choices[2].worldBound.y, 0.5f, $"{where}: three to a row");
            Assert.Greater(choices[3].worldBound.y, choices[0].worldBound.yMax, where);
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
            Press("parts-filter");
            yield return Rested();
            yield return PressesRest();
        }

        // Pressed clay is flatter and wider than it lies.
        private IEnumerator PressesRest()
        {
            var clay = _root.Query<Button>().ToList().Concat<VisualElement>(_root.Query(className: Presses.FaceClass).ToList()).ToList();
            yield return Within(5, () => clay.All(each => each.style.scale.keyword == StyleKeyword.Null));
        }

        // Inside the panel of parts, and clear of everything else in it and beside it.
        private void CheckFilterRoom(VisualElement control, string where)
        {
            var area = Box(control);
            Assert.IsTrue(Inside(_root.Q("parts").worldBound, area), $"{where} {control.name} {area}");
            // A shared edge can differ by a few floating-point units in world coordinates.
            area.xMin += 0.01f;
            area.yMin += 0.01f;
            foreach (var other in new[] { "parts-toggle", "parts-filter", "parts-count", "filter-options", "shelf", "design", "edit", "tools", "launch-panel" }
                         .Select(name => _root.Q(name)).Where(item => item != control && Shown(item)))
            {
                Assert.IsFalse(area.Overlaps(other.worldBound), $"{where} {control.name} {area} covers {other.name} {other.worldBound}");
            }
        }

        // A closed filter shows its kind on mint, or the funnel on the colour of any button.
        private void AssertFilterButton(PartKind kind)
        {
            var button = _root.Q("parts-filter");
            var set = kind != PartKind.None;
            Assert.AreEqual(set, button.ClassListContains("active"));
            Assert.IsFalse(button.ClassListContains("open"));
            AssertColour(PaletteTests.Named(set ? "chosen" : "button"), PaletteTests.Face(button.Q(className: "cell-face")), $"{kind}");
            var icon = button.Q<FilterIcon>();
            var choice = set ? _root.Q("filter-" + kind.ToString().ToLowerInvariant()).Q<FilterIcon>() : null;
            CollectionAssert.AreEquivalent(set ? choice.GetClasses() : new[] { "filter-icon" }, icon.GetClasses().Where(name => name != "filter-funnel"));
            // UI Toolkit rounds the button and the sign to screen pixels independently.
            var pixel = 1f / button.panel.scaledPixelsPerPoint;
            var center = button.LocalToWorld(button.contentRect.center);
            Assert.AreEqual(center.x, icon.worldBound.center.x, pixel);
            Assert.AreEqual(center.y, icon.worldBound.center.y, pixel);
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
