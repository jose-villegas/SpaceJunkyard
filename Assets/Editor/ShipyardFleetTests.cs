using System.Collections;
using System.Linq;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using Unity.Entities;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator SecondShipIsBoughtInFlightAndEachIsHeardAndSeenOnItsOwn()
        {
            yield return new EnterPlayMode();
            Listen();
            yield return LaunchMochi();
            var first = Ship(World);
            Assert.IsFalse(Shown(_flight.Q("again")), "Not while there is no money for it");
            Assert.IsFalse(Shown(_flight.Q("next-ship")) || Shown(_flight.Q("previous-ship")));
            SetCash(850);
            yield return Within(5, () => Shown(_flight.Q("again")));
            Assert.AreEqual(("Same again", "$800"), (_flight.Q<Label>("again-words").text, _flight.Q<Label>("again-price").text));
            _heard.Clear();
            PressFlight("orbit-toggle");
            yield return Hear("the orbit", "Tap");

            PressFlight("again");
            yield return Within(10, () => Ship(World) != first);
            var second = Ship(World);
            HoldBattery(first);
            HoldBattery(second);
            yield return Hear("a second ship", "Tap", "Launch");
            Assert.AreEqual(50, Cash(World));
            Assert.IsFalse(Shown(_flight.Q("again")), "Two are all there is room for");
            Assert.AreEqual("Mochi 2", _flight.Q<Label>("ship-name").text);
            CheckOwnClay(first, second);
            Assert.IsTrue(Shown(_flight.Q("orbit-panel")), "The orbit stays open");
            Assert.AreEqual("Switch ship", _flight.Q("next-ship").tooltip);
            Assert.AreEqual("Switch ship", _flight.Q("previous-ship").tooltip);

            // An order given to one ship goes on while the other is in view.
            PressFlight("collect");
            yield return Hear("an order", "Tap");
            yield return Within(5, () => World.GetComponentData<Collector>(second).Target != Entity.Null);
            var target = World.GetComponentData<Collector>(second).Target;
            foreach (var (button, ship, name) in new[] { ("next-ship", first, "Mochi"), ("next-ship", second, "Mochi 2"), ("previous-ship", first, "Mochi") })
            {
                PressFlight(button);
                yield return Within(5, () => _flight.Q<Label>("ship-name").text == name);
                Assert.AreEqual(ship, Ship(World));
                Assert.IsTrue(Shown(_flight.Q("orbit-panel")), name);
                yield return Hear(button, "Tap");
            }
            Assert.AreEqual(target, World.GetComponentData<Collector>(second).Target);
            Assert.AreEqual(Entity.Null, World.GetComponentData<Collector>(first).Target);

            // The ship out of view still warns, and so does the other one right after.
            Assert.IsFalse(Shown(_flight.Q("help")));
            yield return SetCharge(second, 0.1);
            yield return Hear("the other ship runs low", "BatteryLow");
            yield return SetCharge(first, 0.1);
            yield return Hear("and this one too", "BatteryLow");
            yield return SetCharge(second, 0);
            yield return Hear("the other ship is empty", "BatteryEmpty");
            Assert.IsTrue(Shown(_flight.Q("help")));
            var badge = _flight.Q("help");
            var sign = badge.Q(className: "badge-sign");
            // Edges fall on whole pixels.
            Assert.AreEqual(16, badge.layout.width, 1);
            Assert.AreEqual(16, badge.layout.height, 1);
            Assert.AreEqual(12, sign.layout.width, 1);
            Assert.IsNotNull(sign.resolvedStyle.backgroundImage.texture, "The warning has a sign");
            AssertReadable(sign.resolvedStyle.unityBackgroundImageTintColor, badge.resolvedStyle.backgroundColor, "The badge");
            PressFlight("next-ship");
            yield return Within(5, () => !Shown(_flight.Q("help")));
            foreach (var phase in new[] { CollectionPhase.NoFuelRoute, CollectionPhase.NoBuyer })
            {
                SetPhase(first, phase);
                yield return Within(5, () => Shown(_flight.Q("help")));
                SetPhase(first, CollectionPhase.Idle);
                yield return Within(5, () => !Shown(_flight.Q("help")));
            }

            yield return SceneManager.LoadSceneAsync(0);
            using var clay = World.CreateEntityQuery(typeof(OwnedClay));
            using var ships = World.CreateEntityQuery(typeof(ShipNumber));
            yield return Within(30, () => clay.IsEmpty && ships.IsEmpty);
        }

        [UnityTest]
        public IEnumerator PurchaseWaitsForItsAnswerAndSaysWhenItIsRefused()
        {
            yield return new EnterPlayMode();
            Listen();
            yield return LaunchMochi();
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            var ledger = world.GetExistingSystem<LedgerSystem>();
            SetCash(900);
            yield return Within(5, () => Shown(_flight.Q("again")));
            world.Unmanaged.ResolveSystemStateRef(ledger).Enabled = false;
            _heard.Clear();
            PressFlight("again");
            yield return Hear("the question", "Tap");
            Assert.IsTrue(_flight.Q<WaitingDots>("again-buying").Moving, "Moving dots");
            Assert.AreEqual(0, _flight.Q("again-price").resolvedStyle.color.a, "In place of the price");
            Assert.IsFalse(_flight.Q("again").enabledSelf, "One at a time");
            Assert.AreEqual(900, Cash(World));

            // The money went elsewhere in the meantime.
            SetCash(100);
            world.Unmanaged.ResolveSystemStateRef(ledger).Enabled = true;
            yield return Hear("a refusal", "Refuse");
            Assert.AreEqual("Not enough money for this ship", Tip());
            Assert.IsTrue(Shown(_flight.Q("tip-mark")) && _flight.Q("tip").ClassListContains("error"));
            Assert.IsFalse(Shown(_flight.Q("again")));
            Assert.AreEqual(100, Cash(World));
            Assert.AreEqual(0, Launches());

            // A sale in the meantime gets its turn.
            var order = World.GetComponentData<Collector>(Ship(World));
            order.LastSale = new CargoSale { Number = 1, Cells = 7, Paid = 70 };
            World.SetComponentData(Ship(World), order);
            yield return null;
            yield return null;
            Assert.AreEqual("Not enough money for this ship", Tip());
            yield return Within(8, () => Tip() == "Cells sold: 7");
            Assert.IsFalse(Shown(_flight.Q("tip-mark")) || _flight.Q("tip").ClassListContains("error"));
            yield return Within(8, () => Tip() == "");
            // It came for a refit with an empty hold.
            order.LastSale = new CargoSale { Number = 2 };
            World.SetComponentData(Ship(World), order);
            yield return null;
            yield return null;
            Assert.AreEqual("", Tip());
            using var ships = World.CreateEntityQuery(typeof(ShipNumber));
            Assert.AreEqual(1, ships.CalculateEntityCount());

            // Refused for another reason, with the money still there: the offer stands.
            HoldBattery(Ship(World));
            SetCash(900);
            yield return Within(5, () => Shown(_flight.Q("again")));
            _heard.Clear();
            PressFlight("again");
            yield return Hear("a copy that cannot fly", "Tap", "Refuse");
            Assert.AreEqual("The habitat could not build this ship", Tip());
            Assert.AreEqual((true, "$800"), (_flight.Q("again").enabledSelf, _flight.Q<Label>("again-price").text));
            Assert.AreEqual(900, Cash(World));
        }

        // The purchase with one ship and the arrows with two, on every phone, at every size and in every language.
        [UnityTest]
        public IEnumerator FleetControlsFitPhonesAtEverySize()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var tracker = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<Tools.Camera.CameraTrackerSystem>();
            var camera = Camera.main;
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var text = (Localizer)LocalizerHost.Current;
            var again = _root.Q("again");
            var tip = _root.Q<Label>("tip-message");
            var panel = _root.Q("selection-panel");
            var checks = 0;
            SpaceJunkyardTests.Submit(_root.Q<Button>("orbit-toggle"));
            SetCash(123456);
            yield return Within(5, () => Shown(again));
            try
            {
                foreach (var phone in FlightPhones)
                {
                    foreach (var size in UiSize.Choices)
                    {
                        UiSize.Choose(size);
                        yield return UsePanelScreen(commands.panelSettings, camera, _root, phone.Width, phone.Height, phone.Dpi);
                        yield return Within(10, () => camera.transform.parent.position == (Vector3)tracker.TrackedTransform.Position);
                        yield return OpenTime();
                        foreach (var language in text.Set.All)
                        {
                            text.Use(language);
                            foreach (var state in new[] { "again", "refused", "fleet" })
                            {
                                again.style.display = state == "fleet" ? DisplayStyle.None : DisplayStyle.Flex;
                                tip.text = text.Get(state == "refused" ? "tip.refused" : "tip.collect");
                                tip.parent.EnableInClassList("error", state == "refused");
                                panel.EnableInClassList("fleet", state == "fleet");
                                _root.Q("help").style.display = DisplayStyle.Flex;
                                yield return null;
                                yield return null;
                                var where = $"{phone.Name} at {size}%, {language.Code}, {state}";
                                CheckFleetControls(resources, camera, tracker.TrackedEntity, state == "fleet", where);
                                checks++;
                            }
                        }
                    }
                }
            }
            finally
            {
                text.Use(text.Source);
                commands.panelSettings.targetTexture = null;
                camera.targetTexture = null;
                LeavePhone(saved);
            }
            Assert.AreEqual(FlightPhones.Length * UiSize.Choices.Length * text.Set.All.Count * 3, checks);
        }

        // The arrows leave less room for what the ship is doing. On phones there is only one.
        [UnityTest]
        public IEnumerator EveryStateFitsBesideTheArrows()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            HoldBattery(Ship(World));
            _root = _flight;
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var text = (Localizer)LocalizerHost.Current;
            var panel = _root.Q("selection-panel");
            var status = _root.Q<Label>("status");
            var states = new[]
            {
                "idle", "search", "wait", "collecting", "matching", "depot", "refueling", "buyer", "noFuelRoute", "noBuyer", "noEnergy",
                "lowBattery"
            };
            var misfits = new System.Collections.Generic.List<string>();
            try
            {
                foreach (var screen in Phones.Append(("Desktop", 1600, 900, 96f)))
                {
                    foreach (var size in UiSize.Choices)
                    {
                        UiSize.Choose(size);
                        yield return UsePanelScreen(commands.panelSettings, Camera.main, _root, screen.Item2, screen.Item3, screen.Item4);
                        foreach (var language in text.Set.All)
                        {
                            text.Use(language);
                            panel.AddToClassList("fleet");
                            // The flight writes what the ship is really doing once more.
                            yield return null;
                            yield return null;
                            foreach (var state in states)
                            {
                                status.text = text.Get("hud." + state);
                                yield return null;
                                var room = status.contentRect.width;
                                var wide = status.MeasureTextSize(status.text, 0, VisualElement.MeasureMode.Undefined, 0,
                                    VisualElement.MeasureMode.Undefined).x * 11 / status.resolvedStyle.fontSize;
                                var covered = new[] { "previous-ship", "next-ship" }.Select(name => _root.Q(name))
                                    .Any(arrow => Shown(arrow) && arrow.worldBound.Overlaps(status.worldBound));
                                if (wide > room + 0.5f || covered || !Inside(panel.worldBound, status.worldBound))
                                {
                                    misfits.Add($"{screen.Item1} at {size}%, {language.Code}: '{status.text}' {wide:F0} in {room:F0}");
                                }
                            }
                        }
                    }
                }
            }
            finally
            {
                text.Use(text.Source);
                commands.panelSettings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(saved);
            }
            Assert.AreEqual(0, misfits.Count, string.Join("\n", misfits.Take(60)));
        }

        private void CheckFleetControls(VisualElement resources, Camera camera, Entity tracked, bool fleet, string where)
        {
            var (ship, panels) = CheckFlightPanels(resources, camera, tracked, where);
            CheckTip(_root.Q("tip"), ship, panels, where);
            if (fleet)
            {
                Assert.IsTrue(Shown(_root.Q("ship-name")), $"{where}: which ship is it?");
                Assert.IsFalse(Shown(_root.Q("previous-ship")), $"{where}: one arrow goes round");
                foreach (var name in new[] { "next-ship", "ship-name" })
                {
                    Assert.IsTrue(Inside(_root.Q("selection-panel").worldBound, _root.Q(name).worldBound), $"{where}: {name}");
                }
            }
            else
            {
                var again = _root.Q("again");
                var at = again.worldBound;
                Assert.IsTrue(Inside(_root.panel.visualTree.worldBound, at), $"{where}: {at}");
                Assert.IsFalse(at.Overlaps(ship), $"{where}: {at} covers the ship at {ship}");
                foreach (var other in panels.Append(_root.Q("tip")))
                {
                    Assert.IsFalse(at.Overlaps(other.worldBound), $"{where}: {at} covers {other.name} at {other.worldBound}");
                }
                Assert.IsTrue(Shown(_root.Q("again-price")), $"{where}: what does it cost?");
                Assert.IsTrue(Shown(_root.Q("again-words")) || Shown(_root.Q("again-ship")), $"{where}: what is it?");
                CheckFit(again, where);
            }
            CheckFingers(_root, where);
        }

        private IEnumerator LaunchMochi()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            LoadMochi();
            Press("launch");
            yield return EnterFlight();
        }

        // Two meshes, two paints, and nothing of the authored ship left on either.
        private static void CheckOwnClay(Entity first, Entity second)
        {
            using var shells = World.CreateEntityQuery(typeof(OwnedClay));
            using var worn = shells.ToComponentDataArray<OwnedClay>(Allocator.Temp);
            Assert.AreEqual(2, worn.Length);
            Assert.AreNotSame(worn[0].Mesh.Value, worn[1].Mesh.Value);
            Assert.AreNotSame(worn[0].Paint.Value, worn[1].Paint.Value);
            Assert.AreEqual(worn[0].Mesh.Value.bounds, worn[1].Mesh.Value.bounds);
            Assert.AreEqual(0, Launches());
            var pieces = new[] { first, second }.Select(ship =>
                World.GetBuffer<ReplacedClay>(ship).Reinterpret<Entity>().ToNativeArray(Allocator.Temp).ToArray()).ToArray();
            Assert.AreEqual(pieces[0].Length, pieces[1].Length);
            CollectionAssert.IsEmpty(pieces[0].Intersect(pieces[1]));
            foreach (var piece in pieces.SelectMany(piece => piece))
            {
                Assert.IsTrue(World.Exists(piece));
            }
            Assert.AreEqual(2, World.GetBuffer<ExhaustPlume>(second).Length);
        }
    }
}
