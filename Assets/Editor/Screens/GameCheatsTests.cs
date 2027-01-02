#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Shared.Cheats;
using Shared.Haptics;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.Tests.UI.Skin;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Garbage.Spawning;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Collections;
using Unity.Entities;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using FingerPhase = UnityEngine.InputSystem.TouchPhase;
using TouchPhase = UnityEngine.TouchPhase;

namespace SpaceJunkyard.Tests.Screens
{
    public class GameCheatsTests
    {
        internal static VisualElement Sheet => Object.FindObjectsByType<UIDocument>(FindObjectsInactive.Include)
            .Single(CheatMenu.Owns).rootVisualElement;

        [UnityTearDown]
        public IEnumerator Leave()
        {
            if (Application.isPlaying)
            {
                yield return new ExitPlayMode();
            }
        }

        [UnityTest]
        public IEnumerator OneMenuStaysOpenFromTheLauncherThroughTheYardIntoTheFlight()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync(SceneNames.Launcher);
            yield return null;
            var play = Root("Launcher").Q<Button>("play");
            yield return new WaitUntil(() => play.enabledInHierarchy, System.TimeSpan.FromSeconds(25), () => Assert.Fail("No launcher"));
            var menu = GameCheats.Menu;
            Assert.IsNotNull(menu, "The launcher mounts it");
            yield return ThreeFingers(true);
            CollectionAssert.AreEqual(new[] { "Everywhere" }, Headings(), "The launcher has no cheats of its own");
            Assert.IsFalse(play.enabledInHierarchy, "Nothing under the menu answers");
            menu.RestoreStars(new[] { "game.money", "yard.parts" });

            yield return SceneManager.LoadSceneAsync(SceneNames.Shipyard);
            yield return SpaceJunkyardTests.AwaitChange(() => Headings().FirstOrDefault() == "Yard");
            Assert.AreSame(menu, GameCheats.Menu);
            Assert.IsTrue(menu.IsOpen);
            var yard = Root("Shipyard");
            Assert.IsFalse(yard.Q("launch").enabledInHierarchy, "A screen that opens under the menu starts held");
            Assert.AreEqual("game.money", Sheet.Q(className: "cheats-row").userData);
            menu.Close();
            yield return SpaceJunkyardTests.AwaitChange(() => yard.Q("launch").enabledInHierarchy);
            yield return null;
            Assert.AreEqual("yard.parts", Sheet.Q(className: "cheats-chip").userData);

            menu.Open();
            yield return SceneManager.LoadSceneAsync(SceneNames.SampleScene);
            yield return SpaceJunkyardTests.AwaitChange(() => Headings().FirstOrDefault() == "Flight");
            Assert.IsTrue(menu.IsOpen);
            var flight = Root("Commands");
            Assert.IsFalse(flight.Q("speed-20").enabledInHierarchy);
            yield return ThreeFingers(false);
            yield return SpaceJunkyardTests.AwaitChange(() => flight.Q("speed-20").enabledInHierarchy);
            CollectionAssert.AreEqual(new[] { "game.money", "yard.parts" }, menu.ExportStars());

            yield return SceneManager.LoadSceneAsync(SceneNames.Launcher);
            yield return null;
            Assert.IsTrue(Root("Launcher").Q("home").enabledInHierarchy);
            Assert.AreSame(menu, GameCheats.Menu);
        }

        [UnityTest]
        public IEnumerator FlightCheatsReachTheShipAndGeneralOnesAreNeverSaved()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync(SceneNames.SampleScene);
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            var manager = world.EntityManager;
            var bridge = world.GetExistingSystemManaged<SalvageHudSystem>();
            yield return SpaceJunkyardTests.AwaitChange(() => bridge.Can(OrderAction.Collect));
            var ship = bridge.Selected;
            GameCheats.Menu.Open();
            yield return SpaceJunkyardTests.AwaitChange(() => Headings().FirstOrDefault() == "Flight");
            Slide("flight.fuel", 40);
            Slide("flight.energy", 0);
            yield return SpaceJunkyardTests.AwaitChange(() => bridge.FuelPercent == 40 && bridge.EnergyPercent <= 1);
            Assert.AreEqual(0.4, manager.GetComponentData<ShipFuel>(ship).Remaining / manager.GetComponentData<ShipFuel>(ship).Capacity, 0.01);
            Slide("flight.energy", 100);

