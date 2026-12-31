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
    // The panel of parts, with the row on top of its list, and what can be done with the chosen part beside it.
    public partial class ShipyardTests
    {
        private static IEnumerable<(string Name, int Width, int Height, float Dpi, int Size)> YardScreens()
        {
            return Phones.Append((Name: "Desktop", Width: 1600, Height: 900, Dpi: 96f)).SelectMany(screen => UiSize.Choices.Select(size =>
                (screen.Name, screen.Width, screen.Height, screen.Dpi, size)));
        }

        // What can be done with a part comes and goes over the bench. The room for the ship stays as it is, and so does the
        // ship in it.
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
                    yield return Open("tray");
                    foreach (var folded in _root.Q("yard").ClassListContains("compact") ? new[] { false, true } : new[] { false })
                    {
                        if (folded)
                        {
                            Press("tray-toggle");
                        }
                        Hold(-1);
                        yield return Rested();
                        yield return FramingSettles();
                        var where = $"{name} at {size}%, folded {folded}";
                        Assert.IsFalse(Shown(_root.Q("actions")), where);
                        var bench = Bench();
                        var view = _camera.orthographicSize;
                        var ship = YardShipOnScreen();
                        Hold(1);
                        yield return null;
                        yield return null;
                        yield return FramingSettles();
                        Assert.IsTrue(Shown(_root.Q("remove")), where);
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
            var covered = new List<string>();
            try
            {
                foreach (var (name, width, height, dpi, size) in YardScreens())
                {
                    UiSize.Choose(size);
                    yield return UseScreen(width, height, dpi);
                    yield return Open("tray");
                    var where = $"{name} at {size}%";
                    var compact = _root.Q("yard").ClassListContains("compact");
                    var pixel = Rounding();
                    var panel = _root.Q("parts").worldBound;
                    var button = Box(_root.Q("parts-filter"));
                    var shelf = _root.Q("shelf").worldBound;
                    Assert.AreEqual(compact ? 166 : 214, panel.width, pixel, where);
                    Assert.AreEqual(_root.Q("side-left").worldBound.yMin, panel.yMin, pixel, where);
                    Assert.AreEqual(6, _root.Q("modes").worldBound.yMin - panel.yMax, pixel, where);
                    Assert.AreEqual(compact ? new Vector2(54, 0) : new Vector2(6, 6), Snapped(button.min - panel.min, pixel, compact), where);
                    Assert.AreEqual(compact ? 54 : 62, shelf.yMin - panel.yMin, pixel, where);
                    Assert.AreEqual(FilterGrid.End, panel.yMax - shelf.yMax, pixel, where);

                    Press("parts-filter");
                    yield return Rested();
                    Assert.AreEqual(panel, _root.Q("parts").worldBound, $"{where}, open");
                    Assert.AreEqual(button, Box(_root.Q("parts-filter")), $"{where}, open");
                    var choices = _root.Q("filter-options").Query<Button>(className: "filter-choice").ToList().Select(Box).ToList();
                    var options = Rect.MinMaxRect(choices.Min(choice => choice.xMin), choices.Min(choice => choice.yMin),
                        choices.Max(choice => choice.xMax), choices.Max(choice => choice.yMax));
                    Assert.AreEqual(panel.center.x, options.center.x, pixel, where);
                    Assert.AreEqual(_root.Q("tray").worldBound.yMin, options.yMin, pixel, $"{where}: choices start at the top of the tray");
                    Assert.AreEqual(compact ? 152 : 188, options.width, pixel, where);
                    Assert.AreEqual(100, options.height, pixel, where);
                    Assert.IsTrue(Inside(panel, options), $"{where}: {options} in {panel}");
                    if (Shown(_root.Q("shelf")))
                    {
                        var cards = _root.Q("shelf").worldBound;
                        Assert.AreEqual(compact ? 160 : 168, cards.yMin - panel.yMin, pixel, where);
                        Assert.GreaterOrEqual(cards.height, 40 - pixel, where);
                    }
                    else
                    {
                        covered.Add(where);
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
            CollectionAssert.AreEqual(new[] { "iPhone SE at 130%" }, covered, "Where the choices take the place of the cards");
        }

        // Beside the panel, one above the other, and only for a chosen part. Neither moves from part to part, and
        // nothing lies on them, not even a badge on the bin.
        [UnityTest]
        public IEnumerator WhatCanBeDoneWithAPartShowsBesideThePanel()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            ChoicesTakeNoTime();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var badge = new PanelBadge();
            try
            {
                LoadMochi();
                yield return Settle();
                _root.Q("remove").Add(badge);
                badge.Show(MessageLevel.Warning);
                var wing = _yard.Draft.Blueprint.Parts.FindIndex(part => part.Id == ShipClay.Wing);
                foreach (var (name, width, height, dpi, size) in YardScreens())
                {
                    UiSize.Choose(size);
                    yield return UseScreen(width, height, dpi);
                    var pixel = Rounding();
                    foreach (var drawer in new[] { "tray", "design" })
                    {
                        yield return Open(drawer);
                        var where = $"{name} at {size}%, {drawer} open";
                        Hold(-1);
                        yield return Arrived();
                        Assert.IsFalse(Shown(_root.Q("blend")) || Shown(_root.Q("remove")), where);
                        Rect? first = null;
                        foreach (var part in new[] { 1, wing })
                        {
                            Hold(part);
                            yield return Arrived();
                            var column = _root.Q("side-left").worldBound;
                            var join = Box(_root.Q("blend"));
                            var bin = Box(_root.Q("remove"));
                            Assert.IsTrue(Shown(_root.Q("blend")) && Shown(_root.Q("remove")), where);
                            Assert.IsTrue(_root.Q("blend").enabledSelf, where);
                            Assert.IsTrue(_root.Q("remove").enabledSelf, where);
                            Assert.AreEqual(column.xMax + 6, join.xMin, pixel, where);
                            Assert.AreEqual(column.xMax + 6, bin.xMin, pixel, where);
                            Assert.AreEqual(column.yMin, join.yMin, pixel, where);
                            Assert.AreEqual(column.yMin + 54, bin.yMin, pixel, where);
                            Assert.AreEqual(first ?? bin, bin, $"{where}: it never moves");
                            first = bin;
                            var plate = badge.worldBound;
                            Assert.AreEqual(16, plate.width, pixel, where);
                            Assert.Greater(plate.yMin, join.yMax, $"{where}: the badge is clear of the join");
                            foreach (var other in new[] { "parts", "design", "history", "modes", "launch" }.Select(id => _root.Q(id)).Where(Shown))
                            {
                                foreach (var mine in new[] { join, bin, plate })
                                {
                                    Assert.IsFalse(other.worldBound.Overlaps(mine), $"{where}: {mine} on {other.name} at {other.worldBound}");
                                }
                            }
                            CheckFingers(_root.Q("actions"), where);
                        }
                        Hold(1);
                        yield return Arrived();
                        foreach (var id in new[] { "blend", "remove" })
                        {
                            yield return NameWithTheKeys(id, where);
                        }
                        _root.Q("space").Focus();
                    }
                }
            }
            finally
            {
                badge.RemoveFromHierarchy();
                LeavePhone(saved);
            }
        }

        // The way out of the list of designs hangs where they would be. A list that is folded away with its panel is in
        // nobody's way.
        [UnityTest]
        public IEnumerator WhatCanBeDoneWithAPartMakesWayForTheDesigns()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            ChoicesTakeNoTime();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                LoadMochi();
                UiSize.Choose(130);
                yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                yield return Open("design");
                Hold(1);
                yield return Rested();
                Assert.IsTrue(Shown(_root.Q("remove")));
                Press("open");
                yield return Rested();
                Assert.IsFalse(Shown(_root.Q("remove")), "The list is open");
                Hold(2);
                yield return Rested();
                Assert.IsFalse(Shown(_root.Q("remove")), "Also for another part");
                Press("designs-close");
                yield return Rested();
                Assert.IsTrue(Shown(_root.Q("remove")), "Closed");
                Press("open");
                yield return null;
                yield return Open("tray");
                yield return Rested();
                Assert.IsTrue(Shown(_root.Q("remove")), "Folded away with its panel");
                yield return Open("design");
                yield return Rested();
                Assert.IsFalse(Shown(_root.Q("remove")), "In sight again");
            }
            finally
            {
                LeavePhone(saved);
            }
        }

        // Taking the part away takes the button away too, and the keys go back to the ship.
        [UnityTest]
        public IEnumerator TheKeysLeaveTheBinWithIt()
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
            Assert.AreSame(_root.Q("space"), _root.panel.focusController.focusedElement);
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
                var gap = new Vector2(panel.worldBound.xMax - 4, panel.worldBound.yMin + 24);
                Assert.AreSame(panel, _root.panel.Pick(gap), "An open panel is no way to the ship");
                Press("tray-toggle");
                yield return Rested();
                Assert.AreSame(_root.Q("space"), _root.panel.Pick(middle));
                Assert.AreSame(_root.Q("space"), _root.panel.Pick(gap));
                Assert.IsFalse(Shown(_root.Q("parts-filter")));
                Assert.IsNull(ClayFaces.Colour(panel), "No clay is drawn");
                Assert.AreEqual(0, panel.resolvedStyle.backgroundColor.a, "No panel is drawn");
                Assert.IsTrue(Shown(_root.Q("tray-toggle")));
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
                        _root.Q("tray-toggle").Focus();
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

        // As close to whole points as the pixels of the screen allow.
        private static Vector2 Snapped(Vector2 place, float pixel, bool compact)
        {
            var goal = compact ? new Vector2(54, 0) : new Vector2(6, 6);
            return Mathf.Abs(place.x - goal.x) <= pixel && Mathf.Abs(place.y - goal.y) <= pixel ? goal : place;
        }

        // Until the choices and what can be done with a part have come or gone. For where they stand, not for how they move:
        // both draw themselves with an opacity of their own for exactly as long as they are on their way.
        private IEnumerator Arrived()
        {
            yield return null;
            yield return Within(5, () => new[] { "filter-options", "count-options", "actions" }.All(id => _root.Q(id).style.opacity.keyword == StyleKeyword.Null));
            yield return LayoutSettles();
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
            yield return Within(5, () => new[] { "filter-options", "count-options", "actions" }.All(id => _root.Q(id).style.opacity.keyword == StyleKeyword.Null));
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
                Field<Glide>(hud, "_growth"), Field<Glide>(kinds, "_growth"), Field<Glide>(counts, "_growth"),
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
