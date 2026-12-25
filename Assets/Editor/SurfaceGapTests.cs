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
    // Two pieces come within reach exactly where their surfaces do. A fine grid bounds the real gap from both sides.
    public class SurfaceGapTests
    {
        private const int PairsPerSeed = 400;
        private const float Step = 0.005f;
        // Reaches beyond the widest soft bridge.
        private const float Farthest = 0.3f;
        // How deep the dips round a hold are, and a little for rounding.
        private const float Dip = 0.0301f;
        // How far a collector's rim stands above its middle.
        private const float RimHeight = 0.26f;
        private static readonly string[] Ids =
        {
            "tank.standard", "drive.booster", "collector.scoop", "hold.standard", "hold.large", "frame.beam"
        };

        // Held where two points proven inside the pieces lie within reach, loose where no grid point near one comes
        // within reach of the other. In between the grid cannot tell, but the answer is the same either way round.
        [Test]
        public void PiecesComeWithinReachWhereTheirSurfacesDo([NUnit.Framework.Range(1, 24)] int seed)
        {
            var random = new Unity.Mathematics.Random((uint)seed);
            using var pairs = new NativeArray<Pair>(PairsPerSeed, Allocator.TempJob);
            using var results = new NativeArray<Result>(PairsPerSeed, Allocator.TempJob);
            var write = pairs;
            for (var n = 0; n < PairsPerSeed; n++)
            {
                write[n] = Next(ref random, n);
            }
            new MeasureJob { Pairs = pairs, Results = results }.ScheduleParallel(PairsPerSeed, 1, default).Complete();
            var wrong = new List<string>();
            var (held, loose, longest, undecided) = (0, 0, 0, 0);
            for (var n = 0; n < PairsPerSeed; n++)
            {
                var result = results[n];
                undecided += result.Work.Undecided + result.Back.Undecided;
                longest = result.Work.Steps > results[longest].Work.Steps ? n : longest;
                var (apart, close) = (result.Lowest > pairs[n].Reach, result.Highest <= pairs[n].Reach - ShipSolid.Tolerance);
                held += close ? 1 : 0;
                loose += apart ? 1 : 0;
                if (result.Reaches.x != result.Reaches.y || (apart || close) && result.Reaches.x != close)
                {
                    wrong.Add($"{Describe(pairs[n], result)}: between {result.Lowest} and {result.Highest}, but {result.Reaches}");
                }
            }
            TestContext.WriteLine($"{held} held and {loose} loose of {PairsPerSeed}. Most steps {results[longest].Work.Steps} for " +
                Describe(pairs[longest], results[longest]));
            Assert.IsEmpty(wrong, string.Join("\n", wrong));
            Assert.AreEqual(0, undecided, "Undecided");
            Assert.Greater(held, PairsPerSeed / 6);
            Assert.Greater(loose, PairsPerSeed / 6);
        }

        // The gap between two tanks is the gap between the lines through their middles less both radii, so their reach can
        // be told to within the tolerance.
        [Test]
        public void TanksComeWithinReachToWithinTheTolerance()
        {
            var random = new Unity.Mathematics.Random(5);
            for (var n = 0; n < 2000; n++)
            {
                var a = Solid("tank.standard", default, Turn(ref random));
                var b = Solid("tank.standard", random.NextFloat3Direction() * random.NextFloat(1.2f, 1.7f), Turn(ref random));
                var gap = Between(a.Piece, b.Piece) - 1.1f;
                if (gap < 0.005f)
                {
                    continue;
                }
                Assert.AreEqual(new bool2(true), BothReach(a, b, gap + ShipSolid.Tolerance), $"{gap} apart, pair {n}");
                Assert.AreEqual(new bool2(false), BothReach(a, b, gap - 0.0001f), $"{gap} apart, pair {n}");
            }
        }

        // The distance changes along the first line without a second lowest place, so thirds of it close in on the lowest.
        private static float Between(in ClayPiece a, in ClayPiece b)
        {
            var (low, high) = (-0.22f, 0.22f);
            for (var i = 0; i < 40; i++)
            {
                var third = (high - low) / 3;
                (low, high) = From(a, low + third, b) < From(a, high - third, b) ? (low, high - third) : (low + third, high);
            }
            return From(a, (low + high) / 2, b);
        }

        private static float From(in ClayPiece a, float along, in ClayPiece b)
        {
            var point = b.Local(a.Center + math.rotate(a.Rotation, new float3(along, 0, 0)));
            return math.length(point - new float3(math.clamp(point.x, -0.22f, 0.22f), 0, 0));
        }

        // Crates side by side and turned together, near the middle of the ship and far out, so their gap is known from how
        // they are placed. Most are shifted along the diagonal of a face, where the closest points are hardest to tell.
        [Test]
        public void CratesWithFlatFacesTogetherHoldToTheirGap([Values("hold.standard", "hold.large")] string id,
            [Values(0.01f, 0.226f)] float reach, [Values(false, true)] bool turned)
        {
            using var results = new NativeArray<int4>(64, Allocator.TempJob);
            var inner = id == "hold.large" ? new float3(0.93f, 0.48f, 0.68f) : new float3(0.56f, 0.34f, 0.46f);
            var crate = Solid(id, default, quaternion.identity);
            new CrateJob { Crate = crate, Inner = inner, Reach = reach, Turned = turned, Results = results }.Schedule(64, 1)
                .Complete();
            var sum = new int4();
            foreach (var result in results)
            {
                sum += result;
            }
            TestContext.WriteLine($"{sum.x} pairs: {sum.y} wrong, {sum.z} differ the other way round, {sum.w} undecided");
            Assert.Greater(sum.x, 40000);
            Assert.AreEqual(new int3(0), sum.yzw);
        }

        // Pairs whose gap an earlier search reported 0.040 and 0.019 too long.
        [TestCase("hold.large", 0.32538003f, -0.7185081f, -0.45168895f, 0.41695446f,
            "hold.standard", -0.07355501f, -0.781706f, -0.3604779f, 0.5035685f,
            1.4727348f, -0.41167507f, 0.7413639f, 0.08f, 0.05f)]
        [TestCase("drive.booster", -0.5f, -0.5f, 0.5f, 0.5f,
            "hold.large", 0.50694436f, 0.5670194f, 0.57805854f, 0.29554152f,
            -0.3317796f, -0.6248913f, 1.4255248f, 0.01f, -1f)]
        public void PairsThatWereMissedAreFound(string first, float ax, float ay, float az, float aw,
            string second, float bx, float by, float bz, float bw, float x, float y, float z, float within,
            float beyond)
        {
            var a = Solid(first, default, new quaternion(ax, ay, az, aw));
            var b = Solid(second, new float3(x, y, z), new quaternion(bx, by, bz, bw));
            Assert.AreEqual(new bool2(true), BothReach(a, b, within));
            if (beyond > 0)
            {
                Assert.AreEqual(new bool2(false), BothReach(a, b, beyond));
            }
        }

        // A booster lying over a hold, its collar over one end. The rest of the booster is farther.
        [Test]
        public void ABoosterCollarIsFoundOverAHold()
        {
            var hold = Solid("hold.standard", default, quaternion.identity);
            var booster = Solid("drive.booster", new float3(-0.34f, 1.36f, -0.08f), new quaternion(1, 0, 0, 0));
            Assert.AreEqual(new bool2(true), BothReach(hold, booster, 0.21f));
            Assert.AreEqual(new bool2(false), BothReach(hold, booster, 0.2f));
        }

        internal static bool Reaches(in ShipSolid a, in ShipSolid b, float reach)
        {
            var work = new ContactWork();
            return a.Reaches(b, reach, ref work);
        }

        // Either way round.
        private static bool2 BothReach(in ShipSolid a, in ShipSolid b, float reach)
        {
            return new bool2(Reaches(a, b, reach), Reaches(b, a, reach));
        }

        private static ShipSolid Solid(string id, float3 position, quaternion rotation)
        {
            return new ShipSolid { Piece = PartJoinTests.Piece(ShipLaunchTests.Part(id, position, rotation)) };
        }

        private static string Describe(in Pair pair, in Result result)
        {
            return $"{Describe(pair.First)} and {Describe(result.Second)}, reach {pair.Reach:R}";
        }

        private static string Describe(in ShipSolid solid)
        {
            var (at, turn) = (solid.Piece.Center, solid.Piece.Rotation.value);
            var shape = solid.Block.w == 0 ? $"{ShapeReference.Of(solid.Piece)}" : $"block {solid.Block} disc {solid.Disc}";
            return $"{shape} at ({at.x:R}, {at.y:R}, {at.z:R}) " +
                $"turned ({turn.x:R}, {turn.y:R}, {turn.z:R}, {turn.w:R})";
        }

        // Pieces of every shape turned every way, at gaps up to the farthest. A quarter come at the open top of a
        // collector, a hold or a beam, nearly square on and a little to one side, where cuts and rims face each other.
        // Another quarter are collectors opening towards each other, one spun any way round its opening. The last quarter
        // come at the hull, its deck or its fin, or at a wing's arm. For a fifth of them the reach is close to the gap.
        private static Pair Next(ref Unity.Mathematics.Random random, int n)
        {
            var opening = n % 4 == 2;
            var facing = n % 4 is 1 or 2;
            var top = random.NextInt(4) == 0 ? "frame.beam" : Ids[2 + random.NextInt(3)];
            var first = opening ? "collector.scoop" : facing ? top : Ids[random.NextInt(Ids.Length)];
            var second = opening || facing && random.NextBool() ? "collector.scoop" : Ids[random.NextInt(Ids.Length)];
            var turn = facing ? Square(ref random) : Turn(ref random);
            var spin = random.NextBool() ? math.PI / 2 * random.NextInt(4) : random.NextFloat(2 * math.PI);
            var other = facing ? Square(ref random) : Turn(ref random);
            other = opening ? math.mul(turn, quaternion.EulerZXY(math.PI, spin, 0)) : other;
            var tilt = math.normalize(new float3(random.NextFloat(-0.3f, 0.3f), 1, random.NextFloat(-0.3f, 0.3f)));
            var side = new float3(random.NextFloat(-0.4f, 0.4f), 0, random.NextFloat(-0.4f, 0.4f));
            // A quarter of the pairs are hard, which hold only where they touch.
            var bridge = random.NextFloat(0, 0.45f * ShipBlueprint.MaxBlend);
            var gap = random.NextFloat(0, Farthest);
            var solid = n % 4 == 3 ? Fixed(random.NextInt(4)) : Solid(first, default, turn);
            return new Pair
            {
                First = solid,
                Second = Solid(second, default, other),
                Aside = solid.Piece.Center + (facing ? math.rotate(turn, side) : default),
                Direction = facing ? math.rotate(turn, tilt) : random.NextFloat3Direction(),
                Gap = gap,
                Opening = opening,
                Reach = n % 5 == 0
                    ? math.max(0.01f, gap + random.NextFloat(-0.004f, 0.004f))
                    : 0.01f + (random.NextInt(4) == 0 ? 0 : bridge)
            };
        }

        private static ShipSolid Fixed(int index)
        {
            var wing = new ClayPiece { Rotation = quaternion.identity };
            return index switch
            {
                0 => ShipSolid.Hull,
                1 => ShipSolid.Deck,
                2 => ShipSolid.Fin,
                _ => ShipSolid.Spar(wing, 1)
            };
        }

        // Half the time one of the square turns, which most designs use.
        private static quaternion Turn(ref Unity.Mathematics.Random random)
        {
            return random.NextBool() ? Square(ref random) : random.NextQuaternionRotation();
        }

        private static quaternion Square(ref Unity.Mathematics.Random random)
        {
            return quaternion.EulerZXY(math.PI / 2 * (float3)random.NextInt3(4));
        }

        [BurstCompile]
        private struct CrateJob : IJobParallelFor
        {
            // Both edges of the crates.
            private const float Radii = 0.32f;

            public ShipSolid Crate;
            public float3 Inner;
            public float Reach;
            public bool Turned;
            // Pairs, wrong answers, answers that differ the other way round, and undecided searches.
            public NativeArray<int4> Results;

            public void Execute(int index)
            {
                var random = new Unity.Mathematics.Random((uint)index + 1);
                var work = new ContactWork();
                var result = new int4();
                for (var n = 0; n < 2000; n++)
                {
                    var face = random.NextInt(3);
                    var shift = random.NextInt(4) == 0
                        ? random.NextFloat3(-1.5f, 1.5f) * Inner
                        : Inner * random.NextFloat(0, 1.5f) * math.select(-1, 1, random.NextBool3()) + random.NextFloat3(-0.002f, 0.002f);
                    // Up to just short of the reach less the tolerance, or just past the reach.
                    var held = random.NextBool();
                    var gap = Reach + (held ? random.NextFloat(-0.0095f, -0.00101f) : random.NextFloat(0.0001f, 0.004f));
                    shift[face] = (2 * Inner[face] + Radii + gap) * (random.NextBool() ? 1 : -1);
                    var (first, second) = (Crate, Crate);
                    first.Piece.Rotation = second.Piece.Rotation = Turned ? random.NextQuaternionRotation() : quaternion.identity;
                    first.Piece.Center = random.NextInt(4) == 0 ? 0 : random.NextFloat3(-3.5f, 3.5f);
                    second.Piece.Center = first.Piece.Center + math.rotate(first.Piece.Rotation, shift);
                    var one = first.Reaches(second, Reach, ref work);
                    var other = second.Reaches(first, Reach, ref work);
                    result += new int4(1, one != held ? 1 : 0, one != other ? 1 : 0, 0);
                }
                result.w = work.Undecided;
                Results[index] = result;
            }
        }

        // The second piece is moved out along the direction, starting to one side.
        private struct Pair
        {
            internal ShipSolid First;
            internal ShipSolid Second;
            internal float3 Aside;
            internal float3 Direction;
            internal float Gap;
            internal bool Opening;
            internal float Reach;
        }

        private struct Result
        {
            internal ShipSolid Second;
            internal float Lowest;
            internal float Highest;
            internal bool2 Reaches;
            internal ContactWork Work;
            internal ContactWork Back;
        }

        [BurstCompile]
        private struct MeasureJob : IJobFor
        {
            [ReadOnly] public NativeArray<Pair> Pairs;
            public NativeArray<Result> Results;

            public void Execute(int index)
            {
                var pair = Pairs[index];
                var a = pair.First;
                var b = Place(pair);
                var result = new Result { Second = b };
                var (fullA, fullB) = (Filled(a), Filled(b));
                result.Lowest = math.max(Lowest(fullA, fullB), Lowest(fullB, fullA));
                if (a.Block.w == 0 && a.Piece.Banded && b.Piece.Banded)
                {
                    // Two holds hold where their clay does, and never farther than the depth of one dip beyond that.
                    (fullA, fullB) = (a, b);
                    result.Lowest = math.max(result.Lowest, math.max(Lowest(a, b), Lowest(b, a)) - Dip);
                }
                result.Highest = result.Lowest > pair.Reach
                    ? float.MaxValue
                    : math.min(Highest(fullA, fullB, pair.Reach - ShipSolid.Tolerance), Highest(fullB, fullA, pair.Reach - ShipSolid.Tolerance));
                result.Reaches.x = a.Reaches(b, pair.Reach, ref result.Work);
                result.Reaches.y = b.Reaches(a, pair.Reach, ref result.Back);
                Results[index] = result;
            }

            // The ship check counts the shallow dips round a hold as clay, so a hold holds on to other parts like the plain
            // box it was.
            private static ShipSolid Filled(in ShipSolid solid)
            {
                const float edge = 0.16f;
                if (solid.Block.w > 0 || !solid.Piece.Banded)
                {
                    return solid;
                }
                var box = new ShipSolid(solid.Piece.Center, new float4(solid.Piece.Size() - edge, edge));
                box.Piece.Rotation = solid.Piece.Rotation;
                return box;
            }

            // Out to the gap aimed for. Rims that face each other are set this far apart instead, where the gap may well be
            // longer.
            private static ShipSolid Place(in Pair pair)
            {
                var second = pair.Second;
                var (near, far) = (0f, pair.Opening ? 2 * RimHeight + pair.Gap : 4);
                for (var i = 0; i < 20 && !pair.Opening; i++)
                {
                    var middle = (near + far) / 2;
                    second.Piece.Center = pair.Aside + pair.Direction * middle;
                    (near, far) = SurfaceGapTests.Reaches(pair.First, second, pair.Gap) ? (middle, far) : (near, middle);
                }
                second.Piece.Center = pair.Aside + pair.Direction * far;
                return second;
            }

            // Never more than the real gap: every point of the first solid lies within half a grid diagonal of a grid
            // point where its distance says so, and the second solid's distance there is never more than the real one.
            // Distances change no faster than the point moves, so points that cannot count are skipped.
            private static float Lowest(in ShipSolid a, in ShipSolid b)
            {
                var cover = Step * math.sqrt(3) / 2;
                var (low, count) = Grid(a, cover, b, Farthest + Step);
                var lowest = math.any(count <= 0) ? float.MaxValue : Farthest + 2 * Step;
                for (var i = 0; i < count.x * count.y; i++)
                {
                    for (var z = 0; z < count.z;)
                    {
                        var point = low + new float3(i / count.y, i % count.y, z) * Step;
                        var (inside, gap) = (a.Distance(point) - cover, math.max(0, b.Distance(point)));
                        lowest = inside <= 0 ? math.min(lowest, gap) : lowest;
                        z += Skip(math.max(inside, gap - lowest));
                    }
                }
                return lowest - cover;
            }

            // Never less than the real gap: the distance between two points that lie inside each solid, the first on
            // the grid and the second reached from it. Stops once they are this close.
            private static float Highest(in ShipSolid a, in ShipSolid b, float enough)
            {
                var (low, count) = Grid(a, 0, b, enough);
                var highest = float.MaxValue;
                for (var i = 0; i < count.x * count.y; i++)
                {
                    for (var z = 0; z < count.z && highest > enough;)
                    {
                        var point = low + new float3(i / count.y, i % count.y, z) * Step;
                        var outside = math.max(a.Distance(point), b.Distance(point) - enough);
                        if (outside <= 0 && Enters(b, point, out var there))
                        {
                            highest = math.min(highest, math.distance(point, there));
                        }
                        z += Skip(outside);
                    }
                }
                return highest;
            }

            private static bool Enters(in ShipSolid solid, float3 point, out float3 there)
            {
                there = point;
                var distance = solid.Distance(there);
                for (var i = 0; i < 8 && distance > 0; i++)
                {
                    var slope = float3.zero;
                    for (var axis = 0; axis < 3; axis++)
                    {
                        var step = float3.zero;
                        step[axis] = 0.001f;
                        slope[axis] = solid.Distance(there + step) - solid.Distance(there - step);
                    }
                    there -= (distance + 0.0002f) * math.normalizesafe(slope);
                    distance = solid.Distance(there);
                }
                return distance <= 0;
            }

            // The grid over the space this close to both solids.
            private static (float3, int3) Grid(in ShipSolid a, float aroundA, in ShipSolid b, float aroundB)
            {
                var (halfA, halfB) = (Extents(a) + aroundA, Extents(b) + aroundB);
                var low = math.max(a.Piece.Center - halfA, b.Piece.Center - halfB);
                var high = math.min(a.Piece.Center + halfA, b.Piece.Center + halfB);
                return (low, math.any(high < low) ? default : (int3)math.ceil((high - low) / Step) + 1);
            }

            // Half size along the ship's axes.
            private static float3 Extents(in ShipSolid solid)
            {
                if (solid.Block.w == 0)
                {
                    return solid.Piece.Extents();
                }
                var half = solid.Block.xyz + solid.Block.w + new float3(solid.Disc, 0, solid.Disc);
                var axes = new float3x3(solid.Piece.Rotation);
                return math.abs(axes.c0) * half.x + math.abs(axes.c1) * half.y + math.abs(axes.c2) * half.z;
            }

            private static int Skip(float distance)
            {
                return math.max(1, (int)math.floor(0.999f * distance / Step));
            }
        }
    }
}