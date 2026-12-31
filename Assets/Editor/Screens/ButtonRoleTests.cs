using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.Yard.Checks;
using SpaceJunkyard.Tests.UI.Skin;
using SpaceJunkyard.World.Ships;
using Unity.Entities;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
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
            WriteBrokenShip("part");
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
            Press("design-saved-delete");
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
            yield return OpenLists();
            AssertRoles(_flight, "the lists");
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
                Assert.IsEmpty(menu.Query(className: ButtonRole.Take).ToList(), "No question has been asked");
                Assert.IsTrue(menu.Q("play").ClassListContains(ButtonRole.Go), "A new player has only this way on");
            }
        }

        // The colours that show are those of the role, whatever the screen adds.
        [UnityTest]
        public IEnumerator Yard_EachButtonHasTheColoursOfItsRole()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteBrokenShip("part");
            foreach (var state in new[] { new ShipInspection(), new ShipInspection { WingsBlocked = true }, new ShipInspection { Checking = true } })
            {
                Judge(state);
                yield return null;
                yield return LocksSettle(_root);
                AssertLooks(_root, $"Launch: {state.State}");
            }
            Press("open");
            yield return null;
            Press("design-saved-delete");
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
            yield return OpenLists();
            yield return LocksSettle(_flight);
            AssertLooks(_flight, "the lists");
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

        // A button that cannot be used is grey, whatever it does. A screen that is covered or busy dims as one instead, and what
        // was grey before stays grey under it.
        [UnityTest]
        public IEnumerator Yard_LockedButtonsAreGrey_AndACoveredScreenKeepsItsColours()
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
                yield return Locks(_root, $"Launch: {state.State}");
            }
        }

        [UnityTest]
        public IEnumerator Flight_LockedButtonsAreGrey_AndACoveredScreenKeepsItsColours()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            yield return Locks(_flight, "the flight");
            yield return Locks(GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement, "the money");
        }

        [UnityTest]
        public IEnumerator Menu_LockedButtonsAreGrey_AndACoveredScreenKeepsItsColours()
        {
            yield return new EnterPlayMode();
            yield return InLauncher(Steps);

            IEnumerator Steps(VisualElement menu, PanelSettings settings)
            {
                yield return Locks(menu, "the menu");
            }
        }

        private static IEnumerator Locks(VisualElement root, string where)
        {
            yield return Seconds(0.3f);
            // With all that lies on them, so also the open icons and the filter, and the lumps of the rows.
            var parts = root.Query<Button>().ToList().SelectMany(button => button.Query<VisualElement>().ToList())
                .Concat(root.Query(className: "choice-lump").ToList()).ToList();
            var before = parts.Select(Colours).ToList();
            var seen = parts.Select(part => part.resolvedStyle.opacity).ToList();
            ButtonLock.Set(root, false);
            yield return Seconds(0.4f);
            Assert.AreEqual(PaletteTests.Covered, root.resolvedStyle.opacity, 0.01f, $"{where} dims as one");
            for (var i = 0; i < parts.Count; i++)
            {
                AssertSame(before[i], Colours(parts[i]), $"{where}, covered: {parts[i].name}");
                Assert.IsTrue(parts[i] is not Button || Mathf.Abs(parts[i].resolvedStyle.opacity - seen[i]) < 0.01f, $"{where}: {parts[i].name} dims twice");
            }
            AssertLooks(root, $"{where}, covered");
            ButtonLock.Set(root, true);
            yield return Seconds(0.4f);
            Assert.AreEqual(1, root.resolvedStyle.opacity, 0.01f, where);

            // Now each for itself. The screen may set its own free again at once.
            var buttons = Faces(root).Where(button => button.enabledSelf).ToList();
            var open = buttons.Select(button => Colours(FaceOf(button))).ToList();
            buttons.ForEach(button => ButtonLock.Set(button, false));
            yield return Seconds(0.4f);
            Assert.IsTrue(buttons.Any(button => !button.enabledSelf), $"{where}: none stays locked");
            AssertLooks(root, $"{where}, each locked");
            // Under a dimmed screen too.
            ButtonLock.Set(root, false);
            yield return Seconds(0.4f);
            AssertLooks(root, $"{where}, each locked and covered");
            ButtonLock.Set(root, true);
            buttons.ForEach(button => ButtonLock.Set(button, true));
            yield return Seconds(0.4f);
            for (var i = 0; i < buttons.Count; i++)
            {
                AssertSame(open[i], Colours(FaceOf(buttons[i])), $"{where}, open again: {buttons[i].name}");
            }
        }

        // As drawn, not as the style has it: raised in the colour of its role or flat and grey, each time it locks, opens and changes
        // its role.
        [UnityTest]
        public IEnumerator AButtonIsDrawnAsItsRoleAndItsLockSay()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                UiSize.Choose(100);
                yield return UseScreen(1600, 900, 96);
                yield return Settle();
                var button = _root.Q<Button>("launch");
                ButtonRole.Give(button, ButtonRole.Go);
                yield return Seconds(0.3f);
                Assert.Greater(DrawnPixels(button, "go"), 0.9f, "Open");
                for (var turn = 0; turn < 3; turn++)
                {
                    ButtonLock.Set(button, false);
                    yield return Seconds(0.5f);
                    Assert.Greater(DrawnPixels(button, "locked"), 0.9f, $"Locked, turn {turn}");
                    ButtonLock.Set(button, true);
                    yield return Seconds(0.5f);
                    Assert.Greater(DrawnPixels(button, "go"), 0.9f, $"Open again, turn {turn}");
                }
                ButtonRole.Give(button, ButtonRole.Trade);
                yield return Seconds(0.3f);
                Assert.Greater(DrawnPixels(button, "trade"), 0.9f, "Another role");
            }
            finally
            {
                LeavePhone(saved);
            }
        }

        // The last berth goes while a ship is being bought. The tile was locked before and stays so, and only its look changes.
        [UnityTest]
        public IEnumerator TheTileIsDrawnGreyWithoutABerth()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            HoldBattery(Ship(World));
            SetSale(Ship(World));
            SetCash(2000);
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            try
            {
                yield return UseFlightScreen(("Desktop", 1600, 900, 96, 0, 100), GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement);
                var tile = _root.Q<Button>("again");
                yield return Within(5, () => tile.enabledSelf);
                yield return Seconds(0.5f);
                Assert.Greater(DrawnPixels(tile, "trade"), 0.9f, "For sale");
                var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
                var ledger = world.GetExistingSystem<LedgerSystem>();
                world.Unmanaged.ResolveSystemStateRef(ledger).Enabled = false;
                yield return BuyAnother();
                yield return Within(5, () => tile.ClassListContains("buying"));
                yield return Seconds(0.8f);
                Assert.Greater(DrawnPixels(tile, "trade"), 0.9f, "On its way");
                using var builders = World.CreateEntityQuery(typeof(ShipBuilder));
                World.RemoveComponent<ShipBuilder>(builders);
                world.Unmanaged.ResolveSystemStateRef(ledger).Enabled = true;
                yield return Within(5, () => !tile.ClassListContains("buying") && !tile.enabledSelf);
                yield return Seconds(0.5f);
                Assert.IsFalse(tile.ClassListContains(ButtonRole.Refused), "The money is there");
                Assert.Greater(DrawnPixels(tile, "locked"), 0.9f, "No berth");
            }
            finally
            {
                commands.panelSettings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(null);
            }
        }

        // The share of pixels in a small piece of the face, left of the middle of its lower half, that have about this colour. Light and
        // shade move it a little. A picture is read from its lower edge up.
        private float DrawnPixels(VisualElement button, string name)
        {
            const int side = 6;
            var colour = PaletteTests.Named(name);
            var scale = _screen.width / _root.panel.visualTree.layout.width;
            var area = button.worldBound;
            var picture = new Texture2D(side, side, TextureFormat.RGB24, false);
            var active = RenderTexture.active;
            RenderTexture.active = _screen;
            picture.ReadPixels(new Rect(Mathf.Round((area.xMin + 5) * scale), _screen.height - Mathf.Round((area.yMin + 0.6f * area.height) * scale), side, side), 0, 0);
            RenderTexture.active = active;
            var share = picture.GetPixels32().Count(pixel =>
                Mathf.Abs(pixel.r - colour.r) + Mathf.Abs(pixel.g - colour.g) + Mathf.Abs(pixel.b - colour.b) < 90) / (float)(side * side);
            UnityEngine.Object.Destroy(picture);
            return share;
        }

        private static void AssertSame(Color[] before, Color[] after, string where)
        {
            for (var part = 0; part < after.Length; part++)
            {
                AssertColour(before[part], after[part], $"{where}, colour {part}");
            }
        }

        // Settings is covered by the languages, which changes none of its colours.
        [UnityTest]
        public IEnumerator Settings_TheChosenSizeKeepsItsColoursBehindTheLanguages()
        {
            yield return new EnterPlayMode();
            yield return InLauncher(Steps);

            IEnumerator Steps(VisualElement menu, PanelSettings settings)
            {
                yield return OpenLanguages(menu);
                var sizes = menu.Q("sizes");
                Assert.IsFalse(sizes.enabledInHierarchy);
                foreach (var close in new[] { false, true })
                {
                    if (close)
                    {
                        SpaceJunkyardTests.Submit(menu.panel.visualTree.Q<Button>("language-close"));
                    }
                    yield return Seconds(0.4f);
                    AssertColour(PaletteTests.Named("chosen"), PaletteTests.Face(sizes.Q(className: "choice-lump")), $"The lump, closed {close}");
                    AssertColour(PaletteTests.Named("chosen-ink"),
                        sizes.Query<Button>().ToList().Single(button => button.ClassListContains("selected")).resolvedStyle.color, $"The word on it, closed {close}");
                }
            }
        }

        // Softly while something locks or opens, and only then, or the mouse and a press would be followed late. One slow
        // frame can miss the change, so each way has some tries.
        [UnityTest]
        public IEnumerator ALockIsSoftAndLeavesNothingBehind()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            foreach (var (part, changes) in new[] { (_root, "opacity"), (_root.Q("launch"), "color") })
            {
                var seen = new HashSet<bool>();
                for (var i = 0; i < 20 && (seen.Count < 2 || i % 2 != 0); i++)
                {
                    var enabled = i % 2 != 0;
                    var start = Time.realtimeSinceStartup;
                    ButtonLock.Set(part, enabled);
                    yield return null;
                    if (Time.realtimeSinceStartup - start < 0.14f)
                    {
                        seen.Add(enabled);
                        Assert.IsTrue(part.resolvedStyle.transitionProperty.Any(property => property.ToString() == changes), $"{changes}, softly: {enabled}");
                    }
                    yield return Within(5, () => !part.ClassListContains("locking"));
                    yield return null;
                    Assert.IsFalse(part.resolvedStyle.transitionProperty.Any(property => property.ToString() == changes), $"{changes}, at once again: {enabled}");
                    ButtonLock.Set(part, enabled);
                    Assert.IsFalse(part.ClassListContains("locking"), "Nothing changed");
                }
                Assert.AreEqual(2, seen.Count, "Every try was too slow");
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
                yield return Seconds(0.1f);
                var second = Time.realtimeSinceStartup;
                ButtonLock.Set(_root, true);
                yield return Seconds(first + 0.2f - second);
                if (second - first < 0.14f && Time.realtimeSinceStartup - second < 0.13f)
                {
                    seen = true;
                    Assert.IsTrue(_root.ClassListContains("locking"), "Cut short by the first");
                }
                yield return Within(5, () => !_root.ClassListContains("locking"));
            }
            Assert.IsTrue(seen, "Every try was too slow");
        }

        private static Color[] Colours(VisualElement part)
        {
            var style = part.resolvedStyle;
            return new[] { PaletteTests.Face(part), style.color, style.unityBackgroundImageTintColor };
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

        // Grey if it cannot be used now, and else the colours of its role, also where the whole screen is covered.
        private static void AssertLooks(VisualElement root, string where)
        {
            var buttons = Faces(root);
            Assert.IsNotEmpty(buttons, where);
            foreach (var button in buttons)
            {
                var name = Look(button);
                var face = FaceOf(button);
                var sign = face == button ? face : face.Q(className: "sign");
                AssertColour(PaletteTests.Named(name), PaletteTests.Face(face), $"{where}: the face of {button.name}");
                AssertColour(PaletteTests.Named(name + "-ink"), face.resolvedStyle.color, $"{where}: the words of {button.name}");
                Assert.Greater(Mathf.Min(button.resolvedStyle.opacity, face.resolvedStyle.opacity), 0.99f, $"{where}: {button.name} fades");
                if (name == "locked")
                {
                    AssertColour(PaletteTests.Named("locked-ink"), sign.resolvedStyle.unityBackgroundImageTintColor, $"{where}: the sign of {button.name}");
                }
            }
            // The picture on the head of a panel lies on a face too, which never locks.
            foreach (var face in root.Query(className: "head-face").ToList())
            {
                AssertColour(PaletteTests.Named("button"), PaletteTests.Face(face), $"{where}: the face of a head");
            }
        }

        // A command of the ship has its face inside what a finger may hit.
        private static VisualElement FaceOf(Button button)
        {
            return button.Q(className: "command-face") ?? button;
        }

        // The stations to choose from for an order, and those on the map.
        private IEnumerator OpenLists()
        {
            _root = _flight;
            PressFlight("collect");
            yield return Fold(GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement, "orbit-toggle", PanelSize.Open);
            SpaceJunkyardTests.Submit(_flight.Q<Button>(className: "map-to-stations"));
            yield return LayoutSettles();
            Assert.IsTrue(_flight.Query<StationListRow>().ToList().Any(Shown) && _flight.Query<MapStationRow>().ToList().Any(Shown), "Both lists");
        }

        // Without those that lie bare in a row or on a message, or over a face of their own, the pictures of ships,
        // designs that do not open, and the tab that is a piece of the panel of designs.
        private static List<Button> Faces(VisualElement root)
        {
            var bare = new[] { "panel-head", "station-details", "station-preview", "map-station" };
            return root.Query<Button>().ToList().Where(button => button.parent.name is not ("modes" or "speeds" or "sizes") &&
                !button.parent.ClassListContains("frame-switch") && !button.parent.ClassListContains("station-sort") && !bare.Any(button.ClassListContains) &&
                button.name is not ("pop-up-out" or "designs-close") &&
                !(button.ClassListContains("tile") && button.ClassListContains(ButtonRole.Choice)) && !button.parent.ClassListContains("faulty")).ToList();
        }

        private static string Look(Button button)
        {
            // On its way, a ship being bought is as bright as before.
            if (button.ClassListContains(ButtonLock.Locked) && !button.ClassListContains("buying"))
            {
                return "locked";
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
                ButtonRole.Refused => "locked",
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
                    ("ask-save", ButtonRole.Go), ("ask-cancel", ButtonRole.Plain), ("ask-yes", lose)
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
