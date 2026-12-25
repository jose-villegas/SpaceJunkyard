using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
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
                Assert.IsEmpty(menu.Query(className: ButtonRole.Take).ToList(), "Only an answer takes away for good");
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
                yield return null;
                AssertLooks(_root, $"Launch: {state.State}");
            }
            Press("open");
            yield return null;
            Press("design-kept-2-delete");
            yield return null;
            yield return null;
            AssertLooks(_root, "Delete");
        }

        [UnityTest]
        public IEnumerator Flight_EachButtonHasTheColoursOfItsRole()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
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
                AssertLooks(menu, "the menu");
            }
        }

        private static void AssertLooks(VisualElement root, string where)
        {
            var looked = 0;
            foreach (var button in root.Query<Button>().ToList())
            {
                // Bare in a row, over a face of its own, a picture of a ship, or a design that does not open.
                if (button.parent.name is "modes" or "speeds" or "sizes" || button.name == "parts-filter" ||
                    button.ClassListContains("tile") && button.ClassListContains(ButtonRole.Choice) || button.parent.ClassListContains("faulty"))
                {
                    continue;
                }
                var name = Look(button);
                var style = button.resolvedStyle;
                AssertColour(PaletteTests.Named(name), style.backgroundColor, $"{where}: the face of {button.name}");
                AssertColour(PaletteTests.Named(name + "-ink"), style.color, $"{where}: the words of {button.name}");
                // Neither pressed nor marked for the keys.
                if (button.style.borderBottomColor.keyword == StyleKeyword.Null && button.focusController?.focusedElement != button)
                {
                    var lip = name == "button" && button.ClassListContains(ButtonRole.TakeLight) ? "take-sign-lip" : name + "-lip";
                    AssertColour(PaletteTests.Named(lip), style.borderBottomColor, $"{where}: the lip of {button.name}");
                }
                looked++;
            }
            Assert.Greater(looked, 0, where);
        }

        private static string Look(Button button)
        {
            if (!button.enabledInHierarchy)
            {
                return "disabled";
            }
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
