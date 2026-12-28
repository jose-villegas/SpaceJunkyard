using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Tests
{
    public class ShipBlueprintTests
    {
        // The limit before ships held 128 parts. The made-up ships of the golden and random tests stop here, so their shapes
        // and hashes stay the same.
        internal const int OldMaxParts = 16;
        private const string MochiPath = "Assets/Ships/Mochi.json";
        private const string Pose = "\"Position\":{\"x\":0,\"y\":0,\"z\":0},\"Rotation\":{\"x\":0,\"y\":0,\"z\":0,\"w\":1}";
        private const string Hull = "{\"Id\":\"hull.command\"," + Pose + "}";

        private string _folder;

        [SetUp]
        public void CreateFolder()
        {
            _folder = Path.Combine(Path.GetTempPath(), "sj-blueprint-" + Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void DeleteFolder()
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, true);
            }
        }

        internal static ShipCatalog Catalog()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ShipCatalog>("Assets/Ships/Resources/Modules.asset");
            Assert.IsNotNull(catalog);
            return catalog;
        }

        internal static ShipBlueprint Mochi(string hold = "hold.standard")
        {
            Assert.IsTrue(ShipBlueprintFile.TryLoad(MochiPath, Catalog(), out var blueprint, out var error), error);
            blueprint.Parts.Find(part => part.Id == "hold.standard").Id = hold;
            return blueprint;
        }

        // Its tank floats beside the ship, clear of everything and of where the wings unfold, so nothing else is wrong.
        internal static ShipBlueprint LooseTank()
        {
            var ship = Mochi();
            ship.Parts[3].Position = new Vector3(-3.2f, 0.4f, 2.2f);
            return ship;
        }

        // With its tank and its collector as deep in the hull as they were at first, and nothing turned but the wings.
        internal static ShipBlueprint FirstMochi()
        {
            var ship = Mochi();
            foreach (var part in ship.Parts)
            {
                part.Rotation = part.Id == Presentation.ShipClay.Wing ? part.Rotation : Quaternion.identity;
                part.Position = part.Id switch
                {
                    "tank.standard" => new Vector3(-0.2f, -0.75f, 0), "collector.scoop" => new Vector3(-2.2f, -0.45f, 0), _ => part.Position
                };
            }
            return ship;
        }

        // Every join hard, as a version 1 save without blending.
        internal static ShipBlueprint Harden(ShipBlueprint blueprint)
        {
            foreach (var part in blueprint.Parts)
            {
                part.Join = part.Id == "hull.command" ? ClayJoin.Soft : ClayJoin.Hard;
            }
            return blueprint;
        }

        internal static ShipSpecs Derive(ShipBlueprint blueprint)
        {
            Assert.IsTrue(blueprint.TryDerive(Catalog(), out var specs, out var error), error);
            return specs;
        }

        internal static void AssertFliesLike(ShipSpecs specs, EntityManager manager, Entity ship)
        {
            var fuel = manager.GetComponentData<ShipFuel>(ship);
            var energy = manager.GetComponentData<ShipEnergy>(ship);
            var order = manager.GetComponentData<Collector>(ship);
            Assert.AreEqual(specs.CargoCapacity, manager.GetComponentData<ShipCargo>(ship).Capacity);
            Assert.AreEqual((double)specs.FuelCapacity, fuel.Capacity);
            var weight = manager.GetComponentData<ShipWeight>(ship);
            Assert.AreEqual(specs.Weight.Total(1, 1), weight.Total(1, 1), 1e-5);
            Assert.AreEqual(specs.IgnitionEnergy, manager.GetComponentData<ShipEnergy>(ship).Ignition);
            Assert.AreEqual((specs.Weight.Exhaust, specs.Weight.Rated), (weight.Exhaust, weight.Rated));
            Assert.AreEqual((double)specs.EnergyCapacity, energy.Capacity);
            Assert.AreEqual(specs.SolarChargePerSecond, energy.ChargeRate);
            Assert.AreEqual(specs.ShadowDrainPerSecond, energy.DrainRate);
            Assert.AreEqual(specs.SecondsPerPiece, order.SecondsPerPiece);
            Assert.AreEqual(specs.BurnSeconds, order.BurnSeconds);
        }

        [TestCase("hold.standard", "Mochi", 800, 24)]
        [TestCase("hold.large", "Mochi 大", 950, 40)]
        public void SavedDesignReloadsExactlyWithItsPriceAndCapacity(string hold, string name, int price, int capacity)
        {
            var saved = Mochi(hold);
            saved.Name = name;
            saved.Parts[1].Rotation = Quaternion.Euler(13.7f, -41.3f, 88.1f);
            saved.Parts[1].Position = new Vector3(0.1f, -1f / 3, 2.7182817f);
            var path = Path.Combine(_folder, "ship.json");
            Assert.IsTrue(ShipBlueprintFile.TrySave(path, saved, Catalog(), out _, out var error), error);
            Assert.IsTrue(ShipBlueprintFile.TryLoad(path, Catalog(), out var loaded, out error), error);

            Assert.AreEqual(name, loaded.Name);
            Assert.AreEqual(saved.Parts.Count, loaded.Parts.Count);
            for (var i = 0; i < saved.Parts.Count; i++)
            {
                Assert.AreEqual(saved.Parts[i].Id, loaded.Parts[i].Id);
                Assert.IsTrue(saved.Parts[i].Position.Equals(loaded.Parts[i].Position));
                Assert.IsTrue(saved.Parts[i].Rotation.Equals(loaded.Parts[i].Rotation));
            }
            var specs = Derive(loaded);
            Assert.AreEqual(price, specs.Price);
            Assert.AreEqual(capacity, specs.CargoCapacity);
            Assert.IsTrue(specs.Flightworthy);
        }

        [Test]
        public void HoldSwapChangesBothTheClayAndTheShipInFlight()
        {
            var standard = Mochi();
            var large = Mochi("hold.large");
            var small = Measure(ShipClay.Build(standard));
            var wide = Measure(ShipClay.Build(large));
            // Only the stern hold grows. The bow and the motors at each side stay put.
            Assert.Greater(wide.max.x, small.max.x + 0.3f);
            Assert.AreEqual(small.min.x, wide.min.x, 0.001f);
            Assert.AreEqual(small.size.z, wide.size.z, 0.001f);

            using var world = new Unity.Entities.World("Hold swap");
            var manager = world.EntityManager;
            var ship = manager.CreateEntity();
            Derive(standard).Outfit(manager, ship, standard.Name);
            AssertFliesLike(Derive(standard), manager, ship);
            Assert.AreEqual(24, manager.GetComponentData<ShipCargo>(ship).Capacity);
            Derive(large).Outfit(manager, ship, "Mochi II");
            AssertFliesLike(Derive(large), manager, ship);
            Assert.AreEqual(40, manager.GetComponentData<ShipCargo>(ship).Capacity);
            Assert.AreEqual("Mochi II", manager.GetComponentData<ShipName>(ship).Value.ToString());
            Assert.AreEqual(manager.GetComponentData<ShipFuel>(ship).Capacity, manager.GetComponentData<ShipFuel>(ship).Remaining);
            Assert.AreEqual(1, manager.GetComponentData<ShipEnergy>(ship).Deployment);
        }

        [Test]
        public void RotatedPieceKeepsItsWholeSurfaceAtTheEdgeOfTheWorkspace()
        {
            var blueprint = Mochi();
            var motor = blueprint.Parts[1];
            motor.Position = ShipBlueprint.Reach;
            var flat = ShipClay.Build(blueprint);
            motor.Rotation = Quaternion.Euler(0, 0, 90);
            var upright = ShipClay.Build(blueprint);
            Vector3 tip = motor.Position + Vector3.up * 1.2f;
            Assert.Greater(flat.Distance(tip), 0.4f);
            Assert.Less(upright.Distance(tip), 0);
            // Booster paint follows the nozzle, not the ship's axes.
            Assert.AreEqual(1.2f, upright.PaintCoordinates(tip).x, 0.001f);

            var bounds = Measure(upright);
            Assert.AreEqual(motor.Position.x + 0.655f, bounds.max.x, 0.03f);
            Assert.AreEqual(motor.Position.y + 1.34f, bounds.max.y, 0.03f);
            Assert.AreEqual(motor.Position.z + 0.655f, bounds.max.z, 0.03f);
        }

        [Test]
        public void SurfaceGrowsForAWideDesignThenReusesItsBuffers()
        {
            // Boosters on end in every corner take more room than any ship starts with.
            var wide = Mochi();
            wide.Parts.RemoveRange(1, wide.Parts.Count - 1);
            for (var corner = 0; corner < 8; corner++)
            {
                var side = new float3((corner & 1) * 2 - 1, (corner >> 1 & 1) * 2 - 1, (corner >> 2) * 2 - 1);
                wide.Parts.Add(ShipLaunchTests.Part("drive.booster", side * ShipBlueprint.Reach, Quaternion.Euler(0, 0, 90)));
            }
            var reference = ShipClay.Build(Mochi());
            var expected = Measure(reference);
            var surface = new ClaySurface();
            NativeArray<float> samples;
            NativeArray<int> cells;
            try
            {
                Measure(surface, reference);
                var firstSamples = Buffer<float>(surface, "_samples");
                var firstCells = Buffer<int>(surface, "_cellIndex");
                Measure(surface, ShipClay.Build(wide));
                samples = Buffer<float>(surface, "_samples");
                cells = Buffer<int>(surface, "_cellIndex");
                Assert.IsFalse(samples.Equals(firstSamples));
                Assert.IsFalse(cells.Equals(firstCells));

                // The smaller ship must ignore whatever the wide one left behind.
                Assert.AreEqual(expected, Measure(surface, reference));
                Assert.IsTrue(samples.Equals(Buffer<float>(surface, "_samples")));
                Assert.IsTrue(cells.Equals(Buffer<int>(surface, "_cellIndex")));
                // A rebuild may retire the views taken before it. Only views taken now show that disposal ends the lists.
                samples = Buffer<float>(surface, "_samples");
                cells = Buffer<int>(surface, "_cellIndex");
                var (lastSamples, lastCells) = (samples, cells);
                Assert.DoesNotThrow(() => _ = lastSamples[0] + lastCells[0], "Readable until disposed");
            }
            finally
            {
                surface.Dispose();
            }
            AssertDisposed(samples);
            AssertDisposed(cells);
        }

        [Test]
        public void DraggingASoftPartPastAHardOneKeepsTheBuffers()
        {
            var ship = Mochi();
            ship.Parts.RemoveAll(part => part.Id is not ("hull.command" or "drive.booster"));
            ship.Parts[1].Position = new Vector3(0, 0, 2.75f);
            ship.Parts[1].Join = ClayJoin.Hard;
            ship.Parts[2].Rotation = Quaternion.Euler(0, 0, 90);
            var surface = new ClaySurface();
            try
            {
                var samples = default(NativeArray<float>);
                var cells = default(NativeArray<int>);
                for (var step = 0; step <= 7; step++)
                {
                    ship.Parts[2].Position = new Vector3(2.8f, 0.75f, 2.4f + 0.05f * step);
                    Measure(surface, ShipClay.Build(ship));
                    if (step > 0)
                    {
                        Assert.IsTrue(samples.Equals(Buffer<float>(surface, "_samples")), $"Samples at step {step}");
                        Assert.IsTrue(cells.Equals(Buffer<int>(surface, "_cellIndex")), $"Cells at step {step}");
                    }
                    samples = Buffer<float>(surface, "_samples");
                    cells = Buffer<int>(surface, "_cellIndex");
                }
            }
            finally
            {
                surface.Dispose();
            }
        }

        [Test]
        public void SlightlyLongRotationIsSavedExactlyAndTurnsClayAtUnitLength()
        {
            var saved = LongRotation();
            var path = Path.Combine(_folder, "ship.json");
            Assert.IsTrue(ShipBlueprintFile.TrySave(path, saved, Catalog(), out _, out var error), error);
            Assert.IsTrue(ShipBlueprintFile.TryLoad(path, Catalog(), out var loaded, out error), error);
            var field = ShipClay.Build(loaded);
            Assert.IsTrue(saved.Parts[3].Rotation.Equals(loaded.Parts[3].Rotation), "The save changed the rotation");
            for (var i = 0; i < field.Pieces.Length; i++)
            {
                Assert.AreEqual(1, math.length(field.Pieces[i].Rotation.value), 1e-6f, $"Piece {i}");
            }
        }

        [Test]
        public void SlightlyLongRotationKeepsTheDistanceBoundUsedToSkipCells()
        {
            var field = ShipClay.Build(LongRotation());
            var corner = new float3(-1.95f, 0, -1.8f);
            var opposite = corner + 0.05f;
            Assert.LessOrEqual(math.abs(field.Distance(corner) - field.Distance(opposite)),
                math.distance(corner, opposite) + 1e-5f);
        }

        [Test]
        public void SlightlyLongRotationBuildsAClosedSurface()
        {
            Measure(ShipClay.Build(LongRotation()));
        }

        [Test]
        public void EveryModuleHasAStableIdAndClay()
        {
            var ids = new List<string>();
            foreach (var module in Catalog().Modules)
            {
                ids.Add(module.Id);
                var blueprint = new ShipBlueprint();
                blueprint.Parts.Add(new ShipPart { Id = module.Id, Position = Vector3.zero, Rotation = Quaternion.identity });
                Assert.AreEqual(module.Root ? 0 : 1, ShipClay.Build(blueprint).Pieces.Length, module.Id);
            }
            // These names are in player saves. Add to this list, but never change it.
            CollectionAssert.AreEqual(new[]
            {
                "hull.command", "drive.booster", "tank.standard", "solar.wing", "collector.scoop", "hold.standard",
                "hold.large", "frame.beam"
            }, ids);
        }

        [TestCase("", TestName = "Empty file")]
        [TestCase("null", TestName = "Null document")]
        [TestCase("{\"Version\":1,\"Name\":\"Mochi\",\"Parts\":[", TestName = "Truncated file")]
        [TestCase("{\"Name\":\"Mochi\",\"Parts\":[" + Hull + "]}", TestName = "No version")]
        [TestCase("{\"Version\":3,\"Name\":\"Mochi\",\"Parts\":[" + Hull + "]}", TestName = "Newer version")]
        [TestCase("{\"Version\":1,\"Parts\":[" + Hull + "]}", TestName = "No name")]
        [TestCase("{\"Version\":1,\"Name\":\"Mochi\"}", TestName = "No parts")]
        [TestCase("{\"Version\":1,\"Name\":\"Mochi\",\"Parts\":[null]}", TestName = "Null part")]
        [TestCase("{\"Version\":2,\"Name\":\"Mochi\",\"Parts\":[" + Hull + ",null]}", TestName = "Null part beside the hull")]
        [TestCase("{\"Version\":1,\"Name\":\"Mochi\",\"Parts\":null}", TestName = "Null parts in version 1")]
        [TestCase("{\"Version\":2,\"Name\":\"Mochi\",\"Parts\":null}", TestName = "Null parts")]
        [TestCase("{\"Version\":1,\"Blend\":0,\"Name\":\"Mochi\",\"Parts\":[" + Hull + ",{\"Id\":null," + Pose + "}]}",
            TestName = "Hard part without an ID")]
        [TestCase("{\"Version\":1,\"Name\":\"Mochi\",\"Parts\":[" + Hull + "," + Hull + "]}", TestName = "Two hulls")]
        [TestCase("{\"Version\":1,\"Name\":\"Mochi\",\"Parts\":[" + Hull + ",{\"Id\":\"hold.gone\"," + Pose + "}]}",
            TestName = "Unknown module")]
        [TestCase("{\"Version\":1,\"Name\":\"Mochi\",\"Parts\":[{\"Id\":\"hull.command\"}]}", TestName = "No pose")]
        [TestCase("{\"Version\":1,\"Name\":\"Mochi\",\"Parts\":[{\"Id\":\"hull.command\"," +
            "\"Rotation\":{\"x\":0,\"y\":0,\"z\":0,\"w\":1}}]}", TestName = "No position")]
        public void DamagedSaveIsRejectedWithAReason(string json)
        {
            Assert.IsFalse(ShipBlueprintFile.TryParse(json, Catalog(), out var blueprint, out var error));
            Assert.IsNull(blueprint);
            Assert.IsNotEmpty(error);
        }

        [Test]
        public void InvalidPosesAndOversizedDesignsAreRejected()
        {
            AssertInvalid(ship => ship.Parts[1].Position.x = float.NaN);
            AssertInvalid(ship => ship.Parts[1].Position.y = 2.1f);
            AssertInvalid(ship => ship.Parts[1].Rotation.w = float.NaN);
            AssertInvalid(ship => ship.Parts[1].Rotation = new Quaternion(0, 0, 0, 2));
            AssertInvalid(ship => ship.Parts[0].Position.x = 0.1f);
            AssertInvalid(ship => ship.Parts[0].Rotation = Quaternion.Euler(0, 90, 0));
            AssertInvalid(ship => ship.Name = new string('大', 21));
            AssertInvalid(ship =>
            {
                while (ship.Parts.Count <= ShipBlueprint.MaxParts)
                {
                    ship.Parts.Add(ShipLaunchTests.Part("tank.standard", Vector3.zero));
                }
            });
        }

        [Test]
        public void FailedSaveKeepsTheLastGoodDesign()
        {
            var catalog = Catalog();
            var path = Path.Combine(_folder, "ship.json");
            var blueprint = Mochi();
            Assert.IsTrue(ShipBlueprintFile.TrySave(path, blueprint, catalog, out _, out var error), error);
            var good = File.ReadAllText(path);
            blueprint.Parts[1].Id = "drive.gone";
            Assert.IsFalse(ShipBlueprintFile.TrySave(path, blueprint, catalog, out _, out error));
            Assert.AreEqual(good, File.ReadAllText(path));

            // A directory in the draft's place makes the write itself fail.
            Directory.CreateDirectory(path + ".tmp");
            Assert.IsFalse(ShipBlueprintFile.TrySave(path, Mochi("hold.large"), catalog, out _, out error));
            Assert.IsNotEmpty(error);
            Assert.AreEqual(good, File.ReadAllText(path));
            Directory.Delete(path + ".tmp");

            Assert.IsTrue(ShipBlueprintFile.TrySave(path, Mochi("hold.large"), catalog, out _, out error), error);
            Assert.AreEqual(1, Directory.GetFiles(_folder).Length);
            Assert.IsTrue(ShipBlueprintFile.TryLoad(path, catalog, out blueprint, out error), error);
            Assert.AreEqual(40, Derive(blueprint).CargoCapacity);
        }

        private static IEnumerable<TestCaseData> UnreadableSaves()
        {
            var mochi = File.ReadAllText(MochiPath);
            yield return new TestCaseData(Encoding.UTF8.GetBytes(mochi.Replace("hold.standard", "hold.gone"))).SetName("Unknown part is kept");
            yield return new TestCaseData(Encoding.UTF8.GetBytes("{\"Version\":3,\"Name\":\"Mochi\",\"Parts\":[" + Hull + "]}"))
                .SetName("Newer version is kept");
            // Not even text: reading and writing it again would change it.
            yield return new TestCaseData(new byte[] { 0xEF, 0xBB, 0xBF, (byte)'{', 0xFF, 0, 0xC3, (byte)'\r', (byte)'\n' })
                .SetName("Damaged file is kept");
            yield return new TestCaseData(new byte[0]).SetName("Empty file is kept");
            yield return new TestCaseData(Encoding.UTF8.GetBytes(mochi + new string(' ', 140000))).SetName("Too large file is kept");
        }

        [TestCaseSource(nameof(UnreadableSaves))]
        public void SavingKeepsTheFileThatCouldNotBeRead(byte[] old)
        {
            var path = WriteSave(old);
            Assert.IsTrue(ShipBlueprintFile.TrySave(path, Mochi("hold.large"), Catalog(), out var kept, out var error), error);
            Assert.AreEqual(Path.Combine(_folder, "ship.unreadable-1.json"), kept);
            CollectionAssert.AreEqual(old, File.ReadAllBytes(kept));
            Assert.IsTrue(ShipBlueprintFile.TryLoad(path, Catalog(), out var loaded, out error), error);
            Assert.AreEqual(40, Derive(loaded).CargoCapacity);
            Assert.AreEqual(2, Directory.GetFileSystemEntries(_folder).Length);
        }

        [Test]
        public void EveryUnreadableFileGetsACopyOfItsOwn()
        {
            for (var i = 1; i <= 3; i++)
            {
                var path = WriteSave(Encoding.UTF8.GetBytes($"damaged {i}"));
                Assert.IsTrue(ShipBlueprintFile.TrySave(path, Mochi(), Catalog(), out _, out var error), error);
            }
            for (var i = 1; i <= 3; i++)
            {
                Assert.AreEqual($"damaged {i}", File.ReadAllText(Path.Combine(_folder, $"ship.unreadable-{i}.json")));
            }
            Assert.AreEqual(4, Directory.GetFileSystemEntries(_folder).Length);
        }

        // Elsewhere an open file can still be renamed.
        [Test, UnityPlatform(RuntimePlatform.WindowsEditor)]
        public void SaveFailsWhenTheUnreadableFileCannotBeMovedAside()
        {
            var old = Encoding.UTF8.GetBytes("damaged");
            var path = WriteSave(old);
            // Others may read the file, but not move it.
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.IsFalse(ShipBlueprintFile.TrySave(path, Mochi(), Catalog(), out var none, out var reason));
                Assert.IsNull(none);
                Assert.IsNotEmpty(reason);
                CollectionAssert.AreEqual(old, File.ReadAllBytes(path));
                CollectionAssert.IsEmpty(Directory.GetFiles(_folder, "*unreadable*"));
            }
            Assert.IsTrue(ShipBlueprintFile.TrySave(path, Mochi(), Catalog(), out var kept, out var error), error);
            CollectionAssert.AreEqual(old, File.ReadAllBytes(kept));
        }

        [Test]
        public void FailedSaveLeavesTheUnreadableFileInPlace()
        {
            var old = Encoding.UTF8.GetBytes("damaged");
            var path = WriteSave(old);
            var invalid = Mochi();
            invalid.Parts[1].Id = "drive.gone";
            Assert.IsFalse(ShipBlueprintFile.TrySave(path, invalid, Catalog(), out var kept, out _));
            Assert.IsNull(kept);
            CollectionAssert.AreEqual(new[] { path }, Directory.GetFileSystemEntries(_folder));

            Directory.CreateDirectory(path + ".tmp");
            Assert.IsFalse(ShipBlueprintFile.TrySave(path, Mochi(), Catalog(), out kept, out _));
            Assert.IsNull(kept);
            CollectionAssert.AreEquivalent(new[] { path, path + ".tmp" }, Directory.GetFileSystemEntries(_folder));
            CollectionAssert.AreEqual(old, File.ReadAllBytes(path));
        }

        [TestCase(1)]
        [TestCase(2)]
        public void ReadableFileIsReplacedWithoutACopy(int version)
        {
            var path = WriteSave(Encoding.UTF8.GetBytes("{\"Version\":" + version + ",\"Name\":\"Mochi\",\"Parts\":[" + Hull + "]}"));
            Assert.IsTrue(ShipBlueprintFile.TryLoad(path, Catalog(), out _, out var error), error);
            Assert.IsTrue(ShipBlueprintFile.TrySave(path, Mochi(), Catalog(), out var kept, out error), error);
            Assert.IsNull(kept);
            CollectionAssert.AreEqual(new[] { path }, Directory.GetFileSystemEntries(_folder));
            AssertSaved(path, Mochi());
        }

        [Test]
        public void ReadableFileIsKeptWhenAsked()
        {
            var old = Encoding.UTF8.GetBytes(JsonUtility.ToJson(Mochi()));
            var path = WriteSave(old);
            Assert.IsTrue(ShipBlueprintFile.TrySave(path, Mochi("hold.large"), Catalog(), out var kept, out var error, true), error);
            CollectionAssert.AreEqual(old, File.ReadAllBytes(kept));
            AssertSaved(path, Mochi("hold.large"));

            File.Delete(path);
            Assert.IsTrue(ShipBlueprintFile.TrySave(path, Mochi(), Catalog(), out kept, out error, true), error);
            Assert.IsNull(kept, "Nothing there to keep");
        }

        // The state after a crash between moving the old file aside and moving the new one in.
        [Test]
        public void InterruptedSaveIsFinished()
        {
            var ship = Mochi("hold.large");
            var path = WriteSave(Encoding.UTF8.GetBytes(JsonUtility.ToJson(ship)), ".tmp");
            var aside = Path.Combine(_folder, "ship.unreadable-1.json");
            File.WriteAllText(aside, "damaged");
            Assert.IsTrue(ShipBlueprintFile.TryRecover(path, Catalog(), out var kept, out var error), error);
            Assert.IsNull(kept);
            AssertSaved(path, ship);
            Assert.AreEqual("damaged", File.ReadAllText(aside));
            CollectionAssert.AreEquivalent(new[] { path, aside }, Directory.GetFileSystemEntries(_folder));
        }

        [Test]
        public void SavingFinishesTheInterruptedSaveFirst()
        {
            var old = Encoding.UTF8.GetBytes(JsonUtility.ToJson(Mochi("hold.large")));
            var path = WriteSave(old, ".tmp");
            Assert.IsTrue(ShipBlueprintFile.TrySave(path, Mochi(), Catalog(), out var kept, out var error, true), error);
            CollectionAssert.AreEqual(old, File.ReadAllBytes(kept));
            AssertSaved(path, Mochi());
        }

        [Test, UnityPlatform(RuntimePlatform.WindowsEditor)]
        public void FailedSaveLeavesTheInterruptedOneWhole()
        {
            var old = Encoding.UTF8.GetBytes(JsonUtility.ToJson(Mochi("hold.large")));
            var path = WriteSave(old, ".tmp");
            // Others may write the file, but not move it.
            using (new FileStream(path + ".tmp", FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                Assert.IsFalse(ShipBlueprintFile.TrySave(path, Mochi(), Catalog(), out var kept, out var error));
                Assert.IsNull(kept);
                Assert.IsNotEmpty(error);
            }
            CollectionAssert.AreEqual(old, File.ReadAllBytes(path + ".tmp"));
            CollectionAssert.AreEqual(new[] { path + ".tmp" }, Directory.GetFileSystemEntries(_folder));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DamagedDraftWithoutASaveIsKept(bool save)
        {
            var old = Encoding.UTF8.GetBytes("{\"Version\":2");
            var path = WriteSave(old, ".tmp");
            string kept, error;
            var done = save
                ? ShipBlueprintFile.TrySave(path, Mochi(), Catalog(), out kept, out error)
                : ShipBlueprintFile.TryRecover(path, Catalog(), out kept, out error);
            Assert.IsTrue(done, error);
            Assert.AreEqual(Path.Combine(_folder, "ship.unreadable-1.json"), kept);
            CollectionAssert.AreEqual(old, File.ReadAllBytes(kept));
            CollectionAssert.AreEquivalent(save ? new[] { path, kept } : new[] { kept }, Directory.GetFileSystemEntries(_folder));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DraftBesideASaveIsNoInterruptedSave(bool whole)
        {
            var draft = Encoding.UTF8.GetBytes(whole ? JsonUtility.ToJson(Mochi("hold.large")) : "{\"Version\":2");
            WriteSave(draft, ".tmp");
            var path = WriteSave(Encoding.UTF8.GetBytes(JsonUtility.ToJson(Mochi())));
            Assert.IsTrue(ShipBlueprintFile.TryRecover(path, Catalog(), out var kept, out var error), error);
            Assert.IsNull(kept);
            AssertSaved(path, Mochi());
            CollectionAssert.AreEqual(draft, File.ReadAllBytes(path + ".tmp"));

            Assert.IsTrue(ShipBlueprintFile.TrySave(path, Mochi("hold.large"), Catalog(), out kept, out error), error);
            Assert.IsNull(kept);
            AssertSaved(path, Mochi("hold.large"));
            CollectionAssert.AreEqual(new[] { path }, Directory.GetFileSystemEntries(_folder));
        }

        [Test]
        public void NothingSavedIsNothingToRecover()
        {
            Assert.IsTrue(ShipBlueprintFile.TryRecover(Path.Combine(_folder, "ship.json"), Catalog(), out var kept, out var error), error);
            Assert.IsNull(kept);
            Assert.IsFalse(Directory.Exists(_folder));
        }

        private static void AssertSaved(string path, ShipBlueprint ship)
        {
            Assert.IsTrue(ShipBlueprintFile.TryLoad(path, Catalog(), out var loaded, out var error), error);
            Assert.AreEqual(JsonUtility.ToJson(ship), JsonUtility.ToJson(loaded));
        }

        private string WriteSave(byte[] content, string suffix = "")
        {
            Directory.CreateDirectory(_folder);
            var path = Path.Combine(_folder, "ship.json");
            File.WriteAllBytes(path + suffix, content);
            return path;
        }

        [Test]
        public void MissingAndOversizedFilesDoNotThrow()
        {
            var path = Path.Combine(_folder, "ship.json");
            Assert.IsFalse(ShipBlueprintFile.TryLoad(path, Catalog(), out _, out var error));
            Assert.IsNotEmpty(error);
            Directory.CreateDirectory(_folder);
            File.WriteAllText(path, File.ReadAllText(MochiPath) + new string(' ', 140000));
            Assert.IsFalse(ShipBlueprintFile.TryLoad(path, Catalog(), out var blueprint, out error));
            Assert.IsNull(blueprint);
            Assert.IsNotEmpty(error);
        }

        [TestCase("drive.booster")]
        [TestCase("tank.standard")]
        [TestCase("solar.wing")]
        [TestCase("collector.scoop")]
        [TestCase("hold.standard")]
        public void IncompleteDraftCanBeSavedButCannotFly(string missing)
        {
            var draft = Mochi();
            draft.Parts.RemoveAll(part => part.Id == missing);
            Assert.IsTrue(ShipBlueprintFile.TrySave(Path.Combine(_folder, "draft.json"), draft, Catalog(), out _, out var error), error);
            var specs = Derive(draft);
            Assert.IsFalse(specs.Flightworthy);
            using var world = new Unity.Entities.World("Incomplete ship");
            var ship = world.EntityManager.CreateEntity();
            Assert.Throws<InvalidOperationException>(() => specs.Outfit(world.EntityManager, ship, draft.Name));
            Assert.IsFalse(world.EntityManager.HasComponent<ShipName>(ship));
        }

        private static void AssertInvalid(Action<ShipBlueprint> damage)
        {
            var blueprint = Mochi();
            damage(blueprint);
            Assert.IsFalse(blueprint.TryDerive(Catalog(), out var specs, out var error));
            Assert.IsNotEmpty(error);
            Assert.AreEqual(0, specs.Price);
        }

        // Accepted by the blueprint, but its squared length is 1.0008.
        private static ShipBlueprint LongRotation()
        {
            var blueprint = Mochi();
            var tank = blueprint.Parts[3];
            Assert.AreEqual("tank.standard", tank.Id);
            tank.Position = new Vector3(-1.58301f, 0.5866257f, -1.43301f);
            tank.Rotation = new Quaternion(0.7074f, -0.7074f, 0, 0);
            Derive(blueprint);
            return blueprint;
        }

        // The start of the list's memory, which tells a kept buffer from a new one of the same size.
        private static NativeArray<T> Buffer<T>(ClaySurface surface, string name) where T : unmanaged
        {
            return Kept<NativeList<T>>(surface, name).AsArray().GetSubArray(0, 1);
        }

        // A list the surface keeps in its bricks.
        internal static T Kept<T>(ClaySurface surface, string name)
        {
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var bricks = typeof(ClaySurface).GetField("_bricks", hidden);
            Assert.IsNotNull(bricks);
            var field = typeof(ClayBricks).GetField(name, hidden);
            Assert.IsNotNull(field, name);
            return (T)field.GetValue(bricks.GetValue(surface));
        }

        private static void AssertDisposed<T>(NativeArray<T> buffer) where T : unmanaged
        {
            Assert.Throws<ObjectDisposedException>(() => _ = buffer[0]);
        }

        internal static Bounds Measure(in ClayField field)
        {
            var surface = new ClaySurface();
            try
            {
                return Measure(surface, field);
            }
            finally
            {
                surface.Dispose();
            }
        }

        private static Bounds Measure(ClaySurface surface, in ClayField field)
        {
            var mesh = new Mesh();
            try
            {
                // Whatever the last design left to do is done first, so the whole surface of this one comes next.
                surface.Finish(mesh, field, false);
                Assert.IsFalse(surface.Update(mesh, field, true));
                mesh.Clear();
                JobHandle.ScheduleBatchedJobs();
                var clock = Stopwatch.StartNew();
                while (!surface.Drawn)
                {
                    Assert.Less(clock.Elapsed.TotalSeconds, 60, "The clay surface was not built");
                    System.Threading.Thread.Yield();
                    surface.Update(mesh, field, false);
                }
                surface.ShowWhole(mesh);
                AssertClosed(mesh);
                var vertices = mesh.vertices;
                var bounds = new Bounds(vertices[0], Vector3.zero);
                foreach (var vertex in vertices)
                {
                    bounds.Encapsulate(vertex);
                }
                return bounds;
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        private static void AssertClosed(Mesh mesh)
        {
            var vertices = mesh.vertices;
            var indices = mesh.triangles;
            Assert.Greater(indices.Length, 0);
            var edges = new Dictionary<(int, int), int>();
            var invalid = 0;
            var longest = 0f;
            for (var i = 0; i < indices.Length; i++)
            {
                var a = indices[i];
                var b = indices[i % 3 == 2 ? i - 2 : i + 1];
                if (a < 0 || a >= vertices.Length || b < 0 || b >= vertices.Length)
                {
                    invalid++;
                    continue;
                }
                longest = math.max(longest, math.distance(vertices[a], vertices[b]));
                var key = (math.min(a, b), math.max(a, b));
                edges.TryGetValue(key, out var balance);
                edges[key] = balance + (a < b ? 1 : a > b ? -1 : 0);
            }
            Assert.AreEqual(0, invalid, "Triangle indices outside the mesh");
            // Connected vertices are at most two cells apart on two axes and one on the third.
            Assert.Less(longest, 0.151f, "A triangle uses a vertex from an unrelated cell");
            foreach (var balance in edges.Values)
            {
                Assert.AreEqual(0, balance, "Open edge in the surface");
            }
        }
    }
}
