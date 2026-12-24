#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Shared.Cheats;
using Shared.Localization;
using SpaceJunkyard.Presentation;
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

namespace SpaceJunkyard.Tests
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
            yield return SceneManager.LoadSceneAsync(0);
            yield return null;
            var play = Root("Launcher").Q<Button>("play");
            yield return new WaitUntil(() => play.enabledInHierarchy, System.TimeSpan.FromSeconds(25), () => Assert.Fail("No launcher"));
            var menu = GameCheats.Menu;
            Assert.IsNotNull(menu, "The launcher mounts it");
            yield return ThreeFingers(true);
            CollectionAssert.AreEqual(new[] { "Everywhere" }, Headings(), "The launcher has no cheats of its own");
            Assert.IsFalse(play.enabledInHierarchy, "Nothing under the menu answers");
            menu.RestoreStars(new[] { "game.money", "yard.parts" });

            yield return SceneManager.LoadSceneAsync("Shipyard");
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
            yield return SceneManager.LoadSceneAsync("SampleScene");
            yield return SpaceJunkyardTests.AwaitChange(() => Headings().FirstOrDefault() == "Flight");
            Assert.IsTrue(menu.IsOpen);
            var flight = Root("Commands");
            Assert.IsFalse(flight.Q("speed-10").enabledInHierarchy);
            yield return ThreeFingers(false);
            yield return SpaceJunkyardTests.AwaitChange(() => flight.Q("speed-10").enabledInHierarchy);
            CollectionAssert.AreEqual(new[] { "game.money", "yard.parts" }, menu.ExportStars());

            yield return SceneManager.LoadSceneAsync(0);
            yield return null;
            Assert.IsTrue(Root("Launcher").Q("home").enabledInHierarchy);
            Assert.AreSame(menu, GameCheats.Menu);
        }

        [UnityTest]
        public IEnumerator FlightCheatsReachTheShipAndGeneralOnesAreNeverSaved()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync("SampleScene");
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            var manager = world.EntityManager;
            var bridge = world.GetExistingSystemManaged<SalvageHudSystem>();
            yield return SpaceJunkyardTests.AwaitChange(() => bridge.CanCollect);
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

            Press("flight.buyer", "Go to the buyer's berth");
            yield return SpaceJunkyardTests.AwaitChange(() => bridge.Berthed);
            Assert.IsTrue(StationBerth.Waiting(manager, ship));
            Press("flight.cargo", "Full");
            yield return SpaceJunkyardTests.AwaitChange(() => bridge.Sale.Number > 0);
            var earned = GameCheats.Cash;
            Assert.Greater(earned, 0, "A full hold sells where it is");

            Press("game.money", null);
            yield return SpaceJunkyardTests.AwaitChange(() => bridge.Cash == GameCheats.Plenty);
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
            Assert.AreEqual("Recolectar", Root("Commands").Q<Button>("collect").text);
            Assert.IsFalse(store.Has("SpaceJunkyard.Language"), "The player chose no language");
            Assert.IsNull(GameLanguage.Selection.Choice);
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
            var empty = _root.panel.visualTree.layout.size * new Vector2(0.5f, 0.8f);
            foreach (var overPart in new[] { true, false })
            {
                var ship = JsonUtility.ToJson(_yard.Draft.Blueprint);
                var (place, turn, size) = (_camera.transform.position, _camera.transform.rotation, _camera.orthographicSize);
                var first = overPart ? At(Part(1).Position) : empty + Vector2.left * 60;
                Touch(0, first, TouchPhase.Began);
                Touch(0, first + Vector2.right * 30, TouchPhase.Moved);
                Assert.AreEqual(overPart, ship != JsonUtility.ToJson(_yard.Draft.Blueprint), "The first finger moves the part");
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
                yield return GameCheatsTests.ThreeFingers(false);
                yield return SpaceJunkyardTests.AwaitChange(() => _root.enabledInHierarchy);
            }
            // The fingers work again, and a pinch that lasted is the player's own.
            Touch(0, empty, TouchPhase.Began);
            Touch(0, empty + Vector2.right * 60, TouchPhase.Moved);
            Touch(1, empty + Vector2.up * 60, TouchPhase.Began);
            var turned = _camera.transform.rotation;
            yield return new WaitForSecondsRealtime(0.6f);
            yield return GameCheatsTests.ThreeFingers(true);
            Assert.Less(Quaternion.Angle(turned, _camera.transform.rotation), 0.01f);
        }

        [UnityTest]
        public IEnumerator CheatedShipsFillTheYardButAskBeforeTheyReplaceTheSavedOne()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            Tap("tank.standard");
            Press("save");
            var saved = File.ReadAllText(_yard.DraftPath);
            var start = _root.Q<Label>("left").text;
            GameCheats.Menu.Open();
            yield return SpaceJunkyardTests.AwaitChange(() => GameCheatsTests.Headings().FirstOrDefault() == "Yard");
            GameCheatsTests.Press("yard.load", "Mochi");
            foreach (var size in new[] { 128, 16, 64 })
            {
                GameCheatsTests.Press("yard.fill", size.ToString());
                Assert.AreEqual(size, Count());
                Assert.AreEqual(ShipClay.Hull, _yard.Draft.Blueprint.Parts.Single(part => part.Id == ShipClay.Hull).Id);
                yield return null;
            }
            StringAssert.StartsWith("-$", _root.Q<Label>("left").text);
            GameCheatsTests.Press("game.money", null);
            yield return null;
            StringAssert.StartsWith("$9", _root.Q<Label>("left").text);
            GameCheats.Menu.Close();
            yield return SpaceJunkyardTests.AwaitChange(() => _root.enabledInHierarchy);
            Assert.AreEqual(saved, File.ReadAllText(_yard.DraftPath));
            Press("save");
            Assert.AreEqual(saved, File.ReadAllText(_yard.DraftPath), "The first press only asks");
            StringAssert.Contains("Save again", Status());
            Press("save");
            Assert.AreNotEqual(saved, File.ReadAllText(_yard.DraftPath));

            GameCheats.Menu.Open();
            yield return SpaceJunkyardTests.AwaitChange(() => GameCheatsTests.Headings().FirstOrDefault() == "Yard");
            GameCheatsTests.Press("yard.load", "Bare");
            GameCheatsTests.Press("game.money", null);
            Assert.AreEqual(1, Count());
            GameCheats.Menu.Close();
            yield return SpaceJunkyardTests.AwaitChange(() => _root.enabledInHierarchy);
            Press("reset");
            Press("ask-reset");
            Tap("tank.standard");
            Assert.AreEqual(start, _root.Q<Label>("left").text, "The money is the player's again");
            saved = File.ReadAllText(_yard.DraftPath);
            Press("save");
            Assert.AreEqual(saved, File.ReadAllText(_yard.DraftPath), "Undo could still bring the cheated ship back");
            Press("save");
            Assert.AreEqual(2, JsonUtility.FromJson<ShipBlueprint>(File.ReadAllText(_yard.DraftPath)).Parts.Count);
            Tap("tank.standard");
            Press("save");
            Assert.AreEqual(3, JsonUtility.FromJson<ShipBlueprint>(File.ReadAllText(_yard.DraftPath)).Parts.Count, "It asks no more once agreed");
        }
    }

    public partial class FlightZoomTests
    {
        [UnityTest]
        public IEnumerator ThreeFingersOpenTheCheatsWithoutAZoomOrAPress()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Settled();
            var menu = GameCheats.Menu;
            var before = Distance;
            var collect = Middle(_hud.Q("collect"));
            foreach (var onControls in new[] { false, true })
            {
                var speed = Clock().RequestedSpeed;
                var first = onControls ? collect : Free();
                Touch(1, first, FingerPhase.Began);
                Touch(2, Free() + Vector2.right * 100, FingerPhase.Began);
                yield return null;
                Touch(2, Free() + Vector2.right * 260, FingerPhase.Moved);
                yield return null;
                Touch(3, Free() + Vector2.up * 60, FingerPhase.Began);
                yield return null;
                Assert.IsTrue(menu.IsOpen);
                Touch(2, Free() + Vector2.right * 400, FingerPhase.Moved);
                yield return null;
                for (var finger = 1; finger <= 3; finger++)
                {
                    Touch(finger, finger == 1 ? first : Free(), FingerPhase.Ended);
                }
                yield return Settled();
                Assert.AreEqual(before, Distance, 0.01f, "The zoom of the first two is taken back");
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
    }
}
#endif
