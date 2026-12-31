using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Yard.Checks;
using SpaceJunkyard.Tests.Clay;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Tests.Yard.Checks
{
    // Pieces sit in each other as deep as the clay they share is thick, and only where that is neither too much nor too
    // little.
    public class SeatTests
    {
        private const int TurnsPerPair = 24;
        private const int StepsInAMillisecond = 20000;
        // How far the slow search may be off.
        private const float Fine = 0.002f;
        private const string Booster = "drive.booster";
        private const string Tank = "tank.standard";
        private const string Collector = "collector.scoop";
        private const string Hold = "hold.standard";
        private const string Beam = "frame.beam";
        private static readonly string[] Ids = { Booster, Tank, Collector, Hold, "hold.large", Beam };

        // Every part with every other, with the hull, its deck and its fin, turned every way.
        [Test]
        public void TheDepthIsWhatASlowSearchFinds()
        {
            var random = new Unity.Mathematics.Random(15);
            var pairs = new List<Pair>();
            for (var i = 0; i < Ids.Length; i++)
            {
                for (var j = i; j < Ids.Length + 3; j++)
                {
                    for (var n = 0; n < TurnsPerPair; n++)
                    {
                        pairs.Add(Next(ref random, i, j));
                    }
                }
            }
            pairs.AddRange(Flat());
            using var input = new NativeArray<Pair>(pairs.ToArray(), Allocator.TempJob);
            using var results = new NativeArray<Result>(pairs.Count, Allocator.TempJob);
            new DepthJob { Pairs = input, Results = results }.ScheduleParallel(pairs.Count, 1, default).Complete();
            var wrong = new List<string>();
            var (apart, deep, worst, undecided) = (0, 0, 0f, 0);
            for (var i = 0; i < pairs.Count; i++)
            {
                var (pair, result) = (pairs[i], results[i]);
                var off = math.max(result.Lowest - result.Depth, result.Depth - result.Highest);
                worst = math.max(worst, off);
                undecided += result.Work.Undecided;
                apart += result.Depth < 0 ? 1 : 0;
                deep += result.Depth > 0.4f * math.min(pair.First.Thickness(), pair.Second.Thickness()) ? 1 : 0;
                if (!result.Ended || off > 0.0005f || math.abs(result.Depth - result.Back) > 0.0005f)
                {
                    wrong.Add($"{i}: shapes {pair.Shapes}, {result.Depth} and {result.Back} deep, but between {result.Lowest} and {result.Highest}");
                }
            }
            TestContext.WriteLine($"{pairs.Count} pairs, {apart} apart, {deep} deep, at most {worst} past the slow search");
            Assert.IsEmpty(wrong, string.Join("\n", wrong));
            Assert.AreEqual(0, undecided, "Undecided");
            Assert.Greater(apart, pairs.Count / 20);
            Assert.Greater(deep, pairs.Count / 5);
        }

        // About one in 8000 pairs that overlap leaves the search with four corners too flat to tell which side is closest.
        // Taken as they are, the next corner has no room. Not in a job, where that would not show.
        [Test]
        public void CornersTooFlatToTellApartFindTheirDepth()
        {
            var depths = new[] { 0.9847f, 0.8306f, 0.4906f, 0.3f, 0.9406f, 0.94f, 0.9432f, 0.3f, 0.2309f, 0.4959f };
            var pairs = Flat();
            for (var i = 0; i < depths.Length; i++)
            {
                Assert.AreEqual(depths[i], Depth(pairs[i].First, pairs[i].Second), 0.0005f, $"Pair {i}");
                Assert.AreEqual(depths[i], Depth(pairs[i].Second, pairs[i].First), 0.0005f, $"Pair {i}, the other way round");
            }
        }

        // At least a third of a part has to stay in sight, whichever way it lies. How deep it is does not matter by itself.
        [TestCase(Booster, 0.55f, -0.13f, 1.84f, 0.046f, true)]
        [TestCase(Booster, 0.55f, -0.13f, -1.84f, 0.046f, true)]
        [TestCase(Hold, 2.1f, -0.14f, 0, 0.65f, true)]
        [TestCase(Tank, -0.2f, -0.75f, 0, 0.768f, false)]
        [TestCase(Tank, -0.2f, -0.93f, 0, 0.605f, true)]
        [TestCase(Collector, -2.2f, -0.45f, 0, 0.718f, true)]
        public void APartMayStandWhereAThirdOfItStaysInSight(string id, float x, float y, float z, float share, bool valid)
        {
            var part = Part(id, x, y, z);
            var thickness = math.min(Solid(part).Thickness(), ShipSolid.Hull.Thickness());
            Assert.AreEqual(share, Depth(Solid(part), ShipSolid.Hull) / thickness, 0.001f);
            var check = Check(Field(part), default, Set(0));
            Assert.AreEqual(valid, check.Valid);
            Assert.AreEqual(!valid, check.TooDeep.Contains(0));
            Assert.IsTrue(check.Apart.IsEmpty);
        }

        [Test]
        public void APartInsideAnotherIsAsDeepAsItIsThick()
        {
            var tank = Part(Tank, -0.12f, -0.14f, 0);
            Assert.AreEqual(1.1f, Depth(Solid(tank), ShipSolid.Hull), 0.0005f);
            Assert.AreEqual(1.1f, Depth(ShipSolid.Hull, Solid(tank)), 0.0005f);
            Assert.IsTrue(Check(Field(tank), default, Set(0)).TooDeep.Contains(0));
        }

        // The points of a part against a count of many more.
        [Test]
        public void HowMuchIsHiddenIsWhatASlowCountFinds()
        {
            var random = new Unity.Mathematics.Random(8);
            var (seen, worst) = (0, 0f);
            for (var n = 0; n < 30; n++)
            {
                var way = random.NextFloat3Direction() * new float3(2.1f, 1.1f, 1.4f) * random.NextFloat(0.6f, 1.2f);
                var part = Part(Ids[n % Ids.Length], way.x - 0.12f, way.y - 0.14f, way.z, random.NextQuaternionRotation());
                var counted = CountHidden(Solid(part));
                var hidden = new SeatSearch(Field(part), default).Hidden(0, Set(0), default).x;
                worst = math.max(worst, math.abs(counted - hidden));
                seen += counted is > 0.05f and < 0.95f ? 1 : 0;
            }
            Assert.Greater(seen, 12);
            Assert.Less(worst, 0.04f);
        }

        // Straight through each other they share all of their thickness, but most of both stays in sight.
        [Test]
        public void BeamsMayCross()
        {
            var beam = Part(Beam, 0, -0.14f, 2.3f, Quaternion.Euler(0, 90, 0));
            var across = Part(Beam, 0.275f, -0.14f, 2.3f + 0.275f);
            Assert.AreEqual(0.3f, Depth(Solid(beam), Solid(across)), 0.0005f);
            var field = Field(beam, across);
            Assert.IsTrue(Check(field, Set(0), Set(1)).Valid);
        }

        // The end of a tank over the opening of a collector. The bowl counts as clay for the depth, but only its rim holds.
        [TestCase(0.045f, false)]
        [TestCase(0.15f, true)]
        public void ABowlIsFullForTheDepthButHoldsNothing(float depth, bool held)
        {
            var collector = Part(Collector, 0, -0.14f, 1.4f, Quaternion.Euler(90, 0, 0));
            var tank = Part(Tank, 0, -0.14f, 1.4f + 0.26f + 0.77f - depth, Quaternion.Euler(0, 90, 0));
            Assert.AreEqual(depth, Depth(Solid(collector), Solid(tank)), 0.0005f);
            var check = Check(Field(collector, tank), Set(0), Set(1));
            Assert.IsTrue(check.TooDeep.IsEmpty);
            Assert.AreEqual(!held, check.Apart.Contains(1));
        }

        // On its way to a small depth the tank comes to the empty bowl first. There it would hang in the air, so it goes on to
        // the rim.
        [TestCase(0)]
        [TestCase(0.1f)]
        [TestCase(0.25f)]
        public void OverABowlAPartGoesOnToTheRim(float share)
        {
            var field = Field(Part(Collector, 0, -0.14f, 1.4f, Quaternion.Euler(90, 0, 0)), Part(Tank, 9, 9, 9, Quaternion.Euler(0, 90, 0)));
            var place = Seat.From(field, Set(0), Set(1), 1, new float3(0, -0.14f, 9), new float3(0, 0, -1), share);
            Assert.IsTrue(place.Valid);
            Assert.LessOrEqual(Depth(At(field, 1, place.Center), At(field, 0, field.Pieces[0].Center)), 0.15f);
        }

        // Out past the area it touches a tank that reaches there, and farther in there is room beside the hull.
        [Test]
        public void APartGoesOnIntoTheArea()
        {
            var reach = ShipBlueprint.Reach.y;
            var field = Field(Part(Tank, 0, reach + 0.3f, 1.4f, Quaternion.Euler(0, 0, 90)), Part(Tank, 9, 9, 9));
            var place = Seat.From(field, Set(0), Set(1), 1, new float3(0, 9, 2.4f), new float3(0, -1, 0));
            Assert.IsTrue(place.Valid);
            Assert.LessOrEqual(place.Center.y, reach);
            // Straight above one like it, it would go on into that.
            field = Field(Part(Tank, 0, reach + 0.1f, 1.4f), Part(Tank, 9, 9, 9));
            Assert.IsFalse(Seat.From(field, Set(0), Set(1), 1, new float3(0, 9, 1.4f), new float3(0, -1, 0)).Valid);
        }

        // A beam laid across a band of a hold, and beside it.
        [Test]
        public void TheDipsOfAHoldAreFull()
        {
            var hold = Solid(Part(Hold, 0, 0, 0));
            foreach (var x in new[] { 0.25f, 0 })
            {
                var beam = Solid(Part(Beam, x, 0.5f + 0.2f - 0.05f, 0, Quaternion.Euler(0, 90, 0)));
                Assert.AreEqual(0.05f, Depth(hold, beam), 0.0005f);
            }
        }

        [Test]
        public void APieceOutsideTheAreaOrInTheOpenIsNamed()
        {
            var far = Part(Tank, ShipBlueprint.Reach.x + 0.01f, 0, 0);
            var open = Part(Tank, 0, 0, 3);
            var field = Field(far, open);
            var check = Check(field, default, Set(0), Set(1));
            Assert.AreEqual(Set(0), check.Outside);
            Assert.IsTrue(check.TooDeep.IsEmpty);
            Assert.AreEqual(Set(0, 1), check.Apart);
            Assert.IsFalse(check.Valid);
        }

        // Two tanks in a row out from the hull. The outer one holds by the inner one, whichever moves with whom.
        [Test]
        public void PiecesHoldThroughEachOther()
        {
            var inner = Part(Tank, 0, -0.14f, 1.27f + 0.35f);
            var outer = Part(Tank, 0, -0.14f, 1.27f + 0.35f + 0.9f);
            var field = Field(outer, inner);
            Assert.IsTrue(Check(field, default, Set(0), Set(1)).Valid, "Two bodies");
            Assert.IsTrue(Check(field, default, Set(0, 1)).Valid, "One body");
            Assert.IsTrue(Check(field, Set(1), Set(0)).Valid, "The outer one alone");
            Assert.AreEqual(Set(0), Check(field, default, Set(0)).Apart, "On a loose one");
        }

        // Pieces that move as one keep how they sit in each other, even if that is too deep. Copies do not.
        [Test]
        public void OnlyPiecesThatMoveApartAreCompared()
        {
            var one = Part(Tank, 0, -0.14f, 1.62f);
            var same = Part(Tank, 0.1f, -0.14f, 1.62f);
            var field = Field(one, same);
            Assert.IsTrue(Check(field, default, Set(0, 1)).Valid);
            Assert.AreEqual(Set(0, 1), Check(field, default, Set(0), Set(1)).TooDeep);
        }

        // From below, to the depth that is asked for, but it always holds.
        [TestCase(0.25f, 0.25f * 1.1f)]
        [TestCase(0, Seat.Least)]
        [TestCase(0.6f, 0.6f * 1.1f)]
        public void APartComesInToTheDepthItIsGiven(float share, float depth)
        {
            var field = Field(Part(Tank, 9, 9, 9));
            var place = Seat.From(field, default, Set(0), 0, new float3(0.2f, -20, 0.1f), new float3(0, 3, 0), share);
            Assert.IsTrue(place.Valid);
            Assert.AreEqual(new float2(0.2f, 0.1f), place.Center.xz);
            Assert.AreEqual(depth, Depth(At(field, 0, place.Center), ShipSolid.Hull), 0.0025f);
        }

        // Past the side of the hull, where the tank never gets as deep as usual: it stops where it is deepest. Farther out
        // there is no place.
        [Test]
        public void APartThatOnlyGrazesStopsWhereItIsDeepest()
        {
            var field = Field(Part(Tank, 9, 9, 9));
            var graze = Seat.From(field, default, Set(0), 0, new float3(-0.12f, 20, 1.27f + 0.55f - 0.1f), new float3(0, -1, 0));
            Assert.IsTrue(graze.Valid);
            Assert.AreEqual(-0.14f, graze.Center.y, 0.1f);
            Assert.AreEqual(0.1f, Depth(At(field, 0, graze.Center), ShipSolid.Hull), 0.0025f);
            var past = Seat.From(field, default, Set(0), 0, new float3(-0.12f, 20, 1.27f + 0.55f - 0.01f), new float3(0, -1, 0));
            Assert.IsFalse(past.Found);
            Assert.IsFalse(past.Valid);
        }

        // A tank that carries another one. Only the tank in the hand is seated, and the other has to fit as well.
        [Test]
        public void WhatAPartCarriesComesAlong()
        {
            var field = Field(Part(Tank, 0, 4, 0), Part(Tank, 0, 4.9f, 0), Part(Tank, 1.9f, 1.7f, 0));
            var place = Seat.From(field, Set(2), Set(0, 1), 0, new float3(1, -9, 0), new float3(0, 1, 0));
            Assert.IsTrue(place.Found);
            Assert.AreEqual(0.275f, Depth(At(field, 0, place.Center), ShipSolid.Hull), 0.0025f);
            Assert.IsTrue(place.Check.TooDeep.Contains(1), "The one it carries went into the hull");
            Assert.IsFalse(place.Check.TooDeep.Contains(0));
            place = Seat.From(field, Set(2), Set(0, 1), 0, new float3(1, -0.14f, 9), new float3(0, 0, -1));
            Assert.IsTrue(place.Valid);
        }

        // Ships built only from places that were found valid, soft or hard, in any direction and to any depth.
        [Test]
        public void NothingThatIsSeatedIsEverLoose()
        {
            const int ships = 1200;
            var wrong = new List<string>();
            var (seated, refused, missed) = (0, 0, 0);
            for (var seed = 1u; seed <= ships; seed++)
            {
                var random = new Unity.Mathematics.Random(seed * 7919);
                var ship = Build(ref random, 1 + random.NextInt(12), ref refused, ref missed);
                seated += ship.Parts.Count - 1;
                var loose = ShipLaunchTests.Inspect(ship).Loose;
                if (!loose.IsEmpty)
                {
                    wrong.Add($"{seed}: {loose} of {JsonUtility.ToJson(ship)}");
                }
            }
            TestContext.WriteLine($"{seated} parts seated in {ships} ships, {refused} refused, {missed} came past everything");
            Assert.IsEmpty(wrong, string.Join("\n", wrong));
            Assert.Greater(seated, 4 * ships);
            Assert.Greater(refused, 100);
            Assert.Greater(missed, 100);
        }

        // On its way a piece is nowhere deeper than where it stops, unless it could not stay there. Nothing it could hold on to
        // is passed by.
        [Test]
        public void NoPlaceOnTheWayIsPassed()
        {
            var random = new Unity.Mathematics.Random(99);
            var (stopped, grazed, missed, unused) = (0, 0, 0, 0);
            var ways = new List<Way>();
            for (var n = 0; n < 200; n++)
            {
                var ship = Build(ref random, 5, ref unused, ref unused);
                ship.Parts.Add(Part(Ids[random.NextInt(Ids.Length)], 0, 0, 0, random.NextQuaternionRotation()));
                var field = ShipClay.Build(ship);
                var piece = field.Pieces.Length - 1;
                var (start, direction) = Aim(ref random, field, piece);
                var place = Seat.From(field, ~default(PartSet), Set(piece), piece, start, direction);
                var end = place.Found ? math.dot(place.Center - start, direction) : 24;
                ways.Add(new Way { Field = field, Piece = piece, Start = start, Direction = direction, End = end, Place = place });
            }
            using var input = new NativeArray<Way>(ways.ToArray(), Allocator.TempJob);
            using var walks = new NativeArray<Walk>(ways.Count, Allocator.TempJob);
            new WalkJob { Ways = input, Walks = walks }.ScheduleParallel(ways.Count, 1, default).Complete();
            for (var n = 0; n < ways.Count; n++)
            {
                var (way, walk, place) = (ways[n], walks[n], ways[n].Place);
                Assert.IsTrue(walk.First == float.MaxValue ||
                    !Check(At(way, walk.First), ~default(PartSet), Set(way.Piece)).Valid, $"Way {n} of {way.End} goes on past a place at {walk.First}");
                Assert.IsTrue(place.Found || walk.Deepest < Seat.Least + 0.001f, $"Way {n} missed a place {walk.Deepest} deep");
                missed += place.Found ? 0 : 1;
                var last = place.Found ? Deepest(way.Field, way.Piece, place.Center) : 0;
                stopped += last > 0.99f ? 1 : 0;
                grazed += place.Found && last <= 0.99f ? 1 : 0;
            }
            TestContext.WriteLine($"{stopped} stopped at the usual depth, {grazed} grazed, {missed} came past everything");
            Assert.Greater(stopped, 100);
            Assert.Greater(grazed, 0);
            Assert.Greater(missed, 5);
        }

        // The boxes of all the others meet that of the tank, and hide nothing of it. The part in hand goes right over it, and it is
        // the last that is asked for.
        [Test]
        public void InACrowdThePartInHandStillCounts()
        {
            var at = new float3(3, 1, 3);
            var parts = new List<ShipPart> { Part(Tank, at.x, at.y, at.z) };
            var reach = Solid(parts[0]).Extents() + Solid(Part("collector.scoop", 0, 0, 0)).Extents();
            while (parts.Count < ClayField.MaxPieces - 1)
            {
                var corner = at + 0.97f * reach * new float3((parts.Count & 1) * 2 - 1, (parts.Count & 2) - 1, (parts.Count & 4) / 2 - 1);
                parts.Add(Part("collector.scoop", corner.x, corner.y, corner.z));
            }
            parts.Add(Part("hold.large", at.x, at.y, at.z));
            var field = Field(parts.ToArray());
            var hidden = new SeatSearch(field, default).Hidden(0, Set(field.Pieces.Length - 1), default);
            Assert.Greater(hidden.x, 0.9f);
            Assert.Less(hidden.y, 0.05f);
            var bodies = new FixedList512Bytes<PartSet>();
            bodies.Add(Set(field.Pieces.Length - 1));
            Assert.IsTrue(Seat.Check(field, ~default(PartSet), bodies).TooDeep.Contains(0));
            Assert.GreaterOrEqual(new FixedList4096Bytes<SeatSearch.NearSolid>().Capacity, ClayField.MaxPieces + SeatSearch.Fixed);
        }

        // As the drag will ask, once a frame: one part of 128, one that carries 60, and six copies. The median counts, in
        // steps and in milliseconds. A step gets 50 ns of the time, so both limits are the same.
        [Test]
        public void SeatingAPartOfALargeShipIsQuick()
        {
            foreach (var (name, ship) in new[] { ("loaded", BigShipTests.Loaded()), ("frame", BigShipTests.Frame()) })
            {
                var field = ShipClay.Build(ship);
                var carried = new PartSet();
                var copies = new PartSet();
                for (var i = 0; i < 61; i++)
                {
                    carried.Add(i);
                }
                // The hull is the first of the parts.
                var six = Enumerable.Range(0, 6).Select(i => 10 * i + 1).ToArray();
                foreach (var part in six)
                {
                    copies.Add(part);
                }
                var seats = six.Select(part => HandSeat.Of(ship, new[] { part }, ~default(PartSet), false, copies)).ToArray();
                var poses = six.Select(part => new Pose(ship.Parts[part].Position, ship.Parts[part].Rotation)).ToArray();
                var held = new Held[6];
                var all = ~default(PartSet);
                var one = Measure(field, (piece, start, direction) => Seat.From(field, all, Set(piece), piece, start, direction).Check.Steps);
                var many = Measure(field, (_, start, direction) => Seat.From(field, all, carried, 0, start, direction).Check.Steps);
                var ring = Measure(field, (_, _, _) =>
                {
                    HandSeat.Stand(seats, poses, held);
                    return held.Sum(each => each.Check.Steps);
                });
                TestContext.WriteLine($"{name}, {field.Pieces.Length} pieces, median, 95 % and longest in ms: one {one.Times}, with 60 {many.Times}, check of six {ring.Times}");
                TestContext.WriteLine($"{name}, median and most steps: one {one.Steps}, with 60 {many.Steps}, check of six {ring.Steps}");
                foreach (var (what, most, seen) in new[] { ("one", 0.2, one), ("with 60", 0.8, many), ("check of six", 0.5, ring) })
                {
                    Assert.Greater(seen.Steps.x, 0, $"{name}, {what}: steps");
                    Assert.Less(seen.Steps.x, most * StepsInAMillisecond, $"{name}, {what}: steps");
                    MachineTime.Under(most, seen.Times.x, $"{name}, {what}");
                }
            }
        }

        // The share of its clay that is in the hull, the deck or the fin.
        private static float CountHidden(in ShipSolid solid)
        {
            const float step = 0.05f;
            var half = PartTable.Row(solid.Piece.Part).Size;
            var (all, hidden) = (0, 0);
            for (var at = -half; at.x < half.x; at.x += step)
            {
                for (at.y = -half.y; at.y < half.y; at.y += step)
                {
                    for (at.z = -half.z; at.z < half.z; at.z += step)
                    {
                        if (PartTable.Distance(solid.Piece.Part, at) > 0)
                        {
                            continue;
                        }
                        all++;
                        var point = solid.Piece.Center + math.rotate(solid.Piece.Rotation, at);
                        hidden += ShipSolid.Hull.Distance(point) <= 0 || ShipSolid.Deck.Distance(point) <= 0 || ShipSolid.Fin.Distance(point) <= 0 ? 1 : 0;
                    }
                }
            }
            return (float)hidden / all;
        }

        // Turns in steps of 15 degrees and places in steps of 0.05.
        private static List<Pair> Flat()
        {
            return new List<Pair>
            {
                Flat(3, new int3(1, 4, 19), 0, new int3(-6, -3, -1), new int3(21, 7, 20)),
                Flat(4, new int3(19, 10, 14), 0, new int3(17, 6, -9), new int3(12, 22, 1)),
                Flat(2, new int3(1, 13, 20), 0, new int3(3, -5, 10), new int3(13, 2, 10)),
                Flat(0, new int3(4, 3, 8), 5, new int3(-8, 5, 0), new int3(20, 13, 12)),
                Flat(1, new int3(4, 3, 1), 0, new int3(-9, -3, 9), new int3(0, 3, 3)),
                Flat(0, new int3(10, 9, 6), 1, new int3(5, -6, 6), new int3(2, 20, 12)),
                Flat(3, new int3(20, 4, 2), 0, new int3(1, 6, -6), new int3(11, 5, 15)),
                Flat(5, new int3(8, 10, 17), 0, new int3(-20, -6, 0), new int3(18, 21, 15)),
                Flat(5, new int3(7, 20, 22), 5, new int3(-19, -2, -12), new int3(1, 22, 3)),
                Flat(0, new int3(20, 5, 21), 2, new int3(-11, -5, -1), new int3(19, 10, 2))
            };
        }

        private static Pair Flat(int first, int3 turn, int second, int3 place, int3 secondTurn)
        {
            var (a, b) = (Solid(Part(Ids[first], 0, 0, 0)), Solid(Part(Ids[second], 0, 0, 0)));
            a.Piece.Rotation = quaternion.EulerZXY(math.radians(15f * (float3)turn));
            b.Piece.Rotation = quaternion.EulerZXY(math.radians(15f * (float3)secondTurn));
            b.Piece.Center = 0.05f * (float3)place;
            return new Pair { First = a, Second = b, Shapes = new int2(first, second) };
        }

        private static (float3 Times, int2 Steps) Measure(in ClayField field, Func<int, float3, float3, int> seat)
        {
            var random = new Unity.Mathematics.Random(3);
            var (times, steps) = (new List<float>(), new List<int>());
            for (var n = 0; n < 420; n++)
            {
                var piece = random.NextInt(field.Pieces.Length);
                var (start, direction) = Aim(ref random, field, piece);
                var clock = Stopwatch.StartNew();
                var took = seat(piece, start, direction);
                // The first ones wait for the compiler.
                if (n >= 20)
                {
                    times.Add((float)clock.Elapsed.TotalMilliseconds);
                    steps.Add(took);
                }
            }
            times.Sort();
            steps.Sort();
            return (new float3(times[times.Count / 2], times[times.Count * 95 / 100], times[^1]), new int2(steps[steps.Count / 2], steps[^1]));
        }

        private static ShipBlueprint Build(ref Unity.Mathematics.Random random, int tries, ref int refused, ref int missed)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != ShipClay.Hull);
            ship.Blend = random.NextBool() ? ShipBlueprint.SoftBlend : 0.1f;
            for (var i = 0; i < tries; i++)
            {
                var part = Part(Ids[random.NextInt(Ids.Length)], 0, 0, 0, random.NextBool() ? Quaternion.identity : (Quaternion)random.NextQuaternionRotation());
                part.Join = random.NextBool() ? ClayJoin.Hard : ClayJoin.Soft;
                ship.Parts.Add(part);
                var field = ShipClay.Build(ship);
                var piece = field.Pieces.Length - 1;
                var (start, direction) = Aim(ref random, field, piece);
                var place = Seat.From(field, ~default(PartSet), Set(piece), piece, start, direction, random.NextFloat(0, 0.8f));
                Assert.AreEqual(0, place.Check.Undecided, "Undecided");
                if (place.Valid)
                {
                    part.Position = place.Center;
                    continue;
                }
                ship.Parts.RemoveAt(ship.Parts.Count - 1);
                refused += place.Found ? 1 : 0;
                missed += place.Found ? 0 : 1;
            }
            return ship;
        }

        // From far out towards the hull or another piece, and often to one side of it.
        private static (float3 Start, float3 Direction) Aim(ref Unity.Mathematics.Random random, in ClayField field, int piece)
        {
            var target = random.NextInt(piece + 2);
            var middle = target < piece ? field.Pieces[target].Center : ClayField.HullCenter;
            var direction = random.NextFloat3Direction();
            return (middle - 12 * direction + random.NextFloat3(-2, 2), direction);
        }

        // As a share of the usual depth.
        private static float Deepest(in ClayField field, int piece, float3 center)
        {
            var held = At(field, piece, center);
            var share = 0f;
            for (var i = 0; i < piece + 3; i++)
            {
                var other = Other(field, piece, i);
                share = math.max(share, Depth(held, other) / (Seat.Usual * math.min(held.Thickness(), other.Thickness())));
            }
            return share;
        }

        // The pieces before the last one, then the hull, its deck and its fin.
        private static ShipSolid Other(in ClayField field, int piece, int index)
        {
            return (index - piece) switch
            {
                0 => ShipSolid.Hull,
                1 => ShipSolid.Deck,
                2 => ShipSolid.Fin,
                _ => new ShipSolid { Piece = field.Pieces[index] }
            };
        }

        private static ClayField At(in Way way, float at)
        {
            var field = way.Field;
            field.Pieces.ElementAt(way.Piece).Center = way.Start + at * way.Direction;
            return field;
        }

        private static ShipSolid At(in ClayField field, int piece, float3 center)
        {
            var solid = new ShipSolid { Piece = field.Pieces[piece] };
            solid.Piece.Center = center;
            return solid;
        }

        private static float Depth(in ShipSolid a, in ShipSolid b)
        {
            var work = new ContactWork();
            return Seat.Depth(a, b, ref work);
        }

        private static SeatCheck Check(in ClayField field, PartSet attached, params PartSet[] bodies)
        {
            var list = new FixedList512Bytes<PartSet>();
            foreach (var body in bodies)
            {
                list.Add(body);
            }
            return Seat.Check(field, attached, list);
        }

        private static PartSet Set(params int[] places)
        {
            var set = new PartSet();
            foreach (var place in places)
            {
                set.Add(place);
            }
            return set;
        }

        private static ClayField Field(params ShipPart[] parts)
        {
            var ship = new ShipBlueprint();
            ship.Parts.AddRange(parts);
            return ShipClay.Build(ship);
        }

        private static ShipSolid Solid(ShipPart part)
        {
            return new ShipSolid { Piece = PartJoinTests.Piece(part) };
        }

        private static ShipPart Part(string id, float x, float y, float z, Quaternion? turn = null)
        {
            return ShipLaunchTests.Part(id, new Vector3(x, y, z), turn);
        }

        // From one inside the other to a little apart.
        private static Pair Next(ref Unity.Mathematics.Random random, int first, int second)
        {
            var other = second < Ids.Length ? Solid(Part(Ids[second], 0, 0, 0, Turn(ref random))) : Other(default, 0, second - Ids.Length);
            var solid = Solid(Part(Ids[first], 0, 0, 0, Turn(ref random)));
            var direction = random.NextFloat3Direction();
            solid.Piece.Center = other.Piece.Center +
                direction * random.NextFloat(1.1f) * math.dot(math.abs(direction), solid.Extents() + other.Extents());
            return new Pair { First = solid, Second = other, Shapes = new int2(first, second) };
        }

        private static quaternion Turn(ref Unity.Mathematics.Random random)
        {
            return random.NextInt(3) == 0 ? quaternion.EulerZXY(math.PI / 2 * (float3)random.NextInt3(4)) : random.NextQuaternionRotation();
        }

        private struct Pair
        {
            internal ShipSolid First;
            internal ShipSolid Second;
            // Their places in the list of ids. The hull, the deck and the fin come after them.
            internal int2 Shapes;
        }

        private struct Result
        {
            internal float Depth;
            internal float Back;
            internal float Lowest;
            internal float Highest;
            internal bool Ended;
            internal ContactWork Work;
        }

        private struct Way
        {
            internal ClayField Field;
            internal int Piece;
            internal float3 Start;
            internal float3 Direction;
            internal float End;
            internal SeatPlace Place;
        }

        private struct Walk
        {
            internal float Deepest;
            // Where it first is deeper than wanted.
            internal float First;
        }

        [BurstCompile]
        private struct WalkJob : IJobFor
        {
            [ReadOnly] public NativeArray<Way> Ways;
            public NativeArray<Walk> Walks;

            public void Execute(int index)
            {
                var way = Ways[index];
                var walk = new Walk { Deepest = float.MinValue, First = float.MaxValue };
                for (var at = 0f; at < way.End; at += 0.03f)
                {
                    var held = At(way.Field, way.Piece, way.Start + at * way.Direction);
                    for (var i = 0; i < way.Piece + 3; i++)
                    {
                        var other = Other(way.Field, way.Piece, i);
                        var depth = Depth(held, other);
                        walk.Deepest = math.max(walk.Deepest, depth);
                        if (depth - Seat.Usual * math.min(held.Thickness(), other.Thickness()) >= 0.002f)
                        {
                            walk.First = math.min(walk.First, at);
                        }
                    }
                }
                Walks[index] = walk;
            }
        }

        [BurstCompile]
        private struct DepthJob : IJobFor
        {
            [ReadOnly] public NativeArray<Pair> Pairs;
            public NativeArray<Result> Results;

            public void Execute(int index)
            {
                var pair = Pairs[index];
                var result = new Result();
                result.Depth = Seat.Depth(pair.First, pair.Second, ref result.Work);
                result.Back = Seat.Depth(pair.Second, pair.First, ref result.Work);
                Search(pair, ref result);
                Results[index] = result;
            }

            // A ball fits into both shapes where both distances are at most minus its radius. No distance changes faster
            // than the point moves, so a box whose middle is far from good enough holds no better place.
            private static void Search(in Pair pair, ref Result result)
            {
                var (halfA, halfB) = (pair.First.Extents(), pair.Second.Extents());
                var low = math.min(pair.First.Piece.Center - halfA, pair.Second.Piece.Center - halfB);
                var high = math.max(pair.First.Piece.Center + halfA, pair.Second.Piece.Center + halfB);
                var open = new NativeList<float3x2>(256, Allocator.Temp);
                open.Add(new float3x2((low + high) / 2, (high - low) / 2));
                var best = float.MaxValue;
                for (var steps = 0; open.Length > 0 && steps < 20000000; steps++)
                {
                    var (center, half) = (open[^1].c0, open[^1].c1);
                    open.Length--;
                    var least = Outside(pair, center);
                    best = math.min(best, least);
                    if (least - math.length(half) >= best - Fine / 2)
                    {
                        continue;
                    }
                    var axis = half.x >= math.cmax(half.yz) ? 0 : half.y >= half.z ? 1 : 2;
                    half[axis] /= 2;
                    var step = float3.zero;
                    step[axis] = half[axis];
                    // The better half first.
                    var side = Outside(pair, center - step) < Outside(pair, center + step) ? 1 : -1;
                    open.Add(new float3x2(center + side * step, half));
                    open.Add(new float3x2(center - side * step, half));
                }
                result.Ended = open.Length == 0;
                (result.Lowest, result.Highest) = (-2 * best, -2 * best + Fine);
            }

            private static float Outside(in Pair pair, float3 point)
            {
                return math.max(Distance(pair.First, pair.Shapes.x, point), Distance(pair.Second, pair.Shapes.y, point));
            }

            // The shapes with their bowls, dips and the hole of the collar filled, as they were drawn before parts became data.
            private static float Distance(in ShipSolid solid, int shape, float3 point)
            {
                var p = solid.Piece.Local(point);
                return shape switch
                {
                    0 => math.min(Round(p, 0.95f, 0.22f, 0.39f), Round(p - new float3(0.89f, 0, 0), 0, 0.54f, 0.115f)),
                    1 => ClayPiece.RoundedBlock(p, new float3(0.22f, 0, 0), 0.55f),
                    2 => ClayPiece.RoundedBlock(p, new float3(0.16f, 0.1f, 0.3f), 0.16f),
                    3 => ClayPiece.RoundedBlock(p, new float3(0.56f, 0.34f, 0.46f), 0.16f),
                    4 => ClayPiece.RoundedBlock(p, new float3(0.93f, 0.48f, 0.68f), 0.16f),
                    5 => BeamDistance(p),
                    _ => solid.Distance(point)
                };
            }

            // Flat in its third direction, but as wide there as it is round, or no point would be deeper than the edge.
            private static float Round(float3 p, float length, float radius, float edge)
            {
                return ClayPiece.RoundedBlock(new float3(p.x, math.length(p.yz), 0), new float3(length, radius, radius), edge);
            }

            private static float BeamDistance(float3 p)
            {
                var distance = ClayPiece.RoundedBlock(p, new float3(1.1f, 0.06f, 0.06f), 0.09f);
                for (var band = -2; band <= 2; band++)
                {
                    distance = math.min(distance, ClayPiece.RoundedBlock(p - new float3(0.55f * band, 0, 0), new float3(0.03f, 0.14f, 0.14f), 0.06f));
                }
                return distance;
            }
        }
    }
}
