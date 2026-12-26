using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    // Every button says by its class what its tap does.
    public partial class ShipyardTests
    {
        [TestCase("CommandBar")]
        [TestCase("Launcher")]
        [TestCase("ResourcesPanel")]
        [TestCase("Shipyard")]
        public void EachButtonOfALayoutHasOneRole(string screen)
        {
            var buttons = Regex.Matches(File.ReadAllText($"Assets/UI/{screen}.uxml"), "<ui:Button[^>]*>").Select(match => match.Value).ToList();
            Assert.IsNotEmpty(buttons);
            foreach (var button in buttons)
            {
                var classes = Regex.Match(button, "class=\"([^\"]*)\"").Groups[1].Value.Split(' ');
                Assert.AreEqual(1, classes.Count(ButtonRole.All.Contains), $"{screen}: {button}");
            }
        }

        [UnityTest]
        public IEnumerator Yard_EachButtonHasOneRole()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteBrokenShips();
            AssertRoles(_root, "the yard");
            foreach (var (state, role) in new[]
                {
                    (new ShipInspection(), ButtonRole.Go), (new ShipInspection { WingsBlocked = true }, ButtonRole.Refused),
                    (new ShipInspection { Over = 150 }, ButtonRole.Refused), (new ShipInspection { Missing = ShipNeeds.Drive }, ButtonRole.Refused),
                    (new ShipInspection { Checking = true }, ButtonRole.Plain)
                })
            {
                Judge(state);
                AssertRoles(_root, $"Launch: {state.State}");
                Assert.IsTrue(_root.Q("launch").ClassListContains(role), $"{state.State}");
            }

            Press("open");
            yield return null;
            AssertRoles(_root, "the designs");
            Assert.IsEmpty(_root.Q("designs").Query(className: ButtonRole.Take).ToList(), "In a list only the sign is coloured");

            // For good: the only red button there is.
            Press("design-kept-2-delete");
            yield return null;
            AssertRoles(_root, "Delete");
            CollectionAssert.AreEqual(new[] { "ask-yes" }, _root.Query(className: ButtonRole.Take).ToList().Select(button => button.name));
            Assert.IsTrue(_root.Q("ask-cancel").ClassListContains(ButtonRole.Plain), "Cancel changes nothing");
            Press("ask-cancel");
            Press("designs-cancel");
            yield return null;

            // Undo brings it back.
            LoadMochi();
            yield return null;
            Press("reset");
            yield return null;
            AssertRoles(_root, "Reset");
            Assert.IsEmpty(_root.Query(className: ButtonRole.Take).ToList(), "Undo brings it back");
        }

        [UnityTest]
        public IEnumerator Flight_EachButtonHasOneRole()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            AssertRoles(_flight, "the flight");
            AssertRoles(GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement, "the money");
            Assert.IsEmpty(_flight.Query(className: ButtonRole.Take).ToList(), "Only an answer takes away for good");
        }

        [UnityTest]
        public IEnumerator Menu_EachButtonHasOneRole()
        {
            yield return new EnterPlayMode();
            yield return InLauncher(Steps);

            IEnumerator Steps(VisualElement menu, PanelSettings settings)
            {
                yield return OpenLanguages(menu);
                AssertRoles(menu, "the menu");
                CollectionAssert.AreEqual(new[] { "question-lose" }, menu.Query(className: ButtonRole.Take).ToList().Select(button => button.name),
                    "Only an answer takes away for good");
                Assert.IsTrue(menu.Q("play").ClassListContains(ButtonRole.Go), "A new player has only this way on");
            }
        }

        // The colours that show are those of the role, whatever the screen adds.
        [UnityTest]
        public IEnumerator Yard_EachButtonHasTheColoursOfItsRole()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteBrokenShips();
            foreach (var state in new[] { new ShipInspection(), new ShipInspection { WingsBlocked = true }, new ShipInspection { Checking = true } })
            {
                Judge(state);
                yield return null;
                yield return LocksSettle(_root);
                AssertLooks(_root, $"Launch: {state.State}");
            }
            Press("open");
            yield return null;
            Press("design-kept-2-delete");
            yield return null;
            yield return LocksSettle(_root);
            AssertLooks(_root, "Delete");
        }

        [UnityTest]
        public IEnumerator Flight_EachButtonHasTheColoursOfItsRole()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            yield return LocksSettle(_flight);
            AssertLooks(_flight, "the flight");
            AssertLooks(GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement, "the money");
        }

        [UnityTest]
        public IEnumerator Menu_EachButtonHasTheColoursOfItsRole()
        {
            yield return new EnterPlayMode();
            yield return InLauncher(Steps);

            IEnumerator Steps(VisualElement menu, PanelSettings settings)
            {
                yield return OpenLanguages(menu);
                yield return LocksSettle(menu);
                AssertLooks(menu, "the menu");
            }
        }

        // Locked for a moment, green stays green and a choice stays chosen: a coloured face dims and its words turn light, and
        // any other button fades as a whole.
        [UnityTest]
        public IEnumerator Yard_LockedButtonsKeepTheirColourAndTheirWords()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            Press("parts-filter");
            yield return null;
            Press("filter-holds");
            yield return Seconds(0.3f);
            foreach (var state in new[] { new ShipInspection(), new ShipInspection { WingsBlocked = true }, new ShipInspection { Checking = true } })
            {
                Judge(state);
                yield return Locks(_root, $"Launch: {state.State}", () =>
                {
                    AssertColour(PaletteTests.Named("chosen-locked"), _root.Q("filter-face").resolvedStyle.backgroundColor, "The filter is still set");
                    AssertColour(PaletteTests.Named("locked-ink"), _root.Q("parts-filter").Q(className: "filter-icon").resolvedStyle.unityBackgroundImageTintColor, "Its sign");
                    AssertColour(PaletteTests.Named("locked-ink"), _root.Q("filter-dot").resolvedStyle.backgroundColor, "The ring of its mark");
                    AssertColour(PaletteTests.Named("chosen-locked"), _root.Q("filter-dot")[0].resolvedStyle.backgroundColor, "The middle, as the face around it");
                    if (state.State == LaunchState.Ready)
                    {
                        AssertColour(PaletteTests.Named("locked-ink"), _root.Q("launch-mark").resolvedStyle.unityBackgroundImageTintColor, "The rocket");
                    }
                });
            }
        }

        [UnityTest]
        public IEnumerator Flight_LockedButtonsKeepTheirColourAndTheirWords()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            yield return Locks(_flight, "the flight");
            yield return Locks(GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement, "the money");
        }

        [UnityTest]
        public IEnumerator Menu_LockedButtonsKeepTheirColourAndTheirWords()
        {
            yield return new EnterPlayMode();
            yield return InLauncher(Steps);

            IEnumerator Steps(VisualElement menu, PanelSettings settings)
            {
                yield return Locks(menu, "the menu");
            }
        }

        private static IEnumerator Locks(VisualElement root, string where, Action look = null)
        {
            // Colours settle first, and afterwards the fade.
            yield return Seconds(0.3f);
            var buttons = root.Query<Button>().ToList();
            var before = buttons.Select(Colours).ToList();
            root.SetEnabled(false);
            yield return Seconds(0.3f);
            for (var i = 0; i < buttons.Count; i++)
            {
                var button = buttons[i];
                var name = Look(button);
                // Refused or on its way on its tile, or a file that does not open: all say why.
                var says = button.name == "again" && (button.ClassListContains(ButtonRole.Refused) || button.ClassListContains("buying"));
                if (!says && name is "go" or "trade" or "take" or "chosen" && !(name == "chosen" && button.ClassListContains("tile")))
                {
                    Assert.Greater(button.resolvedStyle.opacity, 0.99f, $"{where}: {button.name} fades");
                    AssertColour(PaletteTests.Named("locked-ink"), button.resolvedStyle.color, $"{where}: the words of {button.name}");
                    AssertColour(PaletteTests.Named("locked-ink"), button.resolvedStyle.unityBackgroundImageTintColor, $"{where}: the sign of {button.name}");
                    // Bare over a lump, or over a face of its own.
                    if (button.resolvedStyle.backgroundColor.a > 0)
                    {
                        AssertColour(PaletteTests.Named(name + "-locked"), button.resolvedStyle.backgroundColor, $"{where}: the face of {button.name}");
                    }
                }
                else
                {
                    // On the tile of a ship lies nothing in its own ink: number and picture have theirs.
                    var seen = button.ClassListContains("tile") ? 1 : before[i].Length;
                    AssertSame(before[i].Take(seen).ToArray(), Colours(button).Take(seen).ToArray(), $"{where}: {button.name}");
                    if (!says && !button.parent.ClassListContains("faulty"))
                    {
                        Assert.Less(button.resolvedStyle.opacity, 0.5f, $"{where}: {button.name} fades");
                    }
                }
                Assert.IsTrue(button.Query<Label>().ToList().All(words => words.resolvedStyle.opacity > 0.99f), $"{where}: {button.name} fades its words twice");
            }
            foreach (var part in root.Query(className: "choice-lump").ToList().Concat(root.Query(className: "open-face").ToList()))
            {
                AssertColour(PaletteTests.Named("chosen-locked"), part.resolvedStyle.backgroundColor, $"{where}: {part.parent.name}, still chosen");
            }
            look?.Invoke();
            root.SetEnabled(true);
            yield return Seconds(0.3f);
            for (var i = 0; i < buttons.Count; i++)
            {
                AssertSame(before[i], Colours(buttons[i]), $"{where}, open again: {buttons[i].name}");
            }
        }

        private static void AssertSame(Color[] before, Color[] after, string where)
        {
            for (var part = 0; part < after.Length; part++)
            {
                AssertColour(before[part], after[part], $"{where}, colour {part}");
            }
        }

        // Settings locks behind the languages. As they close, the lump and the words on it brighten together.
        [UnityTest]
        public IEnumerator Settings_TheSizesComeBackAtOnePace()
        {
            yield return new EnterPlayMode();
            yield return InLauncher(Steps);

            IEnumerator Steps(VisualElement menu, PanelSettings settings)
            {
                yield return OpenLanguages(menu);
                yield return Seconds(0.4f);
                var sizes = menu.Q("sizes");
                var lump = sizes.Q(className: "choice-lump");
                var word = sizes.Query<Button>().ToList().Single(button => button.ClassListContains("selected"));
                AssertColour(PaletteTests.Named("chosen-locked"), lump.resolvedStyle.backgroundColor, "Behind the languages");
                SpaceJunkyardTests.Submit(menu.panel.visualTree.Q<Button>("language-close"));
                yield return null;
                foreach (var part in new[] { lump, word })
                {
                    Assert.IsTrue(part.resolvedStyle.transitionProperty.Any(property => property.ToString() == "color"), part.name);
                    Assert.AreEqual(0.15f, part.resolvedStyle.transitionDuration.First().value, 0.001f, part.name);
                }
                yield return Seconds(0.4f);
                AssertColour(PaletteTests.Named("chosen"), lump.resolvedStyle.backgroundColor, "The lump");
                AssertColour(PaletteTests.Named("chosen-ink"), word.resolvedStyle.color, "The word on it");
            }
        }

        // Softly while something locks or opens, and only then, or the mouse and a press would be followed late.
        [UnityTest]
        public IEnumerator ALockIsSoftAndLeavesNothingBehind()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var launch = _root.Q("launch");
            foreach (var enabled in new[] { false, true })
            {
                ButtonLock.Set(_root, enabled);
                yield return null;
                Assert.IsTrue(launch.resolvedStyle.transitionProperty.Any(property => property.ToString() == "background-color"), $"Softly: {enabled}");
                yield return Within(5, () => !_root.ClassListContains("locking"));
                yield return null;
                Assert.IsFalse(launch.resolvedStyle.transitionProperty.Any(property => property.ToString() == "background-color"), $"At once again: {enabled}");
                ButtonLock.Set(_root, enabled);
                Assert.IsFalse(_root.ClassListContains("locking"), "Nothing changed");
            }
        }

        // The end of the first change must not cut the second one short. A slow frame can miss the moment, so it has some tries.
        [UnityTest]
        public IEnumerator ALockThatChangesAgainAtOnceIsSoftToo()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var seen = false;
            for (var i = 0; i < 10 && !seen; i++)
            {
                var first = Time.realtimeSinceStartup;
                ButtonLock.Set(_root, false);
                yield return Seconds(0.15f);
                var second = Time.realtimeSinceStartup;
                ButtonLock.Set(_root, true);
                yield return Seconds(first + 0.3f - second);
                if (second - first < 0.24f && Time.realtimeSinceStartup - second < 0.22f)
                {
                    seen = true;
                    Assert.IsTrue(_root.ClassListContains("locking"), "Cut short by the first");
                }
                yield return Within(5, () => !_root.ClassListContains("locking"));
            }
            Assert.IsTrue(seen, "Every try was too slow");
        }

        private static Color[] Colours(Button button)
        {
            var style = button.resolvedStyle;
            return new[] { style.backgroundColor, style.color, style.unityBackgroundImageTintColor };
        }

        // Save has its sign, and its word has room beside it, on a phone too.
        [UnityTest]
        public IEnumerator Yard_SaveAndOpenFitInEveryLanguage()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var text = (Localizer)LocalizerHost.Current;
            var layouts = new HashSet<bool>();
            try
            {
                UiSize.Choose(100);
                foreach (var (width, height, dpi) in new[] { (1334, 750, 326f), (1600, 900, 96f) })
                {
                    yield return UseScreen(width, height, dpi);
                    var compact = _root.Q("yard").ClassListContains("compact");
                    layouts.Add(compact);
                    if (compact)
                    {
                        Press("design-toggle");
                        yield return LayoutSettles();
                    }
                    foreach (var language in text.Set.All)
                    {
                        text.Use(language);
                        yield return null;
                        yield return null;
                        foreach (var name in new[] { "save", "open" })
                        {
                            var button = _root.Q<Button>(name);
                            var needs = button.MeasureTextSize(button.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                            // Best fit shrinks from the usual size down to 11.
                            Assert.LessOrEqual(needs.x * 11 / (compact ? 15 : 16), button.contentRect.width + 0.5f, $"{language.Code} at {width}x{height}: {name}");
                        }
                    }
                }
                Assert.AreEqual(2, layouts.Count, "Small and large");
                var sign = _root.Q("save").resolvedStyle;
                Assert.AreEqual("save", sign.backgroundImage.texture?.name);
                AssertColour(PaletteTests.Named("go-sign"), sign.unityBackgroundImageTintColor, "It keeps");
            }
            finally
            {
                text.Use(text.Source);
                LeavePhone(saved);
            }
        }

        // While something locks or is set free, its colours are on their way.
        private static IEnumerator LocksSettle(VisualElement root)
        {
            yield return Within(5, () => !root.ClassListContains("locking") && root.Q(className: "locking") == null);
            yield return null;
        }

        // Locked, a coloured face has its dim colours, and any other keeps its own under the fade.
        private static void AssertLooks(VisualElement root, string where)
        {
            var looked = 0;
            foreach (var button in root.Query<Button>().ToList())
            {
                // Bare in a row or on a message, over a face of its own, a picture of a ship, or a design that does not open.
                if (button.parent.name is "modes" or "speeds" or "sizes" || button.name is "parts-filter" or "pop-up-out" ||
                    button.ClassListContains("tile") && button.ClassListContains(ButtonRole.Choice) || button.parent.ClassListContains("faulty"))
                {
                    continue;
                }
                var name = Look(button);
                var style = button.resolvedStyle;
                var locked = !button.enabledInHierarchy && (name is "go" or "trade" or "take" or "chosen");
                var face = locked ? name + "-locked" : name;
                AssertColour(PaletteTests.Named(face), style.backgroundColor, $"{where}: the face of {button.name}");
                AssertColour(PaletteTests.Named(locked ? "locked-ink" : name + "-ink"), style.color, $"{where}: the words of {button.name}");
                // Neither pressed nor marked for the keys.
                if (button.style.borderBottomColor.keyword == StyleKeyword.Null && button.focusController?.focusedElement != button)
                {
                    var lip = name == "button" && button.ClassListContains(ButtonRole.TakeLight) ? "take-sign-lip" : face + "-lip";
                    AssertColour(PaletteTests.Named(lip), style.borderBottomColor, $"{where}: the lip of {button.name}");
                }
                looked++;
            }
            Assert.Greater(looked, 0, where);
        }

        private static string Look(Button button)
        {
            if (button.ClassListContains(ButtonRole.Choice) &&
                (new[] { "active", "chosen", "selected" }.Any(button.ClassListContains) || button.parent.ClassListContains("open")))
            {
                return "chosen";
            }
            return ButtonRole.All.Single(button.ClassListContains) switch
            {
                ButtonRole.Go => "go",
                ButtonRole.Trade => "trade",
                ButtonRole.Take => "take",
                ButtonRole.Refused => "refused",
                _ => "button"
            };
        }

        // The question before a new game, and the menu behind it.
        private static void AssertAnswers(VisualElement menu, string lose, string where)
        {
            AssertRoles(menu, where);
            AssertLooks(menu, where);
            foreach (var (name, role) in new[]
                {
                    ("continue", ButtonRole.Go), ("play", ButtonRole.Plain), ("settings", ButtonRole.Plain),
                    ("question-save", ButtonRole.Go), ("question-cancel", ButtonRole.Plain), ("question-lose", lose)
                })
            {
                Assert.IsTrue(menu.Q(name).ClassListContains(role), $"{where}: {name} is {role}");
                // A game that nobody could read cannot go on. Everything else can be pressed.
                var locked = name == "continue" && lose == ButtonRole.Plain;
                Assert.AreEqual(!locked, menu.Q(name).enabledSelf, $"{where}: {name} is open");
                Assert.AreEqual(!locked, menu.Q(name).enabledInHierarchy, $"{where}: {name} is open, with all it lies in");
            }
        }

        private static void AssertRoles(VisualElement root, string where)
        {
            var buttons = root.Query<Button>().ToList();
            Assert.IsNotEmpty(buttons, where);
            foreach (var button in buttons)
            {
                Assert.AreEqual(1, ButtonRole.All.Count(button.ClassListContains), $"{where}: {button.name} has {string.Join(" ", button.GetClasses())}");
            }
        }
    }
}
