using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Is = UnityEngine.TestTools.Constraints.Is;
using Shared.Localization;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Garbage;
using Unity.Entities;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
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
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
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
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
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
                // The last card, before the note about the hull.
                var last = _root.Q("modules").Children().Last(item => item.name != "included");
                Assert.Greater(last.worldBound.yMax, tray.worldBound.yMax, "Every card is more than a small phone shows");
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
                Assert.IsTrue(Inside(window, last.worldBound), $"The last card came into view: {last.worldBound} in {window}");
                Tap(last.name);
                Assert.AreEqual(2, Count(), "A card in view still fits");

                // Out of the tray sideways, a part is carried as before, here from a card that slid into view.
                var card = last.worldBound.center;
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

        // Every panel of the flight on the screen and clear of the others and of the ship it follows, at the usual zoom. So
        // is the tip above the ship's panel in each of the things it says, as long as they are, in every language.
        [UnityTest]
        public IEnumerator FlightHudFitsPhonesAtEverySize()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/SampleScene.unity");
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>();
            _root = commands.rootVisualElement;
            yield return Within(120, () => _root.Q("selection-panel").worldBound.width > 0);
            var tracker = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<Tools.Camera.CameraTrackerSystem>();
            var camera = Camera.main;
            yield return Within(10, () => tracker.TrackedEntity != Entity.Null &&
                camera.transform.parent.position == (Vector3)tracker.TrackedTransform.Position);
            SpaceJunkyardTests.Submit(_root.Q<Button>("orbit-toggle"));
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var text = (Localizer)LocalizerHost.Current;
            var settings = commands.panelSettings;
            var tip = _root.Q("tip");
            var message = tip.Q<Label>("tip-message");
            var amount = tip.Q<Label>("tip-amount");
            var tips = 0;
            try
            {
                foreach (var phone in Phones)
                {
                    foreach (var size in UiSize.Choices)
                    {
                        UiSize.Choose(size);
                        _dpi = phone.Dpi;
                        UiSize.Dpi = phone.Dpi;
                        DropScreen();
                        _screen = new RenderTexture(phone.Width, phone.Height, 24);
                        settings.targetTexture = _screen;
                        camera.targetTexture = _screen;
                        yield return Within(10, () => Mathf.Abs(_root.panel.visualTree.layout.width / _root.panel.visualTree.layout.height -
                            (float)phone.Width / phone.Height) < 0.01f);
                        foreach (var language in text.Set.All)
                        {
                            text.Use(language);
                            yield return null;
                            yield return null;
                            var where = $"{phone.Name} at {size}%, {language.Code}";
                            var (ship, panels) = CheckFlightPanels(resources.rootVisualElement, camera, tracker.TrackedEntity, where);
                            if (language == text.Source)
                            {
                                CheckFingers(_root, where);
                                CheckFingers(resources.rootVisualElement, where);
                            }

                            // What the tip says: what to do next, the receipt of a sale with the refit it allows, and what a
                            // refit changed.
                            var says = new (string State, string Message, string Amount)[]
                            {
                                ("collect", text.Get("tip.collect"), null), ("sell", text.Get("tip.sell"), null),
                                ("buyer", text.Get("tip.buyer"), null),
                                ("paid", $"{text.Format("tip.paid", "n", 24)}\n{text.Get("tip.refit")}", "+$240"),
                                ("refitted", $"{text.Get("hud.cargo")}  24 > 40\n{text.Get("yard.flights")}  4 > 6", null)
                            };
                            foreach (var (state, words, paid) in says)
                            {
                                tip.style.display = DisplayStyle.Flex;
                                tip.EnableInClassList("paid", paid != null);
                                amount.style.display = paid != null ? DisplayStyle.Flex : DisplayStyle.None;
                                amount.text = paid ?? "";
                                message.text = words;
                                yield return null;
                                yield return null;
                                Assert.AreEqual(words, message.text, $"{where}, {state}: the ship changed what the tip says");
                                CheckTip(tip, ship, panels, $"{where}, {state}");
                                tips++;
                            }
                        }
                    }
                }
            }
            finally
            {
                text.Use(text.Source);
                settings.targetTexture = null;
                camera.targetTexture = null;
                LeavePhone(saved);
            }
            Assert.AreEqual(Phones.Length * UiSize.Choices.Length * text.Set.All.Count * 5, tips);
        }

        // On the smallest phone at the largest size, the slim ship panel still says why an order failed or why the ship waits,
        // in every language, readable and clear of the other panels and the ship. An empty ship in its berth shows Collect and
        // Refit with their words whole.
        [UnityTest]
        public IEnumerator SlimFlightSaysWhyAndKeepsBothOrders()
        {
            yield return new EnterPlayMode();
            // Launched from the yard, so the ship has a berth to come back to.
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            Press("example");
            Press("launch");
            yield return EnterFlight();
            _root = _flight;
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var tracker = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<Tools.Camera.CameraTrackerSystem>();
            var camera = Camera.main;
            var ship = Ship(World);
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var checks = 0;
            try
            {
                UiSize.Choose(130);
                yield return UsePanelScreen(commands.panelSettings, camera, _root, Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                yield return Within(10, () => tracker.TrackedEntity != Entity.Null);
                Assert.IsNotNull(_root.Q(className: "slim"), "The smallest phone at 130 % is slim");
                // With the orbit open, the most the screen has to hold.
                SpaceJunkyardTests.Submit(_root.Q<Button>("orbit-toggle"));
                HoldBattery(ship);

                // Collect with an empty tank finds no route to fuel.
                yield return SetCells(ship, 5);
                SetFuel(ship, 0);
                PressFlight("collect");
                yield return Within(5, () => World.GetComponentData<Collector>(ship).Phase == CollectionPhase.NoFuelRoute);
                SetPhase(ship, CollectionPhase.NoFuelRoute);
                yield return CheckSlimFlight("hud.noFuelRoute", resources, camera, tracker, () => checks++);

                // Sell with every buyer closed finds no buyer.
                var order = World.GetComponentData<Collector>(ship);
                order.Finish();
                World.SetComponentData(ship, order);
                SetFuel(ship, 1);
                yield return Within(5, () => _flight.Q("sell").enabledSelf);
                OpenBuyers(false);
                PressFlight("sell");
                yield return Within(5, () => World.GetComponentData<Collector>(ship).Phase == CollectionPhase.NoBuyer);
                SetPhase(ship, CollectionPhase.NoBuyer);
                yield return CheckSlimFlight("hud.noBuyer", resources, camera, tracker, () => checks++);
                order = World.GetComponentData<Collector>(ship);
                order.Finish();
                World.SetComponentData(ship, order);
                OpenBuyers(true);

                // A flat battery, as after a long eclipse.
                yield return SetCharge(ship, 0);
                yield return CheckSlimFlight("hud.noEnergy", resources, camera, tracker, () => checks++);
                yield return SetCharge(ship, 0.9);

                // Sold out, the empty ship waits in its berth with Collect and Refit.
                yield return Sell(ship, 5);
                Assert.IsTrue(Shown(_flight.Q("refit")), "Refit in the berth");
                yield return CheckSlimFlight(null, resources, camera, tracker, () => checks++);
            }
            finally
            {
                ((Localizer)LocalizerHost.Current).Use(((Localizer)LocalizerHost.Current).Source);
                commands.panelSettings.targetTexture = null;
                camera.targetTexture = null;
                LeavePhone(saved);
            }
            Assert.AreEqual(4 * ((Localizer)LocalizerHost.Current).Set.All.Count, checks);
        }

        private IEnumerator CheckSlimFlight(string why, VisualElement resources, Camera camera,
            Tools.Camera.CameraTrackerSystem tracker, Action counted)
        {
            var text = (Localizer)LocalizerHost.Current;
            // The camera follows the ship onto this screen first.
            yield return Within(10, () => tracker.TrackedEntity != Entity.Null &&
                camera.transform.parent.position == (Vector3)tracker.TrackedTransform.Position);
            yield return null;
            yield return null;
            foreach (var language in text.Set.All)
            {
                text.Use(language);
                yield return null;
                yield return null;
                var where = $"iPhone SE at 130%, {language.Code}, {why ?? "berth"}";
                var status = _root.Q<Label>("status");
                if (why != null)
                {
                    Assert.AreEqual(text.Get(why), status.text, where);
                }
                var (ship, panels) = CheckFlightPanels(resources, camera, tracker.TrackedEntity, where);
                Assert.GreaterOrEqual(status.resolvedStyle.fontSize * DpPerPoint, 10.95f, $"{where}: the status is {status.resolvedStyle.fontSize} points");
                var tip = _root.Q("tip");
                if (Shown(tip))
                {
                    CheckTip(tip, ship, panels, where);
                }
                counted();
            }
            text.Use(text.Source);
        }

        // The panels of the flight on the screen and clear of each other and of the ship it follows, with every word whole.
        // Whatever a narrow layout folds, the ship keeps its state, its meters and its orders in sight.
        private (Rect Ship, VisualElement[] Panels) CheckFlightPanels(VisualElement resources, Camera camera, Entity tracked, string where)
        {
            var screen = _root.panel.visualTree.worldBound;
            var selection = _root.Q("selection-panel");
            var panels = new[] { selection, _root.Q("orbit-panel"), _root.Q("simulation-panel"), resources.Q("resources-panel") };
            var ship = ShipOnScreen(camera, tracked);
            Assert.IsTrue(Inside(screen, ship), $"{where}: the ship at {ship} leaves {screen}");
            foreach (var panel in panels)
            {
                Assert.AreNotEqual(DisplayStyle.None, panel.resolvedStyle.display, $"{where}: {panel.name}");
                Assert.IsTrue(Inside(screen, panel.worldBound), $"{where}: {panel.name} at {panel.worldBound} leaves {screen}");
                Assert.IsFalse(panel.worldBound.Overlaps(ship), $"{where}: {panel.name} at {panel.worldBound} covers the ship at {ship}");
                foreach (var other in panels.Where(other => other != panel))
                {
                    Assert.IsFalse(panel.worldBound.Overlaps(other.worldBound), $"{where}: {panel.name} at {panel.worldBound} covers {other.name} at {other.worldBound}");
                }
            }
            foreach (var name in new[] { "status", "fuel-percent", "energy-percent", "cargo-count", "orbit-toggle", "collect" })
            {
                var item = _root.Q(name);
                Assert.IsTrue(Shown(item), $"{where}: {name} is hidden");
                Assert.IsTrue(Inside(selection.worldBound, item.worldBound), $"{where}: {name} at {item.worldBound} leaves {selection.worldBound}");
            }
            Assert.IsFalse(string.IsNullOrEmpty(_root.Q<Label>("status").text), $"{where}: the ship says nothing");
            Assert.AreNotEqual(Shown(_root.Q("sell")), Shown(_root.Q("refit")), $"{where}: Sell or Refit");
            CheckFit(selection, where);
            CheckFit(_root.Q("simulation-panel"), where);
            CheckFit(_root.Q("orbit-panel"), where);
            return (ship, panels);
        }

        // The tip on the screen, above the ship's panel and clear of the others and of the ship, with its words whole.
        private static void CheckTip(VisualElement tip, Rect ship, VisualElement[] panels, string where)
        {
            var screen = tip.panel.visualTree.worldBound;
            var at = tip.worldBound;
            Assert.IsTrue(Inside(screen, at), $"{where}: the tip at {at} leaves {screen}");
            Assert.IsFalse(at.Overlaps(ship), $"{where}: the tip at {at} covers the ship at {ship}");
            foreach (var panel in panels.Where(panel => panel.name != "selection-panel"))
            {
                Assert.IsFalse(at.Overlaps(panel.worldBound), $"{where}: the tip at {at} covers {panel.name} at {panel.worldBound}");
            }
            CheckFit(tip, where);
        }

        // How wide a button must be for its words at 11 points, the least they shrink to, measured as CheckFit measures them
        // rather than as the game does, and never narrower than a finger.
        private static IEnumerator MeasureLeast(Button button, Action<float> width)
        {
            yield return null;
            var style = button.resolvedStyle;
            var words = button.MeasureTextSize(button.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x *
                11 / style.fontSize;
            width(Mathf.Max(48, words + style.paddingLeft + style.paddingRight + style.borderLeftWidth + style.borderRightWidth));
        }

        // Where the rendered parts of a ship are on the panel, in points.
        private Rect ShipOnScreen(Camera camera, Entity ship)
        {
            var size = _root.panel.visualTree.layout.size;
            var low = new Vector2(float.MaxValue, float.MaxValue);
            var high = new Vector2(float.MinValue, float.MinValue);
            foreach (var corner in FlightZoomTests.Corners(ship))
            {
                var view = camera.WorldToViewportPoint(corner);
                var point = new Vector2(view.x, 1 - view.y) * size;
                low = Vector2.Min(low, point);
                high = Vector2.Max(high, point);
            }
            return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
        }

        [UnityTest]
        public IEnumerator DesktopKeepsItsLayoutAtTheUsualSize()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                // Play Mode has already read whatever size was saved.
                UiSize.Choose(100);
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
        // edge to edge within a pixel, in every language. They keep that place while their panel is folded. Where the words
        // of the buttons between them need the room, Launch gives up its width but keeps its right edge, and every word of
        // the bar still fits at 11 points or more. That is so on the phones at every size, and on screens just around where
        // Launch starts to give way.
        [UnityTest]
        public IEnumerator BottomControlsLineUpWithTheSidePanels()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var text = (Localizer)LocalizerHost.Current;
            var lined = 0;
            var screens = Phones.SelectMany(phone => UiSize.Choices.Select(size => (phone.Name, phone.Width, phone.Height, phone.Dpi, size)))
                // As high as an iPhone SE, from 495 to 630 points wide.
                .Concat(new[] { 1100, 1150, 1200, 1250, 1300, 1400 }.Select(width => ($"{width}x750", width, 750, 326f, 100)))
                // The Pixel's own safe area, either side of the width that takes both side panels at 130 %.
                .Append(("Pixel 9 Pro safe area", 2032, 960, 360f, 130))
                // The iPhone 12's safe area at 130 %, where both buttons and the whole Launch fit in English.
                .Append(("iPhone 12 safe area", 2250, 1107, 460f, 130));
            try
            {
                foreach (var (name, width, height, dpi, size) in screens)
                {
                    UiSize.Choose(size);
                    yield return UseScreen(width, height, dpi);
                    var pixel = 1 / (_screen.height / _root.panel.visualTree.layout.height);
                    foreach (var language in text.Set.All)
                    {
                        text.Use(language);
                        var blend = _root.Q<Button>("blend");
                        var remove = _root.Q<Button>("remove");
                        var least = new float[2];
                        yield return MeasureLeast(blend, width => least[0] = width);
                        yield return MeasureLeast(remove, width => least[1] = width);
                        foreach (var drawer in new[] { "tray", "design" })
                        {
                            yield return Open(drawer);
                            var where = $"{name} at {size}%, {language.Code}, {drawer} open, yard {_root.Q("yard").layout.width}";
                            var modes = _root.Q("modes").worldBound;
                            var launch = _root.Q("launch").worldBound;
                            var tray = _root.Q("tray");
                            var design = _root.Q("design");
                            Assert.IsTrue(_root.Q("tools").Contains(_root.Q("launch")), where);
                            CheckFit(_root.Q("tools"), where);
                            CheckFingers(_root.Q("tools"), where);
                            if (Shown(tray))
                            {
                                Assert.AreEqual(tray.worldBound.xMin, modes.xMin, pixel, $"{where}: modes left");
                                Assert.AreEqual(tray.worldBound.xMax, modes.xMax, pixel, $"{where}: modes right");
                                lined++;
                            }
                            if (Shown(design))
                            {
                                Assert.AreEqual(design.worldBound.xMax, launch.xMax, pixel, $"{where}: launch right");
                                // Launch is as wide as the design panel wherever the buttons beside it still fit their words
                                // at 11 points, and gives up only what they need.
                                var reach = blend.worldBound.xMin + least[0] + blend.resolvedStyle.marginRight +
                                    remove.resolvedStyle.marginLeft + least[1] + remove.resolvedStyle.marginRight;
                                if (reach <= design.worldBound.xMin + pixel)
                                {
                                    Assert.AreEqual(design.worldBound.xMin, launch.xMin, pixel,
                                        $"{where}: launch left; the words beside it need up to {reach}");
                                    lined++;
                                }
                                else
                                {
                                    Assert.LessOrEqual(launch.xMin, Mathf.Max(design.worldBound.xMin, reach) + 1,
                                        $"{where}: Launch gave up more than the words beside it need, up to {reach}");
                                }
                                Assert.GreaterOrEqual(blend.layout.width, least[0] - pixel, $"{where}: blend narrower than its words");
                                Assert.GreaterOrEqual(remove.layout.width, least[1] - pixel, $"{where}: remove narrower than its words");
                            }
                            // A folded panel leaves its controls where they were.
                            Assert.AreEqual(8, modes.xMin, pixel, $"{where}: modes stay");
                            Assert.AreEqual(_root.Q("yard").layout.width - 8, launch.xMax, pixel, $"{where}: launch stays");
                        }
                    }
                }
            }
            finally
            {
                text.Use(text.Source);
                LeavePhone(saved);
            }
            Assert.Greater(lined, 300, "Enough layouts with a panel shown");
        }

        // Whichever side panel is open, or neither, the camera settles on Mochi in the middle of the bench they leave, big
        // enough to take hold of its parts.
        [UnityTest]
        public IEnumerator TheShipStaysLargeBetweenWhateverPanelsAreOpen()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                Press("example");
                foreach (var (phone, size) in new[] { (Phones[0], 115), (Phones[0], 130), (Phones[1], 130), (Phones[2], 130) })
                {
                    UiSize.Choose(size);
                    yield return UseScreen(phone.Width, phone.Height, phone.Dpi);
                    foreach (var open in new[] { "design", "tray", null })
                    {
                        if (open != null)
                        {
                            yield return Open(open);
                        }
                        else
                        {
                            foreach (var drawer in new[] { "tray", "design" }.Where(drawer => Shown(_root.Q(drawer))))
                            {
                                Press(drawer + "-toggle");
                                yield return null;
                                yield return null;
                            }
                        }
                        yield return Within(10, () => _yard.Settled);
                        yield return FramingSettles();
                        var where = $"{phone.Name} at {size}%, {open ?? "both folded"}";
                        var bench = Bench();
                        var ship = YardShipOnScreen();
                        Assert.IsTrue(Rect.MinMaxRect(bench.xMin + bench.width / 4, bench.yMin + bench.height / 4,
                            bench.xMax - bench.width / 4, bench.yMax - bench.height / 4).Contains(ship.center),
                            $"{where}: the ship at {ship} is off the middle of the bench {bench}");
                        var fills = Mathf.Max(ship.width / bench.width, ship.height / bench.height);
                        Assert.Greater(fills, 0.5f, $"{where}: the ship at {ship} is lost on the bench {bench}");
                        Assert.Greater(Mathf.Min(ship.width, ship.height) * DpPerPoint, 90, $"{where}: the ship at {ship} is too small to take hold of");
                    }
                }
            }
            finally
            {
                LeavePhone(saved);
            }
        }

        // An iPad draws two pixels for each of Apple's points and has 264 pixels to the inch, so fingers alone would leave its
        // controls a little short of Apple's 44 points. They are 44 or more in whole pixels, and its words 11.
        [UnityTest]
        public IEnumerator TabletsGetApplePointTargetsAndText()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var checks = 0;
            try
            {
                UiSize.Scale = 2;
                foreach (var size in UiSize.Choices)
                {
                    UiSize.Choose(size);
                    yield return UseScreen(2048, 1536, 264);
                    var pixels = _screen.height / _root.panel.visualTree.layout.height;
                    var compact = _root.Q("yard").ClassListContains("compact");
                    foreach (var drawer in compact ? new[] { "tray", "design" } : new string[] { null })
                    {
                        if (drawer != null)
                        {
                            yield return Open(drawer);
                        }
                        var where = $"iPad at {size}%{(drawer != null ? ", " + drawer : "")}";
                        foreach (var control in _root.Query<VisualElement>().Where(item => item is Button or TextField && Shown(item)).ToList())
                        {
                            var whole = control.layout.size * pixels;
                            var points = Mathf.Floor(Mathf.Min(whole.x, whole.y) + 0.05f) / 2;
                            Assert.GreaterOrEqual(points, 44, $"{where}: {control.name} is {control.layout.size} panel points");
                            checks++;
                        }
                        foreach (var label in _root.Query<TextElement>().Where(item => !string.IsNullOrEmpty(item.text) && Shown(item)).ToList())
                        {
                            Assert.GreaterOrEqual(label.resolvedStyle.fontSize * pixels / 2, 10.99f, $"{where}: '{label.text}'");
                        }
                    }
                }
            }
            finally
            {
                LeavePhone(saved);
            }
            Assert.Greater(checks, 40);
        }

        // The title, Play and Settings stay whole inside the safe area of every phone at every size. In the language pop-up,
        // the list shows no scroll bar but fades where it goes on.
        [UnityTest]
        public IEnumerator LauncherFitsPhonesAtEverySize()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync(0);
            yield return null;
            var document = GameObject.Find("Launcher").GetComponent<UIDocument>();
            var menu = document.rootVisualElement;
            var settings = document.panelSettings;
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                foreach (var phone in Phones)
                {
                    foreach (var size in UiSize.Choices)
                    {
                        UiSize.Choose(size);
                        yield return UsePanelScreen(settings, null, menu, phone.Width, phone.Height, phone.Dpi);
                        var safe = menu.Q("menu").worldBound;
                        foreach (var name in new[] { "space", "junkyard", "play", "settings" })
                        {
                            var at = menu.Q(name).worldBound;
                            Assert.IsTrue(Inside(safe, at), $"{phone.Name} at {size}%: {name} at {at} leaves {safe}");
                        }
                    }
                }
                yield return Within(30, () => menu.Q<Button>("settings").enabledInHierarchy);
                SpaceJunkyardTests.Submit(menu.Q<Button>("settings"));
                SpaceJunkyardTests.Submit(menu.Q<Button>("language-choice"));
                foreach (var size in UiSize.Choices)
                {
                    UiSize.Choose(size);
                    yield return UsePanelScreen(settings, null, menu, Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                    var choices = menu.Q<ScrollView>("choices");
                    yield return CheckFades(choices, () => choices.scrollOffset.y, offset => choices.scrollOffset = new Vector2(0, offset),
                        choices.contentViewport, choices.contentContainer, $"languages at {size}%");
                }

                // The smallest phone at the largest size: the languages go on below at first, both ways halfway, and only above
                // at the last one, which the keys reach. Another screen or language measures them again.
                var list = menu.Q<ScrollView>("choices");
                var viewport = list.contentViewport;
                var items = list.contentContainer;
                UiSize.Choose(130);
                yield return UsePanelScreen(settings, null, menu, Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                list.scrollOffset = Vector2.zero;
                yield return FadesSettle();
                var range = Reach(items) - viewport.layout.height;
                Assert.Greater(range, 20, "The languages go on out of sight");
                Assert.IsTrue(list.Q(className: "fade-bottom").ClassListContains("shown"), "Fade below at the first language");
                CheckFadesNow(list, list.scrollOffset.y, viewport, items, "first language");
                list.scrollOffset = new Vector2(0, range / 2);
                yield return FadesSettle();
                Assert.IsTrue(list.Q(className: "fade-top").ClassListContains("shown") && list.Q(className: "fade-bottom").ClassListContains("shown"),
                    "Both fades halfway");
                CheckFadesNow(list, list.scrollOffset.y, viewport, items, "halfway");
                var last = items.Query<Button>().ToList().Last();
                last.Focus();
                yield return FadesSettle();
                Assert.AreEqual(last, menu.panel.focusController.focusedElement);
                Assert.IsTrue(Inside(viewport.worldBound, last.worldBound), $"Keys bring {last.worldBound} into {viewport.worldBound}");
                Assert.IsTrue(list.Q(className: "fade-top").ClassListContains("shown"), "Fade above at the last language");
                Assert.IsFalse(list.Q(className: "fade-bottom").ClassListContains("shown"), "No fade below at the last language");
                CheckFadesNow(list, list.scrollOffset.y, viewport, items, "last language");
                yield return UsePanelScreen(settings, null, menu, Phones[2].Width, Phones[2].Height, Phones[2].Dpi);
                yield return FadesSettle();
                CheckFadesNow(list, list.scrollOffset.y, viewport, items, "on a wider screen");
                yield return UsePanelScreen(settings, null, menu, Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                var text = (Localizer)LocalizerHost.Current;
                foreach (var language in text.Set.All.Take(4))
                {
                    text.Use(language);
                    list.scrollOffset = Vector2.zero;
                    yield return FadesSettle();
                    CheckFadesNow(list, list.scrollOffset.y, viewport, items, $"in {language.Code}");
                }
                text.Use(text.Source);
            }
            finally
            {
                settings.targetTexture = null;
                LeavePhone(saved);
            }
        }

        // The design panel and the tray show no scroll bar. Where more of them goes on above or below, that edge fades, and
        // only that one. A wheel, a finger and the keys still scroll the design panel.
        [UnityTest]
        public IEnumerator ScrollingPanelsFadeWhereTheyGoOn()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var text = (Localizer)LocalizerHost.Current;
            var details = _root.Q<ScrollView>("details");
            var shelf = _root.Q("shelf");
            var stock = _root.Q("stock");
            var hud = Hidden<ShipyardHud>("_hud");
            var slide = typeof(ShipyardHud).GetMethod("Slide", BindingFlags.Instance | BindingFlags.NonPublic);
            var slid = typeof(ShipyardHud).GetField("_slid", BindingFlags.Instance | BindingFlags.NonPublic);
            try
            {
                foreach (var phone in Phones)
                {
                    foreach (var size in UiSize.Choices)
                    {
                        UiSize.Choose(size);
                        yield return UseScreen(phone.Width, phone.Height, phone.Dpi);
                        foreach (var language in text.Set.All)
                        {
                            text.Use(language);
                            var where = $"{phone.Name} at {size}%, {language.Code}";
                            yield return Open("design");
                            // How the fades look once they have run, in one language; where they show, in all.
                            var settle = language == text.Source;
                            yield return CheckFades(details, () => details.scrollOffset.y, offset => details.scrollOffset = new Vector2(0, offset),
                                details.contentViewport, details.contentContainer, where + ", design", settle);
                            yield return Open("tray");
                            yield return CheckFades(shelf, () => (float)slid.GetValue(hud),
                                offset => slide.Invoke(hud, new object[] { offset - (float)slid.GetValue(hud) }), shelf, stock, where + ", tray", settle);
                        }
                    }
                }

                // The smallest phone at the largest size has the most to scroll.
                text.Use(text.Source);
                UiSize.Choose(130);
                yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                yield return Open("design");
                var viewport = details.contentViewport;
                Assert.Greater(details.contentContainer.layout.height, viewport.layout.height + 40, "Enough to scroll");
                details.scrollOffset = Vector2.zero;
                yield return null;
                var wheel = WheelEvent.GetPooled(new Event { type = EventType.ScrollWheel, delta = new Vector2(0, 3),
                    mousePosition = viewport.worldBound.center });
                _root.panel.visualTree.SendEvent(wheel);
                wheel.Dispose();
                yield return null;
                Assert.Greater(details.scrollOffset.y, 1, "The wheel scrolls");
                details.scrollOffset = Vector2.zero;
                yield return null;
                var from = viewport.worldBound.center + Vector2.down * 10;
                Touch(0, from, TouchPhase.Began);
                for (var step = 1; step <= 6; step++)
                {
                    Touch(0, from + Vector2.down * (10 * step), TouchPhase.Moved);
                    yield return null;
                }
                Touch(0, from + Vector2.down * 60, TouchPhase.Ended);
                yield return null;
                Assert.Greater(details.scrollOffset.y, 20, "A finger scrolls");
                details.scrollOffset = Vector2.zero;
                yield return null;
                var save = _root.Q("save");
                save.Focus();
                yield return null;
                yield return null;
                Assert.AreEqual(save, _root.panel.focusController.focusedElement);
                Assert.IsTrue(Inside(viewport.worldBound, save.worldBound), $"Keys bring {save.worldBound} into {viewport.worldBound}");
            }
            finally
            {
                text.Use(text.Source);
                LeavePhone(saved);
            }
        }

        // A launch that cannot leave opens the design panel at its reasons, both when the check had already finished and
        // when its verdict comes later.
        [UnityTest]
        public IEnumerator RejectedLaunchShowsItsReasons()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                UiSize.Choose(130);
                yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                var details = _root.Q<ScrollView>("details");
                var status = _root.Q("status");
                Assert.IsFalse(Shown(_root.Q("design")), "Folded for the tray");
                yield return Within(10, () => _yard.Settled);
                Press("launch");
                yield return null;
                yield return null;
                yield return null;
                Assert.IsTrue(Shown(_root.Q("design")));
                StringAssert.Contains("Missing", Status());
                AssertReasonsInSight(details, status, "At once");

                // A new part starts a check, and Launch waits for it.
                yield return Open("tray");
                details.scrollOffset = Vector2.zero;
                Tap("tank.standard");
                Assert.IsTrue(_yard.Checking);
                Press("launch");
                yield return null;
                if (_yard.Checking)
                {
                    // Whatever the press showed, the verdict shows again.
                    details.scrollOffset = Vector2.zero;
                }
                yield return Within(10, () => !_yard.Checking);
                yield return null;
                yield return null;
                yield return null;
                Assert.IsTrue(Shown(_root.Q("design")));
                StringAssert.Contains("Missing", Status());
                AssertReasonsInSight(details, status, "Later");
            }
            finally
            {
                LeavePhone(saved);
            }
        }

        // The verdict and the first reason under it are whole in sight, not a sliver at an edge.
        private static void AssertReasonsInSight(ScrollView details, VisualElement status, string moment)
        {
            var view = details.contentViewport.worldBound;
            var at = status.worldBound;
            var lines = Mathf.Min(at.height, 2.4f * status.resolvedStyle.fontSize);
            Assert.IsTrue(at.yMin >= view.yMin - 0.5f && at.yMin + lines <= view.yMax + 0.5f,
                $"{moment}: the first {lines} points of the reasons at {at} are out of sight of {view}");
        }

        // Following the screen every frame makes no garbage once the panels are known.
        [UnityTest]
        public IEnumerator FollowingTheScreenMakesNoGarbage()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync(0);
            yield return null;
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                // A phone and an iPhone's 2x points, so every way to the size is taken.
                UiSize.Dpi = 326;
                UiSize.Scale = 2;
                UiSize.Choose(130);
                yield return null;
                UiSize.Apply();
                Assert.That(() => UiSize.Apply(), Is.Not.AllocatingGCMemory());
            }
            finally
            {
                LeavePhone(saved);
            }
        }

        // A quick flick up or down the tray slides it, even when its first move already leaves the tray, and carries no part
        // out.
        [UnityTest]
        public IEnumerator AFlickOffTheTrayEndSlidesIt()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                UiSize.Choose(130);
                yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                yield return Open("tray");
                var tray = _root.Q("tray").worldBound;
                var shelf = _root.Q("shelf").worldBound;
                var bench = Bench();
                var card = _root.Q("modules").Children().Where(item => item.worldBound.center.x > tray.center.x &&
                        shelf.Contains(item.worldBound.center)).OrderBy(item => Mathf.Abs(item.worldBound.center.y - bench.center.y))
                    .First().worldBound.center;
                var across = tray.xMax + 6 - card.x;
                var to = new Vector2(tray.xMax + 6, card.y - 1.5f * across > bench.yMin + 2 ? card.y - 1.5f * across : card.y + 1.5f * across);
                Assert.IsTrue(bench.Contains(to), $"The flick ends on the bench {bench} at {to}");
                var count = Count();
                Touch(0, card, TouchPhase.Began);
                Touch(0, to, TouchPhase.Moved);
                Touch(0, to, TouchPhase.Ended);
                yield return null;
                yield return null;
                Assert.AreEqual(count, Count(), "Nothing was carried out of the tray");
            }
            finally
            {
                LeavePhone(saved);
            }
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
            yield return UsePanelScreen(_yard.GetComponent<UIDocument>().panelSettings, _camera, _root, width, height, dpi);
        }

        private IEnumerator UsePanelScreen(PanelSettings settings, Camera camera, VisualElement root, int width, int height, float dpi)
        {
            _dpi = dpi;
            UiSize.Dpi = dpi;
            DropScreen();
            _screen = new RenderTexture(width, height, 24);
            settings.targetTexture = _screen;
            if (camera != null)
            {
                camera.targetTexture = _screen;
            }
            yield return Within(10, () =>
            {
                var size = root.panel.visualTree.layout.size;
                return Mathf.Abs(size.x / size.y - (float)width / height) < 0.01f;
            });
            yield return null;
            yield return null;
        }

        // The fade at the top shows only while something is above, the one at the bottom only while something is below, as
        // far as the content truly reaches.
        private static IEnumerator CheckFades(VisualElement host, Func<float> offset, Action<float> scroll, VisualElement window,
            VisualElement content, string where, bool settle = true)
        {
            if (host is ScrollView view)
            {
                Assert.IsFalse(Shown(view.verticalScroller), $"{where}: a scroll bar shows");
            }
            var room = Reach(content) - window.layout.height;
            var stops = room > 4 ? new[] { 0, room / 2, room } : room > 0.5f ? new[] { 0, room } : new[] { 0f };
            foreach (var stop in stops)
            {
                scroll(stop);
                if (settle)
                {
                    yield return FadesSettle();
                }
                else
                {
                    yield return null;
                    yield return null;
                }
                CheckFadesNow(host, offset(), window, content, $"{where}, at {stop}", settle);
            }
            scroll(0);
            yield return null;
        }

        // Each edge fades exactly while there is more beyond it, drawn over the list, solid or clear once its fade has run.
        private static void CheckFadesNow(VisualElement host, float offset, VisualElement window, VisualElement content, string where,
            bool settled = true)
        {
            var top = host.Q(className: "fade-top");
            var bottom = host.Q(className: "fade-bottom");
            Assert.IsNotNull(top, $"{where}: no fade above");
            Assert.IsNotNull(bottom, $"{where}: no fade below");
            var under = content;
            while (under.hierarchy.parent != host)
            {
                under = under.hierarchy.parent;
            }
            var room = Reach(content) - window.layout.height;
            foreach (var (fade, shown, edge) in new[] { (top, offset > 0.5f, "above"), (bottom, room - offset > 0.5f, "below") })
            {
                var state = $"{where}: fade {edge} at {offset} of {room}";
                Assert.Greater(host.hierarchy.IndexOf(fade), host.hierarchy.IndexOf(under), $"{state} is under the list");
                Assert.IsTrue(fade.worldBound.Overlaps(window.worldBound), $"{state} at {fade.worldBound} is off {window.worldBound}");
                Assert.AreEqual(shown, fade.ClassListContains("shown"), state);
                if (settled)
                {
                    Assert.AreEqual(shown ? 1 : 0, fade.resolvedStyle.opacity, 0.01f, $"{state}: opacity");
                }
            }
        }

        // How far below its top the content goes: to the bottom of its lowest item, which may lie past its own box.
        private static float Reach(VisualElement content)
        {
            var reach = content.layout.height;
            foreach (var item in content.Children().Where(item => item.resolvedStyle.display != DisplayStyle.None))
            {
                reach = Mathf.Max(reach, item.worldBound.yMax - content.worldBound.yMin);
            }
            return reach;
        }

        // Until a fade that changed has run its course.
        private static IEnumerator FadesSettle()
        {
            var until = Time.realtimeSinceStartup + 0.35f;
            yield return null;
            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
            }
            yield return null;
        }

        // Until the camera has stopped drawing back and turning towards the bench.
        private IEnumerator FramingSettles()
        {
            var deadline = Time.realtimeSinceStartup + 10;
            var still = 0;
            var size = float.NaN;
            var place = Vector3.positiveInfinity;
            while (still < 3)
            {
                Assert.Less(Time.realtimeSinceStartup, deadline, "The view kept moving");
                yield return null;
                still = size.Equals(_camera.orthographicSize) && place == _camera.transform.position ? still + 1 : 0;
                size = _camera.orthographicSize;
                place = _camera.transform.position;
            }
        }

        // Where the clay of the ship is on the panel, in points.
        private Rect YardShipOnScreen()
        {
            var bounds = Hidden<MeshFilter>("_shell").GetComponent<MeshRenderer>().bounds;
            var low = new Vector2(float.MaxValue, float.MaxValue);
            var high = new Vector2(float.MinValue, float.MinValue);
            for (var i = 0; i < 8; i++)
            {
                var corner = bounds.center + Vector3.Scale(bounds.extents, new Vector3(i & 1, (i >> 1) & 1, (i >> 2) & 1) * 2 - Vector3.one);
                var point = At(corner);
                low = Vector2.Min(low, point);
                high = Vector2.Max(high, point);
            }
            return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
        }

        // A screen left by another test may be gone with its Play Mode.
        private void DropScreen()
        {
            if (_screen != null)
            {
                _screen.Release();
            }
            _screen = null;
        }

        private void LeavePhone(int? saved)
        {
            UiSize.Dpi = null;
            UiSize.Scale = null;
            UiSize.Choose(saved ?? 100);
            if (saved == null)
            {
                Preferences.Store.Delete(SizePreference);
                Preferences.Store.Save();
            }
            if (_yard != null)
            {
                _yard.GetComponent<UIDocument>().panelSettings.targetTexture = null;
            }
            if (_camera != null)
            {
                _camera.targetTexture = null;
            }
            DropScreen();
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
                    // The note about the hull wraps within its cell.
                    var wraps = label.resolvedStyle.whiteSpace == WhiteSpace.Normal;
                    var size = label.MeasureTextSize(label.text, label.contentRect.width,
                        wraps ? VisualElement.MeasureMode.AtMost : VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                    Assert.LessOrEqual(size.x, label.contentRect.width + 1, $"{where}: {card.name} '{label.text}'");
                    Assert.LessOrEqual(size.y, label.contentRect.height + 1, $"{where}: {card.name} '{label.text}'");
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
