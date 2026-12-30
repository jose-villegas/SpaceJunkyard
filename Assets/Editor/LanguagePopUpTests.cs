using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    // The language button in Settings opens the languages in a carousel pop-up over a dim: Auto first, each language in its
    // own name and script, the choice across the middle, several to a row where the screen is wide.
    public partial class ShipyardTests
    {
        private const string LanguagePreference = "SpaceJunkyard.Language";

        // Desktop, the Pixel at both ends of the UI size, the iPhone 15 between them, and the smallest phone at both ends,
        // with the fewest columns each should show.
        private static readonly (string Name, int Width, int Height, float Dpi, int Size, int Columns)[] LanguageScreens =
        {
            ("desktop", 1600, 900, 96, 100, 3), ("Pixel 9 Pro", 2074, 960, 360, 100, 3), ("Pixel 9 Pro", 2074, 960, 360, 130, 2),
            ("iPhone 15", 2202, 1179, 460, 115, 2), ("iPhone SE", 1334, 750, 326, 100, 2), ("iPhone SE", 1334, 750, 326, 130, 2)
        };

        [UnityTest]
        public IEnumerator LanguagePopUpFitsDesktopAndPhonesInEveryScript()
        {
            yield return new EnterPlayMode();
            yield return InLauncher(Steps);

            IEnumerator Steps(VisualElement menu, PanelSettings settings)
            {
                foreach (var screen in LanguageScreens)
                {
                    var where = $"{screen.Name} at {screen.Size}%";
                    UiSize.Choose(screen.Size);
                    yield return UsePanelScreen(settings, null, menu, screen.Width, screen.Height, screen.Dpi);
                    // The language button is a little larger until its last tap is over.
                    yield return LayoutSettles();
                    CheckFingers(menu.Q("sheet"), $"{where}, Settings");
                    var choice = menu.Q<Button>("language-choice");
                    Assert.IsTrue(Inside(menu.Q("sheet").worldBound, choice.worldBound), $"{where}: the language button leaves Settings");
                    AssertOneColumn(menu, where);

                    yield return OpenLanguages(menu);
                    var popup = menu.Q("language-popup");
                    Assert.AreEqual(menu.panel.visualTree.worldBound, popup.worldBound, $"{where}: the dim covers the screen");
                    var card = menu.Q("language-card");
                    Assert.IsTrue(Inside(menu.Q("language-safe").worldBound, card.worldBound), $"{where}: the pop-up leaves the safe area");
                    CheckFingers(card, where);
                    Assert.IsFalse(Seen(menu.Q("sheet")), $"{where}: Settings shows behind the languages");
                    var title = menu.Q<Label>("language-title");
                    var close = menu.Q<Button>("language-close");
                    Assert.AreEqual(menu.Q<Label>("language").text, title.text, $"{where}: the title");
                    Assert.IsFalse(string.IsNullOrEmpty(close.text), $"{where}: the way back has a name");
                    foreach (var part in new VisualElement[] { title, close })
                    {
                        Assert.IsTrue(Shown(part) && Inside(card.worldBound, part.worldBound), $"{where}: {part.name} at {part.worldBound} is off the pop-up {card.worldBound}");
                    }
                    var safe = menu.Q("language-safe");
                    var layout = (safe.ClassListContains("compact"), safe.ClassListContains("slim"));
                    var list = menu.Q<ScrollView>("choices");
                    var entries = Entries(list);
                    Assert.AreEqual(20, entries.Count, where);
                    Assert.AreEqual("auto", entries[0].name, $"{where}: Auto first");
                    var columns = list.contentContainer[0].childCount;
                    var widest = entries.Max(entry => entry.MeasureTextSize(entry.text, 0, VisualElement.MeasureMode.Undefined, 0,
                        VisualElement.MeasureMode.Undefined).x + entry.resolvedStyle.paddingLeft + entry.resolvedStyle.paddingRight);
                    Assert.GreaterOrEqual(columns, screen.Columns, $"{where}: languages to a row in {list.contentViewport.layout.width}, the widest {widest} and {entries[0].resolvedStyle.marginLeft} margins, panel {menu.panel.visualTree.layout.width}");
                    foreach (var entry in entries)
                    {
                        var at = $"{where}, {entry.name}";
                        Assert.IsTrue(Inside(card.worldBound, new Rect(entry.worldBound.x, card.worldBound.y, entry.worldBound.width, 1)),
                            $"{at}: {entry.worldBound} leaves the pop-up {card.worldBound}");
                        // Whole, on one line or, where the pop-up is slim, two.
                        var wraps = entry.resolvedStyle.whiteSpace == WhiteSpace.Normal;
                        var words = entry.MeasureTextSize(entry.text, entry.contentRect.width,
                            wraps ? VisualElement.MeasureMode.AtMost : VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                        Assert.LessOrEqual(words.x, entry.contentRect.width + 1, $"{at}: '{entry.text}' is cut");
                        if (wraps)
                        {
                            Assert.LessOrEqual(words.y, entry.contentRect.height + 1, $"{at}: '{entry.text}' takes more than two lines");
                        }
                        if (entry.userData is Language own)
                        {
                            var probe = new VisualElement();
                            GameLanguage.ApplyFont(probe, own);
                            Assert.AreEqual(own.Name, entry.text, $"{at}: its own name");
                            Assert.AreEqual(probe.style.unityFontDefinition, entry.style.unityFontDefinition, $"{at}: its own script");
                        }
                    }
                    Assert.AreEqual(entries.Max(entry => entry.worldBound.xMax), close.worldBound.xMax, 1, $"{where}: the way back ends with the right column");
                    AssertAcrossTheMiddle(list, entries.Single(entry => entry.ClassListContains("selected")), where);
                    yield return CloseLanguages(menu);
                    yield return null;
                    yield return Within(5, () => Seen(menu.Q("sheet")));
                    // Hidden, the pop-up has no size, which is no reason to lay its languages out again.
                    Assert.AreEqual(layout, (safe.ClassListContains("compact"), safe.ClassListContains("slim")), $"{where}: closing changed the layout");
                }
            }
        }

        // The smallest phone at the largest size, where the languages scroll: a pick closes the pop-up and the next opening
        // centres on it; keys, the wheel, a tap on the dim and Cancel do what they say.
        [UnityTest]
        public IEnumerator LanguagePopUpPicksAndAnswersKeysWheelAndDim()
        {
            yield return new EnterPlayMode();
            yield return InLauncher(Steps);

            IEnumerator Steps(VisualElement menu, PanelSettings settings)
            {
                UiSize.Choose(130);
                yield return UsePanelScreen(settings, null, menu, Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                var popup = menu.Q("language-popup");
                Assert.IsFalse(Shown(popup), "Closed in Settings");
                yield return OpenLanguages(menu);
                Assert.IsFalse(menu.Q("sheet").enabledInHierarchy, "Keys stay in the pop-up");
                var list = menu.Q<ScrollView>("choices");
                var entries = Entries(list);
                Assert.Greater(list.contentContainer.layout.height, list.contentViewport.layout.height + 60, "The languages scroll");

                // A tap on a language in the middle picks it and closes.
                var middle = entries[10];
                middle.Focus();
                yield return Still(list);
                Assert.IsTrue(Inside(list.contentViewport.worldBound, middle.worldBound), $"Focus brings {middle.name} into sight");
                yield return Click(menu, middle.worldBound.center);
                Assert.AreEqual(middle.name, Preferences.Store.GetString(LanguagePreference, ""), "Picked");
                Assert.IsFalse(Shown(popup), "A pick closes the pop-up");
                Assert.IsTrue(menu.Q("sheet").enabledInHierarchy);
                Assert.AreEqual(middle.text, menu.Q<Button>("language-choice").text, "Settings shows the pick in its own name");
                Assert.AreEqual(middle.style.unityFontDefinition, menu.Q<Button>("language-choice").style.unityFontDefinition,
                    "and its own script");

                // Opened again, on the pick, with the keys on it.
                yield return OpenLanguages(menu);
                AssertAcrossTheMiddle(list, middle, "Reopened");
                Assert.AreEqual(middle, menu.panel.focusController.focusedElement, "The keys start on the choice");

                // A key moves to the row below, which comes to the middle; Submit picks it.
                var row = Row(middle);
                Navigate(menu, NavigationMoveEvent.Direction.Down);
                yield return Still(list);
                var below = menu.panel.focusController.focusedElement as Button;
                Assert.IsNotNull(below, "A language has the keys");
                Assert.IsTrue(entries.Contains(below), $"{below.name} is a language");
                Assert.AreEqual(row + 1, Row(below), "The next row down");
                AssertAcrossTheMiddle(list, below, "Keys");
                SpaceJunkyardTests.Submit(below);
                yield return null;
                Assert.AreEqual(below.name, Preferences.Store.GetString(LanguagePreference, ""));
                Assert.IsFalse(Shown(popup), "Submit picks and closes");

                // The wheel moves a row; Cancel closes without a change.
                yield return OpenLanguages(menu);
                var before = list.scrollOffset.y;
                var wheel = WheelEvent.GetPooled(new Event { type = EventType.ScrollWheel, delta = new Vector2(0, -3),
                    mousePosition = list.contentViewport.worldBound.center });
                menu.panel.visualTree.SendEvent(wheel);
                wheel.Dispose();
                yield return Still(list);
                Assert.Less(list.scrollOffset.y, before - 10, "The wheel moves the list up a row");
                Assert.IsTrue(Shown(popup));
                Navigate(menu, null);
                yield return null;
                Assert.IsFalse(Shown(popup), "Cancel closes");
                Assert.AreEqual(below.name, Preferences.Store.GetString(LanguagePreference, ""), "Cancel changes nothing");
                Assert.AreEqual(menu.Q("language-choice"), menu.panel.focusController.focusedElement, "The keys go back to the button");

                // A tap on the dim closes; a tap on the card between languages doesn't.
                yield return OpenLanguages(menu);
                var card = menu.Q("language-card").worldBound;
                yield return Click(menu, new Vector2(card.center.x, card.yMin + 2));
                Assert.IsTrue(Shown(popup), "The card is not the dim");
                yield return Click(menu, new Vector2(card.center.x, (card.yMax + menu.panel.visualTree.worldBound.yMax) / 2));
                Assert.IsFalse(Shown(popup), "The dim closes");
                Assert.AreEqual(below.name, Preferences.Store.GetString(LanguagePreference, ""), "The dim changes nothing");
            }
        }

        // A tap between languages leaves nothing focused, so Cancel comes from the panel's root; it still closes.
        [UnityTest]
        public IEnumerator LanguagePopUpCancelsAfterATapBetweenLanguages()
        {
            yield return new EnterPlayMode();
            yield return InLauncher(Steps, true);

            IEnumerator Steps(VisualElement menu, PanelSettings settings)
            {
                var card = menu.Q("language-card").worldBound;
                yield return Click(menu, new Vector2(card.center.x, card.yMin + 2));
                Assert.IsTrue(Shown(menu.Q("language-popup")), "The card is not the dim");
                using (var cancel = NavigationCancelEvent.GetPooled())
                {
                    cancel.target = menu.panel.visualTree;
                    menu.panel.visualTree.SendEvent(cancel);
                }
                yield return null;
                AssertClosedUnchanged(menu, "Cancel from the root");
            }
        }

        // The way back in the pop-up's corner, for a finger on the smallest phone.
        [UnityTest]
        public IEnumerator LanguagePopUpClosesFromItsBackButton()
        {
            yield return new EnterPlayMode();
            yield return InLauncher(Steps, true);

            IEnumerator Steps(VisualElement menu, PanelSettings settings)
            {
                var close = menu.Q<Button>("language-close");
                Assert.IsNotNull(close, "A way back");
                CheckFingers(close, "Back in the pop-up");
                yield return Click(menu, close.worldBound.center);
                AssertClosedUnchanged(menu, "Back");
            }
        }

        // A finger drags the languages: they settle with a row across the middle, or at an end, and none is picked.
        [UnityTest]
        public IEnumerator LanguagePopUpSettlesAfterAFingerDragWithoutPicking()
        {
            yield return new EnterPlayMode();
            yield return InLauncher(Steps, true);

            IEnumerator Steps(VisualElement menu, PanelSettings settings)
            {
                var list = menu.Q<ScrollView>("choices");
                var start = list.scrollOffset.y;
                var from = list.contentViewport.worldBound.center;
                Touch(0, from, TouchPhase.Began);
                yield return null;
                for (var step = 1; step <= 7; step++)
                {
                    Touch(0, from + Vector2.down * (10 * step), TouchPhase.Moved);
                    yield return null;
                }
                Touch(0, from + Vector2.down * 70, TouchPhase.Ended);
                yield return Still(list);
                Assert.Greater(list.scrollOffset.y, start + 10, "The finger moved the list");
                Assert.IsTrue(Shown(menu.Q("language-popup")), "A drag picks nothing");
                Assert.AreEqual("en", Preferences.Store.GetString(LanguagePreference, ""));
                var view = list.contentViewport.worldBound;
                var room = list.contentContainer.layout.height - list.contentViewport.layout.height;
                var offset = list.scrollOffset.y;
                var middle = list.contentContainer.Children().Any(row => Mathf.Abs(row.worldBound.center.y - view.center.y) < 1);
                Assert.IsTrue(middle || offset < 0.5f || offset > room - 0.5f, $"Settled at {offset} of {room}");
            }
        }

        // The first and the last of the list come back across the middle, or as near as the list goes.
        [UnityTest]
        public IEnumerator LanguagePopUpReopensOnAutoAndOnTheLastLanguage()
        {
            yield return new EnterPlayMode();
            yield return InLauncher(Steps, true);

            IEnumerator Steps(VisualElement menu, PanelSettings settings)
            {
                var list = menu.Q<ScrollView>("choices");
                var entries = Entries(list);
                foreach (var pick in new[] { entries[0], entries[entries.Count - 1] })
                {
                    SpaceJunkyardTests.Submit(pick);
                    yield return null;
                    Assert.AreEqual(pick.userData is Language own ? own.Code : "", Preferences.Store.GetString(LanguagePreference, ""), pick.name);
                    yield return OpenLanguages(menu);
                    AssertAcrossTheMiddle(list, pick, $"Reopened on {pick.name}");
                    Assert.AreEqual(pick, menu.panel.focusController.focusedElement, $"The keys start on {pick.name}");
                }
            }
        }

        // The launcher enabled again with the languages open shows Settings again, closed, and opens them as before.
        [UnityTest]
        public IEnumerator LanguagePopUpComesBackClosedWhenTheLauncherIsEnabledAgain()
        {
            yield return new EnterPlayMode();
            yield return InLauncher(Steps, true);

            IEnumerator Steps(VisualElement menu, PanelSettings settings)
            {
                var launcher = GameObject.Find("Launcher").GetComponent<Launcher>();
                launcher.enabled = false;
                yield return null;
                launcher.enabled = true;
                yield return null;
                yield return null;
                Assert.IsFalse(Shown(menu.Q("language-popup")), "Closed");
                // Enabled again, the launcher starts on its home screen, as it always has.
                yield return Within(10, () => menu.Q<Button>("settings").enabledInHierarchy);
                SpaceJunkyardTests.Submit(menu.Q<Button>("settings"));
                yield return null;
                // It comes softly.
                Assert.IsTrue(menu.Q("sheet").enabledInHierarchy, "Settings answers");
                yield return Within(5, () => Seen(menu.Q("sheet")));
                yield return OpenLanguages(menu);
                AssertAcrossTheMiddle(menu.Q<ScrollView>("choices"), menu.Q<Button>("en"), "Opened again");
            }
        }

        // Volume, size and language begin and end alike. Without the height for four rows both volumes share one.
        private static void AssertOneColumn(VisualElement menu, string where)
        {
            var (sheet, choice, sizes) = (menu.Q("sheet"), menu.Q("language-choice").worldBound, menu.Q("sizes").worldBound);
            Assert.IsTrue(Inside(menu.Q("menu").worldBound, sheet.worldBound), $"{where}: Settings at {sheet.worldBound} leaves the screen");
            Assert.AreEqual(choice.xMin, sizes.xMin, 0.6f, $"{where}: the sizes begin with the language");
            Assert.AreEqual(choice.xMax, sizes.xMax, 0.6f, $"{where}: the sizes end with the language");
            var shared = menu.Q("menu").ClassListContains("slim");
            Assert.AreEqual(shared, Mathf.Abs(menu.Q("effects").worldBound.y - menu.Q("ambience").worldBound.y) < 1, $"{where}: volumes in one row");
            foreach (var volume in new[] { menu.Q("effects"), menu.Q("ambience") })
            {
                var (word, bar) = (volume.Q<Label>().worldBound, volume.Q(className: "volume-bar").worldBound);
                var (less, more) = (volume.Q(className: "less").worldBound, volume.Q(className: "more").worldBound);
                Assert.GreaterOrEqual(bar.width, 75, $"{where}: the bar of {volume.name}");
                Assert.IsTrue(less.xMax < bar.xMin && bar.xMax < more.xMin, $"{where}: less, bar and more of {volume.name}");
                Assert.IsFalse(new[] { less, bar, more }.Any(word.Overlaps), $"{where}: the word of {volume.name} is clear of its control");
                Assert.IsTrue(Inside(volume.worldBound, less) && Inside(volume.worldBound, more), $"{where}: {volume.name} keeps its buttons");
                if (!shared)
                {
                    Assert.AreEqual(choice.xMin, less.xMin, 0.6f, $"{where}: {volume.name} begins with the language");
                    Assert.AreEqual(choice.xMax, more.xMax, 0.6f, $"{where}: {volume.name} ends with the language");
                }
            }
        }

        // Two of them stand between the buttons of a volume there, and the shortest room is the smallest phone's.
        [UnityTest]
        public IEnumerator TheWordsOfSettingsFitOnTheSmallestPhone()
        {
            yield return new EnterPlayMode();
            yield return InLauncher(Steps);

            IEnumerator Steps(VisualElement menu, PanelSettings settings)
            {
                var text = (Localizer)LocalizerHost.Current;
                UiSize.Choose(130);
                yield return UsePanelScreen(settings, null, menu, 1280, 720, 320);
                foreach (var language in text.Set.All)
                {
                    text.Use(language);
                    yield return null;
                    yield return null;
                    CheckFit(menu.Q("sheet"), language.Code);
                    AssertOneColumn(menu, language.Code);
                }
                text.Use(text.Source);
            }
        }

        // The smallest phone at the largest size, with the languages open.
        private IEnumerator SmallPhoneLanguages(PanelSettings settings, VisualElement menu)
        {
            UiSize.Choose(130);
            yield return UsePanelScreen(settings, null, menu, Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
            yield return OpenLanguages(menu);
        }

        // Shown and not see-through.
        private static bool Seen(VisualElement element)
        {
            return Shown(element) && element.resolvedStyle.opacity > 0.99f;
        }

        // Closed without a change, and the keys back on the language button.
        private static void AssertClosedUnchanged(VisualElement menu, string how)
        {
            Assert.IsFalse(Shown(menu.Q("language-popup")), $"{how} closes the languages");
            Assert.AreEqual("en", Preferences.Store.GetString(LanguagePreference, ""), $"{how} changes nothing");
            Assert.AreEqual(menu.Q("language-choice"), menu.panel.focusController.focusedElement, $"{how}: the keys go back to the button");
        }

        // Settings open in the launcher, English, and on the smallest phone at the largest size the languages too; then
        // everything as it was.
        private IEnumerator InLauncher(Func<VisualElement, PanelSettings, IEnumerator> steps, bool smallPhone = false)
        {
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var language = Preferences.Store.Has(LanguagePreference) ? Preferences.Store.GetString(LanguagePreference, "") : null;
            PanelSettings settings = null;
            Preferences.Store.SetString(LanguagePreference, "en");
            try
            {
                // Waited for by hand: an operation yielded from a nested routine isn't.
                var load = SceneManager.LoadSceneAsync(SceneNames.Launcher);
                yield return Within(30, () => load.isDone);
                yield return null;
                var document = GameObject.Find("Launcher").GetComponent<UIDocument>();
                var menu = document.rootVisualElement;
                settings = document.panelSettings;
                _root = menu;
                // The studio intro plays first in a fresh editor.
                yield return Within(60, () => GameObject.Find("Baiyuandian") == null);
                yield return Within(10, () => menu.Q<Button>("settings").enabledInHierarchy);
                SpaceJunkyardTests.Submit(menu.Q<Button>("settings"));
                yield return null;
                if (smallPhone)
                {
                    yield return SmallPhoneLanguages(settings, menu);
                }
                yield return steps(menu, settings);
            }
            finally
            {
                if (settings != null)
                {
                    settings.targetTexture = null;
                }
                LeavePhone(saved);
                if (language == null)
                {
                    Preferences.Store.Delete(LanguagePreference);
                }
                else
                {
                    Preferences.Store.SetString(LanguagePreference, language);
                }
                Preferences.Store.Save();
            }
        }

        // The choice has the focus either way, so that keys go on from it.
        [UnityTest]
        public IEnumerator OnlyKeysShowAFrameAroundTheLanguage()
        {
            yield return new EnterPlayMode();
            yield return InLauncher(Steps);

            IEnumerator Steps(VisualElement menu, PanelSettings settings)
            {
                yield return OpenLanguages(menu);
                var choice = (VisualElement)menu.panel.focusController.focusedElement;
                Assert.IsTrue(choice.customStyle.TryGetValue(FocusRing.Ink, out var ring) && ring.a > 0, "Opened with the keys");
                using (var down = PointerDownEvent.GetPooled())
                {
                    down.target = menu.Q("language-title");
                    menu.SendEvent(down);
                }
                yield return null;
                yield return null;
                choice.Focus();
                yield return null;
                Assert.AreSame(choice, menu.panel.focusController.focusedElement);
                Assert.IsFalse(choice.customStyle.TryGetValue(FocusRing.Ink, out ring) && ring.a > 0, "After a finger");
            }
        }

        private static IEnumerator OpenLanguages(VisualElement menu)
        {
            SpaceJunkyardTests.Submit(menu.Q<Button>("language-choice"));
            yield return Still(menu.Q<ScrollView>("choices"));
            Assert.IsTrue(Shown(menu.Q("language-popup")), "The language button opens the pop-up");
        }

        private static IEnumerator CloseLanguages(VisualElement menu)
        {
            Navigate(menu, null);
            yield return null;
            Assert.IsFalse(Shown(menu.Q("language-popup")));
        }

        private static List<Button> Entries(ScrollView list)
        {
            return list.contentContainer.Query<Button>().ToList();
        }

        // Which row of the carousel an entry is in.
        private static int Row(VisualElement entry)
        {
            var row = entry;
            while (!row.ClassListContains(ScrollViewCarousel.RowClass))
            {
                row = row.parent;
            }
            return row.parent.IndexOf(row);
        }

        // The entry's row is across the middle of the list, or the list rests on the end that row is near.
        private static void AssertAcrossTheMiddle(ScrollView list, VisualElement entry, string where)
        {
            var view = list.contentViewport.worldBound;
            var row = entry.parent;
            while (!row.ClassListContains(ScrollViewCarousel.RowClass))
            {
                row = row.parent;
            }
            var room = Mathf.Max(0, list.contentContainer.layout.height - list.contentViewport.layout.height);
            var offset = list.scrollOffset.y;
            var middle = Mathf.Abs(row.worldBound.center.y - view.center.y) < 1;
            var end = offset < 0.5f || offset > room - 0.5f;
            Assert.IsTrue(Inside(view, row.worldBound), $"{where}: {entry.name}'s row {row.worldBound} is out of {view}, offset {offset} of {room}, {row.childCount} to a row, {row.parent.childCount} rows");
            Assert.IsTrue(middle || end, $"{where}: {entry.name}'s row at {row.worldBound.center.y}, the middle at {view.center.y}, offset {offset} of {room}");
        }

        // Until the list has come to rest.
        private static IEnumerator Still(ScrollView list)
        {
            var patience = new Patience(3);
            var still = 0;
            var last = float.NaN;
            while (still < 4)
            {
                patience.Check("The languages kept moving");
                yield return null;
                still = last.Equals(list.scrollOffset.y) ? still + 1 : 0;
                last = list.scrollOffset.y;
            }
        }

        // A mouse click at a point of the panel.
        private static IEnumerator Click(VisualElement menu, Vector2 at)
        {
            foreach (var type in new[] { EventType.MouseDown, EventType.MouseUp })
            {
                using var pointer = type == EventType.MouseDown
                    ? (EventBase)PointerDownEvent.GetPooled(new Event { type = type, mousePosition = at, button = 0, clickCount = 1 })
                    : PointerUpEvent.GetPooled(new Event { type = type, mousePosition = at, button = 0, clickCount = 1 });
                menu.panel.visualTree.SendEvent(pointer);
                yield return null;
            }
            yield return null;
        }

        // A key: an arrow, or Cancel without one.
        private static void Navigate(VisualElement menu, NavigationMoveEvent.Direction? direction)
        {
            var focused = menu.panel.focusController.focusedElement as VisualElement ?? menu;
            using EventBase key = direction == null
                ? NavigationCancelEvent.GetPooled()
                : NavigationMoveEvent.GetPooled(direction.Value);
            key.target = focused;
            focused.SendEvent(key);
        }
    }
}
