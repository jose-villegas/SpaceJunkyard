using System;
using System.Collections;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Random = Unity.Mathematics.Random;

namespace SpaceJunkyard.Tests.Clay
{
    public class PartTableTests
    {
        // As Burst compiles both, which is what the clay is made with.
        [BurstCompile(CompileSynchronously = true)]
        private struct CompareJob : IJob
        {
            internal ShapeReference Piece;
            internal int Part;
            internal NativeArray<int> Off;

            public void Execute()
            {
                CountWithoutBurst(ref Off);
                var random = new Random(5);
                for (var i = 0; i < 200000; i++)
                {
                    var point = random.NextFloat3(-2, 2);
                    var sides = float3x3.Scale(random.NextFloat3(0, i % 3 * 0.2f));
                    var spread = math.abs(sides.c0) + math.abs(sides.c1) + math.abs(sides.c2);
                    var radius = math.sqrt(math.lengthsq(sides.c0) + math.lengthsq(sides.c1) + math.lengthsq(sides.c2));
                    Off[0] += Differs(Piece.Distance(point), PartTable.Distance(Part, point));
                    Off[1] += Differs(Piece.Nearest(point, spread, radius), PartTable.Nearest(Part, point, spread, radius));
                    var way = math.normalize(point);
                    Off[2] += math.abs(Piece.Extent(way) - PartTable.Extent(Part, way)) > 1e-6f ? 1 : 0;
                }
            }

            // Left out by Burst, so it only counts where the job fell back to plain C#.
            [BurstDiscard]
            private static void CountWithoutBurst(ref NativeArray<int> off)
            {
                off[3]++;
            }

            private static int Differs(float one, float other)
            {
                return math.asuint(one) != math.asuint(other) ? 1 : 0;
            }
        }

        [TestCase("drive.booster", ClayShape.Booster)]
        [TestCase("tank.standard", ClayShape.Tank)]
        [TestCase("collector.scoop", ClayShape.Collector)]
        [TestCase("hold.standard", ClayShape.Hold)]
        [TestCase("hold.large", ClayShape.LargeHold)]
        [TestCase("frame.beam", ClayShape.Beam)]
        public void ThePartMeasuresTheSameBitsAsTheCode(string id, object shape)
        {
            Assert.IsTrue(PartLibrary.TryFind(id, out var part));
            var piece = new ShapeReference { Shape = (ClayShape)shape };
            using var off = new NativeArray<int>(4, Allocator.TempJob);
            new CompareJob { Piece = piece, Part = part, Off = off }.Schedule().Complete();
            Assert.AreEqual(0, off[3], "Burst did not compile the comparison");
            Assert.AreEqual(0, off[0], "Distances that differ");
            Assert.AreEqual(0, off[1], "Bounds of boxes that differ");
            Assert.AreEqual(0, off[2], "Reaches that differ");
            var row = PartTable.Row(part);
            CollectionAssert.AreEqual(Enumerable.Range(0, piece.Parts()).Select(piece.Solid),
                Enumerable.Range(row.FirstSolid, row.Solids).Select(PartTable.Solid));
        }

        // The old shapes came in this order, and equal places are told apart by it.
        [Test]
        public void ThePlacesFollowTheCatalogueInAnyOrderOfLoading()
        {
            var (catalog, parts) = (Resources.Load<ShipCatalog>("Modules"), Resources.LoadAll<BakedPart>("Parts"));
            try
            {
                PartLibrary.Use(catalog, parts.OrderByDescending(part => part.name));
                var ids = new[] { "hull.command", "drive.booster", "tank.standard", "solar.wing", "collector.scoop", "hold.standard", "hold.large", "frame.beam" };
                for (var i = 0; i < ids.Length; i++)
                {
                    Assert.IsTrue(PartLibrary.TryFind(ids[i], out var place), ids[i]);
                    Assert.AreEqual(i, place, ids[i]);
                }
                Assert.AreEqual(ids.Length, PartTable.Count);
            }
            finally
            {
                PartLibrary.Load();
            }
        }

        private struct SlowJob : IJob
        {
            public void Execute()
            {
                Thread.Sleep(300);
            }
        }

        // A ship check can still run after its yard is gone, and would read a part of each fill.
        [Test]
        public void ANewFillWaitsForWhoeverStillReads()
        {
            var job = new SlowJob().Schedule();
            JobHandle.ScheduleBatchedJobs();
            PartLibrary.Watch(job);
            Assert.IsFalse(job.IsCompleted, "Nothing to wait for");
            PartLibrary.Load();
            Assert.IsTrue(job.IsCompleted);
        }

        // Stands in for a part of the game until the test is over, however it ends.
        private BakedPart _marked;

