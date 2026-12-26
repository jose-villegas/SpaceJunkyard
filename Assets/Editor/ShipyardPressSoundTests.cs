using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Entities;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    // Which press a sound belongs to, and the moments between two ships or two steps.
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator WaitingLaunchIsHeardOnceWithItsVerdict()
        {
            yield return new EnterPlayMode();
            Listen();
            yield return SceneManager.LoadSceneAsync("Shipyard");
            yield return EnterYard();
            var loose = ShipBlueprintTests.Mochi();
            loose.Parts[3].Position = new Vector3(-2.6f, 0.4f, 2.7f);
            OpenDesign(loose);
            PressWaitingLaunch();
            yield return Settle();
            yield return Hear("an invalid design", "Refuse");

            OpenDesign(ShipBlueprintTests.Mochi());
            SelectPart("drive.booster");
            PressWaitingLaunch();
            Press("blend");
            yield return Settle();
            yield return Hear("a join that cancels the wait", "Tap");
            OpenDesign(ShipBlueprintTests.Mochi());
            PressWaitingLaunch();
            Tap("tank.standard");
            yield return Settle();
            yield return Hear("an edit that cancels the wait", "Place");
            OpenDesign(ShipBlueprintTests.Mochi());
            PressWaitingLaunch();
            yield return EnterFlight();
            yield return Hear("a valid design", "Launch");

            var ship = Ship(World);
            yield return Sell(ship, 20);
            yield return OpenBay();
            SwapHold();
            PressWaitingLaunch();
            yield return LeaveBay();
            yield return Hear("a refit", "Refit");

            yield return OpenBay();
            SelectPart("hold.large");
            Press("blend");
            Press("undo");
            PressWaitingLaunch();
            yield return LeaveBay();
            yield return Hear("a refit that changes nothing", "Tap");

            yield return OpenBay();
            Tap("tank.standard");
            SetCash(0);
            PressWaitingLaunch();
            yield return Settle();
            yield return Within(5, () => _root.enabledInHierarchy);
            yield return Hear("a refit that the habitat refuses", "Refuse");
        }

        // The design is judged and only its lighter clay is still to come. The press waits in silence for the leaving to
        // answer it, or for the edit that cancels it.
        [UnityTest]
        public IEnumerator LaunchWaitingOnlyForClayIsHeardOnce()
        {
            yield return new EnterPlayMode();
            Listen();
            yield return SceneManager.LoadSceneAsync("Shipyard");
            yield return EnterYard();
            OpenDesign(ShipBlueprintTests.Mochi());
            yield return Settle();
            PressWaitingForClay();
            Tap("tank.standard");
            yield return Settle();
            yield return Hear("an edit that cancels the wait for clay", "Place");
            Assert.AreEqual(0, Launches());

            OpenDesign(ShipBlueprintTests.Mochi());
            yield return Settle();
            PressWaitingForClay();
            yield return EnterFlight();
            yield return Hear("a valid design waiting for clay", "Launch");

            var ship = Ship(World);
            yield return Sell(ship, 20);
            yield return OpenBay();
            SwapHold();
            yield return Settle();
            PressWaitingForClay();
            yield return LeaveBay();
            yield return Hear("a refit waiting for clay", "Refit");
        }

        // The check of an older design still runs, or has ended and its verdict is no longer wanted.
        [UnityTest]
        public IEnumerator LaunchBehindAnOldCheckIsHeardOnceWithTheNewestVerdict([Values] bool ended)
        {
            yield return new EnterPlayMode();
            Listen();
            yield return SceneManager.LoadSceneAsync("Shipyard");
            yield return EnterYard();
            OpenDesign(ShipBlueprintTests.Mochi());
            yield return Settle();
            try
            {
                var loose = ShipBlueprintTests.Mochi();
                loose.Parts[3].Position = new Vector3(-2.6f, 0.4f, 2.7f);
                foreach (var good in new[] { false, true })
                {
                    // The old verdict is always the opposite of the one that counts.
                    var old = (Unity.Jobs.JobHandle)HoldCheck(!good);
                    OpenDesign(good ? ShipBlueprintTests.Mochi() : loose);
                    if (ended)
                    {
                        Gate.Set();
                        // Completing a handle clears it.
                        var done = old;
                        done.Complete();
                    }
                    PressWaitingLaunch();
                    AssertSameCheck(old);
                    Press("launch");
                    Gate.Set();
                    if (good)
                    {
                        yield return EnterFlight();
                        yield return Hear("a good design", "Tap", "Launch");
                        Assert.AreEqual(200, Cash(World));
                        yield break;
                    }
                    yield return Settle();
                    yield return Hear("a loose design", "Tap", "Refuse");
                    Assert.AreEqual(0, Launches());
                    Assert.AreEqual("Not attached: Fuel tank", Status());
                }
            }
            finally
            {
                Gate.Set();
            }
        }

        [UnityTest]
        public IEnumerator EveryPressIsHeardEvenInOneFrame()
        {
            yield return new EnterPlayMode();
            Listen();
            yield return SceneManager.LoadSceneAsync("Shipyard");
            yield return MoorMochi();
            // Open, Mochi, two speeds and Sell are taps. The launch waited for its check.
            Assert.AreEqual((5, 1, 1, 1, 0), (Count("Tap"), Count("Launch"), Count("Cell"), Count("Sale"), Count("Refuse")));
            _heard.Clear();
            PressFlight("speed-20");
            PressFlight("speed-1");
            yield return Hear("two speeds", "Tap", "Tap");

            yield return OpenBay();
            // Room for one more part.
            yield return FillYard(ShipBlueprint.MaxParts - 1);
            yield return Settle();
            Tap("drive.booster");
            Press("remove");
            Tap("hold.standard");
            Press("offset");
            Assert.AreEqual(2, Playing("Place"), "Neither part cuts the other short");
            yield return Hear("parts and a tool", "Place", "Remove", "Place", "Tap");
            Tap("hold.standard");
            Tap("drive.booster");
            Assert.AreEqual(2, Playing("Refuse"), "Neither refusal cuts the other short");
            Press("turn");
            yield return Hear("two refusals and a tool", "Refuse", "Refuse", "Tap");
            StartOver();
            Press("place");
            yield return Hear("a reset, its answer and a tool", "Tap", "Tap", "Tap");

            foreach (var (button, sound) in new[]
                { ("undo", "Tap"), ("blend", "Tap"), ("offset", "Tap"), ("remove", "Remove"), ("cancel", "Tap") })
            {
                StartOver();
                Press("place");
                var part = _yard.Draft.Blueprint.Parts.Find(each => each.Id == "hold.standard").Position;
                _heard.Clear();
                HoldAndMove(part, part + Vector3.left * 0.2f);
                Press(button);
                FinishFirstFinger(part);
                yield return Hear($"{button} while a part is held", "Pick", sound);
            }
            yield return LeaveBay();
        }

        [UnityTest]
        public IEnumerator OrdersAreHeardOnceWithTheirAnswer([Values(1, 120)] int speed)
        {
            yield return new EnterPlayMode();
            Listen();
            yield return SceneManager.LoadSceneAsync("SampleScene");
            yield return EnterFlight();
            var ship = Ship(World);
            HoldBattery(ship);
            PressFlight($"speed-{speed}");
            yield return Within(3, () => Clock(World).ValueRO.Speed == speed);
            yield return SetCells(ship, 5);
            SetFuel(ship, 0);
            yield return Hear("getting ready", "Tap", "Cell");

            PressFlight("collect");
            yield return Hear("Collect without fuel", "Refuse");
            Assert.AreEqual(CollectionPhase.NoFuelRoute, World.GetComponentData<Collector>(ship).Phase);
            yield return Retry(ship);
            yield return Hear("a retry without fuel");
            var order = World.GetComponentData<Collector>(ship);
            order.Finish();
            World.SetComponentData(ship, order);
            SetFuel(ship, 1);
            yield return Within(2, () => _flight.Q("sell").enabledSelf);
            yield return null;
            _heard.Clear();

            OpenBuyers(false);
            PressFlight("sell");
            yield return Hear("Sell without a buyer", "Refuse");
            yield return Retry(ship);
            yield return Hear("a retry without a buyer");
            OpenBuyers(true);
            yield return TestClock.Trip(10, () => World.GetComponentData<Collector>(ship).Phase == CollectionPhase.FlyingToBuyer);
            yield return null;
            Assert.AreEqual(0, Count("Tap") + Count("Refuse"), "A retry that works out is no press");
            if (speed == 1)
            {
                yield break;
            }
            OpenBuyers(false);
            yield return TestClock.Trip(120, () => World.GetComponentData<Collector>(ship).Phase == CollectionPhase.NoBuyer);
            yield return null;
            yield return null;
            Assert.AreEqual((0, 1), (Count("Tap"), Count("Refuse")), "The buyer left during the trip");
        }

        [UnityTest]
        public IEnumerator OrdersAreHeardWhileTheSimulationWaits()
        {
            yield return new EnterPlayMode();
            Listen();
            yield return SceneManager.LoadSceneAsync("SampleScene");
            yield return EnterFlight();
            var ship = Ship(World);
            HoldBattery(ship);
            yield return Hear("a new flight");
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld.Unmanaged;
            var orders = world.GetExistingUnmanagedSystem<CollectionSystem>();
            world.ResolveSystemStateRef(orders).Enabled = false;
            PressFlight("collect");
            yield return Hear("nobody there to answer", "Tap");
            SetFuel(ship, 0);
            world.ResolveSystemStateRef(orders).Enabled = true;
            yield return Hear("a late refusal", "Refuse");

            var order = World.GetComponentData<Collector>(ship);
            order.Finish();
            World.SetComponentData(ship, order);
            SetFuel(ship, 1);
            yield return Within(2, () => _flight.Q("collect").enabledSelf);
            yield return null;
            _heard.Clear();
            Time.timeScale = 0;
            yield return null;
            PressFlight("collect");
            yield return Hear("an order while paused", "Tap");
            Time.timeScale = 1;
        }

        [UnityTest]
        public IEnumerator OneListenerHearsEveryWayIn()
        {
            var warnings = 0;
            void Read(string message, string trace, LogType type) => warnings += message.Contains("audio listener") ? 1 : 0;
            Application.logMessageReceived += Read;
            try
            {
                // The first one brings a listener along, as a new scene does. The last one is a second Play in a row.
                foreach (var scene in new[] { "", "Launcher", "Shipyard", "SampleScene", "SampleScene" })
                {
                    if (scene == "")
                    {
                        EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects);
                        Assert.AreEqual(1, Listeners());
                    }
                    else
                    {
                        EditorSceneManager.OpenScene($"Assets/Scenes/{scene}.unity");
                    }
                    yield return new EnterPlayMode();
                    Assert.AreEqual(1, Listeners(), $"'{scene}' on entering Play Mode");
                    yield return null;
                    yield return null;
                    Assert.AreEqual(1, Listeners(), $"'{scene}' after two frames");
                    yield return SceneManager.LoadSceneAsync("Shipyard");
                    Assert.AreEqual(1, Listeners(), $"'{scene}' replaced by the yard");
                    yield return null;
                    Assert.AreEqual(1, Listeners(), $"'{scene}' replaced by the yard, a frame later");
                    yield return new ExitPlayMode();
                }
                Assert.AreEqual(0, warnings, "Unity warned about the listeners");
            }
            finally
            {
                Application.logMessageReceived -= Read;
                if (!Application.isPlaying)
                {
                    EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects);
                }
            }
        }

        [UnityTest]
        public IEnumerator BurnWithinOneStepIsOneShortPuff()
        {
            yield return new EnterPlayMode();
            yield return HearShortPuff();
        }

        [UnityTest]
        public IEnumerator SavedVolumeNeitherChangesATestNorIsLost([Values(0, 0.7f)] float saved)
        {
            yield return new EnterPlayMode();
            UseDefaultSettings();
            // As if the person at this machine had chosen it.
            Preferences.Store.SetFloat(EffectsVolume, saved);
            GameSound.Use(GameSound.Book);
            yield return HearShortPuff();
            RestoreSettings();
            Assert.IsTrue(Preferences.Store.Has(EffectsVolume));
            Assert.AreEqual(saved, Preferences.Store.GetFloat(EffectsVolume, 0), 1e-6f);
        }

        [UnityTest]
        public IEnumerator PressThatFailsLeavesTheNextOneItsTap()
        {
            yield return new EnterPlayMode();
            Listen();
            Assert.Throws<InvalidOperationException>(() => GameSound.Press(() =>
            {
                GameSound.Await();
                throw new InvalidOperationException();
            }));
            GameSound.Tap();
            Assert.AreEqual(1, Count("Tap"));
        }

        private IEnumerator HearShortPuff()
        {
            UseDefaultSettings();
            Listen();
            yield return SceneManager.LoadSceneAsync("SampleScene");
            yield return EnterFlight();
            var ship = Ship(World);
            HoldBattery(ship);
            PressFlight("collect");
            PressFlight("speed-120");
            try
            {
                // Twelve seconds pass in every step, and a burn takes eight.
                Time.captureDeltaTime = 0.1f;
                yield return Within(60, () =>
                {
                    var flight = World.GetComponentData<OrbitTransfer>(ship);
                    var crossed = flight.BurnDeltaV != 0 && !flight.Burning &&
                        World.GetComponentData<EngineExhaust>(ship).Remaining == 0;
                    if (!crossed)
                    {
                        _heard.Clear();
                    }
                    return crossed;
                });
            }
            finally
            {
                Time.captureDeltaTime = 0;
            }
            Clock(World).ValueRW.RequestedSpeed = 1;
            yield return null;
            Assert.AreEqual(1, Count("Burn"), "The burn was over before anyone looked");
            var full = GameSound.Book.Burn.Volume * 0.7f;
            var loudest = 0f;
            yield return Within(2, () =>
            {
                var engine = Source("Burn");
                loudest = Mathf.Max(loudest, engine == null ? 0 : engine.volume);
                return engine == null;
            });
            Assert.That(loudest, NUnit.Framework.Is.InRange(full * 0.8f, full * 1.01f));
            Assert.AreEqual(1, Count("Burn"));
        }

        [UnityTest]
        public IEnumerator AnotherShipBringsItsOwnPast()
        {
            yield return new EnterPlayMode();
            Listen();
            yield return SceneManager.LoadSceneAsync("SampleScene");
            yield return EnterFlight();
            var ship = Ship(World);
            HoldBattery(ship);
            using var query = World.CreateEntityQuery(typeof(ShipSelection));
            var other = AddShip(ship);
            Work(ship);
            Work(other);
            yield return SetCharge(other, 0.15);
            yield return SetCharge(ship, 0.25);
            yield return Hear("two ships");
            foreach (var between in new[] { other, Entity.Null })
            {
                // The last ship with a low battery must not answer for the next.
                query.SetSingleton(new ShipSelection { Ship = other });
                yield return Hear("a ship that is low already");
                if (between == Entity.Null)
                {
                    query.SetSingleton(default(ShipSelection));
                    yield return Hear("no ship");
                }
                query.SetSingleton(new ShipSelection { Ship = ship });
                yield return Hear("a ship with a little more");
                yield return SetCharge(ship, 0.19);
                if (between == other)
                {
                    yield return Hear("its battery runs low", "BatteryLow");
                }
                else
                {
                    yield return Hear("it said so a moment ago");
                }
                yield return SetCharge(ship, 0.25);
                // Forgets that a warning has just been heard.
                GameSound.Use(GameSound.Book);
            }

            query.SetSingleton(new ShipSelection { Ship = other });
            yield return Hear("low once more");
            var bay = World.CreateEntity(typeof(RefitBay));
            yield return null;
            yield return null;
            yield return SetCharge(other, 0.25);
            World.DestroyEntity(bay);
            yield return Hear("back from a refit");
            yield return SetCharge(other, 0.19);
            yield return Hear("low after the refit", "BatteryLow");

            // A refill that was under way is no news, the next one is.
            query.SetSingleton(new ShipSelection { Ship = ship });
            SetFuel(other, 0.3);
            SetPhase(other, CollectionPhase.Refueling);
            yield return Hear("the first ship");
            query.SetSingleton(new ShipSelection { Ship = other });
            yield return Hear("a ship at the pump");
            SetFuel(other, 0.4);
            yield return Hear("a refill that goes on");
            SetPhase(other, CollectionPhase.Idle);
            yield return Hear("a refill that ends");
            SetPhase(other, CollectionPhase.Refueling);
            SetFuel(other, 0.5);
            yield return Hear("the next refill", "Refuel");

            // A burn is not news but goes on, so the ship in view is heard burning.
            query.SetSingleton(new ShipSelection { Ship = ship });
            World.AddComponentData(other, new EngineExhaust { Duration = 1, Remaining = 1 });
            yield return Hear("a burn out of view");
            query.SetSingleton(new ShipSelection { Ship = other });
            yield return Hear("a ship that is burning", "Burn");
            query.SetSingleton(new ShipSelection { Ship = ship });
            yield return Hear("a ship that is not");
            yield return Within(2, () => Source("Burn") == null);
        }

        [UnityTest]
        public IEnumerator PartMovedByTheWheelIsPlaced()
        {
            yield return new EnterPlayMode();
            Listen();
            yield return SceneManager.LoadSceneAsync("Shipyard");
            yield return EnterYard();
            OpenDesign(ShipBlueprintTests.Mochi());
            yield return Settle();
            _heard.Clear();
            var spot = At(Part(1).Position);
            var height = Part(1).Position.y;
            Touch(0, spot, TouchPhase.Began);
            var turn = new Event { type = EventType.ScrollWheel, delta = Vector2.up, mousePosition = spot };
            using (var wheel = WheelEvent.GetPooled(turn))
            {
                wheel.target = _root.Q("space");
                _root.panel.visualTree.SendEvent(wheel);
            }
            Assert.AreNotEqual(height, Part(1).Position.y);
            Touch(0, spot, TouchPhase.Ended);
            yield return Hear("the wheel alone", "Pick", "Place");
        }

        private void PressWaitingForClay()
        {
            AwaitClay();
            // A new player, so that nothing just heard can hide a second sound.
            GameSound.Use(GameSound.Book);
            _heard.Clear();
            Press("launch");
            Assert.IsEmpty(_heard, "The leaving will speak for this press");
        }

        private void PressWaitingLaunch()
        {
            Assert.IsTrue(_yard.Checking);
            // A new player, so that nothing just heard can hide a second sound.
            GameSound.Use(GameSound.Book);
            _heard.Clear();
            Press("launch");
            Assert.IsEmpty(_heard, "The verdict will speak for this press");
        }

        // Opens the draft with tanks added up to this many parts, then waits until nothing of that is heard any more.
        private IEnumerator FillYard(int parts)
        {
            OpenDesign(BigShipTests.Brimful(JsonUtility.FromJson<ShipBlueprint>(JsonUtility.ToJson(_yard.Draft.Blueprint)), parts));
            Assert.AreEqual(parts, Count());
            yield return Within(5, () => Playing("Place") == 0);
            _heard.Clear();
        }

        private static int Playing(string clip)
        {
            return UnityEngine.Object.FindObjectsByType<AudioSource>()
                .Count(source => source.clip != null && source.clip.name == clip && source.isPlaying);
        }

        private static int Listeners()
        {
            return UnityEngine.Object.FindObjectsByType<AudioListener>().Count(listener => listener.isActiveAndEnabled);
        }

        private static void HoldBattery(Entity ship)
        {
            var energy = World.GetComponentData<ShipEnergy>(ship);
            energy.ChargeRate = energy.DrainRate = 0;
            energy.Remaining = energy.Capacity * 0.9;
            World.SetComponentData(ship, energy);
        }

        private static IEnumerator Retry(Entity ship)
        {
            var next = World.GetComponentData<Collector>(ship).NextAction;
            yield return TestClock.Trip(15, () => World.GetComponentData<Collector>(ship).NextAction > next);
        }

        private static void OpenBuyers(bool open)
        {
            foreach (var anchor in Anchors(World))
            {
                var station = World.GetComponentData<GarbageSpawnControl>(anchor).Station;
                if (World.HasComponent<CargoBuyer>(station))
                {
                    World.SetEnabled(station, open);
                }
            }
        }

        // Enough of a ship for the panels to show it.
        private static Entity AddShip(Entity like)
        {
            var ship = World.CreateEntity(typeof(Unity.Transforms.LocalToWorld), typeof(OrbitTransfer), typeof(CollectRequest));
            World.AddComponentData(ship, Unity.Transforms.LocalTransform.Identity);
            World.AddComponentData(ship, World.GetComponentData<Orbiter>(like));
            World.AddComponentData(ship, World.GetComponentData<OrbiterPoint>(like));
            World.AddComponentData(ship, new ShipFuel(0.15));
            World.AddComponentData(ship, World.GetComponentData<ShipWeight>(like));
            World.AddComponentData(ship, new ShipCargo { Capacity = 24, Count = 20 });
            World.AddComponentData(ship, new ShipEnergy(180, 0, 0) { Remaining = 1 });
            World.AddComponentData(ship, World.GetComponentData<Collector>(like));
            return ship;
        }
    }
}
