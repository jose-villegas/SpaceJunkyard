using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Skin;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.Tests.UI.Skin;
using SpaceJunkyard.World.Ships;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // The yard's actions as icons, Reset asking first, and Mochi in the list Open shows.
    public partial class ShipyardTests
    {
        private static readonly string[] Glyphs = { "blend", "remove", "undo", "reset" };

        // Reset asks first. Cancel, Back, Escape and a tap beside the question keep the design; Reset starts over, and Undo
        // brings the design back.
        [UnityTest]
        public IEnumerator ResetAsksFirstAndUndoBringsTheDesignBack()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var text = (Localizer)LocalizerHost.Current;
            var ask = _root.Q("ask");
            Assert.IsNotNull(ask, "Reset asks first");
            LoadMochi();
            yield return null;
            var mochi = JsonUtility.ToJson(_yard.Draft.Blueprint);
            var ways = new (string Name, Action Cancel)[]
            {
                ("Cancel", () => Press("ask-cancel")),
                ("Back", () =>
                {
                    using var back = NavigationCancelEvent.GetPooled();
                    var focused = (VisualElement)_root.panel.focusController.focusedElement;
                    back.target = focused;
                    focused.SendEvent(back);
                }),
                ("Escape", () => Key(KeyCode.Escape)),
                ("a tap beside it", () => Tap(ask.worldBound.min + new Vector2(12, 12)))
            };
            foreach (var (name, cancel) in ways)
            {
                Press("reset");
                yield return null;
                yield return null;
                Assert.IsTrue(Shown(ask), name);
                Assert.AreEqual(mochi, JsonUtility.ToJson(_yard.Draft.Blueprint), $"{name}: asking changes nothing");
                Assert.AreEqual(RoleText.Bare(text.Get("yard.resetAsk")), _root.Q<RoleText>("ask-question").Words);
                Assert.AreEqual(RoleText.Bare(text.Get("yard.resetNote")), _root.Q<RoleText>("ask-note").Words);
                Assert.AreEqual(text.Get("menu.cancel"), _root.Q<Button>("ask-cancel").text);
                Assert.AreEqual(text.Get("yard.reset"), _root.Q<Button>("ask-yes").text);
                AssertColour(PaletteTests.Named("button"), PaletteTests.Face(_root.Q("ask-yes")), "Undo brings it back");
                AssertColour(PaletteTests.Named("take-sign"), _root.Q("ask-yes").resolvedStyle.unityBackgroundImageTintColor, "Reset takes away");
                Assert.AreSame(_root.Q("ask-cancel"), _root.panel.focusController.focusedElement, "Enter keeps the design");
                CheckFit(_root.Q("ask-box"), name);
                if (name == "a tap beside it")
                {
                    yield return Pass(Question.SettleSeconds);
                }
                cancel();
                yield return Within(2, () => !Shown(ask));
                Assert.IsFalse(Shown(ask), name);
                Assert.AreEqual(mochi, JsonUtility.ToJson(_yard.Draft.Blueprint), $"{name} keeps the design");
            }
            Assert.IsTrue(Shown(_root.Q("tray")), "The tap beside the question went no further");
            yield return StartOver();
            Assert.IsFalse(Shown(ask));
            AssertSpecs("$0", "$1000", "0", "0");
            Press("undo");
            Assert.AreEqual(mochi, JsonUtility.ToJson(_yard.Draft.Blueprint), "Undo brings it back");
        }

        // Open lists Mochi first, built in, then the design saved last. Mochi is never deleted or written over: Save writes
        // only the player's own design. The empty yard says where to find Mochi.
        [UnityTest]
        public IEnumerator OpenListsMochiFirstAndSaveNeverReplacesIt()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var text = (Localizer)LocalizerHost.Current;
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            Assert.IsNull(_root.Q("example"), "Mochi is in the list Open shows");
            StringAssert.StartsWith(text.Get("yard.hint"), Status());
            StringAssert.Contains("Mochi", Status(), "The empty yard says where Mochi is");
            var list = _root.Q("designs");
            Assert.IsNotNull(list, "Open lists the designs");
            var mochi = JsonUtility.ToJson(ShipBlueprintTests.Mochi());
            try
            {
                foreach (var phone in new[] { (Name: "Desktop", Width: 1600, Height: 900, Dpi: 96f), Phones[0] })
                {
                    UiSize.Choose(phone.Name == "Desktop" ? 100 : 130);
                    yield return UseScreen(phone.Width, phone.Height, phone.Dpi);
                    yield return Open("design");
                    Press("open");
                    yield return null;
                    yield return null;
                    var where = phone.Name;
                    const string leave = "designs-close";
                    Assert.IsTrue(Shown(list), where);
                    Assert.IsTrue(Inside(_root.Q("design").worldBound, list.worldBound), $"{where}: inside the design panel");
                    Assert.AreEqual(new[] { "design-mochi" }, Choices(list), $"{where}: nothing saved yet");
                    Assert.AreEqual("Mochi", _root.Q<Label>("design-mochi-name").text, where);
                    Assert.AreEqual(text.Get("yard.builtIn"), _root.Q<Label>("design-built-in").text, where);
                    Assert.AreEqual(text.Get("menu.back"), _root.Q(leave).tooltip, where);
                    Assert.AreSame(_root.Q("design-mochi"), _root.panel.focusController.focusedElement, where);
                    CheckFit(list, where);
                    CheckFingers(list, where);
                    Press(leave);
                    yield return null;
                    Assert.IsFalse(Shown(list), $"{where}: Cancel");
                }
                LeavePhone(saved);
                yield return null;
                yield return null;
                LoadMochi();
                yield return null;
                Assert.IsFalse(Shown(list), "Choosing closes the list");
                Assert.AreEqual(mochi, JsonUtility.ToJson(_yard.Draft.Blueprint));
                Assert.AreEqual("Mochi", ShownName());

                // The player's own design, saved under its own name.
                NameShip("Kumo");
                Tap("tank.standard");
                yield return null;
                var kumo = JsonUtility.ToJson(_yard.Draft.Blueprint);
                Assert.AreNotEqual(mochi, kumo);
                SaveShip();
                yield return DesignStored();
                Press("open");
                yield return null;
                yield return null;
                Assert.AreEqual(new[] { "design-mochi", "design-saved", "design-saved-delete" }, Choices(list), "Mochi first");
                Assert.AreEqual("Mochi", _root.Q<Label>("design-mochi-name").text);
                Assert.AreEqual("Kumo", _root.Q<Label>("design-saved-name").text);
                Assert.Less(_root.Q("design-mochi").worldBound.yMax, _root.Q("design-saved").worldBound.yMin);
                Key(KeyCode.Escape);
                yield return null;
                Assert.IsFalse(Shown(list), "Escape closes the list");
                Assert.AreEqual(kumo, JsonUtility.ToJson(_yard.Draft.Blueprint), "and opens nothing");
                Press("open");
                Press("design-mochi");
                yield return null;
                Assert.AreEqual(mochi, JsonUtility.ToJson(_yard.Draft.Blueprint), "Saving never wrote over Mochi");
                Assert.AreEqual("Mochi", ShownName());
                Press("open");
                Press("design-saved");
                yield return null;
                Assert.AreEqual(kumo, JsonUtility.ToJson(_yard.Draft.Blueprint), "The saved design opens");
                Assert.AreEqual("Kumo", ShownName());
            }
            finally
            {
                LeavePhone(saved);
            }
        }

        // An icon says what it does while the mouse is over it, while it has the keys, and after a finger rests on it; a
        // finger that rested does not press it. Flat and grey while there is nothing to act on. Soft joins change their
        // picture and turn teal. The names fit the smallest phone at the largest size in every language.
        [UnityTest]
        public IEnumerator IconsSayWhatTheyDoWhenAsked()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var text = (Localizer)LocalizerHost.Current;
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var tip = _root.Q<Label>("name-tip");
            var ink = PaletteTests.Named("button-ink");
            var takes = PaletteTests.Named("take-sign");
            try
            {
                foreach (var name in new[] { "blend", "remove", "undo" })
                {
                    var icon = _root.Q<Button>(name);
                    Assert.IsFalse(icon.enabledInHierarchy, $"{name}: nothing to act on");
                    AssertColour(PaletteTests.Named("locked"), PaletteTests.Face(icon.Q(className: "cell-face")), name);
                    AssertColour(PaletteTests.Named("locked-ink"), Sign(name).unityBackgroundImageTintColor, name);
                }
                LoadMochi();
                Tap("tank.standard");
                // Set free, they brighten softly.
                yield return Within(3, () => (Color32)Sign("remove").unityBackgroundImageTintColor is var now && now.r == takes.r && now.g == takes.g && now.b == takes.b);
                foreach (var (name, colour, picture) in new[]
                         {
                             ("remove", takes, "trash-2"), ("undo", ink, "undo-2"),
                             ("reset", takes, "eraser")
                         })
                {
                    var icon = _root.Q<Button>(name);
                    Assert.IsTrue(icon.enabledInHierarchy, name);
                    Assert.AreEqual("", icon.text, $"{name} has no words of its own");
                    Assert.AreEqual(text.Get("yard." + name), icon.tooltip, name);
                    Assert.AreEqual(1, icon.resolvedStyle.opacity, 0.01f, name);
                    AssertColour(colour, Sign(name).unityBackgroundImageTintColor, name);
                    Assert.AreEqual(picture, Sign(name).backgroundImage.texture?.name, name);
                }
                // Soft joins, on and off: the melted picture on a chosen face, or the seam on a plain one.
                var blend = _root.Q<Button>("blend");
                Assert.IsTrue(blend.enabledInHierarchy);
                Assert.AreEqual("", blend.text);
                Assert.AreEqual(text.Get("yard.blend"), blend.tooltip);
                for (var press = 0; press < 3; press++)
                {
                    var soft = blend.ClassListContains("active");
                    var sign = _root.Q(soft ? "joins-soft" : "joins-hard");
                    var other = _root.Q(soft ? "joins-hard" : "joins-soft");
                    yield return Within(3, () => sign.resolvedStyle.opacity >= 0.98f && other.resolvedStyle.opacity <= 0.02f);
                    Assert.AreEqual(sign.name, sign.resolvedStyle.backgroundImage.texture?.name, $"soft {soft}");
                    Assert.AreEqual(1, sign.resolvedStyle.opacity, 0.02f, $"soft {soft}");
                    Assert.AreEqual(0, other.resolvedStyle.opacity, 0.02f, $"soft {soft}");
                    AssertColour(soft ? PaletteTests.Named("chosen-ink") : ink, sign.resolvedStyle.unityBackgroundImageTintColor, $"soft {soft}");
                    AssertColour(PaletteTests.Named(soft ? "chosen" : "button"), PaletteTests.Face(blend.Q(className: "cell-face")),
                        $"soft {soft}");
                    Press("blend");
                    yield return Rested();
                    Assert.AreNotEqual(soft, blend.ClassListContains("active"), "Each press turns soft joins over");
                }

                // The mouse over an icon.
                foreach (var name in new[] { "remove", "undo" })
                {
                    Point(EventType.MouseMove, _root.Q(name).worldBound.center);
                    yield return null;
                    yield return null;
                    CheckGlyphName(name, $"{name} under the mouse");
                }
                // Off the screen, so that a mouse left over the yard names nothing when the screen changes.
                Point(EventType.MouseMove, new Vector2(-100, -100));

                // A finger resting on Reset names it and does not ask.
                var reset = _root.Q("reset").worldBound.center;
                Touch(0, reset, TouchPhase.Began);
                var until = Time.realtimeSinceStartup + 0.7f;
                while (Time.realtimeSinceStartup < until)
                {
                    yield return null;
                }
                CheckGlyphName("reset", "a finger resting on Reset");
                Touch(0, reset, TouchPhase.Ended);
                yield return null;
                yield return null;
                Assert.IsFalse(Shown(_root.Q("ask")), "Resting only asked for the name");
                Assert.IsTrue(tip.ClassListContains("shown"), "The name stays a moment after the finger lifts");
                // A quick tap presses it.
                Tap("reset");
                yield return null;
                Assert.IsTrue(Shown(_root.Q("ask")), "A tap asks");
                Press("ask-cancel");
                // The keys go back to Reset once the question has faded.
                yield return Within(2, () => !Shown(_root.Q("ask")));

                // The keys on an icon, in every language on the smallest phone at the largest size.
                UiSize.Choose(130);
                yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                yield return Open("design");
                foreach (var language in text.Set.All)
                {
                    text.Use(language);
                    foreach (var name in Glyphs)
                    {
                        yield return NameWithTheKeys(name, $"{language.Code}: {name} with the keys");
                    }
                }
            }
            finally
            {
                text.Use(text.Source);
                LeavePhone(saved);
            }
        }

        // With a design saved, the list Open shows fits the smallest phone at the largest size: the designs slide in the
        // room the panel has, each comes whole into sight when it has the keys, and the way out stays clear of Launch.
        [UnityTest]
        public IEnumerator OpenListFitsTheSmallestPhoneWithASavedDesign()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                LoadMochi();
                NameShip("Mochi with a name too long for the row");
                Tap("tank.standard");
                var kept = JsonUtility.ToJson(_yard.Draft.Blueprint);
                SaveShip();
                UiSize.Choose(130);
                yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                // The desktop has the same shape, so the phone's own layout comes a little later.
                yield return Within(10, () => _root.Q("yard").ClassListContains("narrow"));
                yield return Open("design");
                Press("open");
                yield return null;
                yield return null;
                Assert.Less(_root.Q("design").layout.height, 200, "The room the smallest phone has");
                var list = _root.Q("designs");
                Assert.AreEqual(new[] { "design-mochi", "design-saved", "design-saved-delete" },
                    list.Query<Button>().Where(item => Displayed(item)).ToList().Select(item => item.name).ToArray());
                var nameBox = Box(_root.Q("design-saved-name"));
                Assert.AreEqual(Box(_root.Q("design-mochi-name")).xMin, nameBox.xMin, 0.1f, "Names align");
                Assert.Less(nameBox.xMax, Box(_root.Q("design-saved-delete")).xMin, "A long name ends before the bin");
                foreach (var name in new[] { "designs-close", "design-mochi", "design-saved", "design-saved-delete" })
                {
                    _root.Q(name).Focus();
                    yield return null;
                    yield return null;
                    yield return null;
                    Assert.IsTrue(Shown(_root.Q(name)), name);
                    var row = _root.Q(name).worldBound;
                    var design = _root.Q("design").worldBound;
                    var window = _root.Q(name).GetFirstAncestorOfType<ScrollView>()?.contentViewport.worldBound ?? design;
                    Assert.IsTrue(Inside(design, row), $"{name} at {row} leaves the panel {design}");
                    Assert.IsTrue(Inside(window, row), $"{name} at {row} is not whole in sight of {window}");
                    Assert.IsFalse(row.Overlaps(_root.Q("launch-panel").worldBound), $"{name} at {row} runs into Launch");
                    foreach (var other in list.Query<Button>().Where(item => item.name != name && Shown(item)).ToList())
                    {
                        Assert.IsFalse(row.Overlaps(other.worldBound), $"{name} at {row} covers {other.name} at {other.worldBound}");
                    }
                }
                // The panel keeps to its column: Launch whole on the screen, under the panel.
                var screen = _root.panel.visualTree.worldBound;
                var bottom = _root.Q("launch-panel").worldBound;
                Assert.IsTrue(Inside(screen, bottom), $"Launch at {bottom} leaves {screen}");
                Assert.LessOrEqual(_root.Q("design").worldBound.yMax, bottom.yMin + 0.5f, $"design {_root.Q("design").worldBound} over Launch {bottom}");
                CheckFingers(list, "SE at 130 %");
                Press("design-saved-delete");
                yield return null;
                Assert.IsTrue(Shown(_root.Q("ask")), "The bin asks without opening the design");
                Assert.IsTrue(_root.Q("design").ClassListContains("choosing"));
                Press("ask-cancel");
                yield return Within(2, () => _root.panel.focusController.focusedElement == _root.Q("design-saved-delete"));
                Press("design-saved");
                yield return null;
                Assert.IsFalse(Shown(_root.Q("ask")), "The row opens without asking to delete");
                Assert.IsFalse(_root.Q("design").ClassListContains("choosing"));
                Assert.IsTrue(File.Exists(_yard.DraftPath));
                Assert.AreEqual(kept, JsonUtility.ToJson(_yard.Draft.Blueprint), "Every choice can be made");
            }
            finally
            {
                LeavePhone(saved);
            }
        }

        // The list Open shows covers the name, the figures, Open and Save, and no key reaches those: not to press Save
        // unseen. Launch stays within reach, and every way out of the list gives them back.
        [UnityTest]
        public IEnumerator OpenListKeepsTheKeysOffWhatItCovers()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            Tap("tank.standard");
            SaveShip();
            yield return DesignStored();
            var saved = File.ReadAllBytes(_yard.DraftPath);
            // Saving again would write another design.
            Tap("drive.booster");
            Press("open");
            yield return null;
            yield return null;
            var covered = new[] { _root.Q("name-edit"), _root.Q("details"), _root.Q("design-actions") };
            var visited = new HashSet<string>();
            var reached = new HashSet<string>();
            foreach (var way in new[]
                     {
                         NavigationMoveEvent.Direction.Previous, NavigationMoveEvent.Direction.Next, NavigationMoveEvent.Direction.Up,
                         NavigationMoveEvent.Direction.Down, NavigationMoveEvent.Direction.Left, NavigationMoveEvent.Direction.Right
                     })
            {
                _root.Q("design-mochi").Focus();
                for (var i = 0; i < 40; i++)
                {
                    if (_root.panel.focusController.focusedElement is not VisualElement from)
                    {
                        break;
                    }
                    using (var move = NavigationMoveEvent.GetPooled(way))
                    {
                        move.target = from;
                        from.SendEvent(move);
                    }
                    yield return null;
                    if (_root.panel.focusController.focusedElement is not VisualElement now)
                    {
                        break;
                    }
                    visited.Add(now.name);
                    if (covered.Any(item => item.Contains(now)))
                    {
                        reached.Add(now.name);
                        if (now.name == "save")
                        {
                            SaveShip();
                        }
                    }
                }
            }
            Assert.IsTrue(_root.Q("design").ClassListContains("choosing"), "The list stayed open");
            Assert.IsEmpty(reached, "Keys reached what the list covers");
            CollectionAssert.AreEqual(saved, File.ReadAllBytes(_yard.DraftPath), "The saved design");
            CollectionAssert.IsSubsetOf(new[] { "design-mochi", "design-saved", "design-saved-delete", "designs-close", "launch" }, visited);

            foreach (var way in new[] { "design-mochi", "design-saved", "designs-close", "Escape" })
            {
                if (!_root.Q("design").ClassListContains("choosing"))
                {
                    Press("open");
                }
                yield return null;
                yield return null;
                Assert.IsFalse(Shown(_root.Q("save")), $"{way}: covered");
                if (way == "Escape")
                {
                    Key(KeyCode.Escape);
                }
                else
                {
                    Press(way);
                }
                yield return null;
                if (Shown(_root.Q("ask")))
                {
                    // Once, as the booster was never saved.
                    Assert.AreEqual("design-mochi", way);
                    yield return AnswerWith("ask-yes");
                }
                yield return null;
                yield return null;
                foreach (var name in new[] { "name-edit", "open", "save" })
                {
                    Assert.IsTrue(Shown(_root.Q(name)) && _root.Q(name).enabledInHierarchy, $"{way}: {name} is back");
                }
                _root.Q("save").Focus();
                Assert.AreEqual(_root.Q("save"), _root.panel.focusController.focusedElement, $"{way}: Save takes the keys again");
            }
            CollectionAssert.AreEqual(saved, File.ReadAllBytes(_yard.DraftPath), "The saved design in the end");
        }

        // A tap between the designs leaves nothing with the keys, so Cancel and Escape come from the panel's root. Either
        // still closes the list.
        [UnityTest]
        public IEnumerator OpenListClosesAfterATapBetweenTheDesigns()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            var design = JsonUtility.ToJson(_yard.Draft.Blueprint);
            foreach (var escape in new[] { false, true })
            {
                Press("open");
                yield return null;
                yield return null;
                var above = _root.Q("design-mochi").worldBound;
                Tap(new Vector2(above.center.x, above.yMax + 20));
                yield return null;
                Assert.IsTrue(_root.Q("design").ClassListContains("choosing"));
                Assert.IsNull(_root.panel.focusController.focusedElement, "The tap took the focus away");
                var top = _root.panel.visualTree;
                using (EventBase back = escape
                           ? KeyDownEvent.GetPooled('\0', KeyCode.Escape, EventModifiers.None)
                           : NavigationCancelEvent.GetPooled())
                {
                    back.target = top;
                    top.SendEvent(back);
                }
                yield return null;
                Assert.IsFalse(_root.Q("design").ClassListContains("choosing"), escape ? "Escape" : "Cancel");
                Assert.AreEqual(design, JsonUtility.ToJson(_yard.Draft.Blueprint));
            }
        }

        // While Reset asks, the yard behind waits: the keys stay on the question, a submit answers it, and a part being
        // dragged is put down rather than moved on by a finger that is still on the screen.
        [UnityTest]
        public IEnumerator ResetQuestionHoldsTheKeysAndStopsTheHands()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return Settle();
            var mochi = JsonUtility.ToJson(_yard.Draft.Blueprint);
            var ask = _root.Q("ask");
            Press("reset");
            yield return null;
            var cancel = ask.Q<Button>("ask-cancel");
            Assert.AreSame(cancel, ask.focusController.focusedElement);
            Assert.IsTrue(ask.ClassListContains(InputInUse.Keys), "A keyboard opener shows the focus");
            using (var move = PointerMoveEvent.GetPooled(new Event
                   {
                       type = EventType.MouseMove, mousePosition = ask.worldBound.center, delta = Vector2.right
                   }))
            {
                move.target = ask;
                ask.SendEvent(move);
            }
            Assert.IsFalse(ask.ClassListContains(InputInUse.Keys), "Moving the mouse hides the focus mark");
            Assert.AreSame(cancel, ask.focusController.focusedElement);
            Key(KeyCode.Tab);
            Assert.IsTrue(ask.ClassListContains(InputInUse.Keys), "The next key shows the focus again");
            foreach (var way in new[] { "Tab", "Shift+Tab", "Next", "Previous" })
            {
                for (var i = 0; i < 3; i++)
                {
                    var focused = (VisualElement)_root.panel.focusController.focusedElement;
                    switch (way)
                    {
                        case "Tab":
                            Key(KeyCode.Tab);
                            break;
                        case "Shift+Tab":
                            Key(KeyCode.Tab, EventModifiers.Shift);
                            break;
                        default:
                            using (var move = NavigationMoveEvent.GetPooled(way == "Next" ? NavigationMoveEvent.Direction.Next :
                                       NavigationMoveEvent.Direction.Previous))
                            {
                                move.target = focused;
                                focused.SendEvent(move);
                            }
                            break;
                    }
                    yield return null;
                    var now = _root.panel.focusController.focusedElement as VisualElement;
                    Assert.IsTrue(now != null && ask.Contains(now), $"{way} {i + 1}: the keys went to {now?.name}");
                }
            }
            _root.Q("ask-cancel").Focus();
            using (var submit = NavigationSubmitEvent.GetPooled())
            {
                var focused = (VisualElement)_root.panel.focusController.focusedElement;
                submit.target = focused;
                focused.SendEvent(submit);
            }
            yield return Within(2, () => !Shown(ask));
            Assert.AreEqual(mochi, JsonUtility.ToJson(_yard.Draft.Blueprint));
            Assert.AreEqual(SceneNames.Shipyard, SceneManager.GetActiveScene().name);

            // A part on the move when a second finger asks to start over.
            var from = At(Part(1).Position);
            Touch(0, from, TouchPhase.Began);
            Touch(0, from + new Vector2(20, 0), TouchPhase.Moved);
            Touch(0, from + new Vector2(40, 0), TouchPhase.Moved);
            yield return null;
            Tap("reset", 1);
            yield return null;
            Assert.IsTrue(Shown(ask), "The second finger asked");
            var put = JsonUtility.ToJson(_yard.Draft.Blueprint);
            Touch(0, from + new Vector2(120, 60), TouchPhase.Moved);
            Touch(0, from + new Vector2(160, 80), TouchPhase.Moved);
            Touch(0, from + new Vector2(160, 80), TouchPhase.Ended);
            yield return null;
            Assert.AreEqual(put, JsonUtility.ToJson(_yard.Draft.Blueprint), "The question put the part down");
            Assert.IsTrue(Shown(ask));
            Press("ask-cancel");
            yield return Within(2, () => !Shown(ask));

            // A finger already on a card or an icon no longer presses it.
            foreach (var name in new[] { "tank.standard", "remove" })
            {
                Hold(1);
                yield return null;
                var held = _root.Q(name).worldBound.center;
                var before = JsonUtility.ToJson(_yard.Draft.Blueprint);
                Touch(0, held, TouchPhase.Began);
                Tap("reset", 1);
                yield return null;
                Assert.IsTrue(Shown(ask), name);
                Touch(0, held, TouchPhase.Ended);
                yield return null;
                Assert.AreEqual(before, JsonUtility.ToJson(_yard.Draft.Blueprint), $"{name} was let go of when Reset asked");
                Press("ask-cancel");
                yield return null;
            }
        }

        // Each finger on an icon is its own: a finger resting on Remove only names it even while another taps Joins, a
        // cancelled touch names nothing, and a finger that rested and lifts elsewhere presses nothing and lets the name go.
        [UnityTest]
        public IEnumerator EachFingerOnAnIconIsItsOwn()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var text = (Localizer)LocalizerHost.Current;
            var tip = _root.Q<Label>("name-tip");
            var ask = _root.Q("ask");
            LoadMochi();
            Tap("tank.standard");
            yield return null;
            yield return null;
            var count = Count();
            var remove = _root.Q("remove").worldBound.center;
            Touch(0, remove, TouchPhase.Began);
            TapButton("blend", 1);
            yield return Linger(0.5f);
            CheckGlyphName("remove", "a finger still resting on Remove");
            Touch(0, remove, TouchPhase.Ended);
            yield return null;
            Assert.AreEqual(count, Count(), "Resting on Remove only named it");

            var reset = _root.Q("reset").worldBound.center;
            var away = Bench().min + new Vector2(16, 16);
            Touch(0, reset, TouchPhase.Began);
            Touch(0, reset, TouchPhase.Canceled);
            yield return Linger(0.5f);
            Assert.AreNotEqual(_root.Q("reset").tooltip, tip.text, "It was not used, and nobody rested on it");
            yield return Within(5, () => !tip.ClassListContains("shown"));
            Assert.IsFalse(Shown(ask));

            Touch(0, reset, TouchPhase.Began);
            yield return Linger(0.5f);
            CheckGlyphName("reset", "a finger resting on Reset");
            Touch(0, away, TouchPhase.Moved);
            Touch(0, away, TouchPhase.Ended);
            yield return null;
            Assert.IsFalse(Shown(ask), "Lifting away presses nothing");
            // The name goes once the finger has lifted.
            yield return Within(5, () => !tip.ClassListContains("shown"));
            Assert.AreEqual(count, Count());

            // Undo leaves nothing to remove, and the name of Remove does not wait for the finger still on it.
            Touch(0, remove, TouchPhase.Began);
            yield return Linger(0.5f);
            CheckGlyphName("remove", "a finger resting on Remove again");
            TapButton("undo", 1);
            yield return null;
            Assert.IsFalse(_root.Q("remove").enabledSelf);
            yield return Within(5, () => !tip.ClassListContains("shown"));
            Touch(0, remove, TouchPhase.Ended);
        }

        // The fold buttons name the panels they open, as the other icons do, and a finger resting on one only names it.
        [UnityTest]
        public IEnumerator FoldButtonsSayWhatTheyOpen()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var text = (Localizer)LocalizerHost.Current;
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var folds = new[]
            {
                ("parts-toggle", "yard.parts"), ("edit-toggle", "yard.edit"), ("tools-toggle", "yard.tools"), ("design-toggle", "yard.design"),
                ("messages-toggle", "yard.messages"), ("launch-toggle", "yard.launch")
            };
            try
            {
                UiSize.Choose(130);
                yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                foreach (var (name, key) in folds)
                {
                    Assert.AreEqual(text.Get(key), _root.Q(name).tooltip, name);
                    Assert.IsFalse(text.Get(key).StartsWith("yard."), key);
                    Point(EventType.MouseMove, _root.Q(name).worldBound.center);
                    yield return null;
                    yield return null;
                    CheckGlyphName(name, $"{name} under the mouse");
                }
                Point(EventType.MouseMove, new Vector2(-100, -100));
                var design = IsOpen("design");
                var fold = _root.Q("design-toggle").worldBound.center;
                Touch(0, fold, TouchPhase.Began);
                yield return Linger(0.5f);
                CheckGlyphName("design-toggle", "a finger resting on Design");
                Touch(0, fold, TouchPhase.Ended);
                yield return null;
                yield return null;
                Assert.AreEqual(design, IsOpen("design"), "Resting only named it");
                foreach (var language in text.Set.All)
                {
                    text.Use(language);
                    foreach (var (name, _) in folds)
                    {
                        yield return NameWithTheKeys(name, $"{language.Code}: {name} with the keys");
                    }
                }
            }
            finally
            {
                text.Use(text.Source);
                LeavePhone(saved);
            }
        }

        // In a refit Open is hidden, so a bare hull asks for parts without offering Mochi, in every language.
        [UnityTest]
        public IEnumerator RefitNeverOffersMochiWhereOpenIsHidden()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return MoorMochi();
            yield return OpenBay();
            var text = (Localizer)LocalizerHost.Current;
            while (Count() > 1)
            {
                Hold(Count() - 1);
                Press("remove");
                yield return null;
            }
            Assert.AreEqual(DisplayStyle.None, _root.Q("open").resolvedStyle.display);
            try
            {
                foreach (var language in text.Set.All)
                {
                    text.Use(language);
                    yield return null;
                    yield return null;
                    var bare = text.Get("yard.hintBare");
                    Assert.IsFalse(bare.StartsWith("yard."), language.Code);
                    StringAssert.StartsWith(bare, Status(), language.Code);
                    StringAssert.DoesNotContain(text.Get("yard.hint"), Status(), language.Code);
                }
            }
            finally
            {
                text.Use(text.Source);
            }
        }

        // Mochi stays the game's own. The personal copy gets a free name.
        [UnityTest]
        public IEnumerator MochiStaysBuiltInWhateverIsSavedUnderItsName()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var mochi = JsonUtility.ToJson(ShipBlueprintTests.Mochi());

            LoadMochi();
            Tap("tank.standard");
            SaveShip();
            yield return DesignStored();
            yield return CheckMochiAndSaved(mochi, "Mochi 2", "an edited Mochi");

            yield return StartOver();
            Tap("drive.booster");
            yield return RenameTo("Comet");
            Assert.AreEqual("Comet", _yard.Draft.Blueprint.Name);
            SaveShip();
            yield return DesignStored();
            yield return RenameTo("Mochi");
            Assert.IsTrue(Shown(_root.Q("name-problem")));
            Assert.AreEqual("Mochi is built in", _root.Q<Label>("name-reason").text);
            Press("designs-close");
            yield return CheckMochiAndSaved(mochi, "Comet", "another design renamed Mochi");
            var old = ShipBlueprintTests.Mochi();
            old.Parts.RemoveAt(old.Parts.Count - 1);
            Assert.IsTrue(ShipBlueprintFile.TrySave(_yard.DraftPath, old, ShipBlueprintTests.Catalog(), out var error), error);
            File.WriteAllText(_yard.DraftPath, Regex.Replace(File.ReadAllText(_yard.DraftPath), "\"Version\":\\s*\\d+", "\"Version\": 1"));
            StringAssert.IsMatch("\"Version\":\\s*1\\b", File.ReadAllText(_yard.DraftPath));
            Press("open");
            yield return null;
            Assert.AreEqual("Mochi", _root.Q<Label>("design-saved-name").text, "an old save");
            Assert.IsFalse(_root.Q("design-saved").enabledInHierarchy, "an old save is refused");
            Press("design-mochi");
            Assert.AreEqual(mochi, JsonUtility.ToJson(_yard.Draft.Blueprint), "an old save left Mochi as built");
        }

        private IEnumerator CheckMochiAndSaved(string mochi, string name, string what)
        {
            var saved = JsonUtility.ToJson(_yard.Draft.Blueprint);
            Press("open");
            yield return null;
            Assert.AreEqual("Mochi", _root.Q<Label>("design-mochi-name").text, what);
            Assert.AreEqual(name, _root.Q<Label>("design-saved-name").text, what);
            Press("design-mochi");
            Assert.AreEqual(mochi, JsonUtility.ToJson(_yard.Draft.Blueprint), $"{what} left Mochi as built");
            OpenSaved();
            Assert.AreEqual(saved, JsonUtility.ToJson(_yard.Draft.Blueprint), $"{what} opens as saved");
        }

        private IResolvedStyle Sign(string name)
        {
            var button = _root.Q(name);
            return (button.Q("joins-hard") ?? button.Q(className: "sign")).resolvedStyle;
        }

        // Selects a part and shows it as selected.
        private void Hold(int part)
        {
            Select(part);
            typeof(Presentation.Yard.Shipyard).GetMethod("Refresh", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_yard, null);
        }

        // Real time, for what waits on the panel's own clock.
        private static IEnumerator Linger(float seconds)
        {
            var until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
            }
        }
        // Opens Mochi from the list of designs, whatever is on the bench.
        private void LoadMochi()
        {
            Pick("design-mochi");
            // To set a test up, nobody has to wait until the question takes an answer.
            var question = Field<Question>(Hidden<ShipyardHud>("_hud"), "_question");
            if (question.IsOpen)
            {
                typeof(Question).GetMethod("Choose", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(question, null);
            }
        }

        // From the panel of the design, which may be shut and then stays so.
        private void Pick(string design)
        {
            var shut = BeginPick();
            FinishPick(design, shut);
        }

        private bool BeginPick()
        {
            var shut = !IsOpen("design");
            if (shut)
            {
                Press("design-toggle");
            }
            Press("open");
            return shut;
        }

        private void FinishPick(string design, bool shut)
        {
            Press(design);
            if (shut)
            {
                Press("design-toggle");
            }
        }

        // Opens the first saved design from the list, as its file has it. The one on the bench would stay as it is.
        private void OpenSaved()
        {
            if (_yard.Draft.Home.Path != null)
            {
                LoadMochi();
            }
            Pick("design-saved");
        }

        // Answers a question once it takes an answer.
        private IEnumerator AnswerWith(string button)
        {
            yield return Seconds(Question.SettleSeconds);
            Press(button);
            yield return Within(2, () => !Shown(_root.Q("ask")));
        }

        // Starts over, answering the question Reset asks. A bare hull has nothing to reset.
        private IEnumerator StartOver()
        {
            if (!_root.Q("reset").enabledSelf)
            {
                yield break;
            }
            Press("reset");
            yield return Seconds(Question.SettleSeconds);
            Press("ask-yes");
            yield return Within(2, () => !Shown(_root.Q("ask")));
        }

        // Two frames of a busy PC can take longer than a name stays, so meanwhile its clock stands still.
        private IEnumerator NameWithTheKeys(string name, string where)
        {
            KeysTo(_root.Q(name));
            var end = Field<IVisualElementScheduledItem>(Hidden<ShipyardHud>("_hud"), "_nameEnd");
            end.Pause();
            yield return null;
            yield return null;
            CheckGlyphName(name, where);
            end.Resume();
        }

        // The name of an icon shows on the screen, below it in the upper half and above it in the lower one, lined up with its outer edge.
        private void CheckGlyphName(string name, string where)
        {
            var tip = _root.Q<Label>("name-tip");
            var icon = Box(_root.Q(name));
            var screen = _root.panel.visualTree.worldBound;
            var place = tip.worldBound;
            Assert.IsTrue(tip.ClassListContains("shown"), where);
            Assert.AreEqual(_root.Q(name).tooltip, tip.text, where);
            Assert.IsTrue(Inside(screen, place), $"{where}: {place} on {screen}");
            Assert.IsTrue(icon.center.y > screen.center.y ? place.yMax <= icon.yMin : place.yMin >= icon.yMax, $"{where}: {place} beside {icon}");
            var left = icon.center.x < screen.center.x;
            Assert.AreEqual(left ? icon.xMin : icon.xMax, left ? place.xMin : place.xMax, 1.5f, $"{where}: lined up");
        }

        // Where an element is laid out, without the moment a pressed button shrinks.
        private static Rect Box(VisualElement element)
        {
            return element.parent.LocalToWorld(element.layout);
        }

        private static string[] Choices(VisualElement list)
        {
            return list.Query<Button>().Where(Shown).ToList().OrderBy(item => item.worldBound.yMin).Select(item => item.name).ToArray();
        }

        private static void AssertColour(Color32 expected, Color actual, string where)
        {
            Color32 got = actual;
            Assert.IsTrue(Mathf.Abs(expected.r - got.r) <= 2 && Mathf.Abs(expected.g - got.g) <= 2 && Mathf.Abs(expected.b - got.b) <= 2,
                $"{where}: {expected} but {got}");
        }
    }
}