        [UnityTearDown]
        public IEnumerator PutBack()
        {
            if (_marked is null)
            {
                yield break;
            }
            if (Application.isPlaying)
            {
                yield return new ExitPlayMode();
            }
            PartLibrary.Load();
            UnityEngine.Object.DestroyImmediate(_marked);
            _marked = null;
        }

        // Jobs of the game may be reading the table.
        [UnityTest]
        public IEnumerator APartChangedWhilePlayingWaitsForTheEnd()
        {
            yield return new EnterPlayMode();
            var parts = Resources.LoadAll<BakedPart>("Parts");
            _marked = UnityEngine.Object.Instantiate(parts.Single(part => part.name == "tank.standard"));
            (_marked.name, _marked.hideFlags, _marked.Bound) = ("tank.standard", HideFlags.DontSave, 9);
            PartLibrary.Use(Resources.Load<ShipCatalog>("Modules"), parts.Where(part => part.name != "tank.standard").Append(_marked));
            AssetDatabase.ImportAsset("Assets/Ships/Resources/Parts/tank.standard.part", ImportAssetOptions.ForceUpdate);
            var playing = TankBound();
            yield return new ExitPlayMode();
            Assert.AreEqual(9, playing, "Filled while playing");
            // The Editor may say that it has stopped a few frames later.
            for (var i = 0; i < 10 && TankBound() == 9; i++)
            {
                yield return null;
            }
            Assert.Less(TankBound(), 2, "Not filled afterwards");
        }

        private static float TankBound()
        {
            Assert.IsTrue(PartLibrary.TryFind("tank.standard", out var tank));
            return PartTable.Row(tank).Bound;
        }

        [Test]
        public void OnlyTheBoosterBurns()
        {
            Assert.IsTrue(PartLibrary.TryFindNozzle("drive.booster", out var x));
            Assert.AreEqual(1.05f, x);
            foreach (var id in new[] { "hull.command", "tank.standard", "solar.wing", "collector.scoop", "hold.standard", "hold.large", "frame.beam" })
            {
                Assert.IsFalse(PartLibrary.TryFindNozzle(id, out _), id);
            }
        }

        [Test]
        public void EveryPartButTheHullStands()
        {
            foreach (var module in ShipBlueprintTests.Catalog().Modules)
            {
                Assert.AreEqual(!module.Root, PartLibrary.TryFindStand(module.Id, out var stand), module.Id);
                Assert.AreEqual(module.Id == ShipClay.Wing, stand.Rig, module.Id);
                Assert.AreEqual(module.Id == ShipClay.Booster, stand.Engine, module.Id);
                Assert.AreEqual(!module.Root && module.Id != ShipClay.Wing, stand.Long, module.Id);
            }
            PartLibrary.TryFindStand(ShipClay.Booster, out var booster);
            Assert.AreEqual((math.up(), math.left()), (booster.Out, booster.Front));
            Assert.AreEqual((new float3(0, -0.57f, 0), new float2(-1.28f, 0)), (booster.Pivot, booster.Ends));
        }

        [Test]
        public void OnlyTheWingHasAMast()
        {
            foreach (var module in ShipBlueprintTests.Catalog().Modules)
            {
                Assert.AreEqual(module.Id == ShipClay.Wing, PartLibrary.TryFindMast(module.Id, out _), module.Id);
            }
            // Straight up from the foot, with the panels standing up towards the nose or the tail.
            PartLibrary.TryFindMast(ShipClay.Wing, out var mast);
            Assert.AreEqual(1.73f, mast.Length);
            Assert.Less(math.distance(new float3(0, 1.73f, 0), mast.Hinge.pos), 1e-5f);
            Assert.Less(math.distance(new float3(0, 1, 0), math.rotate(mast.Hinge, new float3(0, 0, 1))), 1e-5f);
        }

        // What was there before stays when a fill is refused.
        [Test]
        public void ATableWithAPartMissingOrTwiceIsRefused()
        {
            var (catalog, parts) = (Resources.Load<ShipCatalog>("Modules"), Resources.LoadAll<BakedPart>("Parts"));
            StringAssert.Contains("tank.standard",
                Assert.Throws<InvalidOperationException>(() => PartLibrary.Use(catalog, parts.Where(part => part.name != "tank.standard"))).Message);
            StringAssert.Contains("Modules.asset", Assert.Throws<InvalidOperationException>(() => PartLibrary.Use(null, parts)).Message);
            StringAssert.Contains("Two parts",
                Assert.Throws<InvalidOperationException>(() => PartLibrary.Use(catalog, parts.Append(parts[0]))).Message);
            Assert.Throws<ArgumentException>(() => PartTable.Fill(parts.Where(part => !part.Hull).ToArray()));
            Assert.IsTrue(PartLibrary.TryFind("tank.standard", out var tank));
            Assert.AreEqual(-0.55f, PartTable.Distance(tank, 0), 1e-6f);
        }
    }
}
