using System;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Tests.Yard.Checks;
using SpaceJunkyard.World.Ships;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace SpaceJunkyard.Tests.Ships
{
    public class ShipBalanceTests
    {
        private static readonly double3 Nose = new(-1, 0, 0);

        [Test]
        public void MochiFliesNoseFirstWithBothBoostersAtFull()
        {
            AssertBalance(ShipBlueprintTests.Mochi(), Nose, 2, 1, 1);
            AssertBalance(ShipBlueprintTests.Mochi("hold.large"), Nose, 2, 1, 1);
            var specs = ShipBlueprintTests.Derive(ShipBlueprintTests.Mochi());
            Assert.AreEqual(specs.BurnSeconds, Of(ShipBlueprintTests.Mochi(), out _).BurnSeconds, "As long as today");
        }

        [Test]
        public void EnginesThatPushAsideOnlyCountForwardAndAnAwkwardOneStaysOff()
        {
            // The push to either side cancels.
            AssertBalance(Turned(30, -30), Nose, 2 * math.cos(math.PI_DBL / 6), 1, 1);
            // Tail first.
            AssertBalance(Turned(180, 180), -Nose, 2, 1, 1);
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.Add(ShipLaunchTests.Part("drive.booster", new Vector3(-1.35f, -1.9f, 0), Quaternion.Euler(0, 0, -90)));
            AssertBalance(ship, Nose, 2, 1, 1, 0);
        }

        [Test]
        public void NothingBalancedIsNoPush()
        {
            AssertBalance(Turned(0, 180), 0, 0, 0, 0);
            // One booster, far beside the centre of mass.
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAt(2);
            AssertBalance(ship, 0, 0, 0);
            ship.Parts.RemoveAll(part => part.Id == "drive.booster");
            AssertBalance(ship, 0, 0);
        }

        // The largest push there is, from SciPy's linear program for the same engines. Every third pushes a little aside,
        // every fourth has half the push. Rounding may cost half a hundredth, but never the balance.
        [TestCase(1u, 3, 0)]
        [TestCase(2u, 4, 0)]
        [TestCase(3u, 6, 1.5743)]
        [TestCase(4u, 6, 3.5272)]
        [TestCase(5u, 9, 5.4013)]
        [TestCase(6u, 12, 4.424)]
        [TestCase(7u, 40, 29.5874)]
        [TestCase(8u, 127, 99.5793)]
        public void ScatteredEnginesPushAsHardAsTheyCanInBalance(uint seed, int count, double exact)
        {
            var engines = Scattered(seed, count);
            var throttles = new double[count];
            var centre = new double3(0.2, -0.1, 0.1);
            var push = Throttles.Solve(engines, new[] { centre }, Nose, throttles);
            Assert.That(push, Is.InRange(0.995 * exact - 1e-3, exact + 1e-3));
            AssertBalanced(engines, throttles, centre, Nose, push);
        }

        [Test]
        public void TwoWeakEnginesHoldAStrongOne()
        {
            var engines = new[]
            {
                new Engine { Place = new double3(1, 0, 2), Push = Nose },
                new Engine { Place = new double3(1, 0, -2), Push = Nose / 2 },
                new Engine { Place = new double3(1, 0, -2), Push = Nose / 2 }
            };
            var throttles = new double[3];
            Assert.AreEqual(2, Throttles.Solve(engines, new double3[1], Nose, throttles), 1e-3);
            // Without one of them the strong one has to give way.
            Assert.Less(Throttles.Solve(engines.AsSpan(0, 2), new double3[1], Nose, throttles), 1.3);
            Assert.Less(throttles[0], 0.8);
            Assert.AreEqual(1, throttles[1], 1e-3);
        }

        [Test]
        public void AMirroredShipFliesTheMirroredWay()
        {
            var ship = Turned(15, 0);
            var mirrored = Turned(0, -15);
            var one = Of(ship, out var throttles);
            var other = Of(mirrored, out var swapped);
            Assert.AreEqual(one.Push, other.Push, 1e-3);
            AssertNear(one.Forward * new double3(1, 1, -1), other.Forward);
            Assert.Greater(math.abs(one.Forward.z), 0.05, "Askew, or there is nothing to mirror");
            Assert.AreEqual(throttles[0], swapped[1], 1e-3);
            Assert.AreEqual(throttles[1], swapped[0], 1e-3);
        }

        [Test]
        public void TheFullestShipIsBalancedWithoutGarbageAndAlwaysTheSameWay()
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != "hull.command");
            var random = new Unity.Mathematics.Random(9);
            while (ship.Parts.Count < ShipBlueprint.MaxParts)
            {
                var place = random.NextFloat3(-ShipBlueprint.Reach, ShipBlueprint.Reach);
                ship.Parts.Add(ShipLaunchTests.Part("drive.booster", place, Quaternion.Euler(0, 15 * random.NextInt(-2, 3), 0)));
            }
            var catalog = ShipBlueprintTests.Catalog();
            var throttles = new double[ShipBlueprint.MaxParts];
            var ways = new double3[ShipBlueprint.MaxParts];
            var job = new ShipBalanceJob(ship, catalog);
            try
            {
                Assert.AreEqual(127, job.Engines);
                var first = job.Find(throttles, ways);
                Assert.Greater(first.Push, 60);
                var again = new double[ShipBlueprint.MaxParts];
                var second = default(ShipBalance);
                Assert.That(() => { second = job.Find(again, ways); }, Is.Not.AllocatingGCMemory());
                Assert.AreEqual((first.Forward, first.Push, first.BurnSeconds), (second.Forward, second.Push, second.BurnSeconds));
                CollectionAssert.AreEqual(throttles, again);

                job.Stop();
                Assert.IsFalse(job.Find(again, ways).Flies, "Stopped");
            }
            finally
            {
                job.Dispose(default);
            }
        }

        // Two of the three engines nearly face each other, so only a narrow range of directions has a balanced push.
        [Test]
        public void AShipThatOnlyJustBalancesStillFindsItsWay()
        {
            var ship = Boosted((-1.5f, 0, -3, 255), (-1.5f, 0.5f, 2, 90), (2, -0.5f, -1.5f, 345));
            var balance = Of(ship, out var throttles, out var ways);
            Assert.AreEqual(1.316, balance.Push, 5e-3);
            AssertBalancedAtEveryLoad(ship, balance, throttles, ways);
        }

        // On its own, each load would allow another push: 1.14, 1.35, 1.08 and 1.
        [Test]
        public void OneSetOfThrottlesHoldsAtEveryLoadAndAnEngineThatPointsBackMayHelp()
        {
            var ship = Boosted((1, 0.5f, -2, 270), (-2, 1, -3, 315), (0, 1, 4, 45));
            var balance = Of(ship, out var throttles, out var ways);
            Assert.AreEqual(1.005, balance.Push, 5e-3);
            AssertBalancedAtEveryLoad(ship, balance, throttles, ways);
            var engines = Engines(ship);
            Assert.Less(math.dot(engines[2].Push, balance.Forward), -0.3);
            Assert.Greater(throttles[2], 0.3);
            var alone = new double[4];
            for (var i = 0; i < 4; i++)
            {
                alone[i] = Throttles.Solve(engines, new[] { Mass(ship).Filled(i / 2, i % 2) }, balance.Forward, new double[3]);
                Assert.GreaterOrEqual(alone[i], balance.Push - 5e-3);
            }
            Assert.Greater(math.max(math.cmax(new double3(alone[0], alone[1], alone[2])), alone[3]), 1.3);
        }

        [Test]
        public void TheScheduledResultKeepsTheBackwardsEnginesThrottleOnItsOwnPart()
        {
            var ship = Boosted((1, 0.5f, -2, 270), (-2, 1, -3, 315), (0, 1, 4, 45));
            var job = new ShipBalanceJob(ship, ShipBlueprintTests.Catalog());
            var work = job.Schedule();
            try
            {
                work.Complete();
                var setup = job.Drive();
                var powers = setup.Engines.Select(engine => engine.Throttle).ToArray();
                var backward = ship.Parts[^1].Rotation * Vector3.left;
                Assert.Less(math.dot((double3)(float3)backward, job.Result.Forward), -0.3);
                Assert.Greater(powers[^1], 0.3);
                Assert.Greater(powers.Max() - powers.Min(), 0.1f);
                Assert.AreEqual(ship.Parts.Count - 1, setup.Engines[^1].Part);
                Assert.AreEqual(1f / 16, setup.Engines[^1].FullPush, 0.0001f);
                AssertNear(Mass(ship).Filled(1, 1), setup.Drive.Mass.Filled(1, 1));
            }
            finally
            {
                job.Dispose(work);
            }
        }

        // One tap must not ground the ship that everybody begins with.
        [TestCase("tank.standard")]
        [TestCase("hold.standard")]
        [TestCase("hold.large")]
        [TestCase("frame.beam")]
        [TestCase("drive.booster")]
        public void APartTappedOntoMochiLeavesItInBalance(string id)
        {
            var ship = ShipBlueprintTests.Mochi();
            Assert.IsTrue(Presentation.Yard.Checks.SpotSearch.TryFind(ShipBlueprintTests.Catalog(), id, ship, ShipBlueprintTests.Mochi(), out var pose));
            ship.Parts.Add(ShipLaunchTests.Part(id, pose.position, pose.rotation));
            Assert.Greater(Of(ship, out _).Push, 0, $"{pose.position}");
        }

        // One booster, and both holds go for large ones. Without its hold the ship may be out of balance for a moment.
        [Test]
        public void AHoldSwappedForALargerOneLeavesTheShipInBalance()
        {
            var ship = ShipLaunchTests.Traveller();
            Assert.Greater(Of(ship, out _).Push, 0);
            for (var i = 0; i < 2; i++)
            {
                ship.Parts.RemoveAt(ship.Parts.FindIndex(part => part.Id == "hold.standard"));
                TapHold(ship);
                Assert.Greater(Of(ship, out _).Push, 0, $"{i}: {ship.Parts[^1].Position}");
            }
        }

        // It pushes across the ship far behind the hull, where no hold makes up for it.
        [Test]
        public void AShipThatCannotBalanceStillTakesAPart()
        {
            var ship = Boosted((4, 0, 0, 90));
            Assert.AreEqual(0, Of(ship, out _).Push);
            // Two looks that end after 200 places each, and one that takes the first good place.
            Assert.LessOrEqual(TapHold(ship).Tried, 420);
            Assert.AreEqual(0, Of(ship, out _).Push);
        }

        // As if boosters did not burn, so that there is no balance to look for. Compared with the search that takes its time.
        [TestCase("collector.scoop", 1, 7)]
        [TestCase("frame.beam", 2, 3)]
        public void WhereNothingBalancesATapGoesWhereItWouldWithoutBalance(string id, int count, int taps)
        {
            var catalog = UnityEngine.Object.Instantiate(ShipBlueprintTests.Catalog());
            try
            {
                using var changed = new UnityEditor.SerializedObject(catalog);
                var modules = changed.FindProperty("_modules");
                for (var i = 0; i < modules.arraySize; i++)
                {
                    modules.GetArrayElementAtIndex(i).FindPropertyRelative("BurnSeconds").floatValue = 0;
                }
                changed.ApplyModifiedPropertiesWithoutUndo();
                var ship = ShipBlueprintTests.Mochi();
                ship.Parts.RemoveAll(part => part.Id is "drive.booster" or "solar.wing");
                ship.Parts.Insert(1, ShipLaunchTests.Part("drive.booster", new Vector3(4, 0, 0), Quaternion.Euler(0, 90, 0)));
                for (var i = 0; i < taps; i++)
                {
                    var spot = Presentation.Yard.Checks.SpotSearch.Find(ShipBlueprintTests.Catalog(), id, ship, ShipBlueprintTests.Mochi(), count);
                    var plain = Presentation.Yard.Checks.SpotSearch.Find(catalog, id, ship, ShipBlueprintTests.Mochi(), count, hasty: false);
                    Assert.IsTrue(spot.Found && plain.Found, $"{i}");
                    Assert.AreEqual(plain.Pose, spot.Pose, $"{i}");
                    Assert.IsTrue(plain.Copies == spot.Copies, $"{i}");
                    ship.Parts.Add(ShipLaunchTests.Part(id, spot.Pose.position, spot.Pose.rotation));
                    foreach (var copy in spot.Copies)
                    {
                        ship.Parts.Add(ShipLaunchTests.Part(id, copy.position, copy.rotation));
                    }
                    Assert.AreEqual(0, Of(ship, out _).Push, $"{i}");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(catalog);
            }
        }

        // The hull, engines and one more part are the most that a ship can have. So many engines pull the centre of mass to them, so
        // they are far out. They push past it, but for one that alone lets the ship fly, wherever it is in the list.
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(64)]
        [TestCase(ShipBlueprint.MaxParts - 2)]
        public void EveryEngineOfAFullShipCountsForATap(int straight)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != "hull.command");
            while (ship.Parts.Count < ShipBlueprint.MaxParts - 1)
            {
                var turn = ship.Parts.Count == straight ? 0 : 90;
                ship.Parts.Add(ShipLaunchTests.Part("drive.booster", new Vector3(40, 0, 0), Quaternion.Euler(0, turn, 0)));
            }
            Assert.IsTrue(ShipBlueprintTests.Catalog().TryFind("hold.large", out var hold));
            Assert.AreEqual(straight > 0, PushKeeper.Of(ship, ShipBlueprintTests.Catalog(), hold).Keeps(Pose.identity, default));
        }

        private static Presentation.Yard.Checks.SpotSearch.Spot TapHold(ShipBlueprint ship)
        {
            var spot = Presentation.Yard.Checks.SpotSearch.Find(ShipBlueprintTests.Catalog(), "hold.large", ship, ShipBlueprintTests.Mochi());
            Assert.IsTrue(spot.Found);
            ship.Parts.Add(ShipLaunchTests.Part("hold.large", spot.Pose.position, spot.Pose.rotation));
            return spot;
        }

        [Test]
        public void OnlyABurnTimeThatCanBeIsTakenAndNeverWithoutAnEngine()
        {
            var specs = ShipBlueprintTests.Derive(ShipBlueprintTests.Mochi());
            foreach (var wrong in new[] { 0, -1, float.NaN, float.PositiveInfinity })
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => specs.Balance(wrong), $"{wrong}");
                Assert.AreEqual(8, specs.BurnSeconds);
            }
            specs.Balance(10);
            Assert.AreEqual(10, specs.BurnSeconds);
            Assert.IsTrue(specs.Flightworthy);

            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id == "drive.booster");
            specs = ShipBlueprintTests.Derive(ship);
            specs.Balance(10);
            Assert.AreEqual(0, specs.BurnSeconds);
            Assert.AreEqual(ShipNeeds.Drive, specs.Missing);
        }

        // Against a look in every direction. A hull axis may win with up to a quarter less push, the nose with a little less
        // still. The first seeds are ships that fewer starts have missed, and one where the solver runs away in the
        // direction it would like best.
        [Test]
        public void NoShipIsRefusedWhileAnyDirectionHasAPush()
        {
            var flying = 0;
            for (var i = 0; i < 40; i++)
            {
                var seed = i switch { 0 => 1000149u, 1 => 1000275u, 2 => 1000308u, 3 => 1001581u, 4 => 1003371u, 5 => 1005843u, _ => (uint)i };
                var ship = Random(seed);
                var engines = Engines(ship);
                var centres = new double3[4];
                for (var load = 0; load < 4; load++)
                {
                    centres[load] = Mass(ship).Filled(load / 2, load % 2);
                }
                var room = new double[engines.Length];
                var most = 0.0;
                for (var angle = 0; angle < 360; angle += 3)
                {
                    math.sincos(math.radians((double)angle), out var z, out var x);
                    most = math.max(most, Throttles.Solve(engines, centres, new double3(x, 0, z), room));
                }
                foreach (var engine in engines)
                {
                    most = math.max(most, Throttles.Solve(engines, centres, engine.Push, room));
                }
                var balance = Of(ship, out var throttles, out var ways);
                Assert.GreaterOrEqual(balance.Push, 0.95 * most / 1.3, $"Ship {seed}");
                if (balance.Flies)
                {
                    flying++;
                    AssertBalancedAtEveryLoad(ship, balance, throttles, ways);
                }
            }
            Assert.Greater(flying, 20);
        }

        // Mochi with other boosters: place, and turn about the upright axis in degrees.
        private static ShipBlueprint Boosted(params (float X, float Y, float Z, float Turn)[] boosters)
        {
            var ship = ShipBlueprintTests.FirstMochi();
            ship.Parts.RemoveAll(part => part.Id is "drive.booster" or "solar.wing");
            // The numbers of these ships were measured with this Mochi and their wings here.
            ship.Parts.AddRange(ShipLaunchTests.Wings(new Vector3(-0.14f, 0.305f, 0)));
            foreach (var (x, y, z, turn) in boosters)
            {
                ship.Parts.Add(ShipLaunchTests.Part("drive.booster", new Vector3(x, y, z), Quaternion.Euler(0, turn, 0)));
            }
            return ship;
        }

        // Two to six boosters anywhere, all level.
        private static ShipBlueprint Random(uint seed)
        {
            var random = new Unity.Mathematics.Random(unchecked(seed * 7919 + 1));
            var boosters = new (float, float, float, float)[random.NextInt(2, 7)];
            for (var i = 0; i < boosters.Length; i++)
            {
                boosters[i] = (random.NextInt(-8, 9) / 2f, random.NextInt(-2, 3) / 2f, random.NextInt(-8, 9) / 2f, 15 * random.NextInt(24));
            }
            return Boosted(boosters);
        }

        private static CentreOfMass Mass(ShipBlueprint ship)
        {
            return CentreOfMass.Of(ship, ShipBlueprintTests.Catalog());
        }

        private static Engine[] Engines(ShipBlueprint ship)
        {
            return ship.Parts.FindAll(part => part.Id == "drive.booster").ConvertAll(part => new Engine
            {
                Place = (float3)part.Position, Push = math.normalize((double3)(float3)(part.Rotation * Vector3.left))
            }).ToArray();
        }

        private static void AssertBalancedAtEveryLoad(ShipBlueprint ship, ShipBalance balance, double[] throttles, double3[] ways)
        {
            var engines = Engines(ship);
            for (var i = 0; i < engines.Length; i++)
            {
                engines[i].Push = ways[i];
            }
            for (var i = 0; i < 9; i++)
            {
                AssertBalanced(engines, throttles, Mass(ship).Filled(i / 3 / 2.0, i % 3 / 2.0), balance.Forward, balance.Push);
            }
        }

        // Mochi with its boosters turned about the upright axis, in degrees.
        private static ShipBlueprint Turned(float right, float left)
        {
            var ship = ShipBlueprintTests.Mochi();
            var boosters = ship.Parts.FindAll(part => part.Id == "drive.booster");
            boosters[0].Rotation = Quaternion.Euler(0, right, 0);
            boosters[1].Rotation = Quaternion.Euler(0, left, 0);
            return ship;
        }

        private static Engine[] Scattered(uint seed, int count)
        {
            var random = new Unity.Mathematics.Random(seed);
            var engines = new Engine[count];
            for (var i = 0; i < count; i++)
            {
                var place = random.NextDouble3(new double3(-5.6, -2, -5.5), new double3(5.6, 2, 5.5));
                var push = i % 3 > 0 ? Nose : math.normalize(new double3(-1, random.NextDouble2(-1, 1)));
                engines[i] = new Engine { Place = place, Push = push * (i % 4 == 3 ? 0.5 : 1) };
            }
            return engines;
        }

        private static ShipBalance Of(ShipBlueprint ship, out double[] throttles)
        {
            return Of(ship, out throttles, out _);
        }

        private static ShipBalance Of(ShipBlueprint ship, out double[] throttles, out double3[] ways)
        {
            var job = new ShipBalanceJob(ship, ShipBlueprintTests.Catalog());
            throttles = new double[job.Engines];
            ways = new double3[job.Engines];
            try
            {
                return job.Find(throttles, ways);
            }
            finally
            {
                job.Dispose(default);
            }
        }

        private static void AssertBalance(ShipBlueprint ship, double3 forward, double push, params double[] throttles)
        {
            var balance = Of(ship, out var actual);
            AssertNear(forward, balance.Forward);
            Assert.AreEqual(push, balance.Push, 2e-3);
            Assert.AreEqual(push > 0, balance.Flies);
            Assert.AreEqual(push > 0 ? 16 / push : 0, balance.BurnSeconds, 0.02);
            Assert.That(actual, NUnit.Framework.Is.EqualTo(throttles).Within(2e-3));
        }

        private static void AssertBalanced(Engine[] engines, double[] throttles, double3 centre, double3 forward, double push)
        {
            double3 sum = 0;
            double3 turn = 0;
            for (var i = 0; i < engines.Length; i++)
            {
                Assert.That(throttles[i], Is.InRange(0, 1));
                sum += throttles[i] * engines[i].Push;
                turn += throttles[i] * math.cross(engines[i].Place - centre, engines[i].Push);
            }
            AssertNear(push * forward, sum);
            Assert.LessOrEqual(math.cmax(math.abs(turn)), Throttles.Miss * push + 2e-3);
        }

        private static void AssertNear(double3 expected, double3 actual)
        {
            Assert.Less(math.cmax(math.abs(expected - actual)), 2e-3, $"{expected} against {actual}");
        }
    }
}
