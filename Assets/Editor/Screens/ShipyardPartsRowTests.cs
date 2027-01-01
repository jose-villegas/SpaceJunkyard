using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Presentation.UI.Skin;
using SpaceJunkyard.Presentation.Yard;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // The panel of parts, with the row on top of its list, and what can be done with the chosen part.
    public partial class ShipyardTests
    {
        private static IEnumerable<(string Name, int Width, int Height, float Dpi, int Size)> YardScreens()
        {
            return Phones.Append((Name: "Desktop", Width: 1600, Height: 900, Dpi: 96f)).SelectMany(screen => UiSize.Choices.Select(size =>
                (screen.Name, screen.Width, screen.Height, screen.Dpi, size)));
        }

        // The room for the ship stays as it is, and so does the ship in it.
        [UnityTest]
        public IEnumerator ChoosingAPartMovesNeitherTheBenchNorTheShip()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            _yard.FrameAtOnce = true;
            ChoicesTakeNoTime();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                LoadMochi();
                yield return Settle();
                foreach (var (name, width, height, dpi, size) in YardScreens())
                {
                    UiSize.Choose(size);
                    yield return UseScreen(width, height, dpi);
                    yield return Open("parts");
                    foreach (var folded in new[] { false, true })
                    {
                        if (folded)
                        {
                            yield return Shut("parts");
                        }
                        Hold(-1);
                        yield return Rested();
                        yield return FramingSettles();
                        var where = $"{name} at {size}%, folded {folded}";
                        Assert.IsFalse(_root.Q("remove").enabledSelf, where);
                        var bench = Bench();
                        var view = _camera.orthographicSize;
                        var ship = YardShipOnScreen();
                        Hold(1);
                        yield return null;
                        yield return null;
                        yield return FramingSettles();
                        Assert.IsTrue(_root.Q("remove").enabledSelf, where);
                        // Its numbers come from the layout and differ in the last places.
                        var now = Bench();
                        Assert.Less(Vector2.Distance(bench.min, now.min) + Vector2.Distance(bench.max, now.max), 0.01f, $"{where}: {bench} and {now}");
                        Assert.AreEqual(view, _camera.orthographicSize, 1e-4f, where);
                        Assert.Less(Vector2.Distance(ship.center, YardShipOnScreen().center), 0.5f, where);
                    }
                }
            }
            finally
            {
                LeavePhone(saved);
            }
        }

        // One panel as wide as its column, whether the filter is open or not, and the button that opens it never moves. Cards
        // stay in sight below open choices unless hardly a strip of them would.
        [UnityTest]
        public IEnumerator TheFilterOpensInsideThePanelAndKeepsItsPlace()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            ChoicesTakeNoTime();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                foreach (var (name, width, height, dpi, size) in YardScreens())
                {
                    UiSize.Choose(size);
                    yield return UseScreen(width, height, dpi);
                    yield return Open("parts");
                    var where = $"{name} at {size}%";
                    var narrow = _root.Q("yard").ClassListContains("narrow");
                    var compact = _root.Q("yard").ClassListContains("compact");
                    var pixel = Rounding();
                    var panel = _root.Q("parts").worldBound;
                    var button = Box(_root.Q("parts-filter"));
                    var shelf = _root.Q("shelf").worldBound;
                    Assert.AreEqual(narrow ? 184 : compact ? 206 : 214, panel.width, pixel, where);
                    Assert.AreEqual(_root.Q("side-left").worldBound.yMin, panel.yMin, pixel, where);
                    Assert.AreEqual(narrow ? 4 : 6, _root.Q("edit").worldBound.yMin - panel.yMax, pixel, where);
                    Assert.Less(Vector2.Distance(new Vector2(50, 0), button.min - panel.min), 2 * pixel, where);
                    Assert.AreEqual(narrow ? 50 : 54, shelf.yMin - panel.yMin, pixel, where);
                    Assert.AreEqual(narrow ? 3 : 10, panel.yMax - shelf.yMax, pixel, where);

                    Press("parts-filter");
                    yield return Rested();
                    Assert.AreEqual(panel, _root.Q("parts").worldBound, $"{where}, open");
                    Assert.AreEqual(button, Box(_root.Q("parts-filter")), $"{where}, open");
                    var choices = _root.Q("filter-options").Query<Button>(className: "filter-choice").ToList().Select(Box).ToList();
                    var options = Rect.MinMaxRect(choices.Min(choice => choice.xMin), choices.Min(choice => choice.yMin),
                        choices.Max(choice => choice.xMax), choices.Max(choice => choice.yMax));
                    Assert.AreEqual(panel.center.x, options.center.x, pixel, where);
                    Assert.AreEqual(_root.Q("tray").worldBound.yMin, options.yMin, pixel, $"{where}: choices start at the top of the tray");
                    Assert.AreEqual(narrow ? 170 : 188, options.width, pixel, where);
                    Assert.That(options.height, Is.InRange(2 * FilterGrid.Lowest, 100 + pixel), where);
                    Assert.IsTrue(Inside(panel, options), $"{where}: {options} in {panel}");
                    if (Shown(_root.Q("shelf")))
                    {
                        var cards = _root.Q("shelf").worldBound;
                        Assert.AreEqual(narrow ? 156 : 160, cards.yMin - panel.yMin, pixel, where);
                        Assert.GreaterOrEqual(cards.height, 40 - pixel, where);
                    }
                    else
                    {
                        Assert.Less(_root.Q("tray").worldBound.height - options.height, 46 + 2 * pixel, $"{where}: hardly a strip of the cards");
                    }
                    Press("parts-filter");
                    yield return Rested();
                    Assert.AreEqual(shelf, _root.Q("shelf").worldBound, $"{where}, closed again");
                    Assert.IsTrue(Shown(_root.Q("shelf")), where);
                }
            }
            finally
            {
                LeavePhone(saved);
            }
        }

        // With the part gone there is nothing left to take away.
        [UnityTest]
        public IEnumerator TheBinLocksOnceThePartIsGone()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            Hold(1);
            yield return Rested();
            _root.Q("remove").Focus();
            yield return null;
            Assert.AreSame(_root.Q("remove"), _root.panel.focusController.focusedElement);
            var count = Count();
            Press("remove");
            yield return null;
            Assert.AreEqual(count - 1, Count());
            Assert.IsFalse(_root.Q("remove").enabledSelf);
            Assert.IsTrue(Shown(_root.Q("remove")), "It keeps its place");
            Assert.AreSame(_root.Q("space"), _root.panel.focusController.focusedElement, "The keys go back to the ship");
        }

        // A folded list leaves its room to the ship, for the finger too.
        [UnityTest]
        public IEnumerator AFoldedListLetsTheFingerThrough()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                UiSize.Choose(130);
                yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                var panel = _root.Q("parts");
                var middle = panel.worldBound.center;
                Assert.AreNotSame(_root.Q("space"), _root.panel.Pick(middle));
                var gap = new Vector2(panel.worldBound.xMin + 2, middle.y);
                Assert.AreNotSame(_root.Q("space"), _root.panel.Pick(gap), "An open panel is no way to the ship");
                yield return Shut("parts");
                Assert.AreSame(_root.Q("space"), _root.panel.Pick(middle));
                Assert.AreSame(_root.Q("space"), _root.panel.Pick(gap));
                Assert.IsFalse(Shown(_root.Q("parts-filter")));
                Assert.IsTrue(Shown(_root.Q("parts-toggle")));
            }
            finally
            {
                LeavePhone(saved);
            }
        }

        // The words of the button say what the list shows, in every language.
        [UnityTest]
        public IEnumerator TheFilterSaysWhatItShowsInEveryLanguage()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var text = (Localizer)LocalizerHost.Current;
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                UiSize.Choose(130);
                yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                foreach (var kind in new[] { "all", "tanks" })
                {
                    if (kind != "all")
                    {
                        Press("parts-filter");
                        yield return Rested();
                        Press("filter-" + kind);
                        yield return Rested();
                        Assert.IsFalse(_root.Q("name-tip").ClassListContains("shown"), "Just used, it needs no name");
                    }
                    foreach (var language in text.Set.All)
                    {
                        text.Use(language);
                        var words = _root.Q("parts-filter").tooltip;
                        StringAssert.EndsWith(text.Get("filter." + kind), words, language.Code);
                        Assert.Greater(words.Length, text.Get("filter." + kind).Length + 1, language.Code);
                        _root.Q("parts-toggle").Focus();
                        yield return null;
                        yield return NameWithTheKeys("parts-filter", $"{language.Code}, {kind}");
                    }
                    text.Use(text.Source);
                }
            }
            finally
            {
                text.Use(text.Source);
                LeavePhone(saved);
            }
        }

        // How far two sizes in a row may be off. UI Toolkit rounds each of them to pixels on its own.
        private float Rounding()
        {
            var scale = _root.panel.scaledPixelsPerPoint;
            return (Mathf.Approximately(scale, Mathf.Round(scale)) ? 1 : 2) / scale + 0.01f;
        }

        // Until what comes, goes or slides on the panels is where it belongs.
        private IEnumerator Rested()
        {
            yield return null;
            if (_choicesTakeTime == null)
            {
                yield return Linger(UiMotion.Long + 0.1f);
            }
            // Slow frames make a motion longer.
            yield return Within(5, () => new[] { "filter-options", "count-options" }.All(id => _root.Q(id).style.opacity.keyword == StyleKeyword.Null));
            yield return null;
        }

        private Action _choicesTakeTime;

        private void ChoicesTakeNoTime()
        {
            PressesTakeNoTime();
            var hud = Hidden<ShipyardHud>("_hud");
            var kinds = Field<TrayChoice>(hud, "_kinds");
            var counts = Field<TrayChoice>(hud, "_counts");
            var glides = new[]
            {
                Field<Glide>(kinds, "_growth"), Field<Glide>(counts, "_growth"),
                Field<Glide>(Field<CardShelf>(kinds, "_shelf"), "_growth")
            };
            foreach (var glide in glides)
            {
                glide.AtOnce = true;
            }
            _choicesTakeTime = () =>
            {
                foreach (var glide in glides)
                {
                    glide.AtOnce = false;
                }
            };
        }
    }
}
