using System;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.Models;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Tests.Yard.Checks;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Tests.Ships
{
    public sealed class EngineLeanTests
    {
        private const double Rounding = 2e-3;
        private const float BesideTheHull = 1.84f;
        private static readonly double3 Nose = new(-1, 0, 0);

        private struct Answer
        {
            internal ShipBalance Balance;
            internal double[] Throttles;
            internal double3[] Ways;

            internal readonly double Lean(Engine[] engines)
            {
                var most = 0.0;
                for (var i = 0; i < engines.Length; i++)
                {
                    most = math.max(most, Degrees(engines[i].Push, Ways[i]));
                }
                return most;
            }
        }

        // One booster behind a ship whose centre of mass is at zero. Straight, its line may miss the centre by 0.4.
        [TestCase(2, 0.4, true, 0)]
        [TestCase(2, 0.5, true, 2.85)]
        [TestCase(2, 0.7, true, 8.41)]
        [TestCase(2, 0.8, false, 0)]
        [TestCase(3, 0.9, true, 9.35)]
        [TestCase(3, 1.0, false, 0)]
        public void ABoosterALittleBesideTheCentreLeansJustEnough(double back, double beside, bool flies, double lean)
        {
            var engines = One(back, beside);
            var answer = Find(engines, double3.zero);
            Assert.AreEqual(flies, answer.Balance.Flies);
            // The least lean is found in steps of 0.08 degrees.
            Assert.AreEqual(lean, answer.Lean(engines), 0.1);
            if (flies)
            {
                Assert.AreEqual(1, answer.Throttles[0], Rounding, "One engine has no reason to hold back");
                AssertBalanced(engines, answer, double3.zero);
            }
            else
            {
                Assert.AreEqual(0, answer.Throttles[0]);
            }
        }

        // With 10 degrees both push. The least lean lets only the second one fly the ship, another way than before.
        [Test]
        public void TheLeastLeanIsFoundWhereItNeedsAnotherForward()
        {
            var engines = new[]
            {
                new Engine { Place = new double3(2, 0, 1), Push = math.normalize(new double3(-1, 0, -1)) },
                new Engine { Place = new double3(1.5, 0, -2.5), Push = math.normalize(new double3(-1, 0, 1)) }
            };
            var answer = Find(engines, 0, 0, 0, 0);
            Assert.IsTrue(answer.Balance.Flies);
            Assert.AreEqual(6.2, answer.Lean(engines), 0.1);
            AssertBalanced(engines, answer, 0);
        }

        // Ways may have room for more engines than there are.
        [Test]
        public void AsManyEnginesAsAShipCanHaveLeanTogether()
        {
            var engines = Crowd();
            var (throttles, ways) = (new double[engines.Length], new double3[engines.Length + 1]);
            var answer = new Answer
            {
                Throttles = throttles, Ways = ways,
                Balance = ShipBalance.Find(engines, new double3[1], 16, throttles, ways, new int[1])
            };
            Assert.IsTrue(answer.Balance.Flies);
            Assert.That(answer.Lean(engines), Is.InRange(0.5, 10));
            AssertBalanced(engines, answer, 0);
        }

        [Test]
        public void ASearchForTheLeastLeanStopsMidway()
        {
            var engines = Crowd();
            var whole = Run(engines, double.MaxValue, out var early);
            Assert.IsFalse(early);
            Assert.IsTrue(whole.Balance.Flies);
            // Straight, the ship is refused early on. A slow worker may start late or a fast one be done, so there are more tries.
            foreach (var share in new[] { 0.6, 0.5, 0.4, 0.3, 0.2 })
            {
                var stopped = Run(engines, share * whole.Time, out early);
                if (early)
                {
                    TestContext.WriteLine($"{whole.Time:F1} ms for all of it, ended {stopped.Time - share * whole.Time:F1} ms after the stop");
                    Assert.IsFalse(stopped.Balance.Flies);
                    return;
                }
            }
            Assert.Fail("It was always done before it could be stopped.");
        }

        private static (ShipBalance Balance, double Time) Run(Engine[] engines, double stopAfter, out bool early)
        {
            using var job = new FindJob(engines);
            var clock = Stopwatch.StartNew();
            var work = job.Schedule();
            JobHandle.ScheduleBatchedJobs();
            while (!work.IsCompleted && clock.Elapsed.TotalMilliseconds < stopAfter)
            {
                System.Threading.Thread.Yield();
            }
            early = !work.IsCompleted;
            job.Stop();
            work.Complete();
            return (job.Result.Value, clock.Elapsed.TotalMilliseconds);
        }

        // 127 engines behind the ship and to one side, a little askew.
        internal static Engine[] Crowd()
        {
            var random = new Unity.Mathematics.Random(59);
            var engines = new Engine[ShipBlueprint.MaxParts - 1];
            for (var i = 0; i < engines.Length; i++)
            {
                var turn = random.NextDouble(-0.1, 0.1);
                engines[i] = new Engine
                {
                    Place = random.NextDouble3(new double3(2, -0.5, 0.9), new double3(4, 0.5, 1.5)),
                    Push = new double3(-math.cos(turn), 0, math.sin(turn))
                };
            }
            return engines;
        }

        [BurstCompile]
        internal struct FindJob : IJob, IDisposable
        {
            internal NativeReference<ShipBalance> Result;
            [ReadOnly] private NativeArray<Engine> _engines;
            [ReadOnly] private NativeArray<double3> _centres;
            private NativeArray<double> _throttles;
            private NativeArray<double3> _ways;
            // The main thread writes it while the job runs.
            [NativeDisableContainerSafetyRestriction] private NativeArray<int> _stop;

            internal FindJob(Engine[] engines)
            {
                Result = new NativeReference<ShipBalance>(Allocator.Persistent);
                _engines = new NativeArray<Engine>(engines, Allocator.Persistent);
                _centres = new NativeArray<double3>(CentreOfMass.Loads, Allocator.Persistent);
                _throttles = new NativeArray<double>(engines.Length, Allocator.Persistent);
                _ways = new NativeArray<double3>(engines.Length, Allocator.Persistent);
                _stop = new NativeArray<int>(1, Allocator.Persistent);
            }

            public void Dispose()
            {
                Result.Dispose();
                _engines.Dispose();
                _centres.Dispose();
                _throttles.Dispose();
                _ways.Dispose();
                _stop.Dispose();
            }

            public void Execute()
            {
                Result.Value = ShipBalance.Find(_engines.AsReadOnlySpan(), _centres.AsReadOnlySpan(), 16, _throttles.AsSpan(),
                    _ways.AsSpan(), _stop.AsSpan());
            }

            internal readonly void Stop()
            {
                System.Threading.Volatile.Write(ref _stop.AsSpan()[0], 1);
            }
        }

        // 51 places for one booster, 1 to 3 behind the centre and 0 to 1.6 beside it. Without lean 15 of them fly.
        [Test]
        public void LeaningLetsNineMoreOfTheFiftyOneLayoutsFly()
        {
            var (straight, leaning) = (0, 0);
            for (var back = 1; back <= 3; back++)
            {
                for (var step = 0; step <= 16; step++)
                {
                    var engines = One(back, step / 10.0);
                    var answer = Find(engines, double3.zero);
                    straight += answer.Balance.Flies && answer.Ways[0].Equals(Nose) ? 1 : 0;
                    leaning += answer.Balance.Flies && !answer.Ways[0].Equals(Nose) ? 1 : 0;
                }
            }
            Assert.AreEqual((15, 9), (straight, leaning));
        }

        // What flies without lean flies as it always did: straight engines, and the very throttles of a solver that knows no lean.
        [Test]
        public void ABalancedShipIsNotTouched()
        {
            var flying = 0;
            for (var seed = 1u; seed <= 60; seed++)
            {
                var (engines, centres) = Scattered(seed, 3);
                var plain = new double[engines.Length];
                var answer = Find(engines, centres);
                if (!answer.Balance.Flies || Throttles.Solve(engines, centres, answer.Balance.Forward, plain) == 0)
                {
                    continue;
                }
                flying++;
                CollectionAssert.AreEqual(plain, answer.Throttles, $"{seed}");
                for (var i = 0; i < engines.Length; i++)
                {
                    Assert.AreEqual(math.normalize(engines[i].Push), answer.Ways[i], $"{seed}");
                }
            }
            Assert.Greater(flying, 10);
        }

        [Test]
        public void OneSettingHoldsAtAllFourLoadsAndNothingLeansTooFar()
        {
            var leaning = 0;
            for (var seed = 1u; seed <= 120; seed++)
            {
                var (engines, centres) = Scattered(seed, 1 + (int)(seed % 4));
                var answer = Find(engines, centres);
                Assert.IsTrue(math.all(math.isfinite(answer.Balance.Forward)) && math.isfinite(answer.Balance.Push), $"{seed}");
                for (var i = 0; i < engines.Length; i++)
                {
                    Assert.IsTrue(math.all(math.isfinite(answer.Ways[i])) && math.isfinite(answer.Throttles[i]), $"{seed}");
                    Assert.AreEqual(1, math.length(answer.Ways[i]), 1e-9, $"{seed}");
                    Assert.LessOrEqual(Degrees(engines[i].Push, answer.Ways[i]), 10 + 1e-6, $"{seed}");
                    Assert.IsTrue(answer.Throttles[i] > 0 || answer.Ways[i].Equals(math.normalize(engines[i].Push)), "Dark and straight");
                }
                if (!answer.Balance.Flies)
                {
                    continue;
                }
                leaning += answer.Lean(engines) > 0 ? 1 : 0;
                foreach (var centre in centres)
                {
                    AssertBalanced(engines, answer, centre);
                }
            }
            Assert.Greater(leaning, 8);
        }

        [Test]
        public void AMirroredShipLeansTheMirroredWay()
        {
            var mirror = new double3(1, 1, -1);
            var leaning = 0;
            for (var seed = 1u; seed <= 120; seed++)
            {
                var (engines, centres) = Scattered(seed, 1 + (int)(seed % 2));
                var one = Find(engines, centres);
                if (!one.Balance.Flies || one.Lean(engines) == 0)
                {
                    continue;
                }
                leaning++;
                var other = Find(engines.Select(engine => new Engine { Place = engine.Place * mirror, Push = engine.Push * mirror }).ToArray(),
                    centres.Select(centre => centre * mirror).ToArray());
                Assert.AreEqual(one.Balance.Push, other.Balance.Push, Rounding, $"{seed}");
                AssertNear(one.Balance.Forward * mirror, other.Balance.Forward);
                for (var i = 0; i < engines.Length; i++)
                {
                    Assert.AreEqual(one.Throttles[i], other.Throttles[i], Rounding, $"{seed}");
                    AssertNear(one.Ways[i] * mirror, other.Ways[i]);
                }
            }
            Assert.Greater(leaning, 8);
        }

        // Its price line goes straight through the part, so there is no side to lean to and nothing to divide by.
        [Test]
        public void EnginesWithoutASideToLeanToGiveNumbers()
        {
            foreach (var engines in new[]
                     {
                         One(0, 0), One(0, 3), new[] { One(2, 0)[0], new Engine { Place = new double3(-2, 0, 0), Push = -Nose } },
                         new[] { new Engine { Place = new double3(2, 0, 2), Push = Nose }, new Engine { Place = new double3(2, 0, 2), Push = -Nose } }
                     })
            {
                var answer = Find(engines, double3.zero);
                Assert.IsTrue(math.isfinite(answer.Balance.Push) && math.all(math.isfinite(answer.Balance.Forward)));
                Assert.IsTrue(answer.Ways.All(way => math.all(math.isfinite(way))) && answer.Throttles.All(math.isfinite));
            }
        }

        [Test]
        public void TheFlightPushesAsTheYardPromised()
        {
            var ship = Lopsided();
            var catalog = ShipBlueprintTests.Catalog();
            var job = new ShipBalanceJob(ship, catalog);
            try
            {
                job.Execute();
                var setup = job.Drive();
                Assert.IsTrue(setup.Balance.Flies);
                var part = ship.Parts[setup.Engines[0].Part];
                var axis = (float3)(part.Rotation * Vector3.left);
                Assert.That(Degrees(axis, setup.Engines[0].Direction), Is.InRange(0.5, 10));
                var (push, turn) = (float3.zero, float3.zero);
                foreach (var engine in setup.Engines)
                {
                    var force = engine.Direction * (engine.FullPush * engine.Throttle);
                    push += force;
                    turn += math.cross(engine.Place - (float3)setup.Drive.Mass.Filled(1, 1), force);
                }
                Assert.AreEqual(1 / setup.Balance.BurnSeconds, math.dot(push, setup.Drive.Forward), 1e-4);
                AssertNear(setup.Drive.Forward, math.normalize(push));
                Assert.LessOrEqual(math.cmax(math.abs(turn)), (Throttles.Miss + 0.01) * math.length(push));
                Assert.AreEqual(axis, job.Drive(false).Engines[0].Direction, "Borrowed engines push straight");
            }
            finally
            {
                job.Dispose(default);
            }
        }

        // The clay stays still: only the push leans, and the flame with it.
        [Test]
        public void ALaunchKeepsTheOpeningStraightWhileThePushLeans()
        {
            var ship = Lopsided();
            var job = new ShipBalanceJob(ship, ShipBlueprintTests.Catalog());
            using var world = new Unity.Entities.World("Lean");
            var clay = new Mesh();
            try
            {
                job.Execute();
                var drive = job.Drive();
                var launch = new ShipLaunch { Name = ShipName.From("Lean"), Specs = ShipBlueprintTests.Derive(ship) };
                var manager = world.EntityManager;
                // A launch asks it for the number of its deal.
                manager.CreateEntity(typeof(Ledger));
                ClayShipSystem.Send(manager, launch, ship, clay, drive: drive);
                using var requests = manager.CreateEntityQuery(typeof(EngineNozzle));
                var request = requests.GetSingletonEntity();
                var nozzle = manager.GetBuffer<EngineNozzle>(request)[0];
                AssertNear(new double3(1, 0, 0), nozzle.Direction);
                Assert.AreEqual(drive.Engines[0].Direction, manager.GetBuffer<ShipEngine>(request)[0].Direction);
                Assert.Greater(Degrees(nozzle.Direction, -manager.GetBuffer<ShipEngine>(request)[0].Direction), 0.5);
                Assert.That(nozzle.Rim, Is.InRange(0.1f, 0.5f), "The clay ends a little in front of the flame's root");
            }
            finally
            {
                job.Dispose(default);
                UnityEngine.Object.DestroyImmediate(clay);
            }
        }

        [Test]
        public void TheYardShowsTheLeanedPush()
        {
            var ship = Lopsided();
            var catalog = ShipBlueprintTests.Catalog();
            var job = new ShipBalanceJob(ship, catalog);
            using var preview = new YardBalancePreview(catalog);
            try
            {
                job.Execute();
                var setup = job.Drive();
                preview.Show(new ShipDraft(catalog, ship), default, false, false, job.Result, job.ThrottlesByPart(), setup.Engines);
                Assert.AreEqual(setup.Engines[0].Direction, preview.Ways[0]);
                Assert.AreEqual(setup.Engines[0].Throttle, preview.Throttles[0]);
                Assert.Greater(Degrees((float3)preview.Engines[0].Push, preview.Ways[0]), 0.5);
            }
            finally
            {
                job.Dispose(default);
            }
        }

        // The flame leaves the opening's middle line only within the last stretch before the rim, and is straight from there on.
        [Test]
        public void TheFlameBendsAtTheRimAndItsBoundsHoldIt()
        {
            var axis = new float3(1, 0, 0);
            var way = math.normalize(new float3(1, 0, math.tan(math.radians(10f))));
            const float Rim = 0.29f;
            const float Bend = 0.216f;
            const float Length = 4.7f;
            AssertNear(axis * 0.05f, FlameBend.At(axis, way, Rim, Bend, 0.05f));
            var rim = FlameBend.At(axis, way, Rim, Bend, Rim);
            Assert.AreEqual(Rim, rim.x, 1e-3f);
            Assert.That(rim.z, Is.InRange(0.001f, 0.1f * Bend));
            AssertNear(rim + way * (Length - Rim), FlameBend.At(axis, way, Rim, Bend, Length));
            var bounds = FlameBend.Bounds(float3.zero, axis, way, new float2(Rim, Bend), new float2(0, Length), 0.36f);
            for (var along = 0f; along <= Length; along += 0.05f)
            {
                Assert.IsTrue(bounds.Contains(FlameBend.At(axis, way, Rim, Bend, along)), $"{along}");
            }
            for (var along = 0f; along <= Length; along += 0.5f)
            {
                AssertNear(axis * along, FlameBend.At(axis, axis, Rim, Bend, along));
            }
        }

        // With the rim close to the root or at it, the flame still starts in the middle of the opening and along it.
        [TestCase(0)]
        [TestCase(0.01f)]
        [TestCase(0.1f)]
        public void TheBendNeverStartsBeforeTheRoot(float rim)
        {
            var axis = new float3(1, 0, 0);
            var way = math.normalize(new float3(1, 0, math.tan(math.radians(10f))));
            AssertNear(0, FlameBend.At(axis, way, rim, FlameBend.Length(rim, 0.36f), 0));
            var end = FlameBend.At(axis, way, rim, FlameBend.Length(rim, 0.36f), 2);
            Assert.IsTrue(math.all(math.isfinite(end)));
            AssertNear(way, math.normalize(end - FlameBend.At(axis, way, rim, FlameBend.Length(rim, 0.36f), 1)));
        }

        [Test]
        public void TheFlameLeavesAgainstThePush()
        {
            var push = math.normalize(new float3(-1, 0, 0.1f));
            AssertNear(-push, FlameBend.Way(push, new float3(1, 0, 0), float4x4.identity));
            // The frame turns the ship and makes it smaller.
            var frame = float4x4.TRS(new float3(5, 0, 0), quaternion.RotateY(math.PI / 2), 0.25f);
            AssertNear(-math.rotate(quaternion.RotateY(math.PI / 2), push), FlameBend.Way(push, new float3(1, 0, 0), frame));
            Assert.AreEqual(new float3(1, 0, 0), FlameBend.Way(0, new float3(1, 0, 0), frame), "Without a push, along the opening");
        }

        // Without the lean such a ship counts as one that never balances, and a tapped hold could ground it.
        [Test]
        public void ATapOnAShipThatNeedsItsLeanKeepsItFlying()
        {
            var ship = Lopsided();
            var catalog = ShipBlueprintTests.Catalog();
            Assert.IsTrue(catalog.TryFind("hold.standard", out var hold));
            var keeper = PushKeeper.Of(ship, catalog, hold);
            Assert.IsFalse(keeper.Keeps(new Pose(new Vector3(0, 0, 0), Quaternion.identity), default), "Not straight");
            keeper.AllowLean();
            Assert.IsTrue(keeper.Keeps(new Pose(new Vector3(0, 0, 0.5f), Quaternion.identity), default));
            Assert.IsFalse(keeper.Keeps(new Pose(new Vector3(0, 0, -5), Quaternion.identity), default));
        }

        // Mochi with one booster, a little too far beside the centre of mass to push straight.
        internal static ShipBlueprint Lopsided()
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id == "drive.booster");
            var middle = CentreOfMass.Of(ship, ShipBlueprintTests.Catalog()).Filled(1, 1);
            Assert.Less(math.abs(middle.z), BesideTheHull);
            ship.Parts.Insert(1, ShipLaunchTests.Part("drive.booster", new Vector3(2.3f, -0.13f, 0.62f), Quaternion.identity));
            return ship;
        }

        private static Engine[] One(double back, double beside)
        {
            return new[] { new Engine { Place = new double3(back, 0, beside), Push = Nose } };
        }

        // Engines at the back, most of them straight, and a centre of mass that moves a little with the load.
        private static (Engine[] Engines, double3[] Centres) Scattered(uint seed, int count)
        {
            var random = new Unity.Mathematics.Random(unchecked(seed * 7919 + 1));
            var engines = new Engine[count];
            for (var i = 0; i < count; i++)
            {
                var turn = random.NextInt(10) < 7 ? 0 : random.NextDouble(-0.5, 0.5);
                engines[i] = new Engine
                {
                    Place = new double3(random.NextDouble(0.5, 3), random.NextDouble(-0.6, 0.6), random.NextDouble(-1.2, 1.2)),
                    Push = new double3(-math.cos(turn), 0, math.sin(turn))
                };
            }
            var centres = new double3[CentreOfMass.Loads];
            for (var i = 0; i < centres.Length; i++)
            {
                centres[i] = random.NextDouble3(-0.15, 0.15);
            }
            return (engines, centres);
        }

        private static Answer Find(Engine[] engines, params double3[] centres)
        {
            var answer = new Answer { Throttles = new double[engines.Length], Ways = new double3[engines.Length] };
            answer.Balance = ShipBalance.Find(engines, centres, 16, answer.Throttles, answer.Ways, new int[1]);
            return answer;
        }

        private static void AssertBalanced(Engine[] engines, in Answer answer, double3 centre)
        {
            var (push, turn) = (double3.zero, double3.zero);
            for (var i = 0; i < engines.Length; i++)
            {
                var force = answer.Ways[i] * (math.length(engines[i].Push) * answer.Throttles[i]);
                push += force;
                turn += math.cross(engines[i].Place - centre, force);
                Assert.That(answer.Throttles[i], Is.InRange(0, 1));
            }
            var most = answer.Balance.Push;
            Assert.Less(math.length(push - most * answer.Balance.Forward), 0.015 * most + Rounding);
            Assert.LessOrEqual(math.cmax(math.abs(turn)), (Throttles.Miss + 0.01) * most + Rounding);
        }

        // Exact for small angles too, where the cosine says nothing.
        private static double Degrees(double3 one, double3 other)
        {
            return math.degrees(math.atan2(math.length(math.cross(one, other)), math.dot(one, other)));
        }

        private static void AssertNear(double3 expected, double3 actual)
        {
            Assert.Less(math.cmax(math.abs(expected - actual)), Rounding, $"{expected} against {actual}");
        }
    }
}
