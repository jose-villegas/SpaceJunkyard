using System;
using System.Collections.Generic;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    public class ShipLaunchTests
    {
        private const int Funds = 1000;

        [Test]
        public void ReferenceAndItsUpgradesAreReadyToFly()
        {
            AssertReady(ShipBlueprintTests.Mochi());
            AssertReady(ShipBlueprintTests.Mochi("hold.large"));
            AssertReady(Traveller());
            var crisp = ShipBlueprintTests.Mochi();
            crisp.Blend = 0;
            AssertReady(crisp);
        }

        [TestCase(1, 1)]
        [TestCase(1, 2)]
        [TestCase(2, 1)]
        [TestCase(2, 2)]
        public void EveryAffordableDriveAndTankFinishesAFirstTrip(int boosters, int tanks)
        {
            var blueprint = ShipBlueprintTests.Mochi();
            blueprint.Parts.RemoveAll(part => part.Id is "drive.booster" or "tank.standard");
            for (var i = 0; i < boosters + tanks; i++)
            {
                blueprint.Parts.Add(Part(i < boosters ? "drive.booster" : "tank.standard", default));
            }
            Assert.IsTrue(FirstTrip.CanFinish(ShipBlueprintTests.Derive(blueprint)));
        }

        [Test]
        public void OnlyAShipThatCannotReachADepotIsStranded()
        {
            var specs = ShipBlueprintTests.Derive(ShipBlueprintTests.Mochi());
            specs.FuelCapacity = 0.037f;
            Assert.IsFalse(FirstTrip.CanFinish(specs), "Cannot even reach the ring");
            specs.FuelCapacity = 0.0375f;
            Assert.IsTrue(FirstTrip.CanFinish(specs), "Refuels on the way");
            specs.FuelCapacity = 0.15f;
            Assert.IsTrue(FirstTrip.CanFinish(specs));
            var inspection = ShipInspection.Of(ShipBlueprintTests.Mochi(), new ShipSpecs
            {
                BurnSeconds = 8, FuelCapacity = 0.037f, EnergyCapacity = 180, SolarChargePerSecond = 2,
                ShadowDrainPerSecond = 1, SecondsPerPiece = 0.3f, CargoCapacity = 24, PanelFoldSeconds = 8
            }, Funds);
            Assert.IsTrue(inspection.Stranded);
            Assert.IsFalse(inspection.Ready);
        }

        [Test]
        public void FloatingPartsAndWhateverLeansOnThemAreLoose()
        {
            var ship = ShipBlueprintTests.Mochi();
            var tank = ship.Parts.FindIndex(part => part.Id == "tank.standard");
            ship.Parts[tank].Position = new Vector3(-2.6f, 0.4f, 2.7f);
            Assert.AreEqual(1u << tank, Inspect(ship).Loose);
            Assert.IsFalse(Inspect(ship).Ready);

            ship.Parts.Add(Part("hold.standard", new Vector3(-1.9f, 0.4f, 2.7f)));
            Assert.AreEqual(1u << tank | 1u << ship.Parts.Count - 1, Inspect(ship).Loose);

            // A chain back to the hull holds both, whatever the order they were added in.
            ship.Parts.RemoveAll(part => part.Id == "drive.booster");
            tank = ship.Parts.FindIndex(part => part.Id == "tank.standard");
            ship.Parts[tank].Position = new Vector3(-0.2f, -0.2f, 2.6f);
            ship.Parts[^1].Position = new Vector3(-0.2f, -0.2f, 1.7f);
            Assert.AreEqual(0u, Inspect(ship).Loose);
        }

        [Test]
        public void SoftClayBridgesASmallGapButCrispClayDoesNot()
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id == "drive.booster");
            var tank = ship.Parts.FindIndex(part => part.Id == "tank.standard");
            // The hull ends at z 1.27 and the tank is 0.55 thick.
            ship.Parts[tank].Position = new Vector3(-0.9f, -0.14f, 1.27f + 0.55f + 0.15f);
            Assert.AreEqual(0u, Inspect(ship).Loose);
            ship.Blend = 0;
            Assert.AreEqual(1u << tank, Inspect(ship).Loose);
        }

        [Test]
        public void LooseWingsAreReportedAndHoldNothingUp()
        {
            var ship = ShipBlueprintTests.Mochi();
            var wings = ship.Parts.FindIndex(part => part.Id == "solar.wings");
            ship.Parts[wings].Position = new Vector3(2.7f, 0.75f, 2.7f);
            Assert.AreNotEqual(0u, Inspect(ship).Loose & 1u << wings);
        }

        [Test]
        public void SolarPanelsNeedClearSpace()
        {
            var ship = ShipBlueprintTests.Mochi();
            Assert.IsFalse(Inspect(ship).WingsBlocked);
            var booster = ship.Parts.FindIndex(part => part.Id == "drive.booster");
            ship.Parts[booster].Position = new Vector3(-0.14f, 0.5f, 2.75f);
            Assert.IsTrue(Inspect(ship).WingsBlocked, "A booster where the panels fold");
            Assert.IsFalse(Inspect(ship).Ready);

            ship = ShipBlueprintTests.Mochi();
            ship.Parts.Add(Part("solar.wings", new Vector3(0.4f, 0.305f, 0)));
            Assert.IsTrue(Inspect(ship).WingsBlocked, "Two sets of panels through each other");
        }

        [Test]
        public void PriceAndMissingPartsAreReported()
        {
            var ship = ShipBlueprintTests.Mochi("hold.large");
            var specs = ShipBlueprintTests.Derive(ship);
            Assert.AreEqual(50, ShipInspection.Of(ship, specs, 900).Over);
            Assert.IsFalse(ShipInspection.Of(ship, specs, 900).Ready);
            Assert.IsTrue(ShipInspection.Of(ship, specs, 950).Ready, "The last dollar may be spent");
            ship.Parts.RemoveAll(part => part.Id == "collector.scoop");
            var inspection = Inspect(ship);
            Assert.AreEqual(ShipNeeds.Collector, inspection.Missing);
            Assert.IsFalse(inspection.Ready);
        }

        [Test]
        public void LaunchPaysOnceAndWaitsForTheSceneToProvideAShip()
        {
            using var world = new Unity.Entities.World("Launch");
            var manager = world.EntityManager;
            var clock = world.CreateSystem<GameInitializer>();
            var launches = world.CreateSystem<ShipLaunchSystem>();
            using var money = manager.CreateEntityQuery(typeof(GameResources));
            using var speed = manager.CreateEntityQuery(typeof(GameDynamics));
            // Left over from an earlier game.
            money.SetSingleton(new GameResources { Cash = 5000 });
            speed.GetSingletonRW<GameDynamics>().ValueRW.RequestedSpeed = 120;

            var blueprint = Traveller();
            var specs = ShipBlueprintTests.Derive(blueprint);
            ShipLaunch.Request(manager, new ShipLaunch { Name = ShipName.From("Old"), Specs = specs, Cash = 1 });
            var request = ShipLaunch.Request(manager, new ShipLaunch
            {
                Name = ShipName.From(blueprint.Name), Specs = specs, Cash = 75
            });
            Tick(world, clock, launches);
            Assert.AreEqual(75, money.GetSingleton<GameResources>().Cash);
            Assert.AreEqual(1, speed.GetSingleton<GameDynamics>().RequestedSpeed);
            Assert.AreEqual(Entity.Null, manager.GetComponentData<ShipLaunch>(request).Ship);

            // Money earned before the ship appears must survive.
            money.SetSingleton(new GameResources { Cash = 85 });
            var ship = manager.CreateEntity(typeof(LocalToWorld), typeof(Orbiter));
            ShipBlueprintTests.Derive(ShipBlueprintTests.Mochi()).Outfit(manager, ship, "Mochi");
            manager.AddComponentData(manager.CreateEntity(), new ShipSelection { Ship = ship });
            Tick(world, clock, launches);
            Assert.AreEqual(ship, manager.GetComponentData<ShipLaunch>(request).Ship);
            Assert.AreEqual("Traveller", manager.GetComponentData<ShipName>(ship).Value.ToString());
            ShipBlueprintTests.AssertFliesLike(specs, manager, ship);

            manager.SetComponentData(ship, new ShipCargo { Count = 3, Capacity = specs.CargoCapacity });
            Tick(world, clock, launches);
            Assert.AreEqual(85, money.GetSingleton<GameResources>().Cash);
            Assert.AreEqual(3, manager.GetComponentData<ShipCargo>(ship).Count, "Fitted out only once");
        }

        // One booster, two tanks and two holds for $925. Nothing sits where Mochi carries it.
        internal static ShipBlueprint Traveller()
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Name = "Traveller";
            ship.Parts.RemoveAll(part => part.Id != "hull.command");
            ship.Parts.AddRange(new List<ShipPart>
            {
                Part("drive.booster", new Vector3(0.55f, -0.2f, 1.7f), Quaternion.Euler(0, 12, 0)),
                Part("tank.standard", new Vector3(-0.2f, -0.75f, 0)),
                Part("tank.standard", new Vector3(-1.25f, -0.2f, -1.55f)),
                Part("solar.wings", new Vector3(0, 0.36f, 0), Quaternion.Euler(0, 8, 0)),
                Part("collector.scoop", new Vector3(-2.2f, -0.45f, 0)),
                Part("hold.standard", new Vector3(2.1f, -0.14f, 0)),
                Part("hold.standard", new Vector3(0.55f, -0.2f, -1.7f))
            });
            return ship;
        }

        private static ShipPart Part(string id, Vector3 position, Quaternion? rotation = null)
        {
            return new ShipPart { Id = id, Position = position, Rotation = rotation ?? Quaternion.identity };
        }

        private static ShipInspection Inspect(ShipBlueprint blueprint)
        {
            return ShipInspection.Of(blueprint, ShipBlueprintTests.Derive(blueprint), Funds);
        }

        private static void AssertReady(ShipBlueprint blueprint)
        {
            var inspection = Inspect(blueprint);
            Assert.IsTrue(inspection.Ready, $"{blueprint.Name}: missing {inspection.Missing}, over {inspection.Over}, " +
                $"loose {Convert.ToString(inspection.Loose, 2)}, blocked {inspection.WingsBlocked}, " +
                $"stranded {inspection.Stranded}");
        }

        private static void Tick(Unity.Entities.World world, SystemHandle clock, SystemHandle launches)
        {
            world.SetTime(new TimeData(world.Time.ElapsedTime + 0.1, 0.1f));
            clock.Update(world.Unmanaged);
            launches.Update(world.Unmanaged);
        }
    }
}
