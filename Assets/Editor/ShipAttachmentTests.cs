using System;
using System.Collections.Generic;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    // Parts hold on to each other exactly where the visible surface joins them.
    public class ShipAttachmentTests
    {
        // The search for the gap between two pieces never reports less than the real gap, and at most this much more:
        // 0.015 at most over 1,200 pairs of every shape turned every way, from three seeds, rounded up. Before boosters
        // searched round their collars and collectors along their rims, it was 0.049.
        private const float SearchMiss = 0.02f;
        private const float Step = 0.005f;
        // Reaches beyond the widest soft bridge.
        private const float Farthest = 0.3f;
        // How far a collector's rim stands above its middle.
        private const float RimHeight = 0.26f;
        private static readonly string[] Ids =
        {
            "tank.standard", "drive.booster", "collector.scoop", "hold.standard", "hold.large"
        };

        // Two soft tanks, each just short of a hard one. Where they melt together, they sink into it.
        [TestCase(1.52f, true)]
        [TestCase(1.38f, false)]
        public void SoftPartsThatMeltTogetherRestOnAHardOne(float z, bool held)
        {
            var hard = Tank(0, z, ClayJoin.Hard);
            var left = Tank(-0.36f, 2.65f);
            var right = Tank(0.36f, 2.65f);
            foreach (var order in new[]
                     {
                         new[] { hard, left, right }, new[] { hard, right, left }, new[] { left, hard, right },
                         new[] { right, hard, left }, new[] { left, right, hard }, new[] { right, left, hard }
                     })
            {
                CollectionAssert.AreEquivalent(held ? Array.Empty<ShipPart>() : new[] { left, right }, Loose(order));
            }
            CollectionAssert.AreEqual(new[] { left }, Loose(hard, left), "Alone it stays short of the hard tank");
            CollectionAssert.AreEqual(new[] { right }, Loose(hard, right), "Alone it stays short of the hard tank");
        }

        [TestCase(2.081333f, 0u)]
        [TestCase(2.1f, 0b100u)]
        public void AShallowContactIsFound(float z, uint loose)
        {
            var tank = ShipLaunchTests.Part("tank.standard", new Vector3(0.1660361f, -0.14f, z), Quaternion.Euler(0, -41, 0));
            tank.Join = ClayJoin.Hard;
            Assert.AreEqual(loose, ShipLaunchTests.Inspect(PartJoinTests.Swollen(tank)).Loose.Mask);
        }

        // The raised collar of a booster reaches further than its body.
        [TestCase(1.842f, 0u)]
        [TestCase(1.9f, 0b10u)]
        public void ABoosterHoldsOnToTheHullByItsCollar(float z, uint loose)
        {
            var booster = ShipLaunchTests.Part("drive.booster", new Vector3(0, 0.378f, z));
            booster.Join = ClayJoin.Hard;
            Assert.AreEqual(loose, ShipLaunchTests.Inspect(Ship(booster)).Loose.Mask);
        }

        [TestCase(2.69f, true)]
        [TestCase(2.75f, false)]
        public void ABoosterHoldsOnToAHardPartByItsCollar(float z, bool held)
        {
            var tank = Tank(0, 1.5f, ClayJoin.Hard);
            var booster = ShipLaunchTests.Part("drive.booster", new Vector3(-0.89f, -0.14f, z));
            booster.Join = ClayJoin.Hard;
            var expected = held ? Array.Empty<ShipPart>() : new[] { booster };
            CollectionAssert.AreEqual(expected, Loose(tank, booster));
            CollectionAssert.AreEqual(expected, Loose(booster, tank));
        }

        // A collector on the side of the hull, open away from it, and a hard tank that pokes into the opening. The box
        // around the collector is full, but only its rim can hold the tank.
        [TestCase(0.01f, false)]
        [TestCase(0.045f, true)]
        public void ACollectorHoldsNothingByItsEmptyOpening(float depth, bool held)
        {
            var collector = ShipLaunchTests.Part("collector.scoop", new Vector3(0, -0.14f, 1.63f), Quaternion.Euler(90, 0, 0));
            var tank = Tank(0, 2.66f - depth, ClayJoin.Hard);
            tank.Rotation = Quaternion.Euler(0, 90, 0);
            var expected = held ? Array.Empty<ShipPart>() : new[] { tank };
            CollectionAssert.AreEqual(expected, Loose(collector, tank));
            CollectionAssert.AreEqual(expected, Loose(tank, collector));
        }

        // Bands beside bands 0.03 apart, and a beam 0.04 above another and across it. Only the boxes around them meet.
        [TestCase(0, 1.4f, 0.275f, -0.14f, 1.78f, 0, 0, -0.035f)]
        [TestCase(3, 0, 3.275f, 0.2f, 0.275f, 90, -0.045f, 0)]
        public void HardBeamsHoldOnlyWhereTheyTouch(float x, float z, float bx, float by, float bz, float turn, float down,
            float inward)
        {
            var held = Beam(new Vector3(x, -0.14f, z), 0, ClayJoin.Hard);
            var beam = Beam(new Vector3(bx, by, bz), turn, ClayJoin.Hard);
            CollectionAssert.AreEqual(new[] { beam }, Loose(held, beam));
            CollectionAssert.AreEqual(new[] { beam }, Loose(beam, held));
            var boxes = ShipLaunchTests.Inspect(Ship(held, beam)).Boxes;
            // Telling a long gap this narrow from contact takes about 2600 boxes side by side and 330 across.
            TestContext.WriteLine($"{boxes} boxes searched");
            Assert.Less(boxes, 4000);
            beam.Position += new Vector3(0, down, inward);
            Assert.IsEmpty(Loose(held, beam), "Touching");
            Assert.IsEmpty(Loose(beam, held), "Touching");
        }

        // Beams at an angle melt together at their ends, while their middles stay apart.
        [Test]
        public void SoftBeamsAtAnAngleHoldByTheirEnds()
        {
            var held = Beam(new Vector3(0, -0.14f, 1.4f), 0, ClayJoin.Soft);
            var beam = Beam(new Vector3(0, -0.14f, 2.15f), 15, ClayJoin.Soft);
            Assert.Less(ShipClay.Build(Ship(held, beam)).Distance(new float3(1.05f, -0.14f, 1.633f)), 0, "Joined");
            Assert.IsEmpty(Loose(held, beam));
            Assert.IsEmpty(Loose(beam, held));
            beam.Position += new Vector3(0, 0, 0.45f);
            CollectionAssert.AreEqual(new[] { beam }, Loose(held, beam), "Farther out");
            CollectionAssert.AreEqual(new[] { beam }, Loose(beam, held), "Farther out");
        }

        // Two soft collectors open towards each other. Straight between their middles lie both empty bowls, but their rims
        // are close enough to melt together.
        [TestCase(2.18f, true)]
        [TestCase(2.3f, false)]
        public void SoftCollectorsHoldByTheirRims(float z, bool held)
        {
            var (first, second) = FacingCollectors(z, ClayJoin.Soft);
            var expected = held ? Array.Empty<ShipPart>() : new[] { second };
            CollectionAssert.AreEqual(expected, Loose(first, second));
            CollectionAssert.AreEqual(expected, Loose(second, first));
        }

        // The same pair hard: rims 0.015 apart are apart, rims pressed together hold.
        [TestCase(2.035f, false)]
        [TestCase(2f, true)]
        public void HardCollectorsHoldOnlyWhereTheirRimsTouch(float z, bool held)
        {
            var (first, second) = FacingCollectors(z, ClayJoin.Hard);
            var expected = held ? Array.Empty<ShipPart>() : new[] { second };
            CollectionAssert.AreEqual(expected, Loose(first, second));
            CollectionAssert.AreEqual(expected, Loose(second, first));
        }

        // The second collector turned a quarter round its opening: the rims cross at their sides, away from their
        // middles.
        [TestCase(2.21f, 0.48f, true)]
        [TestCase(2.05f, 0.2f, true)]
        [TestCase(2.3f, 0.48f, false)]
        public void CollectorsTurnedAcrossHoldWhereTheirRimsCross(float z, float blend, bool held)
        {
            var (first, second) = FacingCollectors(z, ClayJoin.Soft);
            second.Rotation = new Quaternion(-0.5f, -0.5f, 0.5f, 0.5f);
            var expected = held ? Array.Empty<ShipPart>() : new[] { second };
            CollectionAssert.AreEqual(expected, Loose(blend, first, second));
            CollectionAssert.AreEqual(expected, Loose(blend, second, first));
        }

        [TestCase(7, 400)]
        public void TheSurfaceSearchFindsEveryGapWithinItsMiss(int seed, int pairs)
        {
            var shapes = new List<string>(Ids) { "frame.beam" };
            var random = new Unity.Mathematics.Random((uint)seed);
            var (worst, at, measured) = (0f, "", 0);
            for (var n = 0; n < pairs; n++)
            {
                // A third of the pairs come at the open top of a collector, a hold or a beam, nearly square on and a
                // little to one side, where cuts and rims face each other. Another third are collectors opening towards
                // each other, one spun any way round its opening.
                var facing = n % 3 == 1;
                var opening = n % 3 == 2;
                var first = facing ? Ids[2 + random.NextInt(3)] : shapes[random.NextInt(shapes.Count)];
                first = facing && random.NextInt(4) == 0 ? "frame.beam" : first;
                first = opening ? "collector.scoop" : first;
                var aTurn = facing || opening ? Square(ref random) : Turn(ref random);
                var a = Solid(ShipLaunchTests.Part(first, Vector3.zero, aTurn));
                var collector = opening || facing && random.NextBool();
                var id = collector ? "collector.scoop" : shapes[random.NextInt(shapes.Count)];
                var turn = facing ? Square(ref random) : Turn(ref random);
                var spin = random.NextBool() ? 90 * random.NextInt(4) : random.NextFloat(360);
                turn = opening ? aTurn * Quaternion.Euler(180, spin, 0) : turn;
                facing |= opening;
                var tilt = new Vector3(random.NextFloat(-0.3f, 0.3f), 1, random.NextFloat(-0.3f, 0.3f));
                var direction = facing ? aTurn * tilt.normalized : (Vector3)random.NextFloat3Direction();
                var side = new Vector3(random.NextFloat(-0.4f, 0.4f), 0, random.NextFloat(-0.4f, 0.4f));
                var aside = facing ? aTurn * side : Vector3.zero;
                var target = random.NextFloat(0, Farthest);
                // Out along the direction until the search reports the gap aimed for. Rims that face each other are set
                // this far apart instead, where the search may well report more.
                var (near, far) = (0f, opening ? 2 * RimHeight + target : 4f);
                for (var i = 0; i < 20 && !opening; i++)
                {
                    var middle = (near + far) / 2;
                    var gap = Found(a, Solid(ShipLaunchTests.Part(id, aside + direction * middle, turn)));
                    (near, far) = gap < target ? (middle, far) : (near, middle);
                }
                var b = Solid(ShipLaunchTests.Part(id, aside + direction * far, turn));
                var found = Found(a, b);
                var lowest = math.max(Lowest(a, b), Lowest(b, a));
                var where = $"{a.Piece.Shape} and {b.Piece.Shape} turned {aTurn} and {turn}, " +
                    $"{aside + direction * far} apart: " +
                    $"found {found}, real at least {lowest}";
                Assert.GreaterOrEqual(found, lowest, where);
                if (lowest > Farthest)
                {
                    continue;
                }
                measured++;

                if (found - lowest > worst)
                {
                    // The closest grid points inside both solids are never closer than the real gap.
                    var highest = Highest(a, b, lowest);
                    (worst, at) = (found - lowest, $"{where}, at most {highest}");
                }
            }
            TestContext.WriteLine($"{measured} of {pairs} pairs within {Farthest}; missed by {worst} at most, {at}");
            Assert.Greater(measured, pairs / 2);
            Assert.LessOrEqual(worst, SearchMiss, at);
        }

        // A booster lying over a hold, its collar over one end. The rest of the booster is farther, and a bounce from
        // the middle settles between the two flat faces.
        [Test]
        public void ABoosterCollarIsFoundOverAHold()
        {
            var hold = Solid(ShipLaunchTests.Part("hold.standard", Vector3.zero));
            var over = new Vector3(-0.34f, 1.36f, -0.08f);
            var booster = Solid(ShipLaunchTests.Part("drive.booster", over, new Quaternion(1, 0, 0, 0)));
            Assert.AreEqual(1.36f - 0.655f - 0.5f, Found(hold, booster), 0.003f);
        }

        private static float Found(in ShipSolid a, in ShipSolid b)
        {
            return math.min(a.Gap(b), b.Gap(a));
        }

        // Half the time one of the square turns, which most designs use.
        private static Quaternion Turn(ref Unity.Mathematics.Random random)
        {
            return random.NextBool() ? Square(ref random) : random.NextQuaternionRotation();
        }

        private static Quaternion Square(ref Unity.Mathematics.Random random)
        {
            return Quaternion.Euler(90 * random.NextInt(4), 90 * random.NextInt(4), 90 * random.NextInt(4));
        }

        // Never less than the real gap: the shortest distance between grid points inside each solid near the other.
        private static float Highest(in ShipSolid a, in ShipSolid b, float lowest)
        {
            var near = lowest + 0.1f;
            using var first = Inside(a, b, near);
            using var second = Inside(b, a, near);
            var closest = new NativeArray<float>(first.Length, Allocator.TempJob);
            try
            {
                new ClosestJob { From = first.AsArray(), To = second.AsArray(), Closest = closest }
                    .ScheduleParallel(first.Length, 64, default).Complete();
                var result = float.MaxValue;
                foreach (var distance in closest)
                {
                    result = math.min(result, distance);
                }
                return result;
            }
            finally
            {
                closest.Dispose();
            }
        }

        // Grid points just inside the first solid, where the second one may be this near.
        private static NativeList<float3> Inside(in ShipSolid a, in ShipSolid b, float near)
        {
            var points = new NativeList<float3>(Allocator.TempJob);
            var low = math.max(a.Piece.Center - a.Piece.Extents(), b.Piece.Center - b.Piece.Extents() - near);
            var high = math.min(a.Piece.Center + a.Piece.Extents(), b.Piece.Center + b.Piece.Extents() + near);
            var count = (int3)math.ceil(math.max(high - low, 0) / Step) + 1;
            new InsideJob { A = a, B = b, Low = low, Count = count, Near = near, Points = points }.Run();
            return points;
        }

        [BurstCompile]
        private struct InsideJob : IJob
        {
            public ShipSolid A;
            public ShipSolid B;
            public float3 Low;
            public int3 Count;
            public float Near;
            public NativeList<float3> Points;

            public void Execute()
            {
                for (var x = 0; x < Count.x; x++)
                {
                    for (var y = 0; y < Count.y; y++)
                    {
                        for (var z = 0; z < Count.z; z++)
                        {
                            var point = Low + new float3(x, y, z) * Step;
                            var depth = A.Distance(point);
                            if (depth <= 0 && depth > -2 * Step && B.Distance(point) <= Near)
                            {
                                Points.Add(point);
                            }
                        }
                    }
                }
            }
        }

        [BurstCompile]
        private struct ClosestJob : IJobFor
        {
            [ReadOnly] public NativeArray<float3> From;
            [ReadOnly] public NativeArray<float3> To;
            public NativeArray<float> Closest;

            public void Execute(int index)
            {
                var closest = float.MaxValue;
                for (var i = 0; i < To.Length; i++)
                {
                    closest = math.min(closest, math.distancesq(From[index], To[i]));
                }
                Closest[index] = math.sqrt(closest);
            }
        }

        // Never more than the real gap: every point of the first solid lies within half a grid diagonal of a grid
        // point where the first solid's distance says so, and the second solid's distance there is never more than the
        // real one.
        private static float Lowest(in ShipSolid a, in ShipSolid b)
        {
            var cover = Step * math.sqrt(3) / 2;
            var (a0, a1) = (a.Piece.Center - a.Piece.Extents() - cover, a.Piece.Center + a.Piece.Extents() + cover);
            var around = b.Piece.Extents() + Farthest + Step;
            var (b0, b1) = (b.Piece.Center - around, b.Piece.Center + around);
            var (low, high) = (math.max(a0, b0), math.min(a1, b1));
            if (math.any(high < low))
            {
                return float.MaxValue;
            }
            var count = (int3)math.ceil((high - low) / Step) + 1;
            var lowest = new NativeArray<float>(count.x, Allocator.TempJob);
            try
            {
                new LowestJob { A = a, B = b, Low = low, Count = count, Cover = cover, Lowest = lowest }
                    .ScheduleParallel(count.x, 4, default).Complete();
                var result = float.MaxValue;
                foreach (var slice in lowest)
                {
                    result = math.min(result, slice);
                }
                return result - cover;
            }
            finally
            {
                lowest.Dispose();
            }
        }

        [BurstCompile]
        private struct LowestJob : IJobFor
        {
            public ShipSolid A;
            public ShipSolid B;
            public float3 Low;
            public int3 Count;
            public float Cover;
            public NativeArray<float> Lowest;

            public void Execute(int x)
            {
                var lowest = float.MaxValue;
                for (var y = 0; y < Count.y; y++)
                {
                    for (var z = 0; z < Count.z; z++)
                    {
                        var point = Low + new float3(x, y, z) * Step;
                        if (A.Distance(point) <= Cover)
                        {
                            lowest = math.min(lowest, math.max(0, B.Distance(point)));
                        }
                    }
                }
                Lowest[x] = lowest;
            }
        }

        private static (ShipPart, ShipPart) FacingCollectors(float z, ClayJoin join)
        {
            var first = ShipLaunchTests.Part("collector.scoop", new Vector3(0, -0.14f, 1.5f), Quaternion.Euler(90, 0, 0));
            var second = ShipLaunchTests.Part("collector.scoop", new Vector3(0, -0.14f, z), Quaternion.Euler(-90, 0, 0));
            first.Join = second.Join = join;
            return (first, second);
        }

        // Faces that almost touch used to be searched all over.
        [TestCase(0, 1.03f, "hold.large", 1.6902f)]
        [TestCase(10, 1.2f, "hold.standard", 1.4702f)]
        public void NearMissesAreRuledOutEarly(float turn, float z, string id, float apart)
        {
            var rotation = Quaternion.Euler(0, turn, 0);
            var soft = ShipLaunchTests.Part("hold.large", new Vector3(0, -0.14f, z), rotation);
            var hard = ShipLaunchTests.Part(id, soft.Position + rotation * new Vector3(0, 0, apart), rotation);
            hard.Join = ClayJoin.Hard;
            var inspection = ShipLaunchTests.Inspect(Ship(soft, hard));
            Assert.AreEqual(0b100u, inspection.Loose.Mask);
            Assert.Less(inspection.Boxes, 200);
            hard.Position -= rotation * new Vector3(0, 0, 0.001f);
            Assert.AreEqual(0u, ShipLaunchTests.Inspect(Ship(soft, hard)).Loose.Mask, "Within reach");
        }

        // The first two are the ships that were compared when eight parts and this height were the limit.
        [TestCase(57u, 150, 7, 0.75f)]
        [TestCase(60u, 150, 7, 0.75f)]
        [TestCase(92u, 60, 15, 2f)]
        public void WholeShipsHoldTogetherWhereTheirVisibleClayDoes(uint seed, int count, int most, float height)
        {
            var random = new Unity.Mathematics.Random(seed);
            var ships = new List<ShipBlueprint>();
            var held = new List<uint>();
            for (var i = 0; i < count; i++)
            {
                ships.Add(Cluster(ref random, most, new float3(2.8f, height, 2.75f)));
                held.Add(Held(ships[i]));
            }
            var result = Compare(ships, held);
            Debug.Log($"Compared {count - result.Undecided} of {count} whole ships with up to {most} added parts, " +
                $"{result.Undecided} too close to call, {result.Bridging.Count} past the soft bridge. " +
                $"{result.Attached} parts surely attached, {result.Loose} surely loose, {result.Wrong.Count} ships wrong");
            Assert.IsEmpty(result.Wrong, string.Join("\n", result.Wrong));
            Assert.Greater(count - result.Undecided, count / 2);
            Assert.Greater(result.Attached, 200);
            Assert.Greater(result.Loose, 2 * count / 15);
            Assert.Less(result.Bridging.Count, 3, "Known exceptions");
        }

        // Two tanks in the hull and a third that neither of them reaches alone. Only their common seam does.
        [Test]
        public void OnlyARealBridgeExcusesAMissedJoint()
        {
            var ship = Ship(Tank(-0.36f, 1.3f), Tank(0.36f, 1.3f), Tank(0, 2.67f));
            var held = Held(ship);
            Assert.AreEqual(0b011u, held, "The known gap in the rule. Remove the exception once it is closed");
            var result = Compare(new[] { ship }, new[] { held });
            Assert.AreEqual(0, result.Undecided);
            Assert.AreEqual(1, result.Bridging.Count);
            Assert.IsEmpty(result.Wrong);

            // The same ship, but the rule also loses a tank that sits in the hull.
            CollectionAssert.IsNotEmpty(Compare(new[] { ship }, new[] { 0b010u }).Wrong, "Hidden behind the bridge");
            var plain = Ship(Tank(-0.36f, 1.3f), Tank(0.36f, 1.3f));
            Assert.AreEqual(0b11u, Held(plain));
            result = Compare(new[] { plain, plain, plain }, new[] { 0b11u, 0b01u, 0b00u });
            Assert.AreEqual(2, result.Wrong.Count, "A missed soft joint is an error like any other");
            Assert.IsEmpty(result.Bridging);
            // A tank that hangs on another one only.
            var chain = Ship(Tank(0, 1.3f), Tank(0, 2.5f));
            Assert.AreEqual(0b11u, Held(chain));
            Assert.AreEqual(1, Compare(new[] { chain }, new[] { 0b01u }).Wrong.Count);
        }

        // Attached pieces, one bit each. The hull comes first and is no piece.
        private static uint Held(ShipBlueprint ship)
        {
            return ~(ShipLaunchTests.Inspect(ship).Loose.Mask >> 1) & (1u << ship.Parts.Count - 1) - 1;
        }

        private static Comparison Compare(IReadOnlyList<ShipBlueprint> ships, IReadOnlyList<uint> held)
        {
            var result = new Comparison();
            using var fields = new NativeArray<ClayField>(ships.Count, Allocator.TempJob);
            using var joined = new NativeArray<uint3>(ships.Count, Allocator.TempJob);
            var input = fields;
            for (var i = 0; i < ships.Count; i++)
            {
                input[i] = ShipClay.Build(ships[i]);
            }
            new FloodJob { Fields = fields, Joined = joined }.Schedule(ships.Count, 1).Complete();
            for (var i = 0; i < ships.Count; i++)
            {
                if (HasThinThread(fields[i]))
                {
                    result.Undecided++;
                    continue;
                }
                var all = (1u << fields[i].Pieces.Length) - 1;
                var (surely, possibly) = (joined[i].x, joined[i].y);
                result.Undecided += surely == possibly ? 0 : 1;
                result.Attached += math.countbits(surely);
                result.Loose += math.countbits(all & ~possibly);
                // Three soft parts can melt together across gaps that no two of them bridge. The rule for soft parts looks
                // at two at a time and lets go of them, and so of whatever only they hold up.
                var past = joined[i].z & ~held[i] & ~HeldByPairs(fields[i]);
                if (past != 0)
                {
                    result.Bridging.Add((i, held[i], past));
                }
                // Parts that are certain count even if another part of the same ship is too close to call.
                var missed = past == 0 ? surely & ~held[i] : joined[i].z & ~held[i] & ~past;
                if (missed != 0 || (held[i] & ~possibly) != 0)
                {
                    result.Wrong.Add($"{i}: held {Bits(held[i])}, surely {Bits(surely)}, possibly {Bits(possibly)} {JsonUtility.ToJson(ships[i])}");
                }
            }
            CheckWithoutBridges(fields, result);
            return result;
        }

        // What still holds together without the known exceptions has to be attached all the same.
        private static void CheckWithoutBridges(NativeArray<ClayField> fields, Comparison result)
        {
            using var rest = new NativeArray<ClayField>(result.Bridging.Count, Allocator.TempJob);
            using var joined = new NativeArray<uint3>(result.Bridging.Count, Allocator.TempJob);
            var input = rest;
            for (var i = 0; i < result.Bridging.Count; i++)
            {
                var field = fields[result.Bridging[i].Ship];
                for (var piece = field.Pieces.Length - 1; piece >= 0; piece--)
                {
                    if ((result.Bridging[i].Bridged >> piece & 1) != 0)
                    {
                        field.Pieces.RemoveAt(piece);
                    }
                }
                input[i] = field;
            }
            new FloodJob { Fields = rest, Joined = joined }.Schedule(result.Bridging.Count, 1).Complete();
            for (var i = 0; i < result.Bridging.Count; i++)
            {
                var (ship, held, bridged) = result.Bridging[i];
                for (int piece = 0, next = 0; piece < fields[ship].Pieces.Length; piece++)
                {
                    if ((bridged >> piece & 1) == 0 && (joined[i].x >> next++ & 1) != 0 && (held >> piece & 1) == 0)
                    {
                        result.Wrong.Add($"{ship}: piece {piece} is held without the bridge {Bits(bridged)}, but counts as loose");
                    }
                }
            }
        }

        // Soft pieces that hang on the hull through gaps that two of them close on their own. None of these needs a bridge of
        // three, whatever the ship check says about it.
        private static uint HeldByPairs(in ClayField field)
        {
            var reach = 0.45f * field.Blend + 0.01f;
            var held = 0u;
            uint previous;
            do
            {
                previous = held;
                for (var i = 0; i < field.Pieces.Length; i++)
                {
                    var piece = new ShipSolid { Piece = field.Pieces[i] };
                    var joined = !field.Pieces[i].Hard && (Apart(piece, ShipSolid.Hull) <= reach ||
                        Apart(piece, ShipSolid.Deck) <= 0.01f || Apart(piece, ShipSolid.Fin) <= 0.01f);
                    for (var j = 0; j < field.Pieces.Length; j++)
                    {
                        joined |= (held >> j & 1) != 0 && !field.Pieces[i].Hard &&
                            Apart(piece, new ShipSolid { Piece = field.Pieces[j] }) <= reach;
                    }
                    held |= joined ? 1u << i : 0;
                }
            }
            while (held != previous);
            return held;
        }

        private static float Apart(in ShipSolid one, in ShipSolid other)
        {
            return math.min(one.Gap(other), other.Gap(one));
        }

        // Soft clay really parts at half the blend. The rule lets go a little earlier, so in between the two disagree.
        private static bool HasThinThread(in ClayField field)
        {
            var soft = new List<ShipSolid> { ShipSolid.Hull };
            foreach (var piece in field.Pieces)
            {
                foreach (var other in soft)
                {
                    var gap = piece.Hard ? 0 : new ShipSolid { Piece = piece }.Gap(other);
                    if (gap > 0.45f * field.Blend + 0.01f && gap < 0.5f * field.Blend + 0.005f)
                    {
                        return true;
                    }
                }
                if (!piece.Hard)
                {
                    soft.Add(new ShipSolid { Piece = piece });
                }
            }
            return false;
        }

        // Parts placed one after another close to the hull or an earlier part, then listed in any order.
        private static ShipBlueprint Cluster(ref Unity.Mathematics.Random random, int most, float3 reach)
        {
            var ship = Ship();
            var solids = new List<ShipSolid> { ShipSolid.Hull };
            var parts = random.NextInt(2, most + 1);
            var anchor = solids[0];
            var join = ClayJoin.Soft;
            var gap = 0f;
            var direction = random.NextFloat3Direction();
            while (ship.Parts.Count <= parts)
            {
                var part = ShipLaunchTests.Part(Ids[random.NextInt(Ids.Length)], Vector3.zero,
                    random.NextBool() ? Quaternion.identity : (Quaternion)random.NextQuaternionRotation());
                // Half of them go right beside the last one with the same join and gap, where the two may melt together.
                var beside = random.NextBool();
                join = beside ? join : random.NextBool() ? ClayJoin.Hard : ClayJoin.Soft;
                part.Join = join;
                gap = beside ? gap : random.NextFloat(-0.05f, random.NextBool() ? 0.08f : 0.5f);
                anchor = beside ? anchor : solids[random.NextInt(solids.Count)];
                direction = math.normalize(random.NextFloat3Direction() + (beside ? 1.5f * direction : 0));
                var near = 0f;
                var far = 5f;
                for (var i = 0; i < 12; i++)
                {
                    var middle = (near + far) / 2;
                    part.Position = anchor.Piece.Center + direction * middle;
                    (near, far) = Solid(part).Gap(anchor) > 0.001f ? (near, middle) : (middle, far);
                }
                part.Position = anchor.Piece.Center + direction * (far + gap);
                if (math.any(math.abs((float3)part.Position) > reach))
                {
                    continue;
                }
                solids.Add(Solid(part));
                ship.Parts.Insert(random.NextInt(1, ship.Parts.Count + 1), part);
            }
            return ship;
        }

        private static ShipPart Tank(float x, float z, ClayJoin join = ClayJoin.Soft)
        {
            var tank = ShipLaunchTests.Part("tank.standard", new Vector3(x, -0.14f, z));
            tank.Join = join;
            return tank;
        }

        private static ShipPart Beam(Vector3 place, float turn, ClayJoin join)
        {
            var beam = ShipLaunchTests.Part("frame.beam", place, Quaternion.Euler(0, turn, 0));
            beam.Join = join;
            return beam;
        }

        private static ShipBlueprint Ship(params ShipPart[] others)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != "hull.command");
            ship.Parts.AddRange(others);
            return ship;
        }

        private static List<ShipPart> Loose(params ShipPart[] parts)
        {
            return Loose(ShipBlueprint.SoftBlend, parts);
        }

        private static List<ShipPart> Loose(float blend, params ShipPart[] parts)
        {
            var ship = Ship(parts);
            ship.Blend = blend;
            var loose = ShipLaunchTests.Inspect(ship).Loose.Mask;
            return ship.Parts.FindAll(part => (loose >> ship.Parts.IndexOf(part) & 1) != 0);
        }

        private static ShipSolid Solid(ShipPart part)
        {
            return new ShipSolid { Piece = PartJoinTests.Piece(part) };
        }

        private static string Bits(uint mask)
        {
            return Convert.ToString(mask, 2);
        }

        private sealed class Comparison
        {
            internal readonly List<string> Wrong = new();
            internal readonly List<(int Ship, uint Held, uint Bridged)> Bridging = new();
            internal int Undecided;
            internal int Attached;
            internal int Loose;
        }

        // Walks through the clay from the hull on a grid, and notes which pieces it surely reaches, which ones it might, and
        // which ones it surely reaches through soft clay alone.
        [BurstCompile(CompileSynchronously = true, DisableSafetyChecks = true)]
        private struct FloodJob : IJobParallelFor
        {
            private const float Step = 0.03f;

            [ReadOnly] internal NativeArray<ClayField> Fields;
            [WriteOnly] internal NativeArray<uint3> Joined;

            public void Execute(int index)
            {
                var field = Fields[index];
                // Distances change no faster than the point moves. Two neighbours this deep have clay all the way between
                // them. No seam or contact, which may be 0.01 wide, slips through the second grid.
                var soft = new ClayField { Blend = field.Blend };
                foreach (var piece in field.Pieces)
                {
                    if (!piece.Hard)
                    {
                        soft.Pieces.Add(piece);
                    }
                }
                var alone = Flood(soft, -Step / 2, false);
                var reached = 0u;
                for (int i = 0, next = 0; i < field.Pieces.Length; i++)
                {
                    reached |= field.Pieces[i].Hard ? 0 : (alone >> next++ & 1) << i;
                }
                Joined[index] = new uint3(Flood(field, -Step / 2, false), Flood(field, Step * 0.867f + 0.005f, true), reached);
            }

            private static uint Flood(ClayField field, float level, bool diagonal)
            {
                var reach = new float3(2.4f, 2.2f, 1.4f);
                for (var i = 0; i < field.Pieces.Length; i++)
                {
                    reach = math.max(reach, math.abs(field.Pieces[i].Center) + field.Pieces[i].Extents());
                }
                var edge = (int3)math.ceil((reach + 0.2f) / Step);
                var size = 2 * edge + 1;
                var seen = new NativeBitArray(size.x * size.y * size.z, Allocator.Temp);
                var open = new NativeList<int3>(4096, Allocator.Temp);
                open.Add(edge);
                seen.Set(Index(edge, size), true);
                while (open.Length > 0)
                {
                    var cell = open[^1];
                    open.Length--;
                    for (var i = 0; i < 27; i++)
                    {
                        var offset = new int3(i % 3, i / 3 % 3, i / 9) - 1;
                        var next = cell + offset;
                        if (!diagonal && math.csum(math.abs(offset)) != 1 || math.any(next < 0 | next >= size) ||
                            seen.IsSet(Index(next, size)))
                        {
                            continue;
                        }
                        seen.Set(Index(next, size), true);
                        var point = (float3)(next - edge) * Step;
                        if (math.min(field.Distance(point),
                                math.min(ShipSolid.Deck.Distance(point), ShipSolid.Fin.Distance(point))) <= level)
                        {
                            open.Add(next);
                        }
                    }
                }
                var found = 0u;
                for (var i = 0; i < field.Pieces.Length; i++)
                {
                    var center = (int3)math.round(field.Pieces[i].Center / Step) + edge;
                    found |= seen.IsSet(Index(center, size)) ? 1u << i : 0;
                }
                return found;
            }

            private static int Index(int3 cell, int3 size)
            {
                return cell.x + size.x * (cell.y + size.y * cell.z);
            }
        }
    }
}