            using var query = manager.CreateEntityQuery(typeof(GarbagePatch), typeof(GarbageSpawnControl));
            // Temp memory does not outlast a yield.
            using var pockets = query.ToEntityArray(Allocator.Persistent);
            var active = pockets.ToArray().Where(pocket => manager.GetComponentData<GarbagePatch>(pocket).IsActive).ToArray();
            Assert.IsNotEmpty(active);
            bool Full(Entity pocket) => manager.GetBuffer<GarbageInstanceEntry>(pocket, true).Length ==
                manager.GetComponentData<GarbagePatch>(pocket).SpawnConfiguration.SpawnLimit;
            Press("flight.pocket", "Nearest");
            yield return SpaceJunkyardTests.AwaitChange(() => active.Any(Full));
            Assert.AreEqual(1, active.Count(Full), "Only the nearest");
            Press("flight.pocket", "All");
            yield return SpaceJunkyardTests.AwaitChange(() => active.All(Full));

            // As in the middle of a trip, with its second burn still to come.
            var energy = manager.GetComponentData<ShipEnergy>(ship);
            Assert.Greater(energy.Ignition, 0);
            energy.Kept = energy.Ignition;
            manager.SetComponentData(ship, energy);
            FlightCheats.SetEnergy(manager, ship, 0);
            Assert.AreEqual(energy.Ignition, manager.GetComponentData<ShipEnergy>(ship).Remaining, "Never less than that burn takes");
            FlightCheats.SetEnergy(manager, ship, 1);
            Press("flight.buyer", "Go to the buyer's berth");
            Assert.AreEqual(0, manager.GetComponentData<ShipEnergy>(ship).Kept, "The next trip pays for both burns");
            yield return TestClock.Trip(15, () => bridge.Berthed);
            Assert.IsTrue(StationBerth.Waiting(manager, ship));
            Press("flight.cargo", "Full");
            Assert.IsTrue(bridge.Request(OrderAction.Sell));
            yield return TestClock.Trip(15, () => bridge.Sale.Number > 0);
            var earned = GameCheats.Cash;
            Assert.Greater(earned, 0, "A full hold sells where it is");

            Press("game.money", null);
            yield return SpaceJunkyardTests.AwaitChange(() => bridge.Cash == earned + GameCheats.Plenty);
            Press("game.money", null);
            yield return SpaceJunkyardTests.AwaitChange(() => bridge.Cash == earned);

