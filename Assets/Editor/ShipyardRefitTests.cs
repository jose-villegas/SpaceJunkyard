using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Astronomical;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Garbage.Spawning;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    public partial class ShipyardTests
    {
        private VisualElement _flight;

        private static EntityManager World => Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager;

        [UnityTest]
        public IEnumerator FirstSalePaysForARefitThatShowsOnTheNextFlight()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            LoadMochi();
            _root.Q<TextField>("ship-name").value = "Comet";
            Press("launch");
            yield return EnterFlight();
            var ship = Ship(World);
            Assert.AreEqual("", Said());
            Assert.AreEqual(DisplayStyle.None, _flight.Q("refit").resolvedStyle.display);

            yield return CollectPocket();
            var cells = World.GetComponentData<ShipCargo>(ship).Count;
            Assert.AreEqual(200, Cash(World), "Cells are worth nothing until they are sold");
            Assert.AreEqual("", Said());
            PressFlight("sell");
            yield return AwaitBerth();
            var earned = 200 + cells * 10;
            Assert.AreEqual(earned, Cash(World));
            yield return Within(5, () => Amount() == $"+${cells * 10}");
            Assert.AreEqual($"Cells sold: {cells}", Said());
            Assert.AreEqual(DisplayStyle.None, _flight.Q("sell").resolvedStyle.display);
            yield return CheckLanguages("a sale");

            var before = Snapshot(ship);
            var clay = Clay();
            yield return OpenBay();
            yield return CheckYardLanguages();
            Assert.AreEqual("Comet", _root.Q<TextField>("ship-name").value);
            AssertSpecs("$0", $"${earned}", "24", "3");
            yield return Settle();
            StringAssert.StartsWith("Add or swap parts", Status());
            foreach (var hidden in new[] { "open", "save" })
            {
                Assert.AreEqual(DisplayStyle.None, _root.Q(hidden).resolvedStyle.display, hidden);
            }

            // Look around, change the ship, then think better of it.
            Tap("tank.standard");
            AssertSpecs("$150", $"${earned - 150}", "24", "6");
            Press("cancel");
            yield return LeaveBay();
            Assert.AreEqual(before, Snapshot(ship));
            Assert.AreSame(clay, Clay());

            yield return OpenBay();
            SwapHold();
            AssertSpecs("$150", $"${earned - 150}", "40", "2");
            AssertWas("cargo", "24");
            AssertWas("flights", "3");
            Assert.AreEqual("Refit cost", _root.Q("cost-row").Q<Label>(className: "caption").text);
            Press("launch");
            Press("launch");
            yield return LeaveBay();
            Assert.AreEqual(earned - 150, Cash(World), "Paid once, and only the difference");
            Assert.AreEqual(ship, Ship(World), "It is still the same ship");
            Assert.AreEqual("Comet", _flight.Q<Label>("ship-name").text);
            Assert.AreEqual("0/40", _flight.Q<Label>("cargo-count").text);
            Assert.AreEqual("", Said(), "Neither the old receipt nor what the yard has shown");
            Assert.AreEqual(before, Snapshot(ship), "The world waited");
            yield return null;
            yield return null;
            Assert.IsTrue(clay == null, "The old clay is released");
            // The sale folded the wings, and they carry on opening where the refit found them.
            // In steps as short as this machine's own frames, which must not lose their fractions.
            yield return TestClock.Trip(30, () => World.GetComponentData<ShipEnergy>(ship).Deployment == 1 &&
                World.GetComponentData<SolarAim>(ship).Deployment == 1, step: 1f / 240);
            yield return null;
            CheckAssembly(World, ship, ShipDesign.Read(World, ship, "Comet"), Clay());

            // The old hold left for the buyer by itself at 24 cells. This one keeps loading, up to 40.
            PressFlight("speed-120");
            var load = 0;
            while (Sales(ship) == 1 && load <= 24)
            {
                yield return TestClock.Trip(60, () => _flight.Q("collect").enabledSelf);
                var aboard = World.GetComponentData<ShipCargo>(ship).Count;
                PressFlight("collect");
                yield return TestClock.Trip(120, () =>
                {
                    var count = World.GetComponentData<ShipCargo>(ship).Count;
                    load = math.max(load, count);
                    return Sales(ship) == 2 ||
                        count > aboard && World.GetComponentData<Collector>(ship).Phase == CollectionPhase.Idle;
                });
            }
            Debug.Log($"First trip sold {cells} cells. After the refit the same ship loaded {load}.");
            if (Sales(ship) == 1)
            {
                yield return TestClock.Trip(60, () => _flight.Q("sell").enabledSelf);
                PressFlight("sell");
                yield return TestClock.Trip(120, () => Sales(ship) == 2);
            }
            var sale = World.GetComponentData<Collector>(ship).LastSale;
            Assert.AreEqual(load, sale.Cells);
            Assert.Greater(sale.Cells, 24, "More than the old hold could sell at once");
            Assert.AreEqual(earned - 150 + sale.Paid, Cash(World));
            yield return Within(5, () => Amount() == $"+${sale.Paid}");
        }

        [UnityTest]
        public IEnumerator RefitSwapsPartsAndARefusalLeavesTheShipUntouched()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            var design = ShipLaunchTests.Traveller();
            OpenDesign(design);
            Press("launch");
            yield return EnterFlight();
            var ship = Ship(World);
            yield return Sell(ship, 10);
            Assert.AreEqual(175, Cash(World));
            yield return OpenBay();
            Assert.AreEqual(JsonUtility.ToJson(design), JsonUtility.ToJson(_yard.Draft.Blueprint));
            Tap("tank.standard");
            Assert.AreEqual(10, Count(), "There is room for more than it left with");
            Press("undo");

            // Both holds for one large one: $250 of parts against $200 already aboard.
            SwapHold();
            AssertSpecs("$150", "$25", "64", "4");
            StartOver();
            AssertSpecs("$0", "$175", "48", "5");
            Assert.AreEqual(9, Count(), "Reset goes back to the ship that arrived, not to a bare hull");
            SwapHold();
            SetCash(149);
            yield return Settle();
            Press("launch");
            yield return Within(5, () => Status() == "The habitat could not refit this ship");
            Assert.IsTrue(_root.enabledInHierarchy);
            Assert.AreEqual(149, Cash(World));
            Assert.AreEqual(48, World.GetComponentData<ShipCargo>(ship).Capacity);

            // The same visit can still pay once the money is there.
            SetCash(175);
            Press("launch");
            yield return LeaveBay();
            Assert.AreEqual(25, Cash(World));
            Assert.AreEqual(64, World.GetComponentData<ShipCargo>(ship).Capacity);

            // Out of money for anything else. The yard says so and Cancel still works.
            yield return OpenBay();
            Look(FromHigher);
            yield return null;
            // The second tank hides the middle of this hold.
            SelectPart("hold.standard", 0.5f);
            Press("remove");
            Tap("hold.large");
            AssertSpecs("$150", "-$125", "80", "4");
            yield return Settle();
            Press("launch");
            Assert.AreEqual("$125 over budget", Status());
            Press("cancel");
            yield return LeaveBay();
            Assert.AreEqual(25, Cash(World));
            Assert.AreEqual(64, World.GetComponentData<ShipCargo>(ship).Capacity);
        }

        [UnityTest]
        public IEnumerator EveryRefitIsDoneWithTheSaleBeforeIt()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return MoorMochi();
            var ship = Ship(World);
            yield return OpenBay();
            Tap("tank.standard");
            yield return Settle();
            Assert.AreEqual("All systems fitted", Status());
            Press("launch");
            yield return LeaveBay();
            Assert.AreEqual("", Said());
            Assert.AreEqual(250, Cash(World));

            // Same berth, same sale. Only the shape changes.
            yield return OpenBay();
            yield return Settle();
            CheckSavedBurnTime(ship);
            // The tank that was tapped stands in front.
            var place = _yard.Draft.Blueprint.Parts.FindLast(part => part.Id == "tank.standard").Position;
            var tank = At(place);
            Drag(tank, tank + Vector2.left * 12);
            Assert.IsTrue(_yard.Draft.Changed);
            AssertSpecs("$0", "$250", "24", "6");
            yield return Settle();
            Assert.AreEqual("All systems fitted", Status());
            Press("launch");
            using var bays = World.CreateEntityQuery(typeof(RefitBay));
            yield return Within(30, () => bays.IsEmpty && _flight.enabledSelf);
            Assert.AreEqual("", Said(), "On the first resumed frame");
            yield return LeaveBay();
            Assert.AreEqual(250, Cash(World));
            Assert.AreNotEqual(place, ShipDesign.Read(World, ship, "Mochi").Parts.FindLast(part => part.Id == "tank.standard").Position,
                "The free change was fitted");
            // Long after the receipt would have gone.
            yield return Wait(7);
            Assert.AreEqual("", Said());
            Assert.IsTrue(MoneyAnswers(), "Back in flight");
        }

        // The ship waits in the berth until its wings are open. The ones it gets there have never seen the Sun.
        [UnityTest]
        public IEnumerator NewWingsFaceTheSunAtOnceWhereTheOldOnesWereOpen()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return MoorMochi();
            var ship = Ship(World);
            using var panels = World.CreateEntityQuery(typeof(SolarLeaf), typeof(LocalToWorld));
            PressFlight("speed-120");
            // Not with the Sun along the arms, where the panels rest.
            yield return TestClock.Trip(60, () => World.GetComponentData<SolarAim>(ship).Deployment == 1 &&
                math.length(World.GetComponentData<SolarAim>(ship).Light.xy) > 0.5f);
            PressFlight("speed-1");
            yield return Within(5, () => Clock(World).ValueRO.Speed == 1);
            yield return OpenBay();
            SwapHold();
            yield return Settle();
            Assert.AreEqual("All systems fitted", Status());
            var old = Panels();
            Assert.AreEqual(8, old.Count);
            Assert.Greater(math.abs(World.GetComponentData<SolarLeaf>(old[0]).Roll), 1, "New panels would start far from here");
            var time = Clock(World).ValueRO.ElapsedTime;
            Press("launch");
            yield return LeaveBay();
            yield return null;
            Assert.Less(Clock(World).ValueRO.ElapsedTime - time, 2, "Too soon to have rolled there");
            Assert.AreEqual(1, World.GetComponentData<SolarAim>(ship).Deployment, "Still open");
            CollectionAssert.IsEmpty(old.FindAll(World.Exists), "The old panels are gone");
            using var leaves = panels.ToEntityArray(Allocator.Temp);
            Assert.AreEqual(8, leaves.Length);
            AssertFacesSun(World, ship, leaves);

            List<Entity> Panels()
            {
                using var found = panels.ToEntityArray(Allocator.Temp);
                return new List<Entity>(found.ToArray());
            }
        }

        // The rule for braking works quietly: the ship says what it does, as ever, and the sign is the usual one for shade.
        [UnityTest]
        public IEnumerator NothingIsSaidWhileOnlyTheEnergyForBrakingIsLeft()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync("SampleScene");
            yield return EnterFlight();
            var ship = Ship(World);
            HoldBattery(ship);
            PressFlight("collect");
            yield return FlyBetweenBurns(ship);
            PressFlight("speed-1");
            using var suns = World.CreateEntityQuery(typeof(Sunlight));
            suns.SetSingleton(new Sunlight { Range = 1 });
            var battery = World.GetComponentData<ShipEnergy>(ship);
            battery.Remaining = battery.Kept;
            World.SetComponentData(ship, battery);
            var energy = _flight.Q("energy");
            yield return Within(5, () => energy.Q<Label>("energy-percent").text == "5%" && !energy.ClassListContains("sunlit"));
            Assert.AreEqual("Matching orbit", _flight.Q<Label>("status").text);
            Assert.AreEqual("", Said());
        }

        // Paid with cells left in its pocket, the ship wants to go back at once but braked on its reserve.
        [UnityTest]
        public IEnumerator ASaleIsShownWhileTheShipIsTooLowToGoBack()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            LoadMochi();
            Press("launch");
            yield return EnterFlight();
            var ship = Ship(World);
            HoldBattery(ship);
            // Full, so it leaves for the buyer by itself.
            yield return SetCells(ship, 24);
            yield return FlyBetweenBurns(ship);
            var order = World.GetComponentData<Collector>(ship);
            Assert.AreEqual(CollectionPhase.FlyingToBuyer, order.Phase);
            order.ReturnPocket = Anchors(World)[0];
            order.PickupCutoff = double.MaxValue;
            World.SetComponentData(ship, order);
            var battery = World.GetComponentData<ShipEnergy>(ship);
            battery.Remaining = battery.Kept + 8;
            World.SetComponentData(ship, battery);

            PressFlight("speed-120");
            yield return TestClock.Trip(120, () => Sales(ship) == 1);
            PressFlight("speed-1");
            yield return Within(2, () => _flight.Q<Label>("status").text == "Low battery");
            Assert.AreEqual(CollectionPhase.Searching, World.GetComponentData<Collector>(ship).Phase, "It would leave if it could");
            Assert.AreEqual("Cells sold: 24", Said());
            yield return Within(2, () => Amount() == "+$240");
            yield return Within(10, () => Said() == "");
            Assert.AreEqual("Low battery", _flight.Q<Label>("status").text);
        }

        [UnityTest]
        public IEnumerator CancelDuringACheckDropsTheWaitingLaunch()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            OpenDesign(ShipLaunchTests.SideBySide(2, 1.6f, 0, false));
            yield return Settle();
            Press("launch");
            yield return EnterFlight();
            var ship = Ship(World);
            yield return Sell(ship, 20);
            var cash = Cash(World);
            yield return OpenBay();
            yield return Settle();
            SelectPart("hold.standard");
            Press("blend");
            Assert.IsTrue(_yard.Checking);
            Press("launch");
            Press("cancel");
            yield return LeaveBay();
            Assert.AreEqual(cash, Cash(World));
            Assert.IsTrue(ShipDesign.Read(World, ship, "Mochi").Parts.TrueForAll(part => part.Join == ClayJoin.Soft));

            // Nothing changed, so leaving through Launch costs nothing either.
            yield return OpenBay();
            yield return Settle();
            Press("launch");
            yield return LeaveBay();
            Assert.AreEqual(cash, Cash(World));
            Assert.IsFalse(World.HasComponent<LastRefit>(ship));

            // Leaving the game from the bay must not freeze the next one.
            yield return OpenBay();
            yield return SceneManager.LoadSceneAsync("Shipyard");
            yield return EnterYard();
            AssertSpecs("$0", "$1000", "0", "0");
            using var bays = World.CreateEntityQuery(typeof(RefitBay));
            Assert.IsTrue(bays.IsEmpty);
        }

        private IEnumerator EnterFlight()
        {
            yield return EnterOrbit();
            _flight = GameObject.Find("Commands").GetComponent<UIDocument>().rootVisualElement;
            yield return Within(10, () => _flight.Q("collect").enabledSelf);
            yield return null;
        }

        private IEnumerator CollectPocket(bool realTime = false)
        {
            IEnumerator Await(float seconds, System.Func<bool> done) => realTime ? Within(seconds, done) : TestClock.Trip(seconds, done);
            var ship = Ship(World);
            var before = World.GetComponentData<ShipCargo>(ship).Count;
            PressFlight("speed-120");
            yield return Await(60, () => _flight.Q("collect").enabledSelf);
            PressFlight("collect");
            yield return Await(120, () => World.GetComponentData<ShipCargo>(ship).Count > before &&
                World.GetComponentData<Collector>(ship).Phase == CollectionPhase.Idle);
            yield return Await(60, () => _flight.Q("sell").enabledSelf);
        }

        // Skips the pickup, which has its own tests.
        private IEnumerator Sell(Entity ship, int cells)
        {
            var cargo = World.GetComponentData<ShipCargo>(ship);
            cargo.Count = cells;
            World.SetComponentData(ship, cargo);
            PressFlight("speed-120");
            yield return TestClock.Trip(60, () => _flight.Q("sell").enabledSelf);
            PressFlight("sell");
            yield return AwaitBerth();
        }

        private static int Sales(Entity ship)
        {
            return World.GetComponentData<Collector>(ship).LastSale.Number;
        }

        private IEnumerator AwaitBerth()
        {
            yield return TestClock.Trip(120, () => _flight.Q("refit").resolvedStyle.display == DisplayStyle.Flex &&
                _flight.Q("refit").enabledSelf);
            PressFlight("speed-1");
            yield return Within(5, () => Clock(World).ValueRO.Speed == 1);
        }

        private static bool MoneyAnswers()
        {
            return GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement.Q("money-toggle").enabledInHierarchy;
        }

        // A refit begins with the time that the ship was balanced to, and with none if that is not known.
        private void CheckSavedBurnTime(Entity ship)
        {
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var design = World.GetComponentData<ShipDesign>(ship);
            Assert.AreEqual(8, design.BurnSeconds);
            var burn = _root.Q<Label>("burn");
            var usual = burn.text;
            var hud = Hidden<ShipyardHud>("_hud");
            Assert.AreEqual(9, Begin(9).Specs.BurnSeconds);
            Assert.AreNotEqual("-", burn.text);
            Assert.AreNotEqual(usual, burn.text);
            Begin(0);
            Assert.AreEqual("-", burn.text);
            Begin(design.BurnSeconds);
            Assert.AreEqual(usual, burn.text);

            ShipDraft Begin(float seconds)
            {
                var saved = design;
                saved.BurnSeconds = seconds;
                World.SetComponentData(ship, saved);
                var draft = (ShipDraft)typeof(Shipyard).GetMethod("StartDraft", hidden).Invoke(_yard, null);
                hud.ForgetVerdict();
                hud.Show(draft, ShipInspection.Of(draft.Specs, Hidden<YardBudget>("_budget")), -1, false);
                return draft;
            }
        }

        private IEnumerator OpenBay()
        {
            yield return Within(60, () => _flight.Q("refit").enabledSelf);
            var view = Camera.main.gameObject;
            var refit = _flight.Q<Button>("refit");
            SpaceJunkyardTests.Submit(refit);
            SpaceJunkyardTests.Submit(refit);
            Assert.IsFalse(MoneyAnswers(), "The money while the yard loads");
            using var bays = World.CreateEntityQuery(typeof(RefitBay));
            Assert.AreEqual(1, bays.CalculateEntityCount());
            yield return EnterYard();
            Assert.AreEqual(2, SceneManager.sceneCount, "The flight stays loaded under one yard");
            yield return Within(10, () => !view.activeInHierarchy && _yard.Draft != null);
            yield return null;
            Assert.AreEqual(DisplayStyle.None, _flight.resolvedStyle.display);
            Assert.AreEqual(1 << LayerMask.NameToLayer("Yard"), _camera.cullingMask);
            foreach (var part in Object.FindObjectsByType<MeshRenderer>())
            {
                if (part.gameObject.scene.name == "Shipyard")
                {
                    Assert.AreEqual("Yard", LayerMask.LayerToName(part.gameObject.layer), part.name);
                }
            }
        }

        private IEnumerator LeaveBay()
        {
            using var bays = World.CreateEntityQuery(typeof(RefitBay));
            yield return Within(30, () => bays.IsEmpty && SceneManager.sceneCount == 1);
            yield return Within(5, () => _flight.resolvedStyle.display == DisplayStyle.Flex && _flight.enabledSelf);
            Assert.AreEqual("SampleScene", SceneManager.GetActiveScene().name);
            Assert.IsTrue(Camera.main.isActiveAndEnabled);
            using var requests = World.CreateEntityQuery(typeof(ShipRefit));
            Assert.IsTrue(requests.IsEmpty);
        }

        private void SwapHold()
        {
            SelectPart("hold.standard");
            Press("remove");
            Tap("hold.large");
        }

        private void SelectPart(string id, float aft = 0)
        {
            var index = _yard.Draft.Blueprint.Parts.FindIndex(part => part.Id == id);
            // A tap on the chosen one would let it go.
            if (index != Hidden<int>("_selected"))
            {
                Tap(SpotOn(index, aft));
            }
            Assert.IsTrue(_root.Q("remove").enabledSelf, id);
            Assert.AreEqual(id, Part(Hidden<int>("_selected")).Id, "Picked another part");
        }

        // Where a tap takes this part. Another may stand in front of its middle.
        private Vector2 SpotOn(int index, float aft)
        {
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var part = Part(index);
            var middle = At(part.Position + Vector3.right * aft);
            var taken = Picked(middle);
            if (taken >= 0 && Part(taken).Id == part.Id)
            {
                return middle;
            }
            for (var y = 0.5f; y >= -0.5f; y -= 0.25f)
            {
                for (var x = -0.5f; x <= 0.5f; x += 0.25f)
                {
                    var spot = At(part.Position + new Vector3(x, y, 0));
                    if (Picked(spot) == index)
                    {
                        return spot;
                    }
                }
            }
            Assert.Fail($"{part.Id} is out of sight");
            return default;

            int Picked(Vector2 spot)
            {
                var ray = typeof(Shipyard).GetMethod("RayAt", hidden).Invoke(_yard, new object[] { spot });
                return (int)typeof(Shipyard).GetMethod("Pick", hidden).Invoke(_yard, new[] { ray });
            }
        }

        private void PressFlight(string button)
        {
            Assert.IsTrue(_flight.Q(button).enabledInHierarchy, button);
            SpaceJunkyardTests.Submit(_flight.Q<Button>(button));
        }

        private static Mesh Clay()
        {
            using var shells = World.CreateEntityQuery(typeof(OwnedClay), typeof(Unity.Rendering.RenderBounds));
            return shells.GetSingleton<OwnedClay>().Mesh.Value;
        }

        private static void SetCash(long cash)
        {
            using var query = World.CreateEntityQuery(typeof(GameResources));
            query.SetSingleton(new GameResources { Cash = cash });
        }

        // Stock and loads of the whole world, and everything about the ship that a refit must not touch.
        private static string Snapshot(Entity ship)
        {
            var stock = new List<int>();
            foreach (var anchor in Anchors(World))
            {
                stock.Add(World.GetBuffer<GarbageInstanceEntry>(anchor, true).Length);
            }
            var fuel = World.GetComponentData<ShipFuel>(ship);
            return $"stock {string.Join(" ", stock)}, cargo {World.GetComponentData<ShipCargo>(ship).Count}, " +
                $"fuel {fuel.Remaining / fuel.Capacity:F2}, sales {World.GetComponentData<Collector>(ship).LastSale.Number}, " +
                $"radius {World.GetComponentData<Orbiter>(ship).Radius:F3}, speed {Clock(World).ValueRO.RequestedSpeed}";
        }

        // Everything above the ship panel and its buttons, in every language.
        private IEnumerator CheckLanguages(string moment)
        {
            var text = (Localizer)LocalizerHost.Current;
            var panel = _flight.Q("selection-panel");
            foreach (var language in text.Set.All)
            {
                text.Use(language);
                yield return null;
                yield return null;
                var where = $"{language.Code}, {moment}";
                foreach (var button in panel.Query<Button>().Where(item => item.resolvedStyle.display == DisplayStyle.Flex &&
                    item.text.Length > 0).ToList())
                {
                    var size = button.MeasureTextSize(button.text, 0, VisualElement.MeasureMode.Undefined, 0,
                        VisualElement.MeasureMode.Undefined);
                    // The words of an order shrink to 11 points if they have to.
                    Assert.LessOrEqual(size.x * 11 / 15, button.contentRect.width + 1, $"{where}: {button.text}");
                    Assert.LessOrEqual(button.worldBound.xMax, panel.worldBound.xMax, $"{where}: {button.text}");
                }
                var track = panel.Q("fuel-fill").parent.worldBound;
                Assert.AreEqual(track.xMin, panel.Q("cargo-fill").parent.worldBound.xMin, 0.01f, where);
                // The receipt leaves by itself, perhaps in the middle of this.
                foreach (var line in Lines())
                {
                    Assert.LessOrEqual(line.worldBound.yMax, panel.worldBound.yMin, where);
                    Assert.Less(panel.worldBound.yMax - line.worldBound.yMin, 440, $"{where}: too tall for a 20:9 phone");
                }
            }
            text.Use(text.Source);
            yield return null;
        }

        private IEnumerator CheckYardLanguages()
        {
            var text = (Localizer)LocalizerHost.Current;
            var start = JsonUtility.ToJson(_yard.Draft.Blueprint);
            foreach (var language in text.Set.All)
            {
                text.Use(language);
                for (var changed = 0; changed < 2; changed++)
                {
                    yield return null;
                    yield return null;
                    yield return Rolled();
                    CheckFit(_root.Q("design"), language.Code);
                    foreach (var row in new[] { "build", "history", "modes", "launch" })
                    {
                        CheckFit(_root.Q(row), language.Code);
                    }
                    if (changed == 0)
                    {
                        Tap("tank.standard");
                        AssertWas("flights", "3");
                    }
                }
                Press("undo");
            }
            text.Use(text.Source);
            yield return null;
            Assert.AreEqual(start, JsonUtility.ToJson(_yard.Draft.Blueprint));
        }

        // What the ship had before, then an arrow to what it gets. Nothing when that stays the same.
        private void AssertWas(string figure, string before)
        {
            var was = _root.Q<Label>(figure + "-was");
            Assert.AreEqual(before ?? "", was.text, figure);
            Assert.AreEqual(before == null ? DisplayStyle.None : DisplayStyle.Flex, was.style.display.value, figure);
        }
    }
}
