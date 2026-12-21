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

        // Desktop, the Pixel at both ends of the UI size, and the smallest phone at its largest, with the fewest columns
        // each should show.
        private static readonly (string Name, int Width, int Height, float Dpi, int Size, int Columns)[] LanguageScreens =
        {
            ("desktop", 1600, 900, 96, 100, 3), ("Pixel 9 Pro", 2074, 960, 360, 100, 3), ("Pixel 9 Pro", 2074, 960, 360, 130, 2),
            ("iPhone SE", 1334, 750, 326, 100, 2), ("iPhone SE", 1334, 750, 326, 130, 2)
        };

        [UnityTest]
        public IEnumerator LanguagePopUpFitsDesktopAndPhonesInEveryScript()
        {
            yield return new EnterPlayMode();
            var (menu, settings, saved, language) = (default(VisualElement), default(PanelSettings), (int?)null, (string)null);
            yield return OpenLauncher(result => (menu, settings, saved, language) = result);
            try
            {
                foreach (var screen in LanguageScreens)
                {
                    var where = $"{screen.Name} at {screen.Size}%";
                    UiSize.Choose(screen.Size);
                    yield return UsePanelScreen(settings, null, menu, screen.Width, screen.Height, screen.Dpi);
                    CheckFingers(menu.Q("sheet"), $"{where}, Settings");
                    var choice = menu.Q<Button>("language-choice");
                    Assert.IsTrue(Inside(menu.Q("sheet").worldBound, choice.worldBound), $"{where}: the language button leaves Settings");

                    yield return OpenLanguages(menu);
                    var popup = menu.Q("language-popup");
                    Assert.AreEqual(menu.panel.visualTree.worldBound, popup.worldBound, $"{where}: the dim covers the screen");
                    var card = menu.Q("language-card");
                    Assert.IsTrue(Inside(menu.Q("language-safe").worldBound, card.worldBound), $"{where}: the pop-up leaves the safe area");
                    CheckFingers(card, where);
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
                    AssertAcrossTheMiddle(list, entries.Single(entry => entry.ClassListContains("selected")), where);
                    yield return CloseLanguages(menu);
                }
            }
            finally
            {
                LeaveLauncher(settings, saved, language);
            }
        }

        // The smallest phone at the largest size, where the languages scroll: a pick closes the pop-up and the next opening
        // centres on it; keys, the wheel, a tap on the dim and Cancel do what they say.
        [UnityTest]
        public IEnumerator LanguagePopUpPicksAndAnswersKeysWheelAndDim()
        {
            yield return new EnterPlayMode();
            var (menu, settings, saved, language) = (default(VisualElement), default(PanelSettings), (int?)null, (string)null);
            yield return OpenLauncher(result => (menu, settings, saved, language) = result);
            try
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
                Assert.AreEqual(middle.name, PlayerPrefs.GetString(LanguagePreference), "Picked");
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
                Assert.AreEqual(below.name, PlayerPrefs.GetString(LanguagePreference));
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
                Assert.AreEqual(below.name, PlayerPrefs.GetString(LanguagePreference), "Cancel changes nothing");
                Assert.AreEqual(menu.Q("language-choice"), menu.panel.focusController.focusedElement, "The keys go back to the button");

                // A tap on the dim closes; a tap on the card between languages doesn't.
                yield return OpenLanguages(menu);
                var card = menu.Q("language-card").worldBound;
                yield return Click(menu, new Vector2(card.center.x, card.yMin + 2));
                Assert.IsTrue(Shown(popup), "The card is not the dim");
                yield return Click(menu, new Vector2(card.center.x, (card.yMax + menu.panel.visualTree.worldBound.yMax) / 2));
                Assert.IsFalse(Shown(popup), "The dim closes");
                Assert.AreEqual(below.name, PlayerPrefs.GetString(LanguagePreference), "The dim changes nothing");
            }
            finally
            {
                LeaveLauncher(settings, saved, language);
            }
        }

        private IEnumerator OpenLauncher(System.Action<(VisualElement, PanelSettings, int?, string)> opened)
        {
            var saved = PlayerPrefs.HasKey(SizePreference) ? PlayerPrefs.GetInt(SizePreference) : (int?)null;
            var language = PlayerPrefs.HasKey(LanguagePreference) ? PlayerPrefs.GetString(LanguagePreference) : null;
            PlayerPrefs.SetString(LanguagePreference, "en");
            // Waited for by hand: an operation yielded from a nested routine isn't.
            var load = SceneManager.LoadSceneAsync(0);
            yield return Within(30, () => load.isDone);
            yield return null;
            var document = GameObject.Find("Launcher").GetComponent<UIDocument>();
            var menu = document.rootVisualElement;
            _root = menu;
            opened((menu, document.panelSettings, saved, language));
            // The studio intro plays first in a fresh editor.
            yield return Within(60, () => GameObject.Find("Baiyuandian") == null);
            yield return Within(10, () => menu.Q<Button>("settings").enabledInHierarchy);
            SpaceJunkyardTests.Submit(menu.Q<Button>("settings"));
            yield return null;
        }

        private void LeaveLauncher(PanelSettings settings, int? saved, string language)
        {
            if (settings != null)
            {
                settings.targetTexture = null;
            }
            LeavePhone(saved);
            if (language == null)
            {
                PlayerPrefs.DeleteKey(LanguagePreference);
            }
            else
            {
                PlayerPrefs.SetString(LanguagePreference, language);
            }
            PlayerPrefs.Save();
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
            Assert.IsTrue(Inside(view, row.worldBound), $"{where}: {entry.name}'s row {row.worldBound} is out of {view}");
            Assert.IsTrue(middle || end, $"{where}: {entry.name}'s row at {row.worldBound.center.y}, the middle at {view.center.y}, offset {offset} of {room}");
        }

        // Until the list has come to rest.
        private static IEnumerator Still(ScrollView list)
        {
            var deadline = Time.realtimeSinceStartup + 3;
            var still = 0;
            var last = float.NaN;
            while (still < 4)
            {
                Assert.Less(Time.realtimeSinceStartup, deadline, "The languages kept moving");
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
