using System.Collections;
using System.Reflection;
using System.Threading;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.Models;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Presentation.Yard.Checks;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Entities;
using Unity.Rendering;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // Every way out of a refit, with the awkward moments forced instead of hoped for.
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator CancelledLaunchNeverPaysWhenItsCheckFinishesLate()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return MoorMochi();
            var ship = Ship(World);
            var clay = Clay();
            var design = JsonUtility.ToJson(ShipDesign.Read(World, ship, "Mochi"));
            yield return OpenBay();
            SwapHold();
            Assert.IsTrue(_yard.Checking);
            Press("launch");
            Press("cancel");

            // The check completes before the unloading yard gets its last update.
            var check = Hidden<ShipCheck>("_check");
            var deadline = System.Diagnostics.Stopwatch.StartNew();
            while (!check.Done)
            {
                Assert.Less(deadline.Elapsed.TotalSeconds, 10, "The check never finished before unloading");
                Thread.Sleep(1);
            }
            _yard.SendMessage("Update");
            Answer();
            Dress();
            Assert.AreEqual(400, Cash(World), "A cancelled launch was paid for");
            yield return LeaveBay();
            Assert.AreEqual(400, Cash(World));
            Assert.AreEqual(24, World.GetComponentData<ShipCargo>(ship).Capacity);
            Assert.AreEqual(design, JsonUtility.ToJson(ShipDesign.Read(World, ship, "Mochi")));
            Assert.IsFalse(World.HasComponent<LastRefit>(ship));
            Assert.IsTrue(clay != null);
            Assert.AreSame(clay, Clay());
        }

        [UnityTest]
        public IEnumerator DressedShipKeepsItsClayWhenTheYardGoesFirst()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return MoorMochi();
            var ship = Ship(World);
            var old = Clay();
            yield return OpenBay();
            SwapHold();
            yield return Settle();
            var clay = Hidden<Mesh>("_mesh");
            Press("launch");
            Answer();
            Dress();
            yield return TearDownYard();
            Assert.IsTrue(clay != null, "The ship lost the clay it wears");
            Assert.AreSame(clay, Clay());
            Assert.IsTrue(old == null, "The old clay is released");
            Assert.AreEqual(250, Cash(World));
            AssertRegistered(clay);
            yield return TestClock.Trip(30, () => World.GetComponentData<ShipEnergy>(ship).Deployment == 1 &&
                World.GetComponentData<SolarAim>(ship).Deployment == 1);
            yield return null;
            CheckAssembly(World, ship, ShipDesign.Read(World, ship, "Mochi"), clay);

            // Leaving the flight releases it, and nothing of the refit reaches the next game.
            yield return SceneManager.LoadSceneAsync(SceneNames.Shipyard);
            yield return EnterYard();
            yield return SpaceJunkyardTests.AwaitChange(() => clay == null);
            AssertSpecs("$0", "$1000", "0", "0");
            LoadMochi();
            Press("launch");
            yield return EnterFlight();
            ship = Ship(World);
            Assert.AreEqual(200, Cash(World));
            Assert.AreEqual(0, Sales(ship));
            Assert.AreEqual(24, World.GetComponentData<ShipCargo>(ship).Capacity);
            Assert.IsFalse(World.HasComponent<LastRefit>(ship));
            Assert.AreEqual("", Said());
            Assert.IsFalse(_flight.Q("refit").enabledSelf, "Not in a berth");
            using var bays = World.CreateEntityQuery(typeof(RefitBay));
            using var requests = World.CreateEntityQuery(typeof(ShipRefit));
            Assert.IsTrue(bays.IsEmpty);
            Assert.IsTrue(requests.IsEmpty);
            AssertRegistered(Clay());
        }

        [UnityTest]
        public IEnumerator EveryAnswerSettlesWhenTheYardGoesFirst()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return MoorMochi();
            var ship = Ship(World);
            var old = Clay();
            foreach (var answered in new[] { false, true })
            {
                yield return OpenBay();
                SwapHold();
                yield return Settle();
                var unused = Hidden<Mesh>("_mesh");
                SetCash(149);
                Press("launch");
                using var sent = World.CreateEntityQuery(typeof(YardClay));
                var picture = sent.GetSingleton<YardClay>().Picture.Value;
                Assert.IsTrue(picture != null);
                if (answered)
                {
                    Answer();
                }
                yield return TearDownYard();
                var where = answered ? "refused" : "pending";
                Assert.IsTrue(unused == null, $"{where}: the yard's own clay is released");
                Assert.IsTrue(picture == null, $"{where}: and so is the picture");
                Assert.IsTrue(old != null, where);
                Assert.AreSame(old, Clay(), where);
                Assert.AreEqual(149, Cash(World), where);
                Assert.AreEqual(24, World.GetComponentData<ShipCargo>(ship).Capacity, where);
                Assert.IsFalse(World.HasComponent<LastRefit>(ship), where);
                SetCash(400);
            }

            // Paid for, but the ship does not wear it yet.
            AssertPainted(ShipBlueprintTests.Mochi());
            var (oldPaint, oldBrushes) = Paint();
            yield return OpenBay();
            SwapHold();
            yield return Settle();
            var clay = Hidden<Mesh>("_mesh");
            var refitted = JsonUtility.FromJson<ShipBlueprint>(JsonUtility.ToJson(_yard.Draft.Blueprint));
            Press("launch");
            Answer();
            yield return TearDownYard();
            Assert.AreEqual(250, Cash(World));
            Assert.AreEqual(40, World.GetComponentData<ShipCargo>(ship).Capacity);
            Assert.IsTrue(clay != null, "The paid clay was thrown away");
            Assert.AreSame(clay, Clay());
            Assert.IsTrue(old == null);
            AssertRegistered(clay);
            AssertPainted(refitted);
            Assert.IsTrue(oldPaint == null && oldBrushes == null, "The old ship's paint was left behind");

            // Paid for, but the flight and its ship are gone.
            var gone = World.CreateEntity();
            World.DestroyEntity(gone);
            var orphan = new Mesh();
            var paid = ClayShipSystem.Send(World, new ShipRefit { Ship = gone }, ShipBlueprintTests.Mochi(), orphan);
            World.SetComponentData(paid, new ShipRefit { Ship = gone, Deal = new Deal { State = DealState.Accepted } });
            Dress();
            yield return null;
            Assert.IsTrue(orphan == null);
            using (var requests = World.CreateEntityQuery(typeof(YardClay)))
            {
                Assert.IsTrue(requests.IsEmpty);
            }

            // The whole game ends while the yard is still open over a dressed ship.
            yield return OpenBay();
            _root.Q<TextField>("ship-name").value = "Nova";
            yield return Settle();
            var last = Hidden<Mesh>("_mesh");
            Press("launch");
            Answer();
            Dress();
            yield return new ExitPlayMode();
            Assert.IsTrue(clay == null);
            Assert.IsTrue(last == null, "Leaving Play Mode leaked the clay");
        }

        [UnityTest]
        public IEnumerator ResetAfterARenameLeavesNothingToRefit()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return MoorMochi();
            var ship = Ship(World);
            var clay = Clay();
            yield return OpenBay();
            var design = JsonUtility.ToJson(_yard.Draft.Blueprint);
            _root.Q<TextField>("ship-name").value = "Nova";
            Assert.IsTrue(_yard.Draft.Changed);
            SwapHold();
            yield return StartOver();
            Assert.AreEqual(design, JsonUtility.ToJson(_yard.Draft.Blueprint));
            Assert.AreEqual("Mochi", _root.Q<TextField>("ship-name").value);
            Assert.IsFalse(_yard.Draft.Changed);
            StringAssert.StartsWith("Add or swap parts", Status());
            Press("undo");
            Assert.AreEqual("Nova", _yard.Draft.Blueprint.Name);
            Assert.IsTrue(_yard.Draft.Changed);
            yield return StartOver();
            yield return Settle();
            Press("launch");
            yield return LeaveBay();
            Assert.AreEqual(400, Cash(World));
            Assert.AreSame(clay, Clay());
            Assert.IsFalse(World.HasComponent<LastRefit>(ship));
            Assert.AreEqual("Mochi", _flight.Q<Label>("ship-name").text);
        }

        [UnityTest]
        public IEnumerator MessagesOnlyFollowNewsFromTheShip()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return MoorMochi();
            var ship = Ship(World);
            var percent = _flight.Q<Label>("energy-value");
            SetBattery(ship, 90, 0);
            yield return Within(5, () => percent.text == "50%");
            yield return Within(8, () => Said() == "");
            Assert.IsTrue(_flight.Q("refit").enabledSelf, "The receipt is gone, though the ship still waits in its berth");

            SetBattery(ship, 81, 0);
            yield return Within(5, () => percent.text == "45%");
            yield return null;
            Assert.AreEqual("", Said(), "The battery is far from empty");

            var text = (Localizer)LocalizerHost.Current;
            text.Use(text.Set.Find("de"));
            Assert.AreEqual("", Said(), "Another language is no news");
            text.Use(text.Source);

            SetBattery(ship, 0, 0);
            yield return Within(5, () => !_flight.Q("refit").enabledSelf);
            Assert.IsFalse(_flight.Q("collect").enabledSelf);
            Assert.AreEqual("", Said(), "An idle ship leaves just its badge");
            Assert.AreEqual("Docked", _flight.Q<Label>("status").text);
            Assert.IsTrue(Says(_flight.Q("ship-state"), "warning", "empty"));
            SetBattery(ship, 180, 2);
            yield return Within(5, () => _flight.Q("refit").enabledSelf);
            Assert.IsTrue(_flight.Q("collect").enabledSelf);
            Assert.AreEqual("", Said());
        }

        [UnityTest]
        public IEnumerator HiddenFlightRestsUntilTheYardCloses()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return MoorMochi();
            yield return OpenBay();
            var bridge = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SalvageHudSystem>();
            var drawn = 0;
            void Count(Vector3 center, Orbiter orbit, OrbitTransfer flight) => drawn++;
            bridge.OrbitChanged += Count;
            try
            {
                for (var i = 0; i < 5; i++)
                {
                    yield return null;
                }
                Assert.AreEqual(0, drawn, "Nobody can see these orbits");
                using var bays = World.CreateEntityQuery(typeof(RefitBay));
                Press("cancel");
                yield return Within(30, () => bays.IsEmpty);
                yield return null;
                Assert.Greater(drawn, 0);
                yield return LeaveBay();
            }
            finally
            {
                bridge.OrbitChanged -= Count;
            }
        }

        // A new game with Mochi, up to its first sale of twenty cells.
        private IEnumerator MoorMochi()
        {
            yield return EnterYard();
            LoadMochi();
            Press("launch");
            yield return EnterFlight();
            yield return Sell(Ship(World), 20);
            Assert.AreEqual(400, Cash(World));
        }

        // The yard disappears without another update, as when its scene unloads in the same frame.
        private IEnumerator TearDownYard()
        {
            var scene = _yard.gameObject.scene;
            Object.DestroyImmediate(_yard);
            yield return SceneManager.UnloadSceneAsync(scene);
            yield return LeaveBay();
            yield return null;
            yield return null;
        }

        private static void Answer()
        {
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            world.GetExistingSystem<LedgerSystem>().Update(world.Unmanaged);
        }

        private static void Dress()
        {
            Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<ClayShipSystem>().Update();
        }

        private static void AssertRegistered(Mesh clay)
        {
            using var shells = World.CreateEntityQuery(typeof(OwnedClay), typeof(RenderBounds));
            var shell = shells.GetSingletonEntity();
            var owned = World.GetComponentData<OwnedClay>(shell);
            var graphics = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<EntitiesGraphicsSystem>();
            Assert.AreSame(clay, owned.Mesh.Value);
            Assert.AreSame(clay, graphics.GetMesh(owned.Id));
            Assert.AreEqual(owned.Id, World.GetComponentData<MaterialMeshInfo>(shell).MeshID);
            Assert.Greater(clay.vertexCount, 0);
        }

        private static (Material, Texture) Paint()
        {
            using var shells = World.CreateEntityQuery(typeof(OwnedClay), typeof(RenderBounds));
            var paint = shells.GetSingleton<OwnedClay>().Paint.Value;
            return (paint, paint.GetTexture(ClayBrushes.Property));
        }

        // The shell draws with its own registered material, whose brushes are those of this design.
        private static void AssertPainted(ShipBlueprint design)
        {
            using var shells = World.CreateEntityQuery(typeof(OwnedClay), typeof(RenderBounds));
            var shell = shells.GetSingletonEntity();
            var owned = World.GetComponentData<OwnedClay>(shell);
            var graphics = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<EntitiesGraphicsSystem>();
            Assert.AreSame(owned.Paint.Value, graphics.GetMaterial(owned.PaintId));
            Assert.AreEqual(owned.PaintId, World.GetComponentData<MaterialMeshInfo>(shell).MaterialID);
            var brushes = (Texture2D)owned.Paint.Value.GetTexture(ClayBrushes.Property);
            var expected = ClayBrushes.Create();
            try
            {
                ClayBrushes.Write(expected, ShipClay.Build(design));
                CollectionAssert.AreEqual(expected.GetPixelData<Vector4>(0).ToArray(), brushes.GetPixelData<Vector4>(0).ToArray());
            }
            finally
            {
                Object.DestroyImmediate(expected);
            }
        }

        private static void SetBattery(Entity ship, double remaining, float chargeRate)
        {
            var energy = World.GetComponentData<ShipEnergy>(ship);
            energy.Remaining = remaining;
            energy.ChargeRate = chargeRate;
            energy.DrainRate = chargeRate / 2;
            World.SetComponentData(ship, energy);
        }

        private T Hidden<T>(string name)
        {
            var field = typeof(Shipyard).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, name);
            return (T)field.GetValue(_yard);
        }
    }
}