            GameCheats.Menu.Open(MenuTab.Diagnostics);
            yield return null;
            GameCheats.Menu.Open(MenuTab.Cheats);
            Press("game.pace", "4x");
            Assert.AreEqual(4, Time.timeScale);
            Press("game.pace", "1x");
            var store = Preferences.Store;
            Press("game.language", null);
            yield return null;
            Press("game.language", "es-419");
            Assert.AreEqual("es-419", LocalizerHost.Current.Language.Code);
            Assert.AreEqual("Recolectar", SpaceJunkyardTests.Word(Root("Commands"), "collect"));
            Assert.IsFalse(store.Has("SpaceJunkyard.Language"), "The player chose no language");
            Assert.IsNull(GameLanguage.Selection.Choice);
        }

        [UnityTest]
        public IEnumerator OpeningTheMenuPutsAVolumeBackThatAFingerMoved()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync(SceneNames.Launcher);
            yield return null;
            var root = Root("Launcher");
            yield return new WaitUntil(() => root.Q("play").enabledInHierarchy, System.TimeSpan.FromSeconds(25), () => Assert.Fail("No launcher"));
            SpaceJunkyardTests.Submit(root.Q<Button>("settings"));
            yield return null;
            yield return null;
            var less = root.Q<Button>("effects-less");
            var before = GameSound.Player.GetVolume(GameSound.Effects);
            Assert.AreEqual(1, before, 0.01f);
            Land(root, 0, less.worldBound.center);
            SpaceJunkyardTests.Submit(less);
            Assert.AreEqual(0.8f, GameSound.Player.GetVolume(GameSound.Effects), 0.01f);
            Land(root, 1, root.worldBound.center);
            yield return ThreeFingers(true);
            Assert.AreEqual(before, GameSound.Player.GetVolume(GameSound.Effects), 0.01f);
            Assert.AreEqual(before, ShipyardTests.Bar(root, "effects"), 0.01f, "Seen too");
        }

        private static void Land(VisualElement root, int finger, Vector2 position)
        {
            var touch = new Touch { fingerId = finger, position = position, rawPosition = position, phase = TouchPhase.Began };
            using var down = PointerDownEvent.GetPooled(touch, EventModifiers.None);
            root.panel.visualTree.SendEvent(down);
        }

        // Fingers of a new screen, all down in one update, then lifted.
        internal static IEnumerator ThreeFingers(bool open)
        {
            var settings = InputSystem.settings;
            var background = settings.backgroundBehavior;
            var routing = settings.editorInputBehaviorInPlayMode;
            var device = InputSystem.AddDevice<Touchscreen>();
            try
            {
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                foreach (var phase in new[] { FingerPhase.Began, FingerPhase.Ended })
                {
                    for (var i = 1; i <= 3; i++)
                    {
                        InputSystem.QueueStateEvent(device, new TouchState
                        {
                            touchId = i, position = new Vector2(30 * i, 80), phase = phase
                        });
                    }
                    yield return null;
                    yield return null;
                }
                Assert.AreEqual(open, GameCheats.Menu.IsOpen);
            }
            finally
            {
                InputSystem.RemoveDevice(device);
                settings.backgroundBehavior = background;
                settings.editorInputBehaviorInPlayMode = routing;
            }
        }

        // One of a row's buttons by what it says, or its only control.
        internal static void Press(string id, string caption)
        {
            var row = Row(id);
            if (caption == null && row.Q<Toggle>() is { } toggle)
            {
                toggle.value = !toggle.value;
                return;
            }
            var buttons = row.Q("controls").Query<Button>().ToList();
            SpaceJunkyardTests.Submit(caption == null ? buttons[0] : buttons.Single(button => Words(button) == caption));
        }

        private static string Words(Button button)
        {
            return button.Q<Label>("face")?.text ?? button.text;
        }

        private static void Slide(string id, float value)
        {
            Row(id).Q<Slider>("value").value = value;
        }

        private static VisualElement Row(string id)
        {
            return Sheet.Query(className: "cheats-row").Where(row => (string)row.userData == id).First();
        }

        internal static string[] Headings()
        {
            return Sheet?.Query<Label>(className: "cheats-context").ToList().Select(label => label.text).ToArray() ?? new string[0];
        }

        private static VisualElement Root(string name)
        {
            return GameObject.Find(name).GetComponent<UIDocument>().rootVisualElement;
        }
    }

    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator ThreeFingersOpenTheCheatsAndUndoWhatTheFirstTwoBegan()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            OpenDesign(ShipBlueprintTests.Mochi());
            yield return Settle();
            Look(FromHigher);
            yield return null;
            var empty = _root.panel.visualTree.layout.size * new Vector2(0.5f, 0.8f);
            foreach (var overPart in new[] { true, false })
            {
                var ship = JsonUtility.ToJson(_yard.Draft.Blueprint);
                var (place, turn, size) = (_camera.transform.position, _camera.transform.rotation, _camera.orthographicSize);
                // The view turns the ship, not the camera.
                var (stand, pose) = (ShipRoot.position, ShipRoot.rotation);
                var first = overPart ? At(Part(1).Position) : empty + Vector2.left * 60;
                Touch(0, first, TouchPhase.Began);
                Touch(0, first + Vector2.right * 30, TouchPhase.Moved);
                Assert.AreEqual(overPart, ship != JsonUtility.ToJson(_yard.Draft.Blueprint), "The first finger moves the part");
                Assert.AreEqual(!overPart, Quaternion.Angle(pose, ShipRoot.rotation) > 1, "Beside it, it turns the ship");
                Touch(1, empty, TouchPhase.Began);
                Touch(1, empty + Vector2.right * 40, TouchPhase.Moved);
                yield return GameCheatsTests.ThreeFingers(true);
                Touch(1, empty + Vector2.right * 90, TouchPhase.Moved);
                Touch(1, empty + Vector2.right * 90, TouchPhase.Ended);
                Touch(0, first, TouchPhase.Ended);
                yield return null;
                Assert.AreEqual(ship, JsonUtility.ToJson(_yard.Draft.Blueprint));
                Assert.Less(Vector3.Distance(place, _camera.transform.position), 1e-3f);
                Assert.Less(Quaternion.Angle(turn, _camera.transform.rotation), 0.01f);
                Assert.AreEqual(size, _camera.orthographicSize, 1e-3f);
                Assert.Less(Vector3.Distance(stand, ShipRoot.position), 1e-3f);
                Assert.Less(Quaternion.Angle(pose, ShipRoot.rotation), 0.05f, "The ship is turned back");
                yield return GameCheatsTests.ThreeFingers(false);
                yield return SpaceJunkyardTests.AwaitChange(() => _root.enabledInHierarchy);
            }
            // The fingers work again, and a pinch that lasted is the player's own.
            Look(new Vector2(YardDock.Pitch, YardDock.Yaw));
            yield return null;
            var usual = ShipRoot.rotation;
            Touch(0, empty, TouchPhase.Began);
            Touch(0, empty + Vector2.right * 60, TouchPhase.Moved);
            Touch(1, empty + Vector2.up * 60, TouchPhase.Began);
            var turned = ShipRoot.rotation;
            Assert.Greater(Quaternion.Angle(usual, turned), 1);
            yield return new WaitForSecondsRealtime(0.6f);
            yield return GameCheatsTests.ThreeFingers(true);
            Assert.Less(Quaternion.Angle(turned, ShipRoot.rotation), 0.05f);
            yield return GameCheatsTests.ThreeFingers(false);
            yield return SpaceJunkyardTests.AwaitChange(() => _root.enabledInHierarchy);
            Touch(1, empty, TouchPhase.Ended);
            Touch(0, empty, TouchPhase.Ended);
            // Fingers soon after these would count as one gesture with them.
            yield return new WaitForSecondsRealtime(0.6f);

            // A ship on its way back to the usual view gets there, though the first two fingers had stopped it.
            Hidden<VisualElement>("_space").Focus();
            Key(KeyCode.Home);
            Touch(0, empty, TouchPhase.Began);
            Touch(1, empty + Vector2.up * 60, TouchPhase.Began);
            yield return GameCheatsTests.ThreeFingers(true);
            yield return Within(5, () => Quaternion.Angle(usual, ShipRoot.rotation) < 0.05f);
        }

        [UnityTest]
        public IEnumerator CheatedShipsFillTheYardButAskBeforeTheyReplaceTheSavedOne()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            Tap("tank.standard");
            SaveShip();
            yield return DesignStored();
            var saved = File.ReadAllText(_yard.DraftPath);
            var start = _root.Q<Label>("left").text;
            GameCheats.Menu.Open();
            yield return SpaceJunkyardTests.AwaitChange(() => GameCheatsTests.Headings().FirstOrDefault() == "Yard");
            GameCheatsTests.Press("yard.load", "Mochi");
            // The last leaves room for one more part.
            foreach (var size in new[] { 64, 128, 16 })
            {
                GameCheatsTests.Press("yard.fill", size.ToString());
                Assert.AreEqual(size, Count());
                Assert.AreEqual(ShipClay.Hull, _yard.Draft.Blueprint.Parts.Single(part => part.Id == ShipClay.Hull).Id);
                yield return null;
            }
            var owed = Money();
            Assert.Less(owed, 0);
            GameCheatsTests.Press("game.money", null);
            yield return null;
            Assert.AreEqual(GameCheats.Plenty + owed, Money());
            GameCheats.Menu.Close();
            yield return SpaceJunkyardTests.AwaitChange(() => _root.enabledInHierarchy);
            Assert.AreEqual(saved, File.ReadAllText(_yard.DraftPath));
            Press("save");
            yield return Settle();
            yield return null;
            Assert.AreEqual(saved, File.ReadAllText(_yard.DraftPath), "The first press only asks");
            Assert.AreEqual("Replace the saved design?", _root.Q<Label>("ask-question").text);
            Press("ask-cancel");
            Assert.AreEqual(saved, File.ReadAllText(_yard.DraftPath), "Cancel leaves the saved design alone");
            SaveShip();
            yield return Seconds(Question.SettleSeconds);
            Press("ask-yes");
            yield return DesignStored();
            var agreed = File.ReadAllText(_yard.DraftPath);
            Assert.AreNotEqual(saved, agreed);

            // Each ship knows for itself where it came from.
            yield return StartOver();
            SaveShip();
            yield return DesignStored();
            var own = File.ReadAllText(_yard.DraftPath);
            Assert.AreEqual(1, JsonUtility.FromJson<ShipBlueprint>(own).Parts.Count, "A fresh start is no cheat");
            Press("undo");
            Assert.AreEqual(16, Count());
            SaveShip();
            Assert.AreEqual(own, File.ReadAllText(_yard.DraftPath), "Undo brought the cheated ship back");
            Press("ask-cancel");
            yield return Within(2, () => !Shown(_root.Q("ask")));
            yield return LayoutSettles();
            Tap("tank.standard");
            Assert.AreEqual(17, Count(), "A part can be added after Cancel");
            SaveShip();
            Assert.AreEqual(own, File.ReadAllText(_yard.DraftPath), "An edit takes the question away, so it is asked again");
            Press("ask-cancel");
            yield return Within(2, () => !Shown(_root.Q("ask")));

            // Neither a save nor a file that fails makes the ship the player's own.
            LogAssert.ignoreFailingMessages = true;
            Press("open");
            // The list only offers what it could read.
            File.WriteAllText(_yard.DraftPath, "broken");
            Press("design-saved");
            yield return AnswerWith("ask-yes");
            Assert.AreEqual(17, Count(), "The ship on the bench stays");
            Press("designs-close");
            SaveShip();
            Assert.AreEqual("broken", File.ReadAllText(_yard.DraftPath));
            var folder = _yard.DraftPath;
            _yard.DraftPath = Path.Combine(folder, "draft.json");
            yield return Seconds(Question.SettleSeconds);
            Press("ask-yes");
            _yard.DraftPath = folder;
            SaveShip();
            Assert.AreEqual("broken", File.ReadAllText(_yard.DraftPath), "The save before failed, so nothing was agreed");
            Press("ask-cancel");
            yield return Within(2, () => !Shown(_root.Q("ask")));
            LogAssert.ignoreFailingMessages = false;

            GameCheats.Menu.Open();
            yield return SpaceJunkyardTests.AwaitChange(() => GameCheatsTests.Headings().FirstOrDefault() == "Yard");
            GameCheatsTests.Press("game.money", null);
            GameCheats.Menu.Close();
            yield return SpaceJunkyardTests.AwaitChange(() => _root.enabledInHierarchy);
            yield return StartOver();
            Tap("tank.standard");
            Assert.AreEqual(start, _root.Q<Label>("left").text, "The money is the player's again");
        }

        [UnityTest]
        public IEnumerator OpeningTheMenuKeepsWhatWasTypedAndUndone()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            Tap("tank.standard");
            Tap("tank.standard");
            yield return Settle();
            var empty = _root.panel.visualTree.layout.size * new Vector2(0.5f, 0.8f);
            Touch(0, empty, TouchPhase.Began);
            NameShip("Comet");
            Touch(1, empty + Vector2.right * 60, TouchPhase.Began);
            yield return GameCheatsTests.ThreeFingers(true);
            Assert.AreEqual("Comet", _yard.Draft.Blueprint.Name);
            Touch(0, empty, TouchPhase.Ended);
            Touch(1, empty, TouchPhase.Ended);
            yield return GameCheatsTests.ThreeFingers(false);
            yield return SpaceJunkyardTests.AwaitChange(() => _root.enabledInHierarchy);

            Press("undo");
            Assert.AreEqual(3, Count());
            Touch(0, empty, TouchPhase.Began);
            Press("undo");
            Touch(1, empty + Vector2.right * 60, TouchPhase.Began);
            yield return GameCheatsTests.ThreeFingers(true);
            Assert.AreEqual(2, Count(), "One step back, not two");
        }

        // Wherever the money becomes unlimited, what is bought and sold meanwhile is the player's in the end.
        [UnityTest]
        public IEnumerator UnlimitedMoneyIsOnlyLent([Values("Start", "Yard", "Flight")] string from)
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync(SceneNames.Launcher);
            yield return SwitchMoney(from == "Start", null);
            yield return OpenYard();
            var funds = Money();
            yield return SwitchMoney(from == "Yard", "Yard");
            Assert.AreEqual(1000 + (from == "Flight" ? 0 : GameCheats.Plenty), from == "Yard" ? Money() : funds);
            LoadMochi();
            var price = _yard.Draft.Specs.Price;
            yield return Settle();
            Press("launch");
            yield return EnterFlight();
            var first = Ship(World);
            // Without a sale there is no fleet to buy for.
            SetSale(first);
            yield return Within(5, () => Shown(_flight.Q("again")) &&
                _flight.Q("again").ClassListContains(ButtonRole.Refused) == (from == "Flight"));
            CheckMoney(from != "Flight");
            yield return SwitchMoney(from == "Flight", "Flight");
            yield return Within(5, () => Cash(World) == 1000 - price + GameCheats.Plenty);

            yield return Within(5, () => _flight.Q("again").enabledSelf);
            CheckMoney(true);
            var offer = int.Parse(_flight.Q<Label>("again-price").text[1..]);
            yield return BuyAnother();
            yield return Within(10, () => Ship(World) != first);
            var second = Ship(World);
            yield return CheckBerths(first, second);

            // Both cheats and sales are for the ship in view.
            var other = World.GetComponentData<ShipCargo>(first).Count;
            FlightCheats.SetCargo(World, second, true);
            // In its berth it still sells only when told to.
            var bridge = World.World.GetExistingSystemManaged<SalvageHudSystem>();
            yield return Within(5, () => bridge.Request(OrderAction.Sell));
            yield return TestClock.Trip(20, () => Sales(second) > 0);
            Assert.AreEqual(other, World.GetComponentData<ShipCargo>(first).Count);
            var paid = World.GetComponentData<Collector>(second).LastSale.Paid;
            Assert.Greater(paid, 0);
            yield return SwitchMoney(true, "Flight");
            yield return Within(5, () => Cash(World) == 1000 - price - offer + paid);
            Assert.IsFalse(GameCheats.Rich);

            // The fleet tells of a cheat like of anything else.
            Work(first);
            FlightCheats.SetEnergy(World, first, 0);
            yield return Within(5, () => ShipTiles().Count == 2 && Says(Sign(0), "warning", "energy") && Says(_flight.Q("fleet-state"), "warning", "energy"));
        }

        // A pinned reading shows whole between the ship, the map and the fleet, on every screen.
        [UnityTest]
        public IEnumerator APinnedReadingHasRoomBesideTheFleet()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            HoldBattery(Ship(World));
            SetSale(Ship(World));
            _root = _flight;
            var settings = GameObject.Find("Commands").GetComponent<UIDocument>().panelSettings;
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            yield return SwitchMoney(true, "Flight");
            var menu = GameCheats.Menu;
            menu.RestoreStars(new[] { "flight.phase" });
            PressesTakeNoTime();
            var again = _root.Q("again");
            var controls = new[] { _root.Q("fleet-panel"), _root.Q("selection-panel"), _root.Q("orbit-panel"), _root.Q("simulation-panel"),
                resources.Q("resources-panel") };
            RenderTexture points = null;
            try
            {
                foreach (var screen in FlightScreens().Append(("Desktop", 1600, 900, 96f, 0f, 100)))
                {
                    var where = $"{screen.Item1} at {screen.Item6}%";
                    yield return UseFlightScreen(screen, resources);
                    yield return Fold(resources, "ship-toggle", PanelSize.Open);
                    yield return Fold(resources, "money-toggle", PanelSize.Open);
                    yield return Fold(resources, "orbit-toggle", PanelSize.Icon);
                    // The menu has a panel of its own, which measures in pixels here. On the phone it goes by the density.
                    var density = Mathf.Max(1, screen.Item4 / 160);
                    menu.Panel.targetTexture = null;
                    Object.DestroyImmediate(points);
                    points = new RenderTexture((int)(screen.Item2 / density), (int)(screen.Item3 / density), 24);
                    menu.Panel.targetTexture = points;
                    menu.UiPercent = UiSize.Percent;
                    foreach (var row in new[] { PanelSize.Icon, PanelSize.Open })
                    {
                        yield return Fold(resources, "fleet-toggle", row);
                        // It looks for room four times a second, and then lays itself out.
                        yield return Linger(0.25f);
                        yield return LayoutSettles();
                        Assert.AreEqual(row == PanelSize.Open, Shown(again), $"{where}: the offer");
                        var room = GameCheatsTests.Sheet.Q(className: "cheats-chips");
                        var area = room.worldBound;
                        var chip = GameCheatsTests.Sheet.Q(className: "cheats-chip");
                        Assert.Greater(area.width, 100, $"{where}: room for readings");
                        // One reading fills little of its room, and more must not reach the fleet. Each panel rounds on its own.
                        Assert.LessOrEqual(Share(room).yMax, Share(controls[0]).yMin + 0.005f, $"{where}, fleet {row}: room for more");
                        Assert.Greater(chip.worldBound.width, 0, where);
                        Assert.IsTrue(Inside(area, chip.worldBound), $"{where}: {chip.worldBound} is cut off by {area}");
                        foreach (var control in controls)
                        {
                            Assert.IsFalse(Share(chip).Overlaps(Share(control)),
                                $"{where}, fleet {row}: {Share(chip)} on {control.name} {Share(control)}");
                        }
                    }
                }
            }
            finally
            {
                menu.Panel.targetTexture = null;
                Object.DestroyImmediate(points);
                settings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(null);
            }
        }

        [UnityTest]
        public IEnumerator ARefitFollowsTheLoanButNoOtherMoney()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync(SceneNames.Shipyard);
            yield return MoorMochi();
            var own = Cash(World);
            yield return SwitchMoney(true, "Flight");
            yield return Within(5, () => Cash(World) == own + GameCheats.Plenty);
            // The loan is there already, so nothing is left to wait for.
            yield return OpenBay();
            yield return Settle();
            Assert.AreEqual(own + GameCheats.Plenty, Money());
            SetCash(own + 7 + GameCheats.Plenty);
            yield return Settle();
            yield return null;
            yield return null;
            Assert.AreEqual(own + GameCheats.Plenty, Money(), "The budget it opened with");
            yield return SwitchMoney(true, "Yard");
            yield return Within(5, () => Money() == own + 7);
            yield return SwitchMoney(true, "Yard");
            yield return Within(5, () => Money() == own + 7 + GameCheats.Plenty);
        }

        // Neither ship is put where the other one is.
        private static IEnumerator CheckBerths(Entity first, Entity second)
        {
            var reach = StationBerth.Reach(World, first);
            var buyers = Anchors(World).Count(anchor => StationBerth.TryBuyer(World, anchor, reach, out _, out _));
            Assert.Greater(buyers, 0);
            Assert.IsTrue(FlightCheats.GoToBuyer(World, second), "It may stay where it is");
            var before = World.GetComponentData<Orbiter>(first);
            Assert.AreEqual(buyers > 1, FlightCheats.GoToBuyer(World, first));
            var after = World.GetComponentData<Orbiter>(first);
            Assert.AreEqual(buyers > 1, before.Radius != after.Radius || before.CurrentAngle != after.CurrentAngle);
            if (buyers > 1)
            {
                Assert.AreNotEqual(World.GetComponentData<Collector>(first).LastSale.Buyer,
                    World.GetComponentData<Collector>(second).LastSale.Buyer);
            }
            Assert.Greater(after.Distance(World.GetComponentData<Orbiter>(second)), 2 * StationBerth.SnugReach);
            yield return null;
        }

        private static IEnumerator SwitchMoney(bool pressed, string screen)
        {
            if (!pressed)
            {
                yield break;
            }
            GameCheats.Menu.Open();
            yield return SpaceJunkyardTests.AwaitChange(() => GameCheatsTests.Headings().Length > 0 &&
                (screen == null || GameCheatsTests.Headings()[0] == screen));
            GameCheatsTests.Press("game.money", null);
            GameCheats.Menu.Close();
            yield return SpaceJunkyardTests.AwaitChange(() => !GameCheats.Held);
            yield return null;
        }

        private long Money()
        {
            return long.Parse(_root.Q<Label>("left").text.Replace("$", ""));
        }

        // Where it is on the screen, whatever the scale of its panel.
        private static Rect Share(VisualElement item)
        {
            var size = item.panel.visualTree.layout.size;
            return new Rect(item.worldBound.position / size, item.worldBound.size / size);
        }
    }

    public partial class FlightViewTests
    {
        [UnityTest]
        public IEnumerator ThreeFingersOpenTheCheatsWithoutAZoomOrAPress()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Settled();
            var menu = GameCheats.Menu;
            var before = Distance;
            var money = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement.Q("money-toggle");
            foreach (var first in new[] { Free(), Middle(_hud.Q("collect")), Middle(money) })
            {
                var speed = Clock().RequestedSpeed;
                Touch(1, first, FingerPhase.Began);
                Touch(2, Free() + Vector2.right * 100, FingerPhase.Began);
                yield return null;
                Touch(2, Free() + Vector2.right * 260, FingerPhase.Moved);
                yield return null;
                Touch(3, Free() + Vector2.up * 60, FingerPhase.Began);
                yield return null;
                Assert.IsTrue(menu.IsOpen);
                Assert.IsFalse(_hud.Q("space").enabledInHierarchy);
                Assert.IsFalse(money.enabledInHierarchy, "The money has a document of its own");
                Touch(2, Free() + Vector2.right * 400, FingerPhase.Moved);
                yield return null;
                for (var finger = 1; finger <= 3; finger++)
                {
                    Touch(finger, finger == 1 ? first : Free(), FingerPhase.Ended);
                }
                yield return Settled();
                Assert.AreEqual(before, Distance, 0.01f, "The zoom of the first two is taken back");
                Assert.IsTrue(money.parent.ClassListContains("open"), "The money stays unfolded");
                Assert.IsFalse(Manager.GetComponentData<CollectRequest>(_tracker.TrackedEntity).Pending);
                Assert.AreEqual(speed, Clock().RequestedSpeed);
                Assert.IsFalse(menu.AnyCheatUsed);
                menu.Close();
                yield return SpaceJunkyardTests.AwaitChange(() => _hud.Q("space").enabledInHierarchy);
            }
            yield return Pinch(Free(), 0.08f, 0.2f, 6);
            yield return Settled();
            Assert.Less(Distance, before, "Two fingers zoom as before");
        }

        // Fingers rest on the panels as the menu opens and lift under it, which the flight never hears of. The next finger gets
        // the number of the first, so it takes two for one that is left over to make a pinch with it.
        [UnityTest]
        public IEnumerator FingersFromBeforeTheCheatsAreForgotten([Values(1, 2)] int resting)
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Settled();
            var menu = GameCheats.Menu;
            var rests = _hud.Query(className: "command-pair").ToList().Select(Middle).ToArray();
            for (var finger = 0; finger < resting; finger++)
            {
                Touch(5 + finger, rests[finger], FingerPhase.Began);
                yield return null;
            }
            menu.Open();
            yield return null;
            for (var finger = 0; finger < resting; finger++)
            {
                Touch(5 + finger, rests[finger], FingerPhase.Ended);
                yield return null;
            }
            menu.Close();
            yield return SpaceJunkyardTests.AwaitChange(() => _hud.Q("space").enabledInHierarchy);
            yield return Settled();

            var held = Distance;
            Touch(8, Free(), FingerPhase.Began);
            yield return null;
            for (var step = 1; step <= 8; step++)
            {
                Touch(8, Free() + new Vector2(0, -20 * step), FingerPhase.Moved);
                yield return null;
            }
            Touch(8, Free() + new Vector2(0, -160), FingerPhase.Ended);
            yield return Settled();
            Assert.AreEqual(held, Distance, 0.001f, "One finger zoomed");

            yield return SpaceJunkyardTests.AwaitChange(() => _hud.Q("collect").enabledInHierarchy);
            yield return TapOrder(9);
            var ship = _tracker.TrackedEntity;
            yield return SpaceJunkyardTests.AwaitChange(() => Manager.GetComponentData<Collector>(ship).Target != Entity.Null);
        }

        // The game's buttons give way like clay. One that is held comes back when the menu covers it, and the menu's own
        // buttons are not of that clay.
        [UnityTest]
        public IEnumerator AHeldButtonLetsGoWhenTheCheatsOpen()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Settled();
            var motor = new ClayTouchTests.Motor();
            GameHaptics.Use(new Haptics(motor, () => Time.realtimeSinceStartupAsDouble));
            var menu = GameCheats.Menu;
            var money = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement.Q("money-toggle");
            var collect = _hud.Q("collect");
            yield return SpaceJunkyardTests.AwaitChange(() => collect.enabledInHierarchy);
            foreach (var button in new[] { collect, money })
            {
                motor.Pulses.Clear();
                var at = Middle(button);
                Touch(1, at, FingerPhase.Began);
                // Some have a face of their own that gives way.
                var face = button.Q(className: Shared.Press.Presses.FaceClass) ?? button;
                yield return SpaceJunkyardTests.AwaitChange(() => face.style.scale.keyword != StyleKeyword.Null);
                Assert.AreEqual(1, motor.Pulses.Count, $"{button.name} is felt");
                motor.Pulses.Clear();
                menu.Open(MenuTab.Cheats);
                // The finger still rests on it.
                yield return SpaceJunkyardTests.AwaitChange(() => face.style.scale.keyword == StyleKeyword.Null);
                Touch(1, at, FingerPhase.Ended);
                yield return null;
                yield return null;
                Assert.IsFalse(Manager.GetComponentData<CollectRequest>(_tracker.TrackedEntity).Pending, "Collect let go unpressed");
                Assert.IsTrue(money.parent.ClassListContains("open"), "The money stays unfolded");

                var tab = GameCheatsTests.Sheet.Query<Button>(className: "cheats-tab").ToList()[(int)MenuTab.Log];
                var share = tab.worldBound.center / tab.panel.visualTree.layout.size;
                var onTab = new Vector2(share.x * Screen.width, (1 - share.y) * Screen.height);
                Touch(1, onTab, FingerPhase.Began);
                yield return new WaitForSecondsRealtime(0.1f);
                Assert.AreEqual(StyleKeyword.Null, tab.style.scale.keyword, "Not of clay");
                Touch(1, onTab, FingerPhase.Ended);
                yield return SpaceJunkyardTests.AwaitChange(() => tab.ClassListContains("is-selected"));
                Assert.IsEmpty(motor.Pulses, "Nothing is felt once the menu is open");
                menu.Close();
                yield return SpaceJunkyardTests.AwaitChange(() => button.enabledInHierarchy);
            }
        }
    }
}
#endif
