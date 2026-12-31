using System;
using System.Collections.Generic;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Models;
using SpaceJunkyard.Presentation.Yard.Checks;
using SpaceJunkyard.Tests.Clay;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace SpaceJunkyard.Tests.Yard.Checks
{
    public class ShipLaunchTests
    {
        private const int Funds = 1000;
        // Distance calculations allowed for one inspection.
        private const int MostWork = 20000;

        [Test]
        public void ReferenceAndItsUpgradesAreReadyToFly()
        {
            AssertReady(ShipBlueprintTests.Mochi());
            AssertReady(ShipBlueprintTests.Mochi("hold.large"));
            AssertReady(Traveller());
            AssertReady(ShipBlueprintTests.Harden(ShipBlueprintTests.Mochi()));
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
            specs.FuelCapacity = 0.0295f;
            Assert.IsFalse(FirstTrip.CanFinish(specs), "Cannot even reach the ring");
            specs.FuelCapacity = 0.0305f;
            Assert.IsFalse(FirstTrip.CanFinish(specs), "Reaches the ring, but no depot after a pickup");
            specs.FuelCapacity = 0.15f;
            Assert.IsTrue(FirstTrip.CanFinish(specs));
            var inspection = Check(ShipBlueprintTests.Mochi(), new ShipSpecs
            {
                Weight = specs.Weight, BurnSeconds = 8, FuelCapacity = 0.0295f, EnergyCapacity = 180, SolarChargePerSecond = 2,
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
            Assert.AreEqual(1u << tank, Inspect(ship).Loose.Mask);
            Assert.IsFalse(Inspect(ship).Ready);

            ship.Parts.Add(Part("hold.standard", new Vector3(-1.9f, 0.4f, 2.7f)));
            Assert.AreEqual(1u << tank | 1u << ship.Parts.Count - 1, Inspect(ship).Loose.Mask);

            // A chain back to the hull holds both, whatever the order they were added in.
            ship.Parts.RemoveAll(part => part.Id == "drive.booster");
            tank = ship.Parts.FindIndex(part => part.Id == "tank.standard");
            ship.Parts[tank].Position = new Vector3(-0.2f, -0.2f, 2.6f);
            ship.Parts[^1].Position = new Vector3(-0.2f, -0.2f, 1.7f);
            Assert.AreEqual(0u, Inspect(ship).Loose.Mask);
        }

        [Test]
        public void SoftClayBridgesASmallGapButCrispClayDoesNot()
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id is "drive.booster" or ShipClay.Wing);
            var tank = ship.Parts.FindIndex(part => part.Id == "tank.standard");
            // The hull ends at z 1.27 and the tank is 0.55 thick.
            ship.Parts[tank].Position = new Vector3(-0.9f, -0.14f, 1.27f + 0.55f + 0.15f);
            Assert.AreEqual(0u, Inspect(ship).Loose.Mask);
            ship.Parts[tank].Join = ClayJoin.Hard;
            Assert.AreEqual(1u << tank, Inspect(ship).Loose.Mask);
        }

        [Test]
        public void AWingOffTheShipIsLoose()
        {
            var ship = ShipBlueprintTests.Mochi();
            var wing = ship.Parts.FindIndex(part => part.Id == ShipClay.Wing);
            ship.Parts[wing].Position = new Vector3(2.7f, 0.75f, 2.7f);
            Assert.AreEqual(1u << wing, Inspect(ship).Loose.Mask);
        }

        // Nothing but the mast gets in the way here, as the panels open far beyond these parts.
        [TestCase("drive.booster", 0.55f, -0.13f, -0.9f)]
        [TestCase("tank.standard", -1.3f, 0.6f, -1.3f)]
        public void AMastNeedsClearSpace(string id, float x, float y, float wing)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id is "drive.booster" or ShipClay.Wing);
            ship.Parts.AddRange(Wings(new Vector3(wing, -0.14f, 0)));
            Assert.IsFalse(Inspect(ship).WingsBlocked);
            ship.Parts.Add(Part(id, new Vector3(x, y, 2)));
            Assert.IsTrue(Inspect(ship).WingsBlocked);
        }

        // The pleats hang on a bar that is wider than the mast. The ball touches neither the mast nor the panels.
        [Test]
        public void TheBarAcrossAMastNeedsClearSpace([Values(0, 1)] int side)
        {
            var clearance = new WingClearance();
            clearance.Wings.Add(Mast(Wings(new Vector3(0, 20, 0), Quaternion.Euler(25, 40, 15))[side]));
            var (hull, ball) = (PartLaneTests.Part(new PartShape { Round = 1, Copies = 1 }), PartLaneTests.Part(new PartShape { Round = 0.24f, Copies = 1 }));
            hull.Hull = true;
            try
            {
                PartTable.Fill(new[] { hull, ball });
                foreach (var (x, hits) in new[] { (0.45f, true), (-0.45f, true), (0.6f, false), (-0.6f, false) })
                {
                    var place = math.transform(clearance.Wings[0].Hinge, new float3(x, 0.037f, -0.34f));
                    clearance.Field = ClayField.Lone(new ClayPiece { Part = 1, Center = place, Rotation = quaternion.identity });
                    Assert.AreEqual(hits, clearance.Hits(0), $"{x}");
                }
            }
            finally
            {
                PartLibrary.Load();
                UnityEngine.Object.DestroyImmediate(hull);
                UnityEngine.Object.DestroyImmediate(ball);
            }
        }

        [Test]
        public void TheMastThatIsCheckedHoldsTheOneThatIsDrawn()
        {
            var mast = Mast(Part(ShipClay.Wing, Vector3.zero));
            mast.Hinge = RigidTransform.identity;
            var model = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Clay/Solar wing.prefab").transform.Find("Hinge/Mast");
            foreach (var vertex in model.GetComponent<MeshFilter>().sharedMesh.vertices)
            {
                Assert.Less(mast.Distance(model.TransformPoint(vertex)), 0.001f, $"{vertex:F3}");
            }
        }

        [Test]
        public void CrossingMastsAreBlocked()
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != ShipClay.Hull);
            foreach (var lean in new[] { -40, 40 })
            {
                ship.Parts.Add(Part(ShipClay.Wing, new Vector3(-0.02f * lean, -0.14f, 1.27f), Quaternion.Euler(0, lean, 0) * Quaternion.Euler(90, 0, 0)));
            }
            var clearance = new WingClearance { Wings = ShipClay.Masts(ship) };
            Assert.IsTrue(clearance.Hits(0));
            Assert.Less(math.abs(clearance.Contact.x), SolarMast.Radius * 2, "Where they cross");
        }

        [Test]
        public void SolarPanelsNeedClearSpace()
        {
            var ship = ShipBlueprintTests.Mochi();
            Assert.IsFalse(Inspect(ship).WingsBlocked);
            var booster = ship.Parts.FindIndex(part => part.Id == "drive.booster");
            ship.Parts[booster].Position = new Vector3(-1.1f, 0.5f, 3);
            Assert.IsTrue(Inspect(ship).WingsBlocked, "A booster where the panels fold");
            Assert.IsFalse(Inspect(ship).Ready);

            ship = ShipBlueprintTests.Mochi();
            ship.Parts.AddRange(Wings(new Vector3(-1.3f, 0.3f, 0)));
            Assert.IsTrue(Inspect(ship).WingsBlocked, "Panels through each other");
        }

        [Test]
        public void ATankThatOnlyGrazesThePanelsBlocksThem()
        {
            var ship = ShipBlueprintTests.Harden(ShipBlueprintTests.Mochi());
            var tank = Part("tank.standard", new Vector3(-2.16f, 1.415f, 4.6f));
            tank.Join = ClayJoin.Hard;
            ship.Parts.Add(tank);
            Assert.IsTrue(Inspect(ship).WingsBlocked);
            tank.Position.y = 1.475f;
            Assert.IsFalse(Inspect(ship).WingsBlocked, "The panels just pass it");
        }

        // The yard checks these after every edit.
        [Test]
        public void ClearShipsTakeLittleWork()
        {
            foreach (var (ship, most) in new[]
            {
                (ShipBlueprintTests.Mochi(), 100), (Traveller(), 100), (BigShipTests.Full(), 100), (BigShipTests.ManyWings(), 1000)
            })
            {
                var inspection = Inspect(ship);
                TestContext.WriteLine($"{ship.Name}: {inspection.Work} calculations");
                Assert.IsFalse(inspection.WingsBlocked, ship.Name);
                Assert.Less(inspection.Work, most, ship.Name);
            }
        }

        [Test]
        public void PartBesideTheRoundedFlightDeckIsLoose()
        {
            var ship = CollectorBesideTheDeck();
            var collector = ship.Parts.FindIndex(part => part.Id == "collector.scoop");
            Assert.AreEqual(1u << collector, Inspect(ship).Loose.Mask);
            Assert.IsFalse(Inspect(ship).Ready);
        }

        [Test]
        public void PartsHangOnlyOnDetailsTheyReallyTouch()
        {
            var meshes = new[] { "Flight deck", "Tail" };
            // A part high up beside one detail can also rest on the other.
            var details = new List<Vector3>();
            foreach (var mesh in meshes)
            {
                details.AddRange(UnityEditor.AssetDatabase.LoadAssetAtPath<Mesh>($"Assets/Art/Clay/{mesh}.asset").vertices);
            }
            var random = new Unity.Mathematics.Random(11);
            var ship = ShipBlueprintTests.Mochi();
            ShipBlueprintTests.Harden(ship);
            ship.Parts.RemoveAll(part => part.Id is not ("hull.command" or "collector.scoop"));
            var loose = 0;
            var held = 0;
            foreach (var mesh in meshes)
            {
                var surface = UnityEditor.AssetDatabase.LoadAssetAtPath<Mesh>($"Assets/Art/Clay/{mesh}.asset");
                for (var i = 0; i < 150; i++)
                {
                    var reach = surface.bounds.extents + Vector3.one * 0.5f;
                    var place = surface.bounds.center + (Vector3)random.NextFloat3(-reach, reach);
                    place.y = math.max(place.y, 0.5f);
                    place = math.clamp(place, -ShipBlueprint.Reach, ShipBlueprint.Reach);
                    ship.Parts[1].Position = place;
                    ship.Parts[1].Rotation = random.NextQuaternionRotation();
                    var piece = ShipClay.Build(ship).Pieces[0];
                    var gap = float.MaxValue;
                    foreach (var vertex in details)
                    {
                        gap = math.min(gap, piece.Distance(vertex));
                    }
                    var hull = new ShipSolid(ShapeReference.HullCenter, ShapeReference.HullBlock);
                    if (SurfaceGapTests.Reaches(new ShipSolid { Piece = piece }, hull, 0.05f))
                    {
                        continue;
                    }
                    var attached = Inspect(ship).Loose.Mask == 0;
                    held += attached ? 1 : 0;
                    loose += attached ? 0 : 1;
                    Assert.IsFalse(attached && gap > 0.1f, $"{mesh}: floats {gap} away at {place:F3}");
                    Assert.IsFalse(!attached && gap < -0.25f, $"{mesh}: sunk {-gap} deep at {place:F3}");
                }
            }
            Assert.Greater(loose, 10);
            Assert.Greater(held, 10);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void PanelsThatWouldOpenInsideTheHoldAreBlocked(bool crisp)
        {
            var inspection = Inspect(WingsAlongTheShip(crisp));
            Assert.AreEqual(0u, inspection.Loose.Mask, "Both feet reach the hull");
            Assert.IsTrue(inspection.WingsBlocked);
            Assert.IsFalse(inspection.Ready);
        }

        // Rolls the open panels all the way round in steps of two degrees and ignores everything but their centres.
        [Test]
        public void NoMountHidesAPanelThatPassesThroughTheShip()
        {
            var random = new Unity.Mathematics.Random(7);
            var blocked = 0;
            for (var i = 0; i < 60; i++)
            {
                var ship = ShipBlueprintTests.Mochi();
                Vector3 middle = random.NextFloat3(new float3(-1, -0.3f, -0.4f), new float3(1, 0.5f, 0.4f));
                Quaternion turn = random.NextQuaternionRotation();
                if (i % 2 == 0)
                {
                    // Along the ship, with one hinge near the hold.
                    middle.x -= 1;
                    turn = Quaternion.Euler(random.NextFloat(-15, 15), random.NextFloat(75, 105), 0);
                }
                ship.Parts.RemoveAll(part => part.Id == ShipClay.Wing);
                ship.Parts.AddRange(Wings(middle, turn));
                if (DeepestPanel(ship) < -0.06f)
                {
                    blocked++;
                    Assert.IsTrue(Inspect(ship).WingsBlocked, $"{i}: {middle:F3} {turn.eulerAngles:F2}");
                }
            }
            Assert.Greater(blocked, 10);
        }

        [Test]
        public void WingsThatCrossAreBlocked()
        {
            var random = new Unity.Mathematics.Random(5);
            var ship = ShipBlueprintTests.Mochi();
            var crossed = 0;
            for (var i = 0; i < 12; i++)
            {
                ship.Parts.RemoveAll(part => part.Id != ShipClay.Hull);
                for (var pair = 0; pair < 2; pair++)
                {
                    ship.Parts.AddRange(Wings(random.NextFloat3(new float3(-2, 0, -0.5f), new float3(2, 0.7f, 0.5f)),
                        Quaternion.Euler(random.NextFloat3(-25, 25))));
                }
                if (Cross(ship.Parts.GetRange(1, 2), ship.Parts.GetRange(3, 2)))
                {
                    crossed++;
                    Assert.IsTrue(Inspect(ship).WingsBlocked, $"Pair {i}");
                }
            }
            Assert.Greater(crossed, 2);
        }

        // Side by side with hardly any room between them. Sets that are turned alike also roll alike and need less of it.
        // Every design here costs at most $1,000.
        [TestCase(2, 1.6f, 0, false)]
        [TestCase(3, 1.58f, 0, true)]
        [TestCase(2, 1.6f, 0.02f, false)]
        [TestCase(2, 2.32f, 0.1f, true)]
        [TestCase(2, 2.4f, 0.5f, false)]
        [TestCase(2, 3, 5, false)]
        public void PanelsThatHardlyPassEachOtherTakeLittleWork(int count, float spacing, float turn, bool crisp)
        {
            var ship = SideBySide(count, spacing, turn, crisp);
            var inspection = Inspect(ship);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Inspect(ship);
            Debug.Log($"{count} wings {spacing} apart, turned {turn}: {inspection.Work} calculations, " +
                $"{clock.Elapsed.TotalMilliseconds:F2} ms, blocked {inspection.WingsBlocked}, loose {inspection.Loose.Mask}, " +
                $"over {inspection.Over}");
            Assert.LessOrEqual(inspection.Over, 0);
            Assert.IsFalse(inspection.WingsBlocked, "The panels never touch");
            Assert.Less(inspection.Work, MostWork);
        }

        [TestCase(1.56f, 0)]
        [TestCase(2.25f, 0.5f)]
        public void PanelsJustTooCloseToEachOtherAreBlocked(float spacing, float turn)
        {
            Assert.IsTrue(Inspect(SideBySide(2, spacing, turn, false)).WingsBlocked);
        }

        // Sets turned alike, anywhere beside each other, every other one shifted along the arm. Looks at the real panels at every stage of opening and rolling.
        [Test]
        public void SetsThatRollAlikeAreBlockedWhereverTheyTouch()
        {
            var random = new Unity.Mathematics.Random(13);
            var (touching, free) = (0, 0);
            for (var i = 0; i < 120; i++)
            {
                var angle = random.NextFloat(2 * math.PI);
                var apart = random.NextFloat(1.2f, 2) * new Vector3(math.cos(angle), math.sin(angle), 0);
                apart.z = i % 2 == 0 ? 0 : random.NextFloat(-3.5f, 3.5f);
                var blocked = BlockedAlike(apart);
                free += blocked ? 0 : 1;
                if (TouchAlike(apart))
                {
                    touching++;
                    Assert.IsTrue(blocked, $"{apart:F3} apart");
                }
            }
            Assert.Greater(touching, 30);
            Assert.Greater(free, 30);
        }

        // Folded, the stacks are too short to reach each other. Open far enough for that, they are too flat.
        [Test]
        public void SetsThatRollAlikeMayPassEachOtherAlongTheArm()
        {
            var apart = new float3(1.5f, 0.75f, 3.25f);
            Assert.IsFalse(TouchAlike(apart));
            Assert.IsFalse(BlockedAlike(apart));
            Assert.IsTrue(BlockedAlike(new float3(apart.xy, 0.5f)), "Side by side they meet");
        }

        [Test]
        public void PanelsWithoutRoomBetweenThemAreBlocked()
        {
            var random = new Unity.Mathematics.Random(9);
            for (var i = 0; i < 24; i++)
            {
                var spacing = random.NextFloat(1.1f, 1.7f);
                var ship = SideBySide(0, 0, 0, i % 2 == 0);
                foreach (var side in new[] { -0.5f, 0.5f })
                {
                    ship.Parts.AddRange(Wings(new Vector3(side * spacing, 0, 0), Quaternion.Euler(random.NextFloat3(-4, 4))));
                }
                var inspection = Inspect(ship);
                Assert.Less(inspection.Work, MostWork, $"Pair {i}");
                Assert.IsTrue(inspection.WingsBlocked, $"Pair {i}");
            }
        }

        // The yard inspects after each edit. Clear designs take longest, so look for many of them.
        [Test]
        public void InspectionTimeStaysBounded()
        {
            var random = new Unity.Mathematics.Random(3);
            var designs = new List<ShipBlueprint>
            {
                ShipBlueprintTests.Mochi(), Traveller(), WingsAlongTheShip(false), SideBySide(2, 1.6f, 0, false),
                SideBySide(3, 1.58f, 0, true), SideBySide(2, 2.32f, 0.1f, false)
            };
            for (var i = 0; i < 400; i++)
            {
                var ship = ShipBlueprintTests.Mochi();
                ship.Name = $"Random {i}";
                ship.Parts.RemoveAll(part => part.Id == ShipClay.Wing || (i % 2 == 0 && part.Id != "hull.command"));
                for (var wings = 0; wings <= i % 3; wings++)
                {
                    // Their feet have to stay within the area.
                    var reach = ShipBlueprint.Reach - new float3(0.7f, 0.7f, 1.3f);
                    ship.Parts.AddRange(Wings(random.NextFloat3(-reach, reach), Quaternion.Euler(random.NextFloat3(-30, 30))));
                }
                designs.Add(ship);
            }
            // Let Burst finish compiling before the clock starts.
            Inspect(designs[0]);
            var slowest = 0.0;
            var clear = 0;
            var most = 0;
            foreach (var design in designs)
            {
                var specs = ShipBlueprintTests.Derive(design);
                var best = double.MaxValue;
                var inspection = default(ShipInspection);
                for (var i = 0; i < 3; i++)
                {
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    inspection = Check(design, specs, Funds);
                    best = math.min(best, clock.Elapsed.TotalMilliseconds);
                }
                clear += inspection.WingsBlocked ? 0 : 1;
                most = math.max(most, inspection.Work);
                if (best > slowest)
                {
                    slowest = best;
                    Debug.Log($"Slowest inspection so far: {design.Name}, {design.Parts.Count} parts, " +
                        $"blocked {inspection.WingsBlocked}, {inspection.Work} calculations, {best:F2} ms");
                }
            }
            Debug.Log($"{clear} of {designs.Count} designs had clear wings. Most calculations: {most}");
            Assert.Less(most, MostWork);
            MachineTime.Under(50, slowest, "The slowest inspection");
        }

        [Test]
        public void PriceAndMissingPartsAreReported()
        {
            var ship = ShipBlueprintTests.Mochi("hold.large");
            var specs = ShipBlueprintTests.Derive(ship);
            Assert.AreEqual(50, Check(ship, specs, 900).Over);
            Assert.IsFalse(Check(ship, specs, 900).Ready);
            Assert.IsTrue(Check(ship, specs, 950).Ready, "The last dollar may be spent");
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
            var ledger = world.CreateSystem<LedgerSystem>();
            var launches = world.CreateSystem<ShipLaunchSystem>();
            using var money = manager.CreateEntityQuery(typeof(GameResources));
            using var speed = manager.CreateEntityQuery(typeof(GameDynamics));
            // Left over from an earlier game.
            money.SetSingleton(new GameResources { Cash = 5000 });
            speed.GetSingletonRW<GameDynamics>().ValueRW.RequestedSpeed = 120;
            speed.GetSingletonRW<GameDynamics>().ValueRW.Paused = true;

            var blueprint = Traveller();
            var specs = ShipBlueprintTests.Derive(blueprint);
            ShipLaunch.Request(manager, new ShipLaunch { Name = ShipName.From("Old"), Specs = specs, Funds = 5000 });
            var request = ShipLaunch.Request(manager, new ShipLaunch
            {
                Name = ShipName.From(blueprint.Name), Specs = specs, Funds = 1000
            });
            Tick(world, clock, ledger, launches);
            Assert.AreEqual(75, money.GetSingleton<GameResources>().Cash);
            Assert.AreEqual(1, speed.GetSingleton<GameDynamics>().RequestedSpeed);
            Assert.IsFalse(speed.GetSingleton<GameDynamics>().Paused);
            Assert.AreEqual(Entity.Null, manager.GetComponentData<ShipLaunch>(request).Ship);

            // Money earned before the ship appears must survive.
            money.SetSingleton(new GameResources { Cash = 85 });
            var prefab = manager.CreateEntity(typeof(Prefab), typeof(LocalToWorld));
            ShipBlueprintTests.Derive(ShipBlueprintTests.Mochi()).Outfit(manager, prefab, "Mochi");
            manager.CreateSingleton(new ShipSlip { Prefab = prefab, Start = new Orbiter(26, 0.88), MostShips = 2 });
            var selection = manager.CreateSingleton<ShipSelection>();
            Tick(world, clock, ledger, launches);
            var ship = manager.GetComponentData<ShipSelection>(selection).Resolve(manager);
            Assert.AreNotEqual(Entity.Null, ship);
            Assert.AreEqual(ship, manager.GetComponentData<ShipLaunch>(request).Ship);
            Assert.AreEqual((26.0, 0.88), (manager.GetComponentData<Orbiter>(ship).Radius, manager.GetComponentData<Orbiter>(ship).CurrentAngle));
            Assert.AreEqual("Traveller", manager.GetComponentData<ShipName>(ship).Value.ToString());
            ShipBlueprintTests.AssertFliesLike(specs, manager, ship);

            manager.SetComponentData(ship, new ShipCargo { Count = 3, Capacity = specs.CargoCapacity });
            Tick(world, clock, ledger, launches);
            Assert.AreEqual(85, money.GetSingleton<GameResources>().Cash);
            Assert.AreEqual(3, manager.GetComponentData<ShipCargo>(ship).Count, "Fitted out only once");
        }

        // One booster, two tanks and two holds for $925. Nothing sits where Mochi carries it.
        internal static ShipBlueprint Traveller()
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Name = "Traveller";
            // Its one booster pushes past the hold at the tail, in line with the middle of the weight.
            ship.Parts.RemoveAll(part => part.Id != "hull.command");
            ship.Parts.AddRange(new List<ShipPart>
            {
                Part("drive.booster", new Vector3(3, -0.2f, -0.9f), Quaternion.Euler(0, 12, 0)),
                Part("tank.standard", new Vector3(-0.2f, -0.75f, 0)),
                Part("tank.standard", new Vector3(-1.25f, -0.2f, -1.55f)),
                Part("collector.scoop", new Vector3(-2.2f, -0.45f, 0)),
                Part("hold.standard", new Vector3(2.1f, -0.14f, 0)),
                Part("hold.standard", new Vector3(0.55f, -0.2f, -1.7f))
            });
            ship.Parts.AddRange(Wings(new Vector3(-0.15f, 0.65f, 0), Quaternion.Euler(0, 8, 0)));
            return ship;
        }

        // Level with the deck and inside its bounding box, but the deck curves away from it.
        internal static ShipBlueprint CollectorBesideTheDeck()
        {
            var ship = ShipBlueprintTests.Mochi();
            ShipBlueprintTests.Harden(ship);
            ship.Parts.Find(part => part.Id == "collector.scoop").Position = new Vector3(-2.5f, 0.75f, 1.55f);
            return ship;
        }

        // Mochi with its wings turned to nose and tail, so that one hinge is in the hold.
        internal static ShipBlueprint WingsAlongTheShip(bool crisp)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship = crisp ? ShipBlueprintTests.Harden(ship) : ship;
            ship.Parts.RemoveAll(part => part.Id == ShipClay.Wing);
            ship.Parts.AddRange(Wings(new Vector3(-0.6f, 0.1f, 0), Quaternion.Euler(0, 90, 0)));
            return ship;
        }

        // Pairs of wings along the ship. The one booster left pushes from behind the hold, in balance and clear of the masts.
        internal static ShipBlueprint SideBySide(int count, float spacing, float turn, bool crisp)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship = crisp ? ShipBlueprintTests.Harden(ship) : ship;
            ship.Parts.RemoveAll(part => part.Id == ShipClay.Wing);
            ship.Parts.Remove(ship.Parts.Find(part => part.Id == "drive.booster"));
            ship.Parts.Find(part => part.Id == "drive.booster").Position = new Vector3(3.2f, -0.14f, 0);
            for (var i = 0; i < count; i++)
            {
                ship.Parts.AddRange(Wings(new Vector3(spacing * (i - (count - 1) / 2f), 0, 0), Quaternion.Euler(0, i * turn, i * turn / 2)));
            }
            return ship;
        }

        private static float DeepestPanel(ShipBlueprint ship)
        {
            var field = ShipClay.Build(ship);
            var wings = ship.Parts.FindAll(part => part.Id == ShipClay.Wing);
            var deepest = float.MaxValue;
            foreach (var deployment in new[] { 0.55f, 0.7f, 0.85f, 1 })
            {
                for (var roll = 0f; roll < 360; roll += 2)
                {
                    foreach (var panel in Panels(wings, deployment, roll))
                    {
                        deepest = math.min(deepest, field.Distance(panel.Center));
                    }
                }
            }
            return deepest;
        }

        // What the launch check says about two wings that are turned alike, far above the ship.
        private static bool BlockedAlike(float3 apart)
        {
            var wing = Mast(Part(ShipClay.Wing, new Vector3(0, 20, 0), Quaternion.Euler(90, 0, 0)));
            var clearance = new WingClearance();
            clearance.Wings.Add(wing);
            wing.Hinge.pos += apart;
            clearance.Wings.Add(wing);
            return clearance.Blocked();
        }

        // Whether any two leaves of wings that are turned alike ever overlap.
        private static bool TouchAlike(float3 apart)
        {
            for (var open = 0f; open <= 1; open += 0.05f)
            {
                var leaves = new LocalTransform[SolarLeaf.Count];
                for (var i = 0; i < leaves.Length; i++)
                {
                    leaves[i] = new SolarLeaf { Index = i, Pitch = SolarLeaf.DefaultPitch }.Pose(open, 0);
                }
                // They only roll once they are open far enough.
                for (var roll = -180; roll < (SolarAim.RollShare(open) > 0 ? 180 : -179); roll += 5)
                {
                    // Turns the way to the other set instead of all the leaves.
                    var way = math.rotate(quaternion.RotateZ(-math.radians(roll) * SolarAim.RollShare(open)), apart);
                    if (math.abs(way.x) < 2 * SolarLeaf.Size.x && Array.Exists(leaves, one => Array.Exists(leaves, other => Overlap(one, other, way))))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        // Seen along the hinges, two leaves are apart if a side of one of them has the other one beyond it.
        private static bool Overlap(in LocalTransform one, in LocalTransform other, float3 way)
        {
            foreach (var axis in new[] { one.Up(), one.Forward(), other.Up(), other.Forward() })
            {
                var reach = SolarLeaf.Size.y * (math.abs(math.dot(axis, one.Up())) + math.abs(math.dot(axis, other.Up()))) +
                    SolarLeaf.Size.z * (math.abs(math.dot(axis, one.Forward())) + math.abs(math.dot(axis, other.Forward())));
                if (math.abs(math.dot(axis, other.Position + way - one.Position)) >= reach)
                {
                    return false;
                }
            }
            return true;
        }

        // True if the middle of one pair's panel passes well inside a panel of the other.
        private static bool Cross(List<ShipPart> a, List<ShipPart> b)
        {
            var inside = SolarLeaf.Size - 0.06f * new float3(1, 0.5f, 1);
            for (var roll = 0f; roll < 360; roll += 0.5f)
            {
                foreach (var one in Panels(a, 1, roll))
                {
                    foreach (var other in Panels(b, 1, roll))
                    {
                        if (math.all(math.abs(one.Local(other.Center)) < inside))
                        {
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        private static List<ClayPiece> Panels(List<ShipPart> wings, float deployment, float roll)
        {
            var panels = new List<ClayPiece>();
            foreach (var wing in wings)
            {
                var hinge = Mast(wing).Hinge;
                for (var leaf = 0; leaf < 4; leaf++)
                {
                    var pose = new SolarLeaf { Index = leaf, Pitch = 0.84f }.Pose(deployment, math.radians(roll));
                    panels.Add(new ClayPiece { Center = math.transform(hinge, pose.Position), Rotation = math.mul(hinge.rot, pose.Rotation) });
                }
            }
            return panels;
        }

        // Two wings out to both sides of this middle, right and left, as Mochi carries them.
        internal static ShipPart[] Wings(Vector3 middle, Quaternion? turn = null, float reach = 1.27f)
        {
            var around = turn ?? Quaternion.identity;
            return Array.ConvertAll(new[] { 0, 180 }, side =>
            {
                var way = around * Quaternion.Euler(0, side, 0);
                return Part(ShipClay.Wing, middle + way * new Vector3(0, 0, reach), way * Quaternion.Euler(90, 0, 0));
            });
        }

        internal static SolarMast Mast(ShipPart wing)
        {
            Assert.IsTrue(ShipClay.TryMount(wing, out var mast), wing.Id);
            return mast;
        }

        internal static ShipPart Part(string id, Vector3 position, Quaternion? rotation = null)
        {
            return new ShipPart { Id = id, Position = position, Rotation = rotation ?? Quaternion.identity };
        }

        private static ShipInspection Check(ShipBlueprint blueprint, in ShipSpecs specs, int funds)
        {
            var inspection = ShipInspection.Of(specs, new YardBudget(funds));
            new ShipCheck(blueprint, ShipBlueprintTests.Catalog()).Finish(blueprint, ref inspection);
            var balanced = specs;
            if (inspection.Balance.BurnSeconds > 0)
            {
                balanced.Balance(inspection.Balance.BurnSeconds);
            }
            else
            {
                balanced.Unbalance();
            }
            inspection.Judge(balanced);
            return inspection;
        }

        internal static ShipInspection Inspect(ShipBlueprint blueprint)
        {
            return Check(blueprint, ShipBlueprintTests.Derive(blueprint), Funds);
        }

        private static void AssertReady(ShipBlueprint blueprint)
        {
            var inspection = Inspect(blueprint);
            Assert.IsTrue(inspection.Ready, $"{blueprint.Name}: missing {inspection.Missing}, over {inspection.Over}, " +
                $"loose {Convert.ToString(inspection.Loose.Mask, 2)}, blocked {inspection.WingsBlocked}, " +
                $"stranded {inspection.Stranded}");
        }

        private static void Tick(Unity.Entities.World world, params SystemHandle[] systems)
        {
            world.SetTime(new TimeData(world.Time.ElapsedTime + 0.1, 0.1f));
            foreach (var system in systems)
            {
                system.Update(world.Unmanaged);
            }
        }
    }
}
