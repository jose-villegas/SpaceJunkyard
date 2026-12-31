using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Is = UnityEngine.TestTools.Constraints.Is;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using Unity.Entities;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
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

        // Small phones too, whose flight is slim at the usual size already. The iPhone is without its home bar. The small
        // Android comes with a camera hole at either end too, in dp, as the flight goes on beside it: left is positive.
        private static readonly (string Name, int Width, int Height, float Dpi, float Cutout)[] FlightPhones = Phones
            .Select(phone => (phone.Name, phone.Width, phone.Height, phone.Dpi, 0f)).Concat(new[]
            {
                ("Small Android", 1280, 720, 320f, 0f), ("iPhone 13 mini", 2040, 1017, 476f, 0f),
                ("Small Android, hole left", 1280, 720, 320f, 29f), ("Small Android, hole right", 1280, 720, 320f, -29f)
            }).ToArray();

        // Beside a camera hole the largest size leaves no two columns and a ship on the smallest screen.
        private static IEnumerable<(string Name, int Width, int Height, float Dpi, float Cutout, int Size)> FlightScreens()
        {
            return FlightPhones.SelectMany(phone => UiSize.Choices.Where(size => phone.Cutout == 0 || size < 130)
                .Select(size => (phone.Name, phone.Width, phone.Height, phone.Dpi, phone.Cutout, size)));
        }

        // Under the hull, where a tank holds and no ring turns it too deep into the clay, which would stop it.
        private static readonly Vector3 FreeToTurn = new(-0.2f, -1.2f, 0);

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
                // All that does not fit anywhere, and only then the verdict.
                var misses = new List<string>();
                var cards = 0;
                OpenUnturned("tank.standard", new Vector3(-0.2f, -0.75f, 0));
                Press("turn");
                foreach (var phone in Phones)
                {
                    foreach (var size in new[] { 100, 130 })
                    {
                        UiSize.Choose(size);
                        yield return UseScreen(phone.Width, phone.Height, phone.Dpi);
                        var where = $"{phone.Name} at {size}%";
                        Check(misses, () => Assert.IsTrue(_root.Q("yard").ClassListContains("compact"), $"{where}: not compact"));
                        foreach (var drawer in new[] { "tray", "design" })
                        {
                            yield return Open(drawer);
                            CheckFingers(_root.Q("yard"), where + ", " + drawer, misses);
                            CheckRoom(where + ", " + drawer, misses);
                            yield return CheckRings(where + ", " + drawer, misses);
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
                        foreach (var row in new[] { "build", "history", "modes", "launch" })
                        {
                            CheckFit(_root.Q(row), where, misses);
                        }
                        // A folded panel has nothing to read.
                        if (Shown(_root.Q("tray")))
                        {
                            CheckCards(where, misses);
                            cards++;
                        }
                        if (Shown(_root.Q("design")))
                        {
                            CheckTiles(where, misses);
                        }
                        CheckRoom(where, misses);
                    }
                }
                Assert.GreaterOrEqual(cards, text.Set.All.Count);
                AssertNone(misses);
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
                Touch(0, card, TouchPhase.Began);
                Touch(0, card + Vector2.right * 20, TouchPhase.Moved);
                Touch(0, CarryUntil(() => true), TouchPhase.Ended);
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
            OpenUnturned("tank.standard", FreeToTurn);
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
                    var view0 = Eye.rotation;
                    Touch(0, rings[axis][far], TouchPhase.Began);
                    Touch(0, rings[axis][(far + 20) % 360], TouchPhase.Moved);
                    Touch(0, rings[axis][(far + 40) % 360], TouchPhase.Moved);
                    Touch(0, rings[axis][(far + 40) % 360], TouchPhase.Ended);
                    Assert.AreEqual(Quaternion.identity, Part(1).Rotation, $"View {view}, ring {axis}: its far half stays put");
                    Assert.Greater(Quaternion.Angle(view0, Eye.rotation), 1, "A drag there looks around");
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
            OpenUnturned("tank.standard", FreeToTurn);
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
        // is a message on the ship's panel in every language, and the ship's panel stays open under it.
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
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var text = (Localizer)LocalizerHost.Current;
            var settings = commands.panelSettings;
            _flight = _root;
            HoldBattery(tracker.TrackedEntity);
            yield return SetCharge(tracker.TrackedEntity, 0);
            yield return Within(5, () => Shown(MessageIcon) && MessageCount == "1");
            SpaceJunkyardTests.Submit(MessageIcon);
            yield return Within(5, () => Lines().Count == 1);
            yield return Arrive();
            // Two pages for every language on every phone, and only where things lie counts.
            PressesTakeNoTime();
            var messages = 0;
            try
            {
                foreach (var screen in FlightScreens())
                {
                    yield return UseFlightScreen(screen, resources.rootVisualElement);
                    yield return Within(10, () => camera.transform.parent.position == (Vector3)tracker.TrackedTransform.Position);
                    yield return Fold(resources.rootVisualElement, "orbit-toggle", PanelSize.Open);
                    yield return OpenTime();
                    foreach (var language in text.Set.All)
                    {
                        text.Use(language);
                        var where = $"{screen.Name} at {screen.Size}%, {language.Code}";
                        // Where the message leaves the ship only a line, that has no page.
                        yield return ShowPage("details");
                        CheckFlightPanels(resources.rootVisualElement, camera, tracker.TrackedEntity, $"{where}, details");
                        yield return ShowPage("commands");
                        var (ship, panels) = CheckFlightPanels(resources.rootVisualElement, camera, tracker.TrackedEntity, where);
                        if (language == text.Source)
                        {
                            CheckFingers(_root, where);
                            CheckFingers(resources.rootVisualElement, where);
                        }

                        Assert.AreEqual(RoleText.Bare(text.Get("hud.noEnergy")), Said(), where);
                        CheckLine(Lines()[0], ship, panels, where);
                        messages++;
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
            Assert.AreEqual(FlightScreens().Count() * text.Set.All.Count, messages);
        }

        // On the smallest phone at the largest size, the slim ship panel still says that the hold is full or why the ship waits,
        // in every language, readable and clear of the other panels and the ship, with the words of its commands whole.
        [UnityTest]
        public IEnumerator SlimFlightSaysWhyAndKeepsItsCommands()
        {
            yield return new EnterPlayMode();
            // Launched from the yard, so the ship has a berth to come back to.
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            LoadMochi();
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
                // With the orbit and the speeds open, the most the screen has to hold.
                yield return Fold(resources, "orbit-toggle", PanelSize.Open);
                yield return OpenTime();
                HoldBattery(ship);

                yield return SetCells(ship, World.GetComponentData<ShipCargo>(ship).Capacity);
                yield return CheckSlimFlight("hud.full", resources, camera, tracker, () => checks++);
                yield return SetCells(ship, 5);

                // A flat battery, as after a long eclipse.
                yield return SetCharge(ship, 0);
                yield return CheckSlimFlight("hud.noEnergy", resources, camera, tracker, () => checks++);

                // An order given with too little for both burns.
                yield return SetCharge(ship, 0.06);
                SetPhase(ship, CollectionPhase.Searching);
                yield return Within(5, () => _flight.Q<Label>("status").text == LocalizerHost.Current.Get("hud.lowBattery"));
                Assert.AreEqual("", Said(), "The status says it");
                yield return CheckSlimFlight("hud.lowBattery", resources, camera, tracker, () => checks++);
                var order = World.GetComponentData<Collector>(ship);
                order.Finish();
                World.SetComponentData(ship, order);
                yield return SetCharge(ship, 0.9);

                // Sold out, the empty ship waits in its berth, and its receipt leaves it a line.
                yield return Sell(ship, 5);
                Assert.IsTrue(_flight.Q("refit").enabledSelf, "Refit in the berth");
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

        // The open list and the quote on the smallest phone at the largest size, with the longest words of each order and the
        // longest numbers. Only the arrow of the quote has words of its own, on up to two lines.
        [UnityTest]
        public IEnumerator TheListAndTheQuoteFitTheSmallestPhone()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var ship = Ship(World);
            HoldBattery(ship);
            World.SetComponentData(ship, new ShipFuel(0.15) { Remaining = 0.14 });
            yield return SetCells(ship, 5);
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var text = (Localizer)LocalizerHost.Current;
            var list = Field<ShipFrame>(UnityEngine.Object.FindAnyObjectByType<SalvageHud>(), "_frame").List;
            var panel = _flight.Q(className: "station-list");
            var commit = panel.Q<Button>(className: "station-commit");
            try
            {
                UiSize.Choose(130);
                yield return UsePanelScreen(commands.panelSettings, Camera.main, _root, Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                yield return Fold(null, "ship-toggle", PanelSize.Open);
                foreach (var order in new[] { "refuel", "collect", "sell" })
                {
                    foreach (var language in LongestOf(text, $"hud.{order}", commit))
                    {
                        text.Use(language);
                        PressFlight(order);
                        // Or it would write its own numbers again.
                        Field<IVisualElementScheduledItem>(list, "_updates").Pause();
                        UseLongNumbers(panel);
                        yield return LayoutSettles();
                        var where = $"{order}, {language.Code}";
                        CheckFit(panel.Q(className: "station-head"), where);
                        CheckFit(panel.Q(className: "station-foot"), where);
                        var rows = panel.Query<StationListRow>().Where(Shown).ToList();
                        Assert.Greater(rows.Count, 2);
                        // Those further down lie below the edge, but are as wide.
                        rows.Take(2).ToList().ForEach(row => CheckFit(row, where));
                        foreach (var name in rows.Select(row => row.Q<Label>(className: "station-name")))
                        {
                            Assert.LessOrEqual(name.MeasureTextSize(name.text, 0, VisualElement.MeasureMode.Undefined, 0,
                                VisualElement.MeasureMode.Undefined).x, name.contentRect.width + 1, $"{where}: {name.text}");
                        }
                        SpaceJunkyardTests.Submit(rows[0].Details);
                        UseLongNumbers(panel);
                        yield return LayoutSettles();
                        Assert.IsTrue(list.Quotes && Shown(commit), where);
                        CheckFit(panel, where);
                        list.GoBack();
                        list.GoBack();
                        yield return LayoutSettles();
                    }
                }
                // The lowest screen there is.
                var low = FlightPhones.Single(phone => phone.Name == "iPhone 13 mini");
                yield return UsePanelScreen(commands.panelSettings, Camera.main, _root, low.Width, low.Height, low.Dpi);
                PressFlight("collect");
                yield return LayoutSettles();
                var money = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement.Q("resources-panel").worldBound;
                Assert.IsTrue(Shown(panel) && money.yMax <= panel.worldBound.yMin, $"The list at {panel.worldBound} covers the money at {money}");
            }
            finally
            {
                text.Use(text.Source);
                commands.panelSettings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(saved);
            }
        }

        // The language with the widest words, and the one with the widest single word, which cannot go on in another line.
        private static IEnumerable<Language> LongestOf(Localizer text, string key, TextElement label)
        {
            var (whole, single) = ((text.Source, 0f), (text.Source, 0f));
            // One of its own, so the whole flight does not change with every language.
            using var reader = new Localizer(text.Set);
            foreach (var language in text.Set.All)
            {
                reader.Use(language);
                var words = reader.Get(key);
                whole = Longer(whole, words);
                single = words.Split(' ').Aggregate(single, Longer);

                (Language, float) Longer((Language, float Width) most, string piece)
                {
                    var width = label.MeasureTextSize(piece, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x;
                    return width > most.Width ? (language, width) : most;
                }
            }
            return new[] { whole.Item1, single.Item1 }.Distinct();
        }

        private static void UseLongNumbers(VisualElement panel)
        {
            foreach (var (kind, words) in new[] { ("kind-time", "999:59"), ("kind-fuel", "999%"), ("kind-money", "$9999"), ("kind-cargo", "128/128") })
            {
                foreach (var figure in panel.Query<StationFigure>(className: kind).ToList())
                {
                    figure.Show(kind == "kind-cargo" && figure.GetFirstAncestorOfType<StationListRow>() != null ? "+128" : words);
                }
            }
        }

        private IEnumerator CheckSlimFlight(string why, VisualElement resources, Camera camera,
            Tools.Camera.CameraTrackerSystem tracker, Action counted)
        {
            var text = (Localizer)LocalizerHost.Current;
            // A phone has no x, so the words have its room.
            _flight.Query<PopUp>().ForEach(message => message.Closable = false);
            // The camera follows the ship onto this screen first.
            yield return Within(10, () => tracker.TrackedEntity != Entity.Null &&
                camera.transform.parent.position == (Vector3)tracker.TrackedTransform.Position);
            yield return null;
            yield return null;
            if (why == "hud.noEnergy")
            {
                yield return Within(5, () => _flight.Q("message-panel").ClassListContains("here"));
                Assert.AreEqual("", Said(), "The state line says it");
            }
            foreach (var language in text.Set.All)
            {
                text.Use(language);
                yield return null;
                yield return null;
                yield return Rolled(_root.Q("selection-panel"));
                yield return Rolled(resources);
                var where = $"iPhone SE at 130%, {language.Code}, {why ?? "berth"}";
                var status = _root.Q<Label>("status");
                if (why != null)
                {
                    Assert.AreEqual(RoleText.Bare(text.Get(why)), status.text, where);
                }
                Assert.GreaterOrEqual(status.resolvedStyle.fontSize * DpPerPoint, 10.95f, $"{where}: the status is {status.resolvedStyle.fontSize} points");
                if (Lines().Any(line => !line.Kept))
                {
                    yield return Arrive();
                }
                // Changing language can resize a receipt that was already held open.
                var receipt = Lines().FirstOrDefault(line => line.parent.ClassListContains("receipt"));
                if (receipt != null)
                {
                    var place = receipt.parent;
                    yield return Within(3, () => Mathf.Abs(place.layout.height - receipt.layout.height - receipt.resolvedStyle.marginTop) <= 0.5f);
                }
                var (ship, panels) = CheckFlightPanels(resources, camera, tracker.TrackedEntity, where);
                foreach (var line in Lines())
                {
                    CheckLine(line, ship, panels, where);
                }
                counted();
            }
            text.Use(text.Source);
        }

        // The panels of the flight on the screen and clear of each other and of the ship it follows, with every word whole.
        // The ship has its state and its commands or its readings in sight, or only the commands in a line.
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
            var open = SizeOf(selection) == PanelSize.Open;
            var details = Shown(_root.Q(className: "readings"));
            var parts = (details ? new[] { "fuel-value", "energy-value", "cargo-value" } : new[] { "refuel", "refit", "collect", "sell" }).Append("ship-toggle");
            foreach (var name in open ? parts.Append("status") : parts)
            {
                var item = _root.Q(name);
                Assert.IsTrue(Shown(item), $"{where}: {name} is hidden");
                Assert.IsTrue(Inside(selection.worldBound, item.worldBound), $"{where}: {name} at {item.worldBound} leaves {selection.worldBound}");
            }
            Assert.IsFalse(string.IsNullOrEmpty(_root.Q<Label>("status").text), $"{where}: the ship says nothing");
            // One width on each side, whatever is open there. The menu keeps the corner beside the money.
            var (money, map, strip) = (panels[3].worldBound, panels[1].worldBound, panels[2].worldBound);
            Assert.IsTrue(!open || Mathf.Abs(selection.worldBound.xMax - money.xMax) < 0.6f, $"{where}: the left column");
            if (details)
            {
                var bars = new[] { "fuel-fill", "energy-fill", "cargo-fill" }.Select(name => _root.Q(name).parent.worldBound).ToArray();
                Assert.IsTrue(bars.All(bar => Mathf.Abs(bar.xMin - bars[0].xMin) < 0.01f && Mathf.Abs(bar.xMax - bars[0].xMax) < 0.01f), $"{where}: the bars line up");
            }
            Assert.GreaterOrEqual(money.xMin, selection.worldBound.xMin + 48, $"{where}: room for the menu");
            if (SizeOf(panels[1]) == PanelSize.Open && SizeOf(panels[2]) == PanelSize.Open)
            {
                Assert.AreEqual((map.xMin, map.xMax), (strip.xMin, strip.xMax), $"{where}: the right column");
            }
            CheckFit(selection, where);
            CheckFit(_root.Q("simulation-panel"), where);
            CheckFit(_root.Q("orbit-panel"), where);
            CheckFit(panels[3], where);
            return (ship, panels);
        }

        // Why there is no new ship: on the screen, as wide as a column and clear of the panels and of the ship, with its words whole.
        private static void CheckRefusal(VisualElement refusal, Rect ship, VisualElement[] panels, string where)
        {
            var screen = refusal.panel.visualTree.worldBound;
            var at = refusal.worldBound;
            Assert.IsTrue(Shown(refusal), $"{where}: nothing is said");
            Assert.AreEqual(panels[0].worldBound.width, at.width, 0.6f, $"{where}: the refusal is as wide as its column");
            Assert.IsTrue(Inside(screen, at), $"{where}: the refusal at {at} leaves {screen}");
            Assert.IsFalse(at.Overlaps(ship), $"{where}: the refusal at {at} covers the ship at {ship}");
            foreach (var panel in panels)
            {
                Assert.IsFalse(at.Overlaps(panel.worldBound), $"{where}: the refusal at {at} covers {panel.name} at {panel.worldBound}");
            }
            CheckFit(refusal, where);
        }

        // Where the rendered parts of a ship are on the panel, in points.
        private Rect ShipOnScreen(Camera camera, Entity ship)
        {
            var size = _root.panel.visualTree.layout.size;
            var low = new Vector2(float.MaxValue, float.MaxValue);
            var high = new Vector2(float.MinValue, float.MinValue);
            foreach (var corner in FlightViewTests.Corners(ship))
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
                Assert.AreEqual(48, _root.Q("undo").layout.height, 1);
                Assert.AreEqual(DisplayStyle.None, _root.Q("tray-toggle").resolvedStyle.display);
                Assert.IsTrue(_root.Q("side-left").Contains(_root.Q("modes")));
                Assert.IsTrue(_root.Q("side-right").Contains(_root.Q("launch")));
            }
            finally
            {
                LeavePhone(saved);
            }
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
                LoadMochi();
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
            yield return SceneManager.LoadSceneAsync(SceneNames.Launcher);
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
        public IEnumerator RejectedLaunchShowsItsReasons([Values] bool longFrame)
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
                // The list Open shows is still up in the folded panel.
                var list = _root.Q("designs");
                yield return Open("design");
                Press("open");
                yield return Open("tray");
                Assert.IsFalse(Shown(_root.Q("design")));
                yield return Within(10, () => _yard.Settled);
                Press("launch");
                if (longFrame)
                {
                    // The next layout must still reveal the reasons after a frame longer than the reveal window.
                    System.Threading.Thread.Sleep(650);
                }
                yield return null;
                yield return null;
                yield return null;
                Assert.IsTrue(Shown(_root.Q("design")));
                Assert.IsFalse(Shown(list), "The reasons, not the list");
                StringAssert.Contains("Missing", Status());
                AssertReasonsInSight(details, status, "At once");

                // The list open in the panel that shows.
                Press("open");
                yield return null;
                Assert.IsTrue(Shown(list));
                Press("launch");
                yield return null;
                yield return null;
                yield return null;
                Assert.IsFalse(Shown(list), "The reasons, not the list, with the panel open");
                AssertReasonsInSight(details, status, "Over the list");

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
            yield return SceneManager.LoadSceneAsync(SceneNames.Launcher);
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

        // Lays the flight out as on this phone, clear of its camera hole.
        private IEnumerator UseFlightScreen((string Name, int Width, int Height, float Dpi, float Cutout, int Size) phone, VisualElement resources)
        {
            var settings = GameObject.Find("Commands").GetComponent<UIDocument>().panelSettings;
            UiSize.Choose(phone.Size);
            yield return UsePanelScreen(settings, Camera.main, _root, phone.Width, phone.Height, phone.Dpi);
            foreach (var root in new[] { _root, resources })
            {
                var area = root.Q<SafeArea>();
                area.style.left = Mathf.Max(0, phone.Cutout) / DpPerPoint;
                area.style.right = Mathf.Max(0, -phone.Cutout) / DpPerPoint;
            }
            yield return LayoutSettles();
        }

        private void LeaveFlightScreen(PanelSettings settings, int? saved)
        {
            settings.targetTexture = null;
            if (Camera.main != null)
            {
                Camera.main.targetTexture = null;
            }
            LeavePhone(saved);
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
            // A slow frame counts as a short one, as a fade may only begin after it.
            var left = 0.35f;
            while (left > 0)
            {
                yield return null;
                left -= Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            }
            yield return null;
        }

        // Until the camera has stopped drawing back and turning towards the bench.
        private IEnumerator FramingSettles()
        {
            var patience = new Patience(10);
            var still = 0;
            var size = float.NaN;
            var place = Vector3.positiveInfinity;
            while (still < 3)
            {
                patience.Check("The view kept moving");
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
                var point = Drawn(corner);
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

        // Every button and field at least 48 dp both ways, and every word at least 11 dp tall. The x of a message is only for the
        // mouse.
        private void CheckFingers(VisualElement root, string where, List<string> misses = null)
        {
            var dp = DpPerPoint;
            // The head of a panel without its picture takes no finger.
            foreach (var control in root.Query<VisualElement>().Where(item => item is Button or TextField && item.name != "pop-up-out" &&
                Shown(item) && !(item.ClassListContains("slim-head") && item.pickingMode == PickingMode.Ignore)).ToList())
            {
                // Its own size: a pressed button shrinks for a moment, but not where a finger finds it.
                var size = control.layout.size * dp;
                Check(misses, () => Assert.GreaterOrEqual(Mathf.Min(size.x, size.y), 47.5f, $"{where}: {control.name} is {size} dp"));
            }
            foreach (var label in root.Query<TextElement>().Where(item => !string.IsNullOrEmpty(item.text) && Shown(item)).ToList())
            {
                // Words that shrink to fit stop at 11 points, or at 9 on the ship's tab where the game is enlarged: PanelHeadTests.
                var smallest = label.resolvedStyle.fontSize;
                Check(misses, () => Assert.GreaterOrEqual(smallest * dp, 10.95f, $"{where}: '{label.text}' is {smallest} points"));
            }
        }

        // The panels stay on the screen and clear of each other, and leave a bench for the ship.
        private void CheckRoom(string where, List<string> misses)
        {
            var screen = _root.panel.visualTree.worldBound;
            // Panels may touch the bench, give or take how edges are rounded.
            var bench = Rect.MinMaxRect(Bench().xMin + 0.5f, Bench().yMin + 0.5f, Bench().xMax - 0.5f, Bench().yMax - 0.5f);
            var panels = new[] { "tray", "design", "build", "history", "modes", "launch" }.Select(name => _root.Q(name)).Where(Shown).ToList();
            foreach (var panel in panels)
            {
                Check(misses, () => Assert.IsTrue(Inside(screen, panel.worldBound), $"{where}: {panel.name} at {panel.worldBound} leaves {screen}"));
                foreach (var other in panels.Where(other => other != panel))
                {
                    Check(misses, () => Assert.IsFalse(panel.worldBound.Overlaps(other.worldBound), $"{where}: {panel.name} at {panel.worldBound} covers {other.name} at {other.worldBound}"));
                }
                Check(misses, () => Assert.IsFalse(panel.worldBound.Overlaps(bench), $"{where}: {panel.name} at {panel.worldBound} covers the bench {bench}"));
            }
            Check(misses, () => Assert.Greater(Bench().width * DpPerPoint, 180, $"{where}: bench {Bench()}"));
            Check(misses, () => Assert.Greater(Bench().height * DpPerPoint, 130, $"{where}: bench {Bench()}"));
        }

        // Every card shows its number and price in full, clear of each other and of the picture.
        private void CheckCards(string where, List<string> misses = null)
        {
            foreach (var card in _root.Q("modules").Children())
            {
                foreach (var label in card.Query<Label>().ToList())
                {
                    Check(misses, () => Assert.LessOrEqual(label.worldBound.xMax, card.worldBound.xMax + 0.5f, $"{where}: {card.name} '{label.text}'"));
                    Check(misses, () => Assert.LessOrEqual(label.worldBound.yMax, card.worldBound.yMax + 0.5f, $"{where}: {card.name} '{label.text}'"));
                    // The note about the hull wraps within its cell.
                    var wraps = label.resolvedStyle.whiteSpace == WhiteSpace.Normal;
                    var size = label.MeasureTextSize(label.text, label.contentRect.width,
                        wraps ? VisualElement.MeasureMode.AtMost : VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                    Check(misses, () => Assert.LessOrEqual(size.x, label.contentRect.width + 1, $"{where}: {card.name} '{label.text}'"));
                    Check(misses, () => CheckHeight(label, size.y, 1, label.resolvedStyle.fontSize, $"{where}: {card.name} '{label.text}'"));
                    if (!OneLine(label) || label.parent != card)
                    {
                        continue;
                    }
                    Check(misses, () =>
                    {
                        var (top, bottom) = Letters(label, size.y, label.resolvedStyle.fontSize);
                        var start = label.worldBound.yMin + label.contentRect.yMin;
                        foreach (var other in new[] { card.Q("thumb"), card.Q("effect"), card.Q("price") }.Where(other => other != null && other != label && Shown(other)))
                        {
                            Assert.IsTrue(start + top >= other.worldBound.yMax || start + bottom <= other.worldBound.yMin,
                                $"{where}: {card.name} '{label.text}' from {start + top} to {start + bottom} runs into {other.name} at {other.worldBound}");
                        }
                    });
                }
            }
        }

        // Before the misses that a test of the checks causes itself, as they stand in the log of a green run too.
        private const string OnPurpose = "ON PURPOSE, expected: ";

        // The check itself, on small cards and large ones: a price two points too large, or two points into what stands
        // above it, is found on every card, also a long one, and so is a second line in a box for one.
        [UnityTest]
        public IEnumerator Yard_APriceThatLeavesItsPlaceIsFound()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                UiSize.Choose(100);
                foreach (var (width, height, dpi) in new[] { (1334, 750, 326f), (1600, 900, 96f) })
                {
                    yield return UseScreen(width, height, dpi);
                    var where = $"{width}x{height}";
                    yield return CheckSecondLine(where);
                    AssertNone(CardMisses(where));
                    var cards = Cards().Select(card => (card.name, Price: card.Q<Label>("price"), Effect: card.Q("effect"), Hollow: card.Q("effect").ClassListContains("hollow"))).ToList();
                    Assert.AreEqual(2, cards.Select(card => card.Hollow).Distinct().Count(), "With a hollow and without");
                    foreach (var (name, price, effect, text) in cards.Select(card => (card.name, card.Price, card.Effect, card.Price.text))
                                 .Append((cards[0].name, cards[0].Price, cards[0].Effect, "$12345")))
                    {
                        var at = $"{where}: {name} '{text}'";
                        var before = price.text;
                        price.text = text;
                        yield return LayoutSettles();
                        AssertNone(CardMisses(where));
                        price.style.fontSize = price.resolvedStyle.fontSize + 2;
                        yield return LayoutSettles();
                        Assert.IsTrue(CardMisses(OnPurpose + where).Any(miss => miss.Contains($"{at}: its letters")), $"{at}: too large");
                        var misses = new List<string>();
                        CheckFit(_root.Q("tray"), OnPurpose + where, misses);
                        Assert.IsTrue(misses.Any(miss => miss.Contains($"'{text}': its letters")), $"{at}: too large for its panel");
                        price.style.fontSize = StyleKeyword.Null;
                        yield return LayoutSettles();
                        // There may be air between the two.
                        var air = Mathf.Max(0, price.worldBound.yMin - effect.worldBound.yMax);
                        price.style.translate = new Translate(0, -2 - air);
                        yield return LayoutSettles();
                        Assert.IsTrue(CardMisses(OnPurpose + where).Any(miss => miss.Contains($"{at} from") && miss.Contains("runs into effect")), $"{at}: too high");
                        price.style.translate = StyleKeyword.Null;
                        price.text = before;
                        yield return LayoutSettles();
                        AssertNone(CardMisses(where));
                    }
                }
            }
            finally
            {
                LeavePhone(saved);
            }
        }

        // A caption on two lines, wrapped or broken, in a box one line high, where its first line alone would fit.
        private IEnumerator CheckSecondLine(string where)
        {
            var box = new VisualElement { style = { position = Position.Absolute, left = 0, top = 0, width = 70 } };
            var caption = new Label { style = { fontSize = 12, paddingTop = 0, paddingBottom = 0, marginTop = 0, marginBottom = 0 } };
            box.Add(caption);
            _root.Q("yard").Add(box);
            foreach (var (text, space) in new[] { ("Flights, full hold", WhiteSpace.Normal), ("Flights,\nfull", WhiteSpace.NoWrap) })
            {
                caption.text = text;
                caption.style.whiteSpace = space;
                foreach (var (height, fits) in new[] { (17, false), (34, true) })
                {
                    caption.style.height = height;
                    yield return LayoutSettles();
                    var misses = new List<string>();
                    CheckFit(box, fits ? where : OnPurpose + where, misses);
                    Assert.AreEqual(fits, misses.Count == 0, $"{where}: two lines, {space}, in {height}: {string.Join("; ", misses)}");
                    Assert.IsTrue(fits || misses.Any(miss => miss.Contains("high in a box of")), $"{where}: {string.Join("; ", misses)}");
                }
            }
            box.RemoveFromHierarchy();
        }

        private List<string> CardMisses(string where)
        {
            var misses = new List<string>();
            CheckCards(where, misses);
            return misses;
        }

        // The rings of the selected part lie on the bench, are big enough to tell apart and turn the part.
        private IEnumerator CheckRings(string where, List<string> misses)
        {
            Select(1);
            yield return null;
            yield return null;
            var bench = Bench();
            var center = Drawn(Handle(1).position);
            for (var axis = 0; axis < 3; axis++)
            {
                var ring = Rings(axis, 72);
                Check(misses, () => Assert.IsTrue(ring.All(bench.Contains), $"{where}: ring {axis} leaves the bench"));
                Check(misses, () => Assert.GreaterOrEqual(ring.Max(point => Vector2.Distance(point, center)) * DpPerPoint, 55, $"{where}: ring {axis}"));
            }
            yield return DragRing(1, 0, 40);
            Check(misses, () => Assert.Less(Quaternion.Angle(Quaternion.AngleAxis(40, Vector3.up), Part(1).Rotation), 4, $"{where}: the turn"));
            Press("undo");
        }

        private static bool Inside(Rect outer, Rect inner)
        {
            return inner.xMin >= outer.xMin - 0.5f && inner.yMin >= outer.yMin - 0.5f && inner.xMax <= outer.xMax + 0.5f &&
                inner.yMax <= outer.yMax + 0.5f;
        }

        private void Look(Vector2 view)
        {
            var type = typeof(Presentation.Yard.Shipyard);
            type.GetField("_pitch", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_yard, view.x);
            type.GetField("_yaw", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_yard, view.y);
        }

        private void Select(int part)
        {
            typeof(Presentation.Yard.Shipyard).GetField("_selected", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_yard, part);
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
