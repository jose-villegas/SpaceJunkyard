using System.Collections;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.Models;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.Tests.UI.Skin;
using SpaceJunkyard.Tools.Camera;
using SpaceJunkyard.World.Astronomical;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Garbage.Spawning;
using SpaceJunkyard.World.Spacing;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using MouseButton = UnityEngine.InputSystem.LowLevel.MouseButton;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace SpaceJunkyard.Tests
{
    // Presentation follows LateUpdate even when a batch test has no camera render callbacks.
    [DisableAutoCreation]
    internal partial class CameraLockProbe : SystemBase
    {
        internal Transform Pivot;
        internal Entity Ship;
        internal float Drift;
        internal int Frames;

        protected override void OnUpdate()
        {
            var position = SystemAPI.GetComponent<LocalToWorld>(Ship).Position;
            Drift = math.max(Drift, math.distance(position, Pivot.position));
            Frames++;
        }
    }

    public class SpaceJunkyardTests
    {
        [Test]
        public void MobileRotation_OnlyAllowsBothLandscapeOrientations()
        {
            Assert.AreEqual(UnityEditor.UIOrientation.AutoRotation, UnityEditor.PlayerSettings.defaultInterfaceOrientation);
            Assert.IsTrue(UnityEditor.PlayerSettings.allowedAutorotateToLandscapeLeft);
            Assert.IsTrue(UnityEditor.PlayerSettings.allowedAutorotateToLandscapeRight);
            Assert.IsFalse(UnityEditor.PlayerSettings.allowedAutorotateToPortrait);
            Assert.IsFalse(UnityEditor.PlayerSettings.allowedAutorotateToPortraitUpsideDown);
        }

        [UnityTest]
        public IEnumerator ClayWorkshop_PinchesAndDragsByTouch()
        {
            yield return new EnterPlayMode();
            var previous = QualitySettings.GetQualityLevel();
            var screen = InputSystem.AddDevice<Touchscreen>();
            try
            {
                var mobile = System.Array.IndexOf(QualitySettings.names, "Mobile");
                Assert.GreaterOrEqual(mobile, 0);
                QualitySettings.SetQualityLevel(mobile);
                yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/ClayWorkshop.unity",
                    new LoadSceneParameters(LoadSceneMode.Single));
                Assert.IsTrue(Camera.main.GetComponent<UniversalAdditionalCameraData>().renderPostProcessing, "Phones have the curve too");
                yield return WithInput(CheckTouch);
            }
            finally
            {
                InputSystem.RemoveDevice(screen);
                QualitySettings.SetQualityLevel(previous);
            }
        }

        [UnityTest]
        public IEnumerator ClayStudy_SpaceTwice_ReassemblesShip()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/ClayStudy.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return WithInput(CheckStudy);
        }

        [UnityTest]
        public IEnumerator ClayWorkshop_RebuildsOneSurfaceAtNewContact()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/ClayWorkshop.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return WithInput(CheckWorkshop);
        }

        [UnityTest]
        public IEnumerator SampleSceneOrbitsAndSpawnsDebris()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/SampleScene.unity");

            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            var manager = world.EntityManager;
            using var patches = manager.CreateEntityQuery(typeof(GarbagePatch), typeof(Orbiter),
                typeof(GarbageInstanceEntry));
            var tracker = world.GetExistingSystemManaged<CameraTrackerSystem>();
            var patience = new Patience(120);
            while (patches.IsEmpty || tracker.TrackedEntity == Entity.Null)
            {
                patience.Check("Waiting for WorldSubScene and camera target");
                yield return null;
            }

            Assert.AreEqual(72, patches.CalculateEntityCount());
            var planet = manager.GetComponentData<OrbiterPoint>(tracker.TrackedEntity).Body;
            Assert.IsTrue(manager.HasComponent<Orbitable>(planet));
            using (var anchors = patches.ToEntityArray(Allocator.Temp))
            {
                foreach (var anchor in anchors)
                {
                    Assert.AreEqual(planet, manager.GetComponentData<OrbiterPoint>(anchor).Body);
                }
            }
            yield return CheckPlanet(manager, planet);
            yield return CheckStationRelease(manager);
            var target = tracker.TrackedEntity;
            var start = manager.GetComponentData<LocalToWorld>(target).Position;
            // Earth's longest spawn interval is 20 seconds.
            Time.timeScale = 10;
            var end = world.Time.ElapsedTime + 21;
            yield return TestClock.Trip(15, () => world.Time.ElapsedTime >= end);
            Time.timeScale = 1;

            var position = manager.GetComponentData<LocalToWorld>(target).Position;
            Assert.IsTrue(math.all(math.isfinite(position)));
            Assert.Greater(math.distance(position, start), 0);
            var center = manager.GetComponentData<LocalToWorld>(planet).Position;
            var expected = manager.GetComponentData<Orbiter>(target).CalculateCurrentEllipticalPosition(center);
            Assert.Less(math.distance(position, expected), 0.0001f, "Mochi should follow Earth's current position");
            CheckStations(manager, patches);
            yield return CheckCollection(manager, target);
        }

        private static IEnumerator CheckPlanet(EntityManager manager, Entity planet)
        {
            using var clouds = new EntityQueryBuilder(Allocator.Temp).WithAll<PlanetCloud, MaterialMeshInfo, ClaySunlight, LocalToWorld>()
                .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState).Build(manager);
            Assert.AreEqual(1, clouds.CalculateEntityCount(), "Clouds in the baked world");
            var cloud = clouds.GetSingletonEntity();
            Assert.Less(math.distance(manager.GetComponentData<LocalToWorld>(cloud).Position, manager.GetComponentData<LocalToWorld>(planet).Position), 0.01f);
            yield return AwaitChange(() => manager.GetComponentData<ClaySunlight>(cloud).Value.w == 2);
            using var drawn = manager.CreateEntityQuery(typeof(ClaySunlight), typeof(LocalToWorld), typeof(MaterialMeshInfo));
            Assert.AreEqual(2, AtPlanet(), "Ground and clouds");
            PlanetEffects.Current = new PlanetEffects { Map = true, Air = true };
            try
            {
                yield return AwaitChange(() => !manager.IsComponentEnabled<MaterialMeshInfo>(cloud));
                Assert.AreEqual(1, AtPlanet(), "The ground alone");
            }
            finally
            {
                PlanetEffects.Current = PlanetEffects.All;
            }
            yield return AwaitChange(() => manager.IsComponentEnabled<MaterialMeshInfo>(cloud));

            int AtPlanet()
            {
                var center = manager.GetComponentData<LocalToWorld>(planet).Position;
                using var places = drawn.ToComponentDataArray<LocalToWorld>(Allocator.Temp);
                var count = 0;
                foreach (var place in places)
                {
                    count += math.distance(place.Position, center) < 0.01f ? 1 : 0;
                }
                return count;
            }
        }

        private static IEnumerator CheckStationRelease(EntityManager manager)
        {
            using var stations = manager.CreateEntityQuery(typeof(GarbageSpawnControl), typeof(GarbageInstanceEntry));
            yield return AwaitChange(() => !stations.IsEmpty);
            Entity anchor;
            using (var anchors = stations.ToEntityArray(Allocator.Temp))
            {
                anchor = anchors[0];
            }
            var station = manager.GetComponentData<GarbageSpawnControl>(anchor).Station;
            var cell = manager.GetBuffer<GarbageInstanceEntry>(anchor, true)[0].Entity;
            var config = manager.GetComponentData<GarbagePatch>(anchor).SpawnConfiguration;
            Assert.AreEqual(6, config.DriftSeconds);
            Assert.AreEqual(0.55f, config.ReleaseSpacing);
            var initial = math.distance(manager.GetComponentData<LocalToWorld>(cell).Position,
                manager.GetComponentData<LocalToWorld>(station).Position);
            Assert.Less(initial, 2, "The first cell should start inside the station");
            yield return TestClock.Trip(15, () => math.distance(manager.GetComponentData<LocalToWorld>(cell).Position,
                manager.GetComponentData<LocalToWorld>(station).Position) > 3);
            Assert.AreEqual(anchor, manager.GetComponentData<Parent>(cell).Value);
        }

        private static void CheckStations(EntityManager manager, EntityQuery patches)
        {
            using var depots = manager.CreateEntityQuery(typeof(FuelDepot), typeof(Parent));
            Assert.AreEqual(3, depots.CalculateEntityCount());
            using var buyers = manager.CreateEntityQuery(typeof(CargoBuyer), typeof(Parent));
            Assert.AreEqual(3, buyers.CalculateEntityCount());
            using var entities = patches.ToEntityArray(Allocator.Temp);
            var reserved = new bool[entities.Length];
            var active = 0;
            var debris = 0;
            foreach (var entity in entities)
            {
                var patch = manager.GetComponentData<GarbagePatch>(entity);
                var instances = manager.GetBuffer<GarbageInstanceEntry>(entity, true);
                if (!patch.IsActive)
                {
                    Assert.AreEqual(0, instances.Length);
                    continue;
                }

                active++;
                var width = patch.PatchedOrbitConfiguration.PerPatchOccupation;
                Assert.AreEqual(5, width);
                for (var i = patch.PatchIndex; i < patch.PatchIndex + width; i++)
                {
                    Assert.IsFalse(reserved[i], $"Overlapping patches at slot {i}");
                    reserved[i] = true;
                }
                var timer = manager.GetComponentData<GarbageSpawnControl>(entity);
                Assert.That(instances.Length, Is.InRange(1, patch.SpawnConfiguration.SpawnLimit),
                    $"Patch {patch.PatchIndex}, next spawn {timer.NextSpawnTime}, " +
                    $"interval {timer.Interval}, count range {patch.SpawnConfiguration.SpawnCountValues}");
                foreach (var instance in instances)
                {
                    Assert.AreEqual(entity, manager.GetComponentData<Parent>(instance.Entity).Value);
                    debris++;
                }
            }
            foreach (var entity in entities)
            {
                var patch = manager.GetComponentData<GarbagePatch>(entity);
                Assert.AreEqual(reserved[patch.PatchIndex], patch.IsOccupied);
            }
            Assert.AreEqual(9, active);
            Debug.Log($"SampleScene: {active} active patches, {debris} debris entities.");
        }

        private static IEnumerator CheckCollection(EntityManager manager, Entity ship)
        {
            var reference = ShipBlueprintTests.Mochi();
            ShipBlueprintTests.AssertFliesLike(ShipBlueprintTests.Derive(reference), manager, ship);
            Assert.AreEqual(reference.Name, manager.GetComponentData<ShipName>(ship).Value.ToString());
            var camera = Camera.main;
            Assert.That(camera.transform.forward.y, Is.InRange(-0.88f, -0.85f));
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>().rootVisualElement;
            var panel = commands.Q("selection-panel");
            var simulation = commands.Q("simulation-panel");
            var details = commands.Q("orbit-panel");
            var toggle = details.Q<Button>("orbit-toggle");
            var button = panel.Q<Button>("collect");
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement.Q("resources-panel");
            var percent = panel.Q<Label>("fuel-value");
            // The readings, whose bars line up.
            Submit(panel.Q<Button>(className: "ship-to-details"));
            yield return AwaitChange(() => percent.worldBound.width > 0);
            Assert.AreEqual(DisplayStyle.Flex, panel.resolvedStyle.display);
            Assert.AreEqual("Mochi", panel.Q<Label>("ship-name").text);
            var icon = toggle.Q(className: "closed-face");
            var picture = icon.Q(className: "fold-picture");
            Assert.IsNotNull(picture.resolvedStyle.backgroundImage.texture);
            Assert.Less(Vector2.Distance(toggle.worldBound.center, picture.worldBound.center), 4f);
            Assert.IsFalse(details.ClassListContains("open"));
            Assert.Less(resources.worldBound.yMax, panel.worldBound.yMin);
            Assert.Less(panel.worldBound.xMax, simulation.worldBound.xMin);
            Assert.AreEqual("100%", percent.text);
            Assert.IsNotNull(percent.PostProcessTextVertices);
            Assert.AreEqual(1, icon.style.opacity.value);
            var text = (Localizer)LocalizerHost.Current;
            text.Use(text.Set.Find("ja"));
            Assert.AreEqual("回収", Word(panel, "collect"));
            Assert.AreEqual("マップ", toggle.tooltip);
            Assert.AreEqual("燃料", panel.Q<Label>("fuel-label").text);
            Assert.AreEqual("電力", panel.Q<Label>("energy-label").text);
            Assert.AreEqual("積荷", panel.Q<Label>("cargo-label").text);
            Assert.AreEqual("売却", Word(panel, "sell"));
            Assert.IsFalse(panel.Q<Button>("sell").enabledSelf);
            Assert.AreEqual("0/24", panel.Q<Label>("cargo-value").text);
            text.Use(text.Source);
            Assert.AreEqual("Collect", Word(panel, "collect"));
            yield return null;
            var emptyTrack = CheckMeterAlignment(panel);
            var cash = resources.Q<Label>("cash");
            Assert.AreEqual("$0", cash.text);
            Assert.Greater(cash.contentRect.width, 10);
            Assert.LessOrEqual(cash.worldBound.yMax, resources.worldBound.yMax);
            var current = GameObject.Find("Current orbit").GetComponent<LineRenderer>();
            var target = GameObject.Find("Target orbit").GetComponent<LineRenderer>();
            var marker = GameObject.Find("Rendezvous").GetComponent<MeshRenderer>();
            Assert.IsTrue(current.enabled && !target.enabled && !marker.enabled);
            Assert.AreEqual(26f, current.GetPosition(0).magnitude, 0.01f);
            CheckLineStyles(current, target);
            CheckOrbitExposure(manager, ship, current);
            using var clock = manager.CreateEntityQuery(typeof(GameDynamics));
            using var balance = manager.CreateEntityQuery(typeof(GameResources));
            Assert.AreEqual(1, clock.GetSingleton<GameDynamics>().Speed);
            Submit(toggle);
            var tracks = details.Q("tracks");
            yield return AwaitChange(() => details.ClassListContains("open") &&
                tracks.contentRect.height > 0 && details.Q<Label>("arrival-time").text == "Orbit");
            yield return AwaitChange(() => icon.style.opacity.value < 0.001f);
            Assert.AreEqual(1, toggle.Q(className: "open-face").style.opacity.value);
            Assert.Greater(tracks.contentRect.height, 100);
            Assert.Less(simulation.worldBound.yMax, details.worldBound.yMin, "The orbit is below the clock");
            Assert.AreEqual(DisplayStyle.None, details.Q("target-key").resolvedStyle.display);
            Assert.AreEqual("Sunlight", details.Q<Label>("sun-key").text);
            Assert.AreEqual("Shadow", details.Q<Label>("shadow-key").text);
            Assert.AreEqual(CollectionPhase.Idle, manager.GetComponentData<Collector>(ship).Phase);
            var judged = CheckPanels(manager, ship, true);
            Submit(toggle);
            yield return AwaitChange(() => !details.ClassListContains("open") && tracks.contentRect.height == 0);
            Order(panel, "collect");
            Time.timeScale = 4;
            yield return AwaitChange(() => manager.GetComponentData<OrbitTransfer>(ship).Remaining > 0);
            var order = manager.GetComponentData<Collector>(ship);
            Assert.AreEqual(0, balance.GetSingleton<GameResources>().Cash);
            // The camera is near the ship, so the place where they meet is out of sight, and its ring with it.
            yield return AwaitChange(() => target.enabled);
            var flight = manager.GetComponentData<OrbitTransfer>(ship);
            Assert.AreEqual(World.Ships.ShipSpecs.FirstFlight, flight.TotalDeltaV, 1e-6, "The yard promises this range");
            var arrival = flight.Arrival.CalculateCurrentEllipticalPosition(default);
            var meeting = manager.World.GetExistingSystemManaged<SalvageHudSystem>().Trip.Meeting.Local;
            Assert.Less(math.distance(arrival, meeting), 0.02f);
            Assert.AreEqual(44f, target.GetPosition(0).magnitude, 0.01f);
            yield return TestClock.Trip(15, () => manager.GetComponentData<OrbitTransfer>(ship).Burning);
            CheckPanels(manager, ship, false);
            Assert.AreEqual(1, clock.GetSingleton<GameDynamics>().Speed, "Collect must leave the clock alone");
            var status = panel.Q<Label>("status");
            yield return TestClock.Trip(15, () => status.text.StartsWith("Matching orbit · ") && MaximumRadius(current) > 30);
            Assert.AreNotEqual("100%", percent.text);
            Assert.Less(MaximumRadius(current), 44);
            Assert.IsFalse(details.ClassListContains("open"));
            Submit(toggle);
            var mapClock = details.Q("map-clock");
            yield return AwaitChange(() => details.ClassListContains("open") && mapClock.layout.width > 0);
            Assert.AreEqual(DisplayStyle.Flex, details.Q("target-key").resolvedStyle.display);
            Assert.AreEqual(LabelSign.Magnet, mapClock.Q<OrbitBead>(className: "prefix").Sign);
            Assert.AreEqual(LabelSign.Timer, mapClock.Query<OrbitBead>().Last().Sign);
            Assert.That(mapClock.Q<Label>(className: "whole").text, Does.Match(@"^\d+$"));
            Assert.AreEqual(":", mapClock.Q<Label>(className: "separator").text);
            Assert.That(mapClock.Q<Label>(className: "fraction").text, Does.Match(@"^\d{2}$"));
            text.Use(text.Set.Find("fr"));
            yield return AwaitChange(() => details.Q("pe").Q<Label>(className: "separator").text == ",");
            Assert.AreEqual("Pe", details.Q("pe").Q<Label>(className: "bead").text);
            Assert.AreEqual("Ap", details.Q("ap").Q<Label>(className: "bead").text);
            Assert.AreEqual("Cible", details.Q<Label>("target").text);
            Assert.AreEqual("À l’ombre", details.Q<Label>("shadow-key").text);
            text.Use(text.Source);
            yield return TestClock.Trip(15, () => !manager.GetComponentData<OrbitTransfer>(ship).Burning);
            yield return AwaitChange(() => status.text.StartsWith("Matching orbit · "));
            Assert.IsTrue(current.loop);
            Submit(simulation.Q<Button>("speed-120"));
            yield return AwaitChange(() => clock.GetSingleton<GameDynamics>().Speed == 120);
            Assert.AreEqual(44, MaximumRadius(current), 0.01);
            CheckOrbitExposure(manager, ship, current);
            yield return CheckCameraLock(manager, ship, camera);
            judged |= CheckPanels(manager, ship, true);
            Assert.IsTrue(judged, "The Sun was in line with the wings both times, so this says nothing");
            Submit(simulation.Q<Button>("speed-20"));
            yield return TestClock.Trip(15, () => manager.GetComponentData<OrbitTransfer>(ship).Circularizing);
            CheckPanels(manager, ship, false);
            StringAssert.StartsWith("Matching orbit · ", status.text);
            Assert.AreEqual(0, balance.GetSingleton<GameResources>().Cash);
            Submit(simulation.Q<Button>("speed-1"));
            var source = manager.GetComponentData<GarbageSpawnControl>(order.Target);
            Assert.AreEqual(order.Target, manager.GetComponentData<Parent>(source.Station).Value);
            var first = manager.GetBuffer<GarbageInstanceEntry>(order.Target)[0].Entity;
            yield return TestClock.Trip(15, () => manager.GetComponentData<ShipCargo>(ship).Count > 0);
            Assert.AreEqual(0, balance.GetSingleton<GameResources>().Cash);
            yield return AwaitChange(() => current.loop && !marker.enabled);
            Assert.IsFalse(target.enabled);
            yield return AwaitChange(() => details.Q<Label>("arrival-time").text == "Orbit matched");
            StringAssert.StartsWith("Collecting · ", status.text);
            CheckPanels(manager, ship, false);
            for (var i = 0; i < current.positionCount; i++)
            {
                Assert.AreEqual(44, current.GetPosition(i).magnitude, 0.001f);
            }
            // Parent cleanup follows the end-of-simulation destruction command.
            yield return AwaitChange(() => !manager.Exists(first));
            yield return CheckUnselectedPickup(manager, ship, panel, simulation, cash);
            // It would stay until the hold is full, and can leave for the buyer at any time. The rest needs it idle with room left.
            yield return AwaitChange(() => panel.Q<Button>("sell").enabledSelf);
            order = manager.GetComponentData<Collector>(ship);
            var pocket = order.Target;
            var bridge = manager.World.GetExistingSystemManaged<SalvageHudSystem>();
            Assert.IsTrue(bridge.TryOrderBlock(OrderAction.Collect, out var here, pocket) && here == OrderBlock.Busy, "It is collecting here already");
            Assert.IsTrue(button.enabledSelf, "Another pocket would do");
            order.Finish();
            manager.SetComponentData(ship, order);
            var aboard = manager.GetComponentData<ShipCargo>(ship);
            aboard.Count = math.min(aboard.Count, 20);
            manager.SetComponentData(ship, aboard);
            yield return AwaitChange(() => button.enabledSelf && panel.Q<Button>("sell").enabledSelf);
            yield return null;
            var loadedTrack = CheckMeterAlignment(panel);
            Assert.AreEqual(emptyTrack.xMin, loadedTrack.xMin, 0.01f);
            Assert.AreEqual(emptyTrack.width, loadedTrack.width, 0.01f);
            var fuel = manager.GetComponentData<ShipFuel>(ship);
            var spent = manager.GetComponentData<ShipWeight>(ship).Spent(flight.TotalDeltaV, 0, fuel.Capacity);
            Assert.AreEqual(fuel.Capacity - spent, fuel.Remaining, 1e-8);
            Assert.AreEqual("76%", percent.text);
            Assert.AreEqual($"${balance.GetSingleton<GameResources>().Cash}", cash.text);
            Assert.AreEqual(DisplayStyle.Flex, details.resolvedStyle.display);
            Assert.IsTrue(details.ClassListContains("open"), "Without a ship it is gone, and with one it is back as it was left");
            var orbit = manager.GetComponentData<Orbiter>(ship);
            var station = manager.GetComponentData<Orbiter>(pocket);
            Assert.AreEqual(station.Radius, orbit.Radius, 0.0001);
            Assert.AreEqual(station.Time, orbit.Time, 1e-7);
            var patch = manager.GetComponentData<GarbagePatch>(pocket);
            Assert.Greater(math.cos(orbit.CurrentAngle - station.CurrentAngle - patch.PocketAngle), 0.999999);
            var center = math.transform(manager.GetComponentData<LocalToWorld>(pocket).Value, patch.PocketCenter);
            Assert.Less(math.distance(center, manager.GetComponentData<LocalToWorld>(ship).Position), 0.01f);
            Assert.IsTrue(current.enabled && !target.enabled && !marker.enabled);
            Assert.AreEqual(44f, current.GetPosition(0).magnitude, 0.01f);
            yield return CheckSelection(manager, ship, current, target, panel, cash);
            yield return CheckSale(manager, ship, panel, simulation, cash);
            yield return CheckEclipse(manager, ship, panel);
        }

        private static Rect CheckMeterAlignment(VisualElement panel)
        {
            var track = panel.Q("fuel-fill").parent.worldBound;
            Assert.Greater(track.width, 0);
            foreach (var name in new[] { "energy-fill", "cargo-fill" })
            {
                var other = panel.Q(name).parent.worldBound;
                Assert.AreEqual(track.xMin, other.xMin, 0.01f, name);
                Assert.AreEqual(track.xMax, other.xMax, 0.01f, name);
            }
            return track;
        }

        // Says whether the Sun stood where open panels can be checked against it.
        private static bool CheckPanels(EntityManager manager, Entity ship, bool open)
        {
            Assert.AreEqual(open ? 1f : 0f, manager.GetComponentData<ShipEnergy>(ship).Deployment);
            using var query = manager.CreateEntityQuery(typeof(SolarLeaf), typeof(LocalTransform), typeof(ClaySunlight));
            using var leaves = query.ToEntityArray(Allocator.Temp);
            Assert.AreEqual(8, leaves.Length);
            using var lights = manager.CreateEntityQuery(typeof(Sunlight));
            var light = manager.GetComponentData<LocalToWorld>(lights.GetSingletonEntity()).Position;
            var direction = math.normalize(light - manager.GetComponentData<LocalToWorld>(ship).Position);
            var judged = false;
            foreach (var entity in leaves)
            {
                var leaf = manager.GetComponentData<SolarLeaf>(entity);
                var pose = manager.GetComponentData<LocalTransform>(entity);
                Assert.AreEqual(ship, leaf.Ship);
                if (open)
                {
                    judged |= AssertRolledToSun(manager.GetComponentData<LocalToWorld>(entity), direction, 0.9999f);
                    Assert.AreEqual((leaf.Index + 0.5f) * leaf.Pitch, math.length(pose.Position), 0.001);
                }
                else
                {
                    var sign = (leaf.Index & 1) == 0 ? 1 : -1;
                    Assert.AreEqual(sign * math.sin(math.radians(77f)), pose.Forward().y, 0.001);
                    Assert.AreEqual(sign * pose.Forward().y * leaf.Pitch / 2, pose.Position.y, 0.001);
                }
            }
            return judged;
        }

        private static IEnumerator CheckCameraLock(EntityManager manager, Entity ship, Camera camera)
        {
            var world = manager.World;
            var presentation = world.GetExistingSystemManaged<PresentationSystemGroup>();
            var probe = world.CreateSystemManaged<CameraLockProbe>();
            probe.Ship = ship;
            probe.Pivot = camera.transform.parent;
            presentation.AddSystemToUpdateList(probe);
            try
            {
                yield return TestClock.Trip(15, () => manager.GetComponentData<OrbitTransfer>(ship).Remaining < 100);
                Assert.Greater(probe.Frames, 1, "Expected multiple frames during the 120× transfer");
                Assert.Less(probe.Drift, 0.0001f, $"Camera pivot lagged the ship over {probe.Frames} frames");
            }
            finally
            {
                presentation.RemoveSystemFromUpdateList(probe);
                presentation.SortSystems();
                world.DestroySystemManaged(probe);
            }
        }

        private static IEnumerator CheckEclipse(EntityManager manager, Entity ship, VisualElement panel)
        {
            var earth = manager.GetComponentData<OrbiterPoint>(ship).Body;
            var sun = manager.GetComponentData<OrbiterPoint>(earth).Body;
            Assert.AreEqual(17, manager.GetComponentData<ShadowCaster>(earth).Radius, 0.001);
            Assert.AreEqual(1400, manager.GetComponentData<Sunlight>(sun).Range);
            var battery = manager.GetComponentData<ShipEnergy>(ship);
            Assert.AreEqual(180, battery.Capacity);
            battery.Remaining = 0.1;
            manager.SetComponentData(ship, battery);
            var angle = manager.GetComponentData<Orbiter>(earth).CurrentAngle;
            manager.SetComponentData(ship, new Orbiter(26, angle));
            var button = panel.Q<Button>("collect");
            var energy = panel.Q("energy");
            var label = energy.Q<Label>("energy-value");
            yield return AwaitChange(() => label.text == "0%" && !button.enabledSelf);
            Assert.AreEqual("In orbit", panel.Q<Label>("status").text);
            Assert.IsTrue(panel.Q("ship-state").ClassListContains("warning"), "The idle ship keeps only its badge");
            Assert.AreEqual("Shadow", energy.tooltip);
            CheckShipLighting(manager, ship, earth, sun, true);
            var eclipse = energy.Q(className: "reading-shadow");
            Assert.IsNotNull(eclipse.resolvedStyle.backgroundImage.texture);
            yield return AwaitChange(() => energy.Q(className: "reading-sun").style.opacity.value < 0.001f);
            Assert.AreEqual(1, eclipse.style.opacity.value);
            Submit(button);
            Assert.IsFalse(manager.GetComponentData<CollectRequest>(ship).Pending);
            manager.SetComponentData(ship, new Orbiter(26, angle + math.PI_DBL));
            yield return AwaitChange(() => button.enabledSelf && energy.tooltip == "Sunlight");
            Assert.AreNotEqual("0%", label.text);
            yield return AwaitChange(() => eclipse.style.opacity.value < 0.001f);
            Assert.AreEqual(1, energy.Q(className: "reading-sun").style.opacity.value);
            CheckShipLighting(manager, ship, earth, sun, false);
            Assert.AreEqual(CollectionPhase.Idle, manager.GetComponentData<Collector>(ship).Phase);
            var line = GameObject.Find("Current orbit").GetComponent<LineRenderer>();
            var original = manager.GetComponentData<Sunlight>(sun);
            battery.Remaining = 90;
            manager.SetComponentData(ship, battery);
            manager.SetComponentData(sun, new Sunlight { Range = 1 });
            yield return AwaitChange(() => energy.tooltip == "Shadow");
            Assert.IsTrue(button.enabledSelf, "Exposure can change before the battery empties");
            foreach (var sample in ReadExposure(line).GetPixels32())
            {
                Assert.AreEqual(0, sample.r);
            }
            manager.SetComponentData(sun, original);
            yield return AwaitChange(() => energy.tooltip == "Sunlight");
            CheckOrbitExposure(manager, ship, line);
            var arrow = GameObject.Find("Direction of travel").GetComponent<LineRenderer>();
            var properties = new MaterialPropertyBlock();
            manager.SetEnabled(sun, false);
            yield return null;
            yield return null;
            arrow.GetPropertyBlock(properties);
            var shadow = properties.GetColor("_Tint");
            Assert.Greater(shadow.b, shadow.g);
            Assert.AreEqual("Shadow", energy.tooltip);
            manager.SetEnabled(sun, true);
            yield return AwaitChange(() => energy.tooltip == "Sunlight");
            arrow.GetPropertyBlock(properties);
            Assert.Greater(properties.GetColor("_Tint").g, shadow.g);
        }

        private static Texture2D ReadExposure(LineRenderer line)
        {
            var properties = new MaterialPropertyBlock();
            line.GetPropertyBlock(properties);
            var texture = properties.GetTexture("_Exposure") as Texture2D;
            Assert.IsNotNull(texture);
            Assert.AreEqual(line.positionCount, texture.width);
            Assert.AreEqual(LineTextureMode.DistributePerSegment, line.textureMode);
            return texture;
        }

        private static void CheckOrbitExposure(EntityManager manager, Entity ship, LineRenderer line)
        {
            var earth = manager.GetComponentData<OrbiterPoint>(ship).Body;
            var sun = manager.GetComponentData<OrbiterPoint>(earth).Body;
            var center = manager.GetComponentData<LocalToWorld>(earth).Position;
            var source = manager.GetComponentData<LocalToWorld>(sun).Position;
            var radius = manager.GetComponentData<ShadowCaster>(earth).Radius;
            var samples = ReadExposure(line).GetPixels32();
            var lit = 0;
            var dark = 0;
            for (var i = 0; i < samples.Length; i++)
            {
                var position = (float3)line.transform.TransformPoint(line.GetPosition(i));
                var ray = math.normalize(source - position);
                var nearest = position + ray * math.max(0, math.dot(center - position, ray));
                if (math.distance(nearest, center) < radius - 0.01f)
                {
                    Assert.AreEqual(0, samples[i].r, $"Sunlight behind Earth at vertex {i}");
                    dark++;
                }
                if (samples[i].r > 0)
                {
                    lit++;
                }
            }
            Assert.Greater(lit, samples.Length / 2);
            Assert.Greater(dark, 10);
        }

        private static void CheckShipLighting(EntityManager manager, Entity ship, Entity earth, Entity sun, bool eclipse)
        {
            var position = manager.GetComponentData<LocalToWorld>(ship).Position;
            var center = manager.GetComponentData<LocalToWorld>(earth).Position;
            var source = manager.GetComponentData<LocalToWorld>(sun).Position;
            using var query = manager.CreateEntityQuery(typeof(ClaySunlight), typeof(ClayOccluder), typeof(LocalToWorld));
            using var meshes = query.ToEntityArray(Allocator.Temp);
            var foundShip = false;
            var foundEarth = false;
            foreach (var mesh in meshes)
            {
                var location = manager.GetComponentData<LocalToWorld>(mesh).Position;
                var light = manager.GetComponentData<ClaySunlight>(mesh).Value;
                if (math.distance(location, center) < 0.01f)
                {
                    Assert.AreEqual(2, light.w, "Earth needs a day/night horizon");
                    foundEarth = true;
                }
                if (math.distance(location, position) < 0.75f)
                {
                    Assert.AreEqual(new float4(source, 1), light);
                    var blocker = manager.GetComponentData<ClayOccluder>(mesh).Value;
                    Assert.AreEqual(eclipse ? new float4(center, 17) : float4.zero, blocker);
                    foundShip = true;
                }
            }
            Assert.IsTrue(foundEarth && foundShip, "Earth and Mochi must both use orbital lighting");
        }

        private static IEnumerator CheckUnselectedPickup(EntityManager manager, Entity ship, VisualElement panel,
            VisualElement simulation, Label cash)
        {
            using var query = manager.CreateEntityQuery(typeof(ShipSelection));
            using var clock = manager.CreateEntityQuery(typeof(GameDynamics));
            var selection = query.GetSingletonEntity();
            manager.SetComponentData(selection, default(ShipSelection));
            yield return AwaitChange(() => panel.resolvedStyle.display == DisplayStyle.None);
            Assert.AreEqual(DisplayStyle.None, panel.parent.Q("orbit-panel").resolvedStyle.display);
            Assert.AreEqual(DisplayStyle.Flex, simulation.resolvedStyle.display);
            Assert.AreEqual(DisplayStyle.Flex, cash.parent.resolvedStyle.display);
            var previous = manager.GetComponentData<ShipCargo>(ship).Count;
            Submit(simulation.Q<Button>("speed-20"));
            yield return TestClock.Trip(15, () => clock.GetSingleton<GameDynamics>().Speed == 20 &&
                manager.GetComponentData<ShipCargo>(ship).Count > previous);
            Assert.AreEqual("$0", cash.text);
            Assert.AreEqual(DisplayStyle.None, panel.resolvedStyle.display);
            yield return null;
            Assert.LessOrEqual(cash.worldBound.xMax, cash.parent.worldBound.xMax);
            Assert.LessOrEqual(cash.worldBound.yMax, cash.parent.worldBound.yMax);
            Submit(simulation.Q<Button>("speed-1"));
            manager.SetComponentData(selection, new ShipSelection { Ship = ship });
        }

        private static IEnumerator CheckSale(EntityManager manager, Entity ship, VisualElement panel,
            VisualElement simulation, Label cash)
        {
            var count = manager.GetComponentData<ShipCargo>(ship).Count;
            Assert.AreEqual($"{count}/24", panel.Q<Label>("cargo-value").text);
            Assert.AreEqual("$0", cash.text);
            var sell = panel.Q<Button>("sell");
            Order(panel, "sell");
            yield return AwaitChange(() => manager.GetComponentData<OrbitTransfer>(ship).Remaining > 0);
            StringAssert.StartsWith("To buyer · ", panel.Q<Label>("status").text);
            Assert.IsFalse(sell.enabledSelf);
            Assert.AreEqual(count, manager.GetComponentData<ShipCargo>(ship).Count);
            Submit(simulation.Q<Button>("speed-120"));
            yield return TestClock.Trip(15, () => cash.text == $"${count * 10}");
            Submit(simulation.Q<Button>("speed-1"));
            Assert.AreEqual("0/24", panel.Q<Label>("cargo-value").text);
            Assert.IsFalse(sell.enabledSelf);
        }

        private static float MaximumRadius(LineRenderer line)
        {
            var maximum = 0f;
            for (var i = 0; i < line.positionCount; i++)
            {
                maximum = Mathf.Max(maximum, line.GetPosition(i).magnitude);
            }
            return maximum;
        }

        private static void CheckLineStyles(LineRenderer current, LineRenderer target)
        {
            Assert.AreEqual("SpaceJunkyard/Orbit Guide", current.sharedMaterial.shader.name);
            Assert.AreSame(current.sharedMaterial, target.sharedMaterial);
            var properties = new MaterialPropertyBlock();
            current.GetPropertyBlock(properties);
            Assert.AreEqual(1f, properties.GetFloat("_Dashed"));
            var orbit = properties.GetColor("_Tint");
            orbit.a = 1;
            Assert.AreEqual(PaletteTests.Named("orbit"), (Color32)orbit);
            target.GetPropertyBlock(properties);
            Assert.AreEqual(0f, properties.GetFloat("_Dashed"));
            var destination = properties.GetColor("_Tint");
            destination.a = 1;
            Assert.AreEqual(PaletteTests.Named("target"), (Color32)destination);
        }

        // The command, and then the arrow of the first station that the ship can go to.
        internal static void Order(VisualElement flight, string command)
        {
            Submit(flight.Q<Button>(command));
            var row = flight.Query<StationListRow>().ToList().Find(each => each.style.display != DisplayStyle.None && each.Send.enabledSelf);
            Assert.IsNotNull(row, $"{command}: nowhere to go");
            Submit(row.Send);
        }

        // What is written on it.
        internal static string Word(VisualElement flight, string command)
        {
            return flight.Q(command).Q<Label>().text;
        }

        internal static void Submit(Button button)
        {
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        private static IEnumerator CheckSelection(EntityManager manager, Entity original, LineRenderer current,
            LineRenderer target, VisualElement panel, Label cash)
        {
            using var query = manager.CreateEntityQuery(typeof(ShipSelection));
            var selection = query.GetSingletonEntity();
            var tracker = manager.World.GetExistingSystemManaged<CameraTrackerSystem>();
            var button = panel.Q<Button>("collect");
            var percent = panel.Q<Label>("fuel-value");
            var earnings = cash.text;
            Assert.AreEqual(original, manager.GetComponentData<ShipSelection>(selection).Ship);
            var second = manager.CreateEntity(typeof(LocalTransform), typeof(LocalToWorld), typeof(OrbitTransfer),
                typeof(CollectRequest));
            manager.SetComponentData(second, LocalTransform.Identity);
            manager.AddComponentData(second, new Orbiter(26));
            manager.AddComponentData(second, manager.GetComponentData<OrbiterPoint>(original));
            manager.AddComponentData(second, manager.GetComponentData<Collector>(original));
            manager.AddComponentData(second, new ShipFuel(0.15));
            manager.AddComponentData(second, manager.GetComponentData<ShipWeight>(original));
            manager.AddComponentData(second, new ShipCargo { Capacity = 9 });
            manager.AddComponentData(second, new ShipEnergy(180, 2, 1));
            var longName = new string('W', 60);
            manager.AddComponentData(second, new ShipName { Value = new FixedString64Bytes(longName) });
            var map = panel.parent.Q("orbit-panel");
            manager.SetComponentData(selection, new ShipSelection { Ship = second });
            yield return AwaitChange(() => tracker.TrackedEntity == second && current.GetPosition(0).magnitude < 27);
            Assert.AreEqual("100%", percent.text);
            Assert.AreEqual("0/9", panel.Q<Label>("cargo-value").text);
            Assert.IsFalse(panel.Q<Button>("sell").enabledSelf);
            yield return null;
            var name = panel.Q<Label>("ship-name");
            Assert.AreEqual(longName, name.text);
            Assert.Less(panel.worldBound.xMax, panel.parent.Q("simulation-panel").worldBound.xMin);
            Assert.IsTrue(name.isElided);
            Assert.IsTrue(map.ClassListContains("open"), "Open for the next ship too");
            Assert.AreEqual(earnings, cash.text);
            Order(panel, "collect");
            yield return AwaitChange(() => target.enabled && manager.GetComponentData<Collector>(second).Target != Entity.Null);
            Assert.AreEqual(Entity.Null, manager.GetComponentData<Collector>(original).Target);
            // Only the test disables a ship mid-flight. Its pocket must stop for the same two frames.
            var bridge = manager.World.GetExistingSystemManaged<SalvageHudSystem>();
            var anchor = manager.GetComponentData<Collector>(second).Target;
            var pocketTime = manager.GetComponentData<Orbiter>(anchor).Time;
            bridge.RequestPause(true);
            manager.SetEnabled(second, false);
            yield return null;
            yield return null;
            Assert.IsFalse(current.enabled || target.enabled || button.enabledSelf);
            Assert.AreEqual(DisplayStyle.None, panel.style.display.value);
            Assert.AreEqual(DisplayStyle.None, map.style.display.value, "No ship, no orbit");
            Assert.AreEqual(earnings, cash.text);
            Assert.AreEqual(Entity.Null, tracker.TrackedEntity);
            Assert.AreEqual(pocketTime, manager.GetComponentData<Orbiter>(anchor).Time);
            manager.SetEnabled(second, true);
            bridge.RequestPause(false);
            yield return AwaitChange(() => current.enabled && tracker.TrackedEntity == second);
            Assert.AreEqual(anchor, manager.GetComponentData<Collector>(second).Target);
            Assert.IsTrue(target.enabled, $"Expected the same rendezvous after reactivation, got {bridge.Trip.Phase}");
            manager.SetComponentData(selection, default(ShipSelection));
            yield return AwaitChange(() => !current.enabled && !target.enabled && tracker.TrackedEntity == Entity.Null);
            manager.SetComponentData(selection, new ShipSelection { Ship = original });
            yield return AwaitChange(() => current.enabled && button.enabledSelf && tracker.TrackedEntity == original);
            Assert.AreEqual("76%", percent.text);
            Assert.IsFalse(target.enabled);
            Assert.AreEqual(44f, current.GetPosition(0).magnitude, 0.01f);
            manager.DestroyEntity(second);
        }

        [UnityTearDown]
        public IEnumerator ExitSimulation()
        {
            if (Application.isPlaying)
            {
                Time.timeScale = 1;
                yield return new ExitPlayMode();
            }
        }

        private static IEnumerator WithInput(System.Func<Keyboard, Mouse, IEnumerator> check)
        {
            // Batch mode has no focused Game view to receive simulated keyboard and mouse events.
            var settings = InputSystem.settings;
            var background = settings.backgroundBehavior;
            var routing = settings.editorInputBehaviorInPlayMode;
            Keyboard keyboard = null;
            Mouse mouse = null;
            try
            {
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                settings.editorInputBehaviorInPlayMode =
                    InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                keyboard = InputSystem.AddDevice<Keyboard>();
                mouse = InputSystem.AddDevice<Mouse>();
                yield return check(keyboard, mouse);
            }
            finally
            {
                if (mouse != null)
                {
                    InputSystem.RemoveDevice(mouse);
                }
                if (keyboard != null)
                {
                    InputSystem.RemoveDevice(keyboard);
                }
                settings.backgroundBehavior = background;
                settings.editorInputBehaviorInPlayMode = routing;
            }
        }

        private static IEnumerator CheckStudy(Keyboard keyboard, Mouse mouse)
        {
            var ship = GameObject.Find("Mochi").transform;
            var cabin = ship.Find("Flight deck");
            var engine = ship.Find("Port motor");
            var orbit = GameObject.Find("Orbit");
            var material = cabin.GetComponent<MeshRenderer>().sharedMaterial;
            Assert.AreEqual("SpaceJunkyard/Pressed Clay", material.shader.name);
            Assert.IsTrue(material.shader.isSupported);
            Assert.IsNotNull(material.GetTexture("_Impressions"));
            yield return CheckTurntable(ship, keyboard, mouse);
            yield return PressKey(keyboard, Key.Space, () => cabin.localPosition.magnitude > 1.8f);
            Assert.Greater(engine.localPosition.magnitude, 1);
            Assert.IsFalse(orbit.activeSelf);
            yield return PressKey(keyboard, Key.Space, () => cabin.localPosition.Equals(Vector3.zero));
            Assert.AreEqual(Vector3.zero, engine.localPosition);
            Assert.IsTrue(orbit.activeSelf);
        }

        private static IEnumerator CheckWorkshop(Keyboard keyboard, Mouse mouse)
        {
            var mesh = GameObject.Find("SDF shell").GetComponent<MeshFilter>().sharedMesh;
            yield return AwaitChange(() => mesh.vertexCount > 0);
            Assert.AreEqual(1, CountSurfaces(mesh));
            var start = new Vector3(0.55f, -0.13f, -1.84f);
            var away = new Vector3(-0.5f, -0.13f, -2.6f);
            yield return Drag(mouse, start, away);
            yield return AwaitChange(() => mesh.bounds.min.z < -3.1f);
            Assert.AreEqual(2, CountSurfaces(mesh));

            // Leave a small gap. Only the smooth union can bridge it at this new location.
            yield return Drag(mouse, away, new Vector3(-0.75f, -0.13f, -2.04f));
            yield return AwaitChange(() => mesh.bounds.min.z > -2.8f);
            Assert.AreEqual(1, CountSurfaces(mesh));
            // The lighter mesh of the same shape may still arrive, so wait for the shape itself.
            yield return PressKey(keyboard, Key.Space, () => CountSurfaces(mesh) == 2);

            var tank = new MouseState { position = Camera.main.WorldToScreenPoint(Vector3.right * 2.7f) };
            InputSystem.QueueStateEvent(mouse, tank);
            yield return PressKey(keyboard, Key.Digit2, () => mesh.bounds.max.x > 3.4f);
            Assert.AreEqual(2, CountSurfaces(mesh));
            InputSystem.QueueStateEvent(mouse, tank.WithButton(MouseButton.Right));
            yield return null;
            InputSystem.QueueStateEvent(mouse, tank.WithButton(MouseButton.Right, false));
            yield return AwaitChange(() => mesh.bounds.max.x < 2.1f);
            Assert.AreEqual(2, CountSurfaces(mesh));
        }

        private static IEnumerator CheckTouch(Keyboard keyboard, Mouse mouse)
        {
            var camera = Camera.main;
            var mesh = GameObject.Find("SDF shell").GetComponent<MeshFilter>().sharedMesh;
            yield return AwaitChange(() => mesh.vertexCount > 0);
            Assert.AreEqual(6, camera.GetComponent<UIDocument>().rootVisualElement.Q("touch-controls").childCount);
            var size = camera.orthographicSize;
            yield return Pinch(camera, 0.05f, 0.3f, () => camera.orthographicSize < 0.6f * size);
            yield return Pinch(camera, 0.3f, 0.05f, () => camera.orthographicSize > 1.3f * size);
            var screen = Touchscreen.current;
            var start = camera.WorldToScreenPoint(new Vector3(0.55f, -0.13f, -1.84f));
            var end = camera.WorldToScreenPoint(new Vector3(-0.5f, -0.13f, -2.6f));
            Touch(screen, 3, TouchPhase.Began, start);
            yield return null;
            Touch(screen, 3, TouchPhase.Moved, end);
            yield return null;
            Touch(screen, 3, TouchPhase.Ended, end);
            yield return AwaitChange(() => mesh.bounds.min.z < -3.1f);
        }

        // Two fingers move evenly from the middle, by shares of the width of the screen.
        private static IEnumerator Pinch(Camera camera, float from, float to, System.Func<bool> done,
            [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        {
            var screen = Touchscreen.current;
            var center = new Vector2(camera.pixelWidth, camera.pixelHeight) * 0.5f;
            var across = Vector2.right * camera.pixelWidth;
            Touch(screen, 1, TouchPhase.Began, center - from * across);
            Touch(screen, 2, TouchPhase.Began, center + from * across);
            yield return null;
            Touch(screen, 1, TouchPhase.Moved, center - to * across);
            Touch(screen, 2, TouchPhase.Moved, center + to * across);
            yield return AwaitChange(done, file, line);
            Touch(screen, 1, TouchPhase.Ended, center - to * across);
            yield return null;
            Touch(screen, 2, TouchPhase.Ended, center + to * across);
            yield return null;
        }

        private static void Touch(Touchscreen screen, int id, TouchPhase phase, Vector2 position)
        {
            InputSystem.QueueStateEvent(screen, new TouchState { touchId = id, phase = phase, position = position });
        }

        private static IEnumerator Drag(Mouse mouse, Vector3 start, Vector3 end)
        {
            var camera = Camera.main;
            var state = new MouseState { position = camera.WorldToScreenPoint(start) };
            InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left));
            yield return null;
            state.position = camera.WorldToScreenPoint(end);
            InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left, false));
            yield return null;
        }

        private static int CountSurfaces(Mesh mesh)
        {
            // Count connected components from triangle indices, independent of renderer count.
            var roots = new int[mesh.vertexCount];
            for (var i = 0; i < roots.Length; i++)
            {
                roots[i] = i;
            }

            var indices = mesh.triangles;
            for (var i = 0; i < indices.Length; i += 3)
            {
                var root = Root(roots, indices[i]);
                roots[Root(roots, indices[i + 1])] = root;
                roots[Root(roots, indices[i + 2])] = root;
            }
            var count = 0;
            for (var i = 0; i < roots.Length; i++)
            {
                if (roots[i] == i)
                {
                    count++;
                }
            }
            return count;
        }

        private static int Root(int[] roots, int index)
        {
            while (roots[index] != index)
            {
                roots[index] = roots[roots[index]];
                index = roots[index];
            }
            return index;
        }

        private static IEnumerator CheckTurntable(Transform ship, Keyboard keyboard, Mouse mouse)
        {
            yield return null;
            var camera = Camera.main;
            var size = camera.orthographicSize;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.RightArrow));
            InputSystem.QueueStateEvent(mouse, new MouseState { scroll = Vector2.up * 120 });
            yield return null;
            yield return null;
            Assert.AreNotEqual(Quaternion.identity, ship.localRotation);
            Assert.Less(camera.orthographicSize, size);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.R));
            yield return null;
            yield return null;
            Assert.AreEqual(Quaternion.identity, ship.localRotation);
            Assert.AreEqual(size, camera.orthographicSize);
        }

        private static IEnumerator PressKey(Keyboard keyboard, Key key, System.Func<bool> done,
            [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return AwaitChange(done, file, line);
        }

        // In real time, for panels, clay and scenes. What hangs on the clock of the game waits with TestClock.Trip.
        internal static IEnumerator AwaitChange(System.Func<bool> done, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        {
            return Patience.Until(15, done, file, line);
        }

        // Open panels only roll about their arm, so the blue faces look to the Sun as far as it stands beside the arm.
        // Close to the arm they rest, and soon after they may still be rolling over. Says whether there was anything to check.
        internal static bool AssertRolledToSun(LocalToWorld panel, float3 direction, float least)
        {
            var across = direction - math.project(direction, panel.Forward);
            if (math.length(across) <= 0.2f)
            {
                return false;
            }
            Assert.Greater(math.dot(math.normalize(panel.Up), math.normalize(across)), least, "A turned mount must still face the Sun");
            return true;
        }

        // The messages in the design panel, a line for each.
        internal static string Words(VisualElement yard)
        {
            return string.Join("\n", yard.Query<RoleText>(className: "words").ToList().Select(words => words.Words).Where(text => text != ""));
        }

        internal static void UseDraftFolder(Shipyard yard, ref string folder)
        {
            folder ??= Path.Combine(Path.GetTempPath(), "sj-yard-" + System.Guid.NewGuid().ToString("N"));
            yard.DraftPath = Path.Combine(folder, Path.GetFileName(yard.DraftPath));
        }

        internal static void RemoveDraftFolder(ref string folder)
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
            folder = null;
        }
    }
}
