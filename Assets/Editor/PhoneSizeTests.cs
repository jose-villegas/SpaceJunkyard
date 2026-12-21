using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    // Real fingers on real phones: every control at least 48 dp, every word at least 11, and the ship still in sight.
    public partial class ShipyardTests
    {
        private const string SizePreference = "SpaceJunkyard.UiSize";

        // Landscape, in pixels without the notch or the camera hole, and dots per inch. The Pixel 9 Pro is set to 2142x960
        // at density 360.
        private static readonly (string Name, int Width, int Height, float Dpi)[] Phones =
        {
            ("iPhone SE", 1334, 750, 326), ("iPhone 15", 2202, 1179, 460), ("Pixel 9 Pro", 2074, 960, 360)
        };

        private RenderTexture _screen;
        private float _dpi;

        private float DpPerPoint => _screen.height / _root.panel.visualTree.layout.height * 160 / _dpi;

        [UnityTest]
        public IEnumerator PhonesGetFingerSizedControlsAndRoomForTheShip()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = PlayerPrefs.HasKey(SizePreference) ? PlayerPrefs.GetInt(SizePreference) : (int?)null;
            var text = (Localizer)LocalizerHost.Current;
            try
            {
                Tap("tank.standard");
                Press("turn");
                foreach (var phone in Phones)
                {
                    foreach (var size in new[] { 100, 130 })
                    {
                        UiSize.Choose(size);
                        yield return UseScreen(phone.Width, phone.Height, phone.Dpi);
                        var where = $"{phone.Name} at {size}%";
                        Assert.IsTrue(_root.Q("yard").ClassListContains("compact"), where);
                        foreach (var drawer in new[] { "tray", "design" })
                        {
                            yield return Open(drawer);
                            CheckFingers(_root.Q("yard"), where + ", " + drawer);
                            CheckRoom(where + ", " + drawer);
                            yield return CheckRings(where + ", " + drawer);
                        }
                    }
                }
                // The smallest phone at the largest size, in every language.
                UiSize.Choose(130);
                yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                foreach (var language in text.Set.All)
                {
                    text.Use(language);
                    foreach (var drawer in new[] { "tray", "design" })
                    {
                        yield return Open(drawer);
                        var where = $"{language.Code}, {drawer}";
                        CheckFit(_root.Q("edits"), where);
                        CheckFit(_root.Q("tools"), where);
                        // A folded panel has nothing to read.
                        if (Shown(_root.Q("tray")))
                        {
                            CheckCards(where);
                        }
                        if (Shown(_root.Q("design")))
                        {
                            CheckTiles(where);
                        }
                        CheckRoom(where);
                    }
                }
            }
            finally
            {
                text.Use(text.Source);
                LeavePhone(saved);
            }
        }

        [UnityTest]
        public IEnumerator SmallPhonesFoldOnePanelAndSlideTheTray()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = PlayerPrefs.HasKey(SizePreference) ? PlayerPrefs.GetInt(SizePreference) : (int?)null;
            try
            {
                UiSize.Choose(130);
                yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                var tray = _root.Q("tray");
                var design = _root.Q("design");
                Assert.IsTrue(Shown(tray), "Parts first");
                Assert.IsFalse(Shown(design), "No room for both");
                var narrow = Bench().width;
                Press("design-toggle");
                yield return null;
                yield return null;
                Assert.IsTrue(Shown(design));
                Assert.IsFalse(Shown(tray), "One at a time");
                Press("design-toggle");
                yield return null;
                yield return null;
                Assert.IsFalse(Shown(design));
                Assert.IsFalse(Shown(tray));
                Assert.Greater(Bench().width, narrow + 100, "Both folded, the bench takes the room");
                Press("tray-toggle");
                yield return null;
                yield return null;
                Assert.IsTrue(Shown(tray));

                // A drag up and down the tray slides it, and fits nothing.
                var last = _root.Q("hold.large");
                Assert.Greater(last.worldBound.yMax, tray.worldBound.yMax, "Six cards are more than a small phone shows");
                var window = _root.Q("shelf").worldBound;
                for (var stroke = 0; stroke < 4; stroke++)
                {
                    // From the lowest card in sight up to the top of the window.
                    var from = _root.Q("modules").Children().Select(item => item.worldBound.center)
                        .Where(center => center.y < window.yMax - 4).OrderByDescending(center => center.y).First();
                    Touch(0, from, TouchPhase.Began);
                    for (var y = from.y - 10; y > window.yMin + 4; y -= 10)
                    {
                        Touch(0, new Vector2(from.x, y), TouchPhase.Moved);
                    }
                    Touch(0, new Vector2(from.x, window.yMin + 4), TouchPhase.Ended);
                    yield return null;
                }
                var stock = _root.Q("stock");
                Assert.AreEqual(1, Count(), $"Sliding is not fitting: stock {stock.layout.height} in {window.height}, slid " +
                    $"{stock.resolvedStyle.translate}, strokes {Strokes()}");
                Assert.Less(last.worldBound.yMax, window.yMax + 0.5f, "The last card came into view");
                Tap("hold.large");
                Assert.AreEqual(2, Count(), "A card in view still fits");

                // Out of the tray sideways, a part is carried as before, here from a card that slid into view.
                var card = _root.Q("hold.large").worldBound.center;
                var middle = Bench().center;
                Touch(0, card, TouchPhase.Began);
                Touch(0, card + Vector2.right * 20, TouchPhase.Moved);
                Touch(0, middle, TouchPhase.Moved);
                Touch(0, middle, TouchPhase.Ended);
                Assert.AreEqual(3, Count());

                // Launching from a folded panel shows why it waits.
                Press("tray-toggle");
                yield return null;
                Press("launch");
                yield return null;
                yield return null;
                Assert.IsTrue(Shown(design), "The verdict is in the design panel");
                StringAssert.Contains("Missing", Status());
            }
            finally
            {
                LeavePhone(saved);
            }
        }

        [UnityTest]
        public IEnumerator RingsAreTakenOnlyByTheirNearHalf()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            Tap("tank.standard");
            Press("turn");
            var taken = 0;
            foreach (var view in new[] { new Vector2(39, 23), new Vector2(20, 120), new Vector2(70, 250) })
            {
                Look(view);
                yield return null;
                yield return null;
                var rings = Enumerable.Range(0, 3).Select(axis => Rings(axis, 360)).ToArray();
                var near = Enumerable.Range(0, 3).Select(Near).ToArray();
                for (var axis = 0; axis < 3; axis++)
                {
                    // The point of the far half farthest from anything near.
                    var far = Enumerable.Range(0, 360).Where(i => !near[axis][i]).OrderByDescending(i =>
                        Enumerable.Range(0, 3).SelectMany(other => Enumerable.Range(0, 360).Where(j => near[other][j])
                            .Select(j => Vector2.Distance(rings[axis][i], rings[other][j]))).Min()).First();
                    var clear = Enumerable.Range(0, 3).SelectMany(other => Enumerable.Range(0, 360).Where(j => near[other][j])
                        .Select(j => Vector2.Distance(rings[axis][far], rings[other][j]))).Min();
                    if (clear < 40)
                    {
                        continue;
                    }
                    taken++;
                    var view0 = _camera.transform.rotation;
                    Touch(0, rings[axis][far], TouchPhase.Began);
                    Touch(0, rings[axis][(far + 20) % 360], TouchPhase.Moved);
                    Touch(0, rings[axis][(far + 40) % 360], TouchPhase.Moved);
                    Touch(0, rings[axis][(far + 40) % 360], TouchPhase.Ended);
                    Assert.AreEqual(Quaternion.identity, Part(1).Rotation, $"View {view}, ring {axis}: its far half stays put");
                    Assert.Greater(Quaternion.Angle(view0, _camera.transform.rotation), 1, "A drag there looks around");
                    Look(view);
                    Select(1);
                    yield return null;
                    yield return null;
                }
            }
            Assert.Greater(taken, 3, "Enough far halves away from the rest");
        }

        [UnityTest]
        public IEnumerator CrossedRingsFollowTheFirstStrokeOfTheDrag()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            Tap("tank.standard");
            Press("turn");
            var tries = 0;
            var right = 0;
            var misses = new List<string>();
            var views = new[] { new Vector2(39, 23), new Vector2(20, 0), new Vector2(30, 70), new Vector2(55, 150),
                new Vector2(75, 210), new Vector2(45, 300), new Vector2(88, 45), new Vector2(25, 330) };
            // Where the finger lands: on the crossing, and a few points off it, as fingers do.
            var landings = new[] { Vector2.zero, new Vector2(5, -3), new Vector2(-4, 4), new Vector2(3, 5) };
            foreach (var view in views)
            {
                Look(view);
                Select(1);
                yield return null;
                yield return null;
                var rings = Enumerable.Range(0, 3).Select(axis => Rings(axis, 360)).ToArray();
                var near = Enumerable.Range(0, 3).Select(Near).ToArray();
                foreach (var (a, b) in new[] { (0, 1), (0, 2), (1, 2) })
                {
                    // Where the near halves of two rings cross.
                    var pairs = Enumerable.Range(0, 360).Where(i => near[a][i]).SelectMany(i => Enumerable.Range(0, 360)
                        .Where(j => near[b][j]).Select(j => (i, j, Vector2.Distance(rings[a][i], rings[b][j])))).ToList();
                    if (pairs.Count == 0)
                    {
                        continue;
                    }
                    var crossing = pairs.OrderBy(pair => pair.Item3).First();
                    if (crossing.Item3 > 3)
                    {
                        continue;
                    }
                    foreach (var (axis, index) in new[] { (a, crossing.i), (b, crossing.j) })
                    {
                        foreach (var landing in landings)
                        {
                            foreach (var way in new[] { 1, -1 })
                            {
                                tries++;
                                var start = rings[axis][index] + landing;
                                Touch(0, start, TouchPhase.Began);
                                for (var step = 1; step <= 8; step++)
                                {
                                    Touch(0, rings[axis][(index + way * 5 * step + 360) % 360], TouchPhase.Moved);
                                }
                                Touch(0, rings[axis][(index + way * 40 + 360) % 360], TouchPhase.Ended);
                                Part(1).Rotation.ToAngleAxis(out var angle, out var around);
                                if (angle > 20 && Mathf.Abs(Vector3.Dot(around, ShipAxes[axis])) > 0.95f)
                                {
                                    right++;
                                }
                                else
                                {
                                    misses.Add($"view {view}, ring {axis} at {index} from {landing} towards {way}: {angle} around {around}");
                                }
                                if (Part(1).Rotation != Quaternion.identity)
                                {
                                    Press("undo");
                                }
                                Look(view);
                                Select(1);
                                yield return null;
                                yield return null;
                            }
                        }
                    }
                }
            }
            Debug.Log($"Crossings: {right} of {tries} first picks right");
            Assert.Greater(tries, 100, "Enough crossings");
            Assert.GreaterOrEqual(right, 0.9f * tries, string.Join("\n", misses.Take(20)));
        }

        [UnityTest]
        public IEnumerator FlightHudFitsPhonesAtEverySize()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/SampleScene.unity");
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>();
            _root = commands.rootVisualElement;
            yield return Within(120, () => _root.Q("selection-panel").worldBound.width > 0);
            SpaceJunkyardTests.Submit(_root.Q<Button>("orbit-toggle"));
            var saved = PlayerPrefs.HasKey(SizePreference) ? PlayerPrefs.GetInt(SizePreference) : (int?)null;
            var text = (Localizer)LocalizerHost.Current;
            var settings = commands.panelSettings;
            try
            {
                foreach (var phone in Phones)
                {
                    foreach (var size in new[] { 100, 130 })
                    {
                        UiSize.Choose(size);
                        _dpi = phone.Dpi;
                        UiSize.Dpi = phone.Dpi;
                        _screen?.Release();
                        _screen = new RenderTexture(phone.Width, phone.Height, 24);
                        settings.targetTexture = _screen;
                        yield return Within(10, () => Mathf.Abs(_root.panel.visualTree.layout.width / _root.panel.visualTree.layout.height -
                            (float)phone.Width / phone.Height) < 0.01f);
                        foreach (var language in size == 130 && phone.Name == "iPhone SE" ? text.Set.All : new[] { text.Source })
                        {
                            text.Use(language);
                            yield return null;
                            yield return null;
                            var where = $"{phone.Name} at {size}%, {language.Code}";
                            CheckFingers(_root, where);
                            CheckFingers(resources.rootVisualElement, where);
                            var screen = _root.panel.visualTree.worldBound;
                            var panels = new[] { _root.Q("selection-panel"), _root.Q("orbit-panel"), _root.Q("simulation-panel"),
                                resources.rootVisualElement.Q("resources-panel") };
                            foreach (var panel in panels)
                            {
                                Assert.AreNotEqual(DisplayStyle.None, panel.resolvedStyle.display, $"{where}: {panel.name}");
                                Assert.IsTrue(Inside(screen, panel.worldBound), $"{where}: {panel.name} at {panel.worldBound} leaves {screen}");
                                foreach (var other in panels.Where(other => other != panel))
                                {
                                    Assert.IsFalse(panel.worldBound.Overlaps(other.worldBound), $"{where}: {panel.name} at {panel.worldBound} covers {other.name} at {other.worldBound}");
                                }
                            }
                            CheckFit(_root.Q("selection-panel"), where);
                            CheckFit(_root.Q("simulation-panel"), where);
                            CheckFit(_root.Q("orbit-panel"), where);
                        }
                    }
                }
            }
            finally
            {
                text.Use(text.Source);
                settings.targetTexture = null;
                LeavePhone(saved);
            }
        }

        [UnityTest]
        public IEnumerator DesktopKeepsItsLayoutAtTheUsualSize()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = PlayerPrefs.HasKey(SizePreference) ? PlayerPrefs.GetInt(SizePreference) : (int?)null;
            try
            {
                PlayerPrefs.DeleteKey(SizePreference);
                yield return UseScreen(1600, 900, 96);
                var size = _root.panel.visualTree.layout.size;
                // 1080 by 608 points, give or take the rounding of a screen that is not quite as wide. Edges fall on whole
                // pixels, so widths may be a little less.
                Assert.AreEqual(1080, size.x, 1);
                Assert.AreEqual(608, size.y, 1);
                Assert.IsFalse(_root.Q("yard").ClassListContains("compact"));
                Assert.AreEqual(214, _root.Q("tray").layout.width, 1);
                Assert.AreEqual(264, _root.Q("design").layout.width, 1);
                Assert.AreEqual(50, _root.Q("undo").layout.height, 1);
                Assert.AreEqual(DisplayStyle.None, _root.Q("tray-toggle").resolvedStyle.display);
                Assert.IsTrue(_root.Q("tools").Contains(_root.Q("modes")));
                Assert.IsTrue(_root.Q("design").Contains(_root.Q("launch")));
            }
            finally
            {
                LeavePhone(saved);
            }
        }

        // In the compact yard the mode buttons are as wide as the tray above them and Launch as wide as the design panel,
        // edge to edge within a pixel, in every language. They keep that place while their panel is folded. Only a yard
        // narrower than 520 points has no room for such a Launch beside the other buttons, and there it keeps its right edge.
        [UnityTest]
        public IEnumerator BottomControlsLineUpWithTheSidePanels()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = PlayerPrefs.HasKey(SizePreference) ? PlayerPrefs.GetInt(SizePreference) : (int?)null;
            var text = (Localizer)LocalizerHost.Current;
            var lined = 0;
            try
            {
                foreach (var phone in Phones)
                {
                    foreach (var size in UiSize.Choices)
                    {
                        UiSize.Choose(size);
                        yield return UseScreen(phone.Width, phone.Height, phone.Dpi);
                        var pixel = 1 / (_screen.height / _root.panel.visualTree.layout.height);
                        var wide = _root.Q("yard").layout.width >= 520;
                        foreach (var language in text.Set.All)
                        {
                            text.Use(language);
                            foreach (var drawer in new[] { "tray", "design" })
                            {
                                yield return Open(drawer);
                                var where = $"{phone.Name} at {size}%, {language.Code}, {drawer} open";
                                var modes = _root.Q("modes").worldBound;
                                var launch = _root.Q("launch").worldBound;
                                var tray = _root.Q("tray");
                                var design = _root.Q("design");
                                Assert.IsTrue(_root.Q("tools").Contains(_root.Q("launch")), where);
                                if (Shown(tray))
                                {
                                    Assert.AreEqual(tray.worldBound.xMin, modes.xMin, pixel, $"{where}: modes left");
                                    Assert.AreEqual(tray.worldBound.xMax, modes.xMax, pixel, $"{where}: modes right");
                                    lined++;
                                }
                                if (Shown(design))
                                {
                                    Assert.AreEqual(design.worldBound.xMax, launch.xMax, pixel, $"{where}: launch right");
                                    if (wide)
                                    {
                                        Assert.AreEqual(design.worldBound.xMin, launch.xMin, pixel, $"{where}: launch left");
                                        lined++;
                                    }
                                }
                                // A folded panel leaves its controls where they were.
                                Assert.AreEqual(8, modes.xMin, pixel, $"{where}: modes stay");
                                Assert.AreEqual(_root.Q("yard").layout.width - 8, launch.xMax, pixel, $"{where}: launch stays");
                            }
                        }
                    }
                }
            }
            finally
            {
                text.Use(text.Source);
                LeavePhone(saved);
            }
            Assert.Greater(lined, 200, "Enough layouts with a panel shown");
        }

        // Words that shrink to fit their button never go below 11 points, which the finger sizes keep at 12 dp or more.
        [Test]
        public void ShrinkingWordsStopAtElevenPoints()
        {
            var rules = 0;
            foreach (var sheet in System.IO.Directory.GetFiles("Assets/UI", "*.uss"))
            {
                foreach (System.Text.RegularExpressions.Match rule in System.Text.RegularExpressions.Regex.Matches(
                             System.IO.File.ReadAllText(sheet), @"-unity-text-auto-size:\s*best-fit\s+([\d.]+)px"))
                {
                    rules++;
                    Assert.GreaterOrEqual(float.Parse(rule.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture),
                        11, $"{sheet}: {rule.Value}");
                }
            }
            Assert.Greater(rules, 3, "The buttons that need it shrink their words");
        }

        // Lays the yard out as on this screen.
        private IEnumerator UseScreen(int width, int height, float dpi)
        {
            _dpi = dpi;
            UiSize.Dpi = dpi;
            _screen?.Release();
            _screen = new RenderTexture(width, height, 24);
            _yard.GetComponent<UIDocument>().panelSettings.targetTexture = _screen;
            _camera.targetTexture = _screen;
            yield return Within(10, () =>
            {
                var size = _root.panel.visualTree.layout.size;
                return Mathf.Abs(size.x / size.y - (float)width / height) < 0.01f;
            });
            yield return null;
            yield return null;
        }

        private void LeavePhone(int? saved)
        {
            UiSize.Dpi = null;
            UiSize.Choose(saved ?? 100);
            if (saved == null)
            {
                PlayerPrefs.DeleteKey(SizePreference);
                PlayerPrefs.Save();
            }
            if (_yard != null)
            {
                _yard.GetComponent<UIDocument>().panelSettings.targetTexture = null;
            }
            if (_camera != null)
            {
                _camera.targetTexture = null;
            }
            _screen?.Release();
            _screen = null;
        }

        // In compact layouts one side panel may be folded. This opens the one asked for.
        private IEnumerator Open(string drawer)
        {
            if (!Shown(_root.Q(drawer)))
            {
                Press(drawer + "-toggle");
            }
            yield return null;
            yield return null;
            Assert.IsTrue(Shown(_root.Q(drawer)), drawer);
        }

        private static bool Shown(VisualElement element)
        {
            for (var item = element; item != null; item = item.parent)
            {
                if (item.resolvedStyle.display == DisplayStyle.None || item.resolvedStyle.visibility == Visibility.Hidden)
                {
                    return false;
                }
            }
            return element.worldBound.width > 0;
        }

        // What the tray made of each finger, to tell why a slide did not happen.
        private string Strokes()
        {
            var hud = Hidden<ShipyardHud>("_hud");
            var strokes = (IEnumerable)typeof(ShipyardHud).GetField("_strokes", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(hud);
            return string.Join(", ", strokes.Cast<object>());
        }

        private Rect Bench()
        {
            return Hidden<ShipyardHud>("_hud").Bench;
        }

        // Every button and field at least 48 dp both ways, and every word at least 11 dp tall.
        private void CheckFingers(VisualElement root, string where)
        {
            var dp = DpPerPoint;
            foreach (var control in root.Query<VisualElement>().Where(item => item is Button or TextField && Shown(item)).ToList())
            {
                // Its own size: a pressed button shrinks for a moment, but not where a finger finds it.
                var size = control.layout.size * dp;
                Assert.GreaterOrEqual(Mathf.Min(size.x, size.y), 47.5f, $"{where}: {control.name} is {size} dp");
            }
            foreach (var label in root.Query<TextElement>().Where(item => !string.IsNullOrEmpty(item.text) && Shown(item)).ToList())
            {
                // Words that shrink to fit stop at 11 points, as ShrinkingWordsStopAtElevenPoints makes sure.
                var smallest = label.resolvedStyle.fontSize;
                Assert.GreaterOrEqual(smallest * dp, 10.95f, $"{where}: '{label.text}' is {smallest} points");
            }
        }

        // The panels stay on the screen and clear of each other, and leave a bench for the ship.
        private void CheckRoom(string where)
        {
            var screen = _root.panel.visualTree.worldBound;
            // Panels may touch the bench, give or take how edges are rounded.
            var bench = Rect.MinMaxRect(Bench().xMin + 0.5f, Bench().yMin + 0.5f, Bench().xMax - 0.5f, Bench().yMax - 0.5f);
            var panels = new[] { "tray", "design", "edits", "tools" }.Select(name => _root.Q(name)).Where(Shown).ToList();
            foreach (var panel in panels)
            {
                Assert.IsTrue(Inside(screen, panel.worldBound), $"{where}: {panel.name} at {panel.worldBound} leaves {screen}");
                foreach (var other in panels.Where(other => other != panel))
                {
                    Assert.IsFalse(panel.worldBound.Overlaps(other.worldBound), $"{where}: {panel.name} at {panel.worldBound} covers {other.name} at {other.worldBound}");
                }
                Assert.IsFalse(panel.worldBound.Overlaps(bench), $"{where}: {panel.name} at {panel.worldBound} covers the bench {bench}");
            }
            Assert.Greater(Bench().width * DpPerPoint, 180, $"{where}: bench {Bench()}");
            Assert.Greater(Bench().height * DpPerPoint, 130, $"{where}: bench {Bench()}");
        }

        // Every card shows its number and price in full.
        private void CheckCards(string where)
        {
            foreach (var card in _root.Q("modules").Children())
            {
                foreach (var label in card.Query<Label>().ToList())
                {
                    Assert.LessOrEqual(label.worldBound.xMax, card.worldBound.xMax + 0.5f, $"{where}: {card.name} '{label.text}'");
                    Assert.LessOrEqual(label.worldBound.yMax, card.worldBound.yMax + 0.5f, $"{where}: {card.name} '{label.text}'");
                    var size = label.MeasureTextSize(label.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                    Assert.LessOrEqual(size.x, label.contentRect.width + 1, $"{where}: {card.name} '{label.text}'");
                }
            }
        }

        // The rings of the selected part lie on the bench, are big enough to tell apart and turn the part.
        private IEnumerator CheckRings(string where)
        {
            Select(1);
            yield return null;
            yield return null;
            var bench = Bench();
            var center = At(Handle(1).position);
            for (var axis = 0; axis < 3; axis++)
            {
                var ring = Rings(axis, 72);
                Assert.IsTrue(ring.All(bench.Contains), $"{where}: ring {axis} leaves the bench");
                Assert.GreaterOrEqual(ring.Max(point => Vector2.Distance(point, center)) * DpPerPoint, 55, $"{where}: ring {axis}");
            }
            yield return DragRing(1, 0, 40);
            Assert.Less(Quaternion.Angle(Quaternion.AngleAxis(40, Vector3.up), Part(1).Rotation), 4, where);
            Press("undo");
        }

        private static bool Inside(Rect outer, Rect inner)
        {
            return inner.xMin >= outer.xMin - 0.5f && inner.yMin >= outer.yMin - 0.5f && inner.xMax <= outer.xMax + 0.5f &&
                inner.yMax <= outer.yMax + 0.5f;
        }

        private void Look(Vector2 view)
        {
            var type = typeof(Presentation.Shipyard);
            type.GetField("_pitch", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_yard, view.x);
            type.GetField("_yaw", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_yard, view.y);
        }

        private void Select(int part)
        {
            typeof(Presentation.Shipyard).GetField("_selected", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_yard, part);
        }

        // Which of the points of a ring, as Rings gives them, are on the half towards the viewer.
        private bool[] Near(int axis)
        {
            var handle = Handle(axis);
            return Enumerable.Range(0, 360).Select(i => Vector3.Dot(handle.TransformPoint(Quaternion.AngleAxis(i, Vector3.up) *
                Vector3.right * 92) - handle.position, _camera.transform.forward) < 0).ToArray();
        }
    }
}
