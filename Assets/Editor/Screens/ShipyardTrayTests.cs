using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation.Yard;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // The tray and the design panel show pictures and icons. Each one still has a name for the finger, the mouse and the
    // keys, in every language.
    public partial class ShipyardTests
    {
        private static readonly Dictionary<string, (string Icon, string Name, string Value, string Price)> Tray = new()
        {
            ["drive.booster"] = ("timer", "yard.burn", "16 s", "$125"),
            ["tank.standard"] = ("tank", "yard.flights", "+9", "$150"),
            ["solar.wing"] = ("sun", "hud.sunlight", "+1/s", "$75"),
            ["collector.scoop"] = ("magnet", "hud.collect", "0.3 s", "$150"),
            ["hold.standard"] = ("package", "hud.cargo", "+24", "$100"),
            ["hold.large"] = ("package", "hud.cargo", "+40", "$250"),
            // Adds to none of the figures, so its words stand in for a value.
            ["frame.beam"] = ("beam", "yard.structure", "Frame", "$50")
        };
        private static readonly Dictionary<string, string> Rows = new()
        {
            ["cost-row"] = "yard.cost", ["left-row"] = "yard.left", ["cargo-row"] = "hud.cargo",
            ["flights-row"] = "yard.flights", ["energy-row"] = "hud.energy", ["charge-row"] = "hud.sunlight",
            ["burn-row"] = "yard.burn", ["collect-row"] = "hud.collect", ["weight-row"] = "yard.weight"
        };

        [UnityTest]
        public IEnumerator TrayShowsEachPartAsPictureEffectAndPrice()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            var pictures = PartThumbnails.Load();
            var text = LocalizerHost.Current;
            Assert.IsNull(_root.Q("parts-label"), "The pictures speak for themselves");
            foreach (var (id, (icon, name, value, price)) in Tray)
            {
                var card = _root.Q<Button>(id);
                Assert.IsNotNull(pictures.Find(id), id);
                Assert.AreEqual(pictures.Find(id), card.Q("thumb").resolvedStyle.backgroundImage.sprite, id);
                var effect = card.Q<Label>("effect");
                Assert.IsTrue(effect.ClassListContains(icon), id);
                Assert.AreEqual(text.Get(name), effect.tooltip, id);
                Assert.AreEqual(value, effect.text, id);
                // The same icon, with its words, on the line of the design panel that the part adds to.
                var lines = _root.Q("design").Query(className: "spec").ToList()
                    .Where(row => row.Q(className: "icon").ClassListContains(icon)).ToList();
                Assert.AreEqual(id == "frame.beam" ? 0 : 1, lines.Count, id);
                if (lines.Count > 0)
                {
                    Assert.AreEqual(text.Get(name), lines[0].Q<Label>(className: "caption").text, id);
                }
                Assert.AreEqual(price, card.Q<Label>("price").text, id);
                Assert.AreEqual(text.Get("module." + id), card.tooltip, id);
                CollectionAssert.DoesNotContain(card.Query<TextElement>().ToList().Select(item => item.text), card.tooltip,
                    "The name only shows when asked for");
                Assert.IsTrue(_root.Q("tray").worldBound.Contains(card.worldBound.min), id);
                Assert.IsTrue(_root.Q("tray").worldBound.Contains(card.worldBound.max), id);
            }
            Assert.AreEqual(Tray.Count, Cards().Count);
        }

        [UnityTest]
        public IEnumerator FingersMouseAndKeysNamePartsAndIcons()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            var tip = _root.Q<Label>("name-tip");
            var tray = _root.Q("tray").worldBound;
            var hold = _root.Q("hold.standard").worldBound.center;

            // Only parts in the scene get a label that points at them. A short tap adds the part and names nothing.
            Assert.AreEqual(1, _root.Query(className: "part-pointing-label").ToList().Count);
            Touch(0, hold, TouchPhase.Began);
            // Not with a frame in between, which could last as long as a long press.
            Hands("ShowTag", 0f);
            Assert.IsFalse(Named());
            Touch(0, hold, TouchPhase.Ended);
            _yard.FinishTaps();
            Assert.AreEqual(2, Count());
            Assert.IsFalse(tip.ClassListContains("shown"), "A tap did not ask");

            // A long press only names it, and it stays named while the finger rests.
            Touch(0, hold, TouchPhase.Began);
            yield return Wait(0.8f);
            AssertNamed("Hold");
            Assert.Greater(tip.worldBound.xMin, tray.xMax, "Beside the tray, not under the finger");
            Touch(0, hold, TouchPhase.Ended);
            Assert.AreEqual(2, Count(), "A long press adds nothing");
            yield return AssertNameGoes(tip);

            // After a long press the part can still be pulled out.
            var booster = _root.Q("drive.booster").worldBound.center;
            Touch(0, booster, TouchPhase.Began);
            yield return Wait(0.8f);
            Touch(0, At(Vector3.zero), TouchPhase.Moved);
            Assert.IsFalse(tip.ClassListContains("shown"), "A part in hand needs no name");
            Touch(0, At(new Vector3(0.4f, -0.13f, -1.8f)), TouchPhase.Moved);
            Touch(0, At(new Vector3(0.4f, -0.13f, -1.8f)), TouchPhase.Ended);
            Assert.AreEqual(3, Count());

            // The figures of the design panel say their names already.
            Point(EventType.MouseMove, _root.Q("cargo-row").worldBound.center);
            Assert.IsFalse(tip.ClassListContains("shown"), "Cargo is written beside its icon");
            // A mouse on its way over the cards asks for nothing. One that rests does.
            Point(EventType.MouseMove, _root.Q("tank.standard").Q("thumb").worldBound.center);
            yield return null;
            Point(EventType.MouseMove, At(Vector3.zero));
            yield return Wait(0.6f);
            Assert.IsFalse(tip.ClassListContains("shown"), "Only passed");
            Point(EventType.MouseMove, _root.Q("tank.standard").Q("thumb").worldBound.center);
            Assert.IsFalse(tip.ClassListContains("shown"), "Not at once");
            yield return Within(3, () => tip.ClassListContains("shown"));
            AssertNamed("Fuel tank");
            Point(EventType.MouseMove, At(Vector3.zero));
            yield return Within(5, () => !tip.ClassListContains("shown"));

            // Keys and controllers ask by getting there. The game giving the focus back does not.
            _root.Q("collector.scoop").Focus();
            Assert.IsFalse(tip.ClassListContains("shown"));
            using (var move = NavigationMoveEvent.GetPooled(NavigationMoveEvent.Direction.Previous))
            {
                move.target = _root.Q("collector.scoop");
                _root.Q("collector.scoop").SendEvent(move);
            }
            yield return null;
            var focused = (VisualElement)_root.panel.focusController.focusedElement;
            Assert.AreNotEqual("collector.scoop", focused.name);
            AssertNamed(focused.tooltip);
        }

        [UnityTest]
        public IEnumerator PicturesHaveTwiceThePixelsTheyShowOnADesktop()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            var screen = new RenderTexture(1600, 900, 24);
            try
            {
                yield return UsePhone(screen);
                var pixels = screen.width / _root.panel.visualTree.worldBound.width;
                foreach (var card in Cards())
                {
                    var thumb = card.Q("thumb");
                    var sprite = thumb.resolvedStyle.backgroundImage.sprite;
                    Assert.GreaterOrEqual(sprite.rect.width, 2 * thumb.worldBound.width * pixels, card.name);
                    Assert.GreaterOrEqual(sprite.rect.height, 2 * thumb.worldBound.height * pixels, card.name);
                }
            }
            finally
            {
                PutPhoneAway(screen);
            }
        }

        [UnityTest]
        public IEnumerator ThreeDigitRefitValuesStayInTheirTilesInEveryLanguage()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            var text = (Localizer)LocalizerHost.Current;
            var widest = new Dictionary<string, string>
            {
                ["cost"] = "$8,888", ["left"] = "-$8,888", ["cargo-was"] = "888", ["cargo"] = "888",
                ["collect"] = "8.8 s", ["flights-was"] = "888", ["flights"] = "888", ["burn"] = "888 s",
                ["weight"] = "888 t",
                ["energy"] = "888", ["charge"] = "+8.8/s"
            };
            try
            {
                foreach (var language in text.Set.All)
                {
                    text.Use(language);
                    yield return null;
                    // Set after the language, which writes the ship's own values again.
                    foreach (var (label, value) in widest)
                    {
                        _root.Q<Label>(label).text = value;
                        _root.Q<Label>(label).style.display = DisplayStyle.Flex;
                    }
                    yield return null;
                    yield return null;
                    CheckTiles(language.Code);
                    CheckFit(_root.Q("design"), language.Code);
                }
            }
            finally
            {
                text.Use(text.Source);
            }
        }

        [UnityTest]
        public IEnumerator EachLongPressBelongsToItsOwnFingerAndEndsWithIt()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            var tip = _root.Q<Label>("name-tip");
            var hold = _root.Q("hold.standard").worldBound.center;
            var scoop = _root.Q("collector.scoop").worldBound.center;
            var start = Parts();

            // One finger rests on the hold until it is named while another taps the tank: only the tank is fitted.
            Touch(0, hold, TouchPhase.Began);
            yield return Wait(0.8f);
            AssertNamed("Hold");
            Tap("tank.standard", 1);
            Touch(0, hold, TouchPhase.Ended);
            AssertParts(start, "tank.standard");
            yield return AssertNameGoes(tip);

            // A long press the system cancels fits nothing, its name still goes, and keys still fit the part.
            Touch(0, hold, TouchPhase.Began);
            yield return Wait(0.8f);
            AssertNamed("Hold");
            Touch(0, hold, TouchPhase.Canceled);
            AssertParts(start, "tank.standard");
            yield return AssertNameGoes(tip);
            SpaceJunkyardTests.Submit(_root.Q<Button>("hold.standard"));
            _yard.FinishTaps();
            AssertParts(start, "tank.standard", "hold.standard");

            // A long press let go over another card of the tray fits neither, and leaves later presses alone.
            Touch(0, hold, TouchPhase.Began);
            yield return Wait(0.8f);
            Touch(0, scoop, TouchPhase.Moved);
            Touch(0, scoop, TouchPhase.Ended);
            AssertParts(start, "tank.standard", "hold.standard");
            yield return AssertNameGoes(tip);
            SpaceJunkyardTests.Submit(_root.Q<Button>("hold.standard"));
            _yard.FinishTaps();
            Tap("collector.scoop");
            AssertParts(start, "tank.standard", "hold.standard", "hold.standard", "collector.scoop");
        }

        [UnityTest]
        public IEnumerator DesignPanelPairsItsFiguresByPurpose()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            var pairs = new[]
            {
                ("cost-row", "left-row"), ("cargo-row", "collect-row"), ("energy-row", "charge-row")
            };
            var above = float.MinValue;
            foreach (var (first, second) in pairs)
            {
                var (a, b) = (_root.Q(first).worldBound, _root.Q(second).worldBound);
                Assert.AreEqual(a.y, b.y, 0.5f, $"{first} and {second} side by side");
                Assert.LessOrEqual(a.xMax, b.xMin + 0.5f, first);
                Assert.Greater(a.y, above, "Money, then haul and power, from the top");
                above = a.y;
                foreach (var tile in new[] { first, second })
                {
                    var value = _root.Q(tile).Q(className: "value").worldBound;
                    Assert.LessOrEqual(value.yMax, _root.Q(tile).Q(className: "caption").worldBound.yMin + 0.5f,
                        $"{tile}: the number first, its words under it");
                }
            }
            Assert.Greater(_root.Q<Label>("cost").resolvedStyle.fontSize, _root.Q<Label>("cargo").resolvedStyle.fontSize,
                "Money reads first");
            var weight = _root.Q("weight-row");
            var burn = _root.Q("burn-row");
            var balance = _root.Q("balance");
            Assert.AreEqual(weight.worldBound.width, burn.worldBound.width, 0.5f, "A row for each");
            Assert.LessOrEqual(weight.worldBound.yMax, burn.worldBound.yMin + 0.5f, "The time follows from the weight");
            Assert.IsTrue(weight.Contains(balance), "Balance belongs to full weight");
            Assert.IsTrue(weight.worldBound.Contains(balance.worldBound.center), "Balance fits in its row");
        }

        [UnityTest]
        public IEnumerator EveryIconHasANameInEveryLanguage()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            Tap("solar.wing");
            var text = (Localizer)LocalizerHost.Current;
            try
            {
                foreach (var language in text.Set.All)
                {
                    text.Use(language);
                    yield return null;
                    foreach (var panel in new[] { "tray", "design" })
                    {
                        foreach (var icon in _root.Q(panel).Query(className: "icon").ToList())
                        {
                            var named = icon;
                            while (string.IsNullOrEmpty(named.tooltip) && named.name != panel)
                            {
                                named = named.parent;
                            }
                            Assert.IsFalse(string.IsNullOrEmpty(named.tooltip), $"{language.Code}: {icon.parent.name}");
                        }
                    }
                    foreach (var (row, key) in Rows)
                    {
                        Assert.AreEqual(text.Get(key), _root.Q(row).tooltip, $"{language.Code}: {row}");
                    }
                    // The design panel keeps its words beside the icons.
                    foreach (var (row, key) in Rows)
                    {
                        var caption = _root.Q(row).Q<Label>(className: "caption");
                        Assert.AreEqual(text.Get(key), caption?.text, $"{language.Code}: {row}");
                        Assert.AreEqual(DisplayStyle.Flex, caption.resolvedStyle.display, $"{language.Code}: {row}");
                    }
                    foreach (var (id, (_, name, _, _)) in Tray)
                    {
                        Assert.AreEqual(text.Get("module." + id), _root.Q(id).tooltip, language.Code);
                        Assert.AreEqual(text.Get(name), _root.Q(id).Q(className: "effect").tooltip, language.Code);
                    }
                }
                text.Use(text.Set.Find("ja"));
                Assert.AreEqual("16秒", _root.Q("drive.booster").Q<Label>("effect").text);
                Assert.AreEqual("+1/秒", _root.Q<Label>("charge").text);
                Assert.AreEqual("太陽電池翼", _root.Q("solar.wing").tooltip);
            }
            finally
            {
                text.Use(text.Source);
            }
        }

        // Every card and the note about the hull stay apart, on landscape screens and in every language. A lower panel slides.
        [UnityTest]
        public IEnumerator PartsPanelKeepsEveryCardAndTheHullNoteApart()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            var text = (Localizer)LocalizerHost.Current;
            var previous = text.Language;
            try
            {
                foreach (var shape in new[] { new Vector2Int(1600, 900), new Vector2Int(1600, 720), new Vector2Int(2400, 1080) })
                {
                    var screen = new RenderTexture(shape.x, shape.y, 24);
                    try
                    {
                        yield return UsePhone(screen);
                        foreach (var language in text.Set.All)
                        {
                            text.Use(language);
                            yield return null;
                            yield return null;
                            var tray = _root.Q("tray");
                            var inside = tray.worldBound;
                            var note = _root.Q<Label>("included");
                            var items = Cards().Append(note).ToList();
                            for (var i = 0; i < items.Count; i++)
                            {
                                var where = $"{language.Code} at {shape}: {items[i].name}";
                                Assert.IsTrue(items[i].worldBound.xMin >= inside.xMin && items[i].worldBound.xMax <= inside.xMax,
                                    $"{where} {items[i].worldBound} is cut off by {inside}");
                                for (var j = i + 1; j < items.Count; j++)
                                {
                                    Assert.IsFalse(items[i].worldBound.Overlaps(items[j].worldBound), $"{where} covers {items[j].name}");
                                }
                            }
                            var words = note.MeasureTextSize(note.text, note.contentRect.width, VisualElement.MeasureMode.Exactly, 0,
                                VisualElement.MeasureMode.Undefined);
                            Assert.LessOrEqual(words.y, note.contentRect.height + 0.5f, $"{language.Code} at {shape}: '{note.text}'");
                        }
                    }
                    finally
                    {
                        PutPhoneAway(screen);
                    }
                }
            }
            finally
            {
                text.Use(previous);
            }
        }

        private List<VisualElement> Cards()
        {
            return _root.Q("modules").Query(className: "card").ToList();
        }

        private IEnumerator OpenTray()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
        }

        private List<string> Parts()
        {
            return _yard.Draft.Blueprint.Parts.Select(part => part.Id).ToList();
        }

        private void AssertParts(List<string> start, params string[] added)
        {
            CollectionAssert.AreEqual(start.Concat(added).ToList(), Parts());
        }

        // Still there as the finger lifts, gone a moment later.
        private static IEnumerator AssertNameGoes(Label tip)
        {
            Assert.IsTrue(tip.ClassListContains("shown"), "Named until the finger lifts");
            yield return Wait(2.2f);
            // A late frame can reach the deadline before the panel has processed the timer.
            for (var frame = 0; frame < 2 && tip.ClassListContains("shown"); frame++)
            {
                yield return null;
            }
            Assert.IsFalse(tip.ClassListContains("shown"), "The name goes away by itself");
        }

        private void AssertNamed(string name)
        {
            var tip = _root.Q<Label>("name-tip");
            Assert.AreEqual(name, tip.text);
            Assert.IsTrue(tip.ClassListContains("shown"), name);
        }

        // Real time, as the panel counts a long press in it.
        private static IEnumerator Wait(float seconds)
        {
            var until = Time.realtimeSinceStartup + seconds;
            for (var frame = 0; frame < 10000 && Time.realtimeSinceStartup < until; frame++)
            {
                yield return null;
            }
        }
    }
}
