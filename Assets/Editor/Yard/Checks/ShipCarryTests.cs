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
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Tests.Yard.Checks
{
    // What hangs on a part goes where it goes, and nothing else does.
    public class ShipCarryTests
    {
        private static readonly string[] Ids =
        {
            "tank.standard", "drive.booster", "collector.scoop", "hold.standard", "frame.beam"
        };

        [Test]
        public void AChainAndAForkGoAlong()
        {
            // Out from the side of the hull, and the last one up from the second.
            var ship = Ship(Tank(0, -0.14f, 1.62f), Tank(0, -0.14f, 2.52f), Tank(0, -0.14f, 3.42f), Tank(0, 0.76f, 2.52f));
            Assert.IsTrue(Loose(ship).IsEmpty);
            CollectionAssert.AreEqual(new[] { 2, 3, 4 }, Carried(ship, 1));
            CollectionAssert.AreEqual(new[] { 3, 4 }, Carried(ship, 2));
            CollectionAssert.IsEmpty(Carried(ship, 3));
            CollectionAssert.IsEmpty(Carried(ship, 4));
        }

        [Test]
        public void WhatTwoPartsHoldIsCarriedByNeither()
        {
            var ship = Ship(Tank(-1.25f, -0.14f, 1.6f), Tank(0.55f, -0.14f, 1.6f), Tank(-0.35f, -0.14f, 2.4f));
            Assert.IsTrue(Loose(ship).IsEmpty);
            for (var part = 1; part < 4; part++)
            {
                CollectionAssert.IsEmpty(Carried(ship, part));
            }
            // With one of them gone it hangs on the other.
            ship.Parts.RemoveAt(1);
            CollectionAssert.AreEqual(new[] { 2 }, Carried(ship, 1));
        }

        [Test]
        public void OffTheShipTheFirstPartCarriesTheOthers()
        {
            var ship = Ship(Tank(0, -0.14f, 1.62f), Tank(0, -0.14f, 4), Tank(0, -0.14f, 4.9f));
            Assert.AreEqual(0b1100u, Loose(ship).Mask);
            CollectionAssert.IsEmpty(Carried(ship, 1), "They hang on nothing");
            CollectionAssert.AreEqual(new[] { 3 }, Carried(ship, 2));
            CollectionAssert.IsEmpty(Carried(ship, 3));
        }

        [Test]
        public void WingsGoAlongWithWhatTheyStandOn()
        {
            // Behind the hull, at both ends of a beam across.
            var ship = Ship(ShipLaunchTests.Part("frame.beam", new Vector3(2.4f, -0.15f, 0)),
                ShipLaunchTests.Part("frame.beam", new Vector3(3, -0.15f, 0), Quaternion.Euler(0, 90, 0)));
            ship.Parts.AddRange(ShipLaunchTests.Wings(new Vector3(3, 0.1f, 0)));
            Assert.IsTrue(Loose(ship).IsEmpty);
            CollectionAssert.AreEqual(new[] { 2, 3, 4 }, Carried(ship, 1));
            CollectionAssert.AreEqual(new[] { 3, 4 }, Carried(ship, 2));
            CollectionAssert.IsEmpty(Carried(ship, 3));
        }

        // The meaning of the word, asked of the check that Launch asks: loose without the part, and not with it.
        [Test]
        public void CarriedIsWhatIsLooseWithoutThePart()
        {
            var ships = new List<(ShipBlueprint Ship, int Step)> { (BigShipTests.ManyWings(), 1), (BigShipTests.Frame(), 9) };
            var loaded = BigShipTests.Loaded();
            loaded.Parts.RemoveAll(part => part.Id == ShipClay.Wing);
            ships.Add((loaded, 9));
            var random = new Unity.Mathematics.Random(215);
            for (var i = 0; i < 20; i++)
            {
                ships.Add((Grown(ref random), 1));
            }
            var (asked, carriers, most) = (0, 0, 0);
            foreach (var (ship, step) in ships)
            {
                var loose = Loose(ship);
                for (var part = 1; part < ship.Parts.Count; part += step)
                {
                    if (loose.Contains(part))
                    {
                        continue;
                    }
                    var without = Copy(ship);
                    without.Parts.RemoveAt(part);
                    var left = Loose(without);
                    var expected = Enumerable.Range(1, ship.Parts.Count - 1)
                        .Where(i => i != part && !loose.Contains(i) && left.Contains(i > part ? i - 1 : i)).ToArray();
                    var carried = Carried(ship, part);
                    CollectionAssert.AreEqual(expected, carried, $"Part {part} of {JsonUtility.ToJson(ship)}");
                    asked++;
                    carriers += carried.Count > 0 ? 1 : 0;
                    most = math.max(most, carried.Count);
                }
            }
            TestContext.WriteLine($"{asked} parts asked, {carriers} carry something, {most} at most");
            Assert.Greater(carriers, 50);
            Assert.Greater(most, 3);
        }

        [Test]
        public void ALoadMovesAsOnePieceAndComesHomeExactly()
        {
            var draft = Draft(Tank(0, -0.14f, 1.62f), Tank(0, -0.14f, 2.52f), Tank(0.3f, 0.76f, 2.52f));
            var before = JsonUtility.ToJson(draft.Blueprint);
            var steps = draft.CanUndo;
            draft.Begin();
            var load = new ShipLoad(draft.Blueprint, 1, new[] { 2, 3 });
            var arms = Arms(draft.Blueprint);
            var random = new Unity.Mathematics.Random(8);
            var (place, turn) = (load.From.position, load.From.rotation);
            for (var i = 0; i < 3000; i++)
            {
                place = (float3)load.From.position + random.NextFloat3(-0.4f, 0.4f);
                turn = math.normalize(math.mul(quaternion.EulerXYZ(random.NextFloat3(-0.03f, 0.03f)), turn));
                draft.Place(load, place, turn);
            }
            Assert.Greater(Quaternion.Angle(turn, Quaternion.identity), 5);
            AssertSame(arms, Arms(draft.Blueprint));
            Assert.IsTrue(draft.Place(load, load.From.position, load.From.rotation));
            Assert.AreEqual(before, JsonUtility.ToJson(draft.Blueprint));
            Assert.IsFalse(draft.End(), "Put back is no edit");
            Assert.AreEqual(steps, draft.CanUndo);
        }

        [Test]
        public void OneUndoBringsAllBack()
        {
            var draft = Draft(Tank(0, -0.14f, 1.62f), Tank(0, -0.14f, 2.52f));
            var before = JsonUtility.ToJson(draft.Blueprint);
            draft.Begin();
            var load = new ShipLoad(draft.Blueprint, 1, new[] { 2 });
            draft.Place(load, new Vector3(0.5f, 0, 1.62f), Quaternion.identity);
            draft.Place(load, new Vector3(1, 0, 1.62f), Quaternion.Euler(0, 90, 0));
            Assert.IsTrue(draft.End());
            // A quarter turn takes what was behind it to its side.
            AssertNear(new float3(1.9f, 0, 1.62f), draft.Blueprint.Parts[2].Position);
            draft.Undo();
            Assert.AreEqual(before, JsonUtility.ToJson(draft.Blueprint));
        }

        [Test]
        public void CopiesAreEditedTogetherAndSeparatingThemIsNoRefit()
        {
            var draft = Draft(ShipLaunchTests.Part("tank.standard", new Vector3(2, -0.14f, 0)));
            Assert.IsTrue(draft.TryAdd("tank.standard", Sides(1.62f)));
            CollectionAssert.AreEqual(new[] { 2, 3 }, draft.Blueprint.Copies(3));
            CollectionAssert.AreEqual(new[] { 1 }, draft.Blueprint.Copies(1));
            var before = JsonUtility.ToJson(draft.Blueprint);
            draft.ToggleJoin(3);
            Assert.AreEqual((ClayJoin.Soft, ClayJoin.Hard, ClayJoin.Hard),
                (draft.Blueprint.Parts[1].Join, draft.Blueprint.Parts[2].Join, draft.Blueprint.Parts[3].Join));
            draft.Undo();
            draft.Remove(2);
            Assert.AreEqual(3, draft.Blueprint.Parts.Count, "Only this one");
            draft.Undo();
            Assert.AreEqual(before, JsonUtility.ToJson(draft.Blueprint));

            var same = new ShipDraft(ShipBlueprintTests.Catalog(), Copy(draft.Blueprint));
            same.Separate(3);
            CollectionAssert.AreEqual(new[] { 3 }, same.Blueprint.Copies(3));
            Assert.IsFalse(same.Changed);
            same.Undo();
            CollectionAssert.AreEqual(new[] { 2, 3 }, same.Blueprint.Copies(3));

            while (draft.Blueprint.Parts.Count < ShipBlueprint.MaxParts - 1)
            {
                Assert.IsTrue(draft.TryAdd("tank.standard", Vector3.zero));
            }
            Assert.IsFalse(draft.TryAdd("tank.standard", Sides(1)), "Not one of them without the other");
            Assert.AreEqual(ShipBlueprint.MaxParts - 1, draft.Blueprint.Parts.Count);
        }

        // The second of a pair stays where it is and gets others, as one step.
        [Test]
        public void NewCopiesTakeThePlaceOfTheOldOnes()
        {
            var draft = Draft();
            Assert.IsTrue(draft.TryAdd("tank.standard", Sides(1.62f)));
            var before = JsonUtility.ToJson(draft.Blueprint);
            var (part, place) = (2, draft.Blueprint.Parts[2].Position);
            var others = new[] { Tank(0, -0.14f, 1), Tank(0, -0.14f, -1) };
            Assert.IsTrue(draft.TryCopy(ref part, others, new[] { draft.Blueprint.Parts[1] }));
            Assert.AreEqual((1, 4), (part, draft.Blueprint.Parts.Count));
            Assert.AreEqual(place, draft.Blueprint.Parts[part].Position);
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, draft.Blueprint.Copies(part));
            draft.Undo();
            Assert.AreEqual(before, JsonUtility.ToJson(draft.Blueprint));
            while (draft.Blueprint.Parts.Count < ShipBlueprint.MaxParts)
            {
                Assert.IsTrue(draft.TryAdd("tank.standard", Vector3.zero));
            }
            Assert.IsFalse(draft.TryCopy(ref part, others, Array.Empty<ShipPart>()), "Three where there is room for two");
            Assert.AreEqual(ShipBlueprint.MaxParts, draft.Blueprint.Parts.Count);
        }

        // Two carriers with a pair on them, one on each or both on the first.
        [Test]
        public void CarriedCopiesStayCopiesOnlyWithOneOnEachCarrier([Values] bool each, [Values] bool home)
        {
            var draft = Draft();
            Assert.IsTrue(draft.TryAdd("tank.standard", Sides(1.62f)));
            Assert.IsTrue(draft.TryAdd("tank.standard", Sides(2.52f)));
            var ship = draft.Blueprint;
            var loads = each ? new[] { new ShipLoad(ship, 1, new[] { 3 }), new ShipLoad(ship, 2, new[] { 4 }) }
                : new[] { new ShipLoad(ship, 1, new[] { 3, 4 }), new ShipLoad(ship, 2) };
            draft.Begin();
            Assert.IsTrue(draft.Place(loads, Sides(1.7f)));
            Assert.IsTrue(!home || draft.Place(loads, Sides(1.62f)));
            Assert.AreEqual(!home, draft.End());
            Assert.AreEqual(2, draft.Blueprint.Copies(1).Count);
            Assert.AreEqual(each || home ? 2 : 1, draft.Blueprint.Copies(3).Count);
        }

        // Four with one more on each. The second goes with what is on it, and nothing else moves, neither then nor out of its place.
        [Test]
        public void OneOfTheCopiesIsRemovedAndLeavesAGap()
        {
            var draft = Draft();
            Assert.IsTrue(draft.TryAdd("tank.standard", Around(1.62f)));
            Assert.IsTrue(draft.TryAdd("tank.standard", Around(2.52f)));
            CollectionAssert.AreEqual(new[] { 6 }, CarryCheck.On(draft.Blueprint, 2));
            var before = JsonUtility.ToJson(draft.Blueprint);
            var kept = new[] { 1, 3, 4, 5, 7, 8 }.Select(part => draft.Blueprint.Parts[part].Position).ToArray();
            draft.Remove(2, new[] { 6 });
            CollectionAssert.AreEqual(kept, draft.Blueprint.Parts.Skip(1).Select(part => part.Position));
            CheckGap(draft.Blueprint);
            CheckGap(Copy(draft.Blueprint));
            draft.Undo();
            Assert.AreEqual(before, JsonUtility.ToJson(draft.Blueprint), "One step");

            // Carried around with the gap, those on them stay copies too.
            draft.Remove(2, new[] { 6 });
            var loads = new[] { 1, 2, 3 }.Select(part => new ShipLoad(draft.Blueprint, part, new[] { part + 3 })).ToArray();
            Assert.IsTrue(draft.Place(loads, loads.Select(load => new Pose(load.From.position + Vector3.right * 0.3f, load.From.rotation)).ToArray()));
            CheckGap(draft.Blueprint);
            draft.Remove(1);
            CollectionAssert.AreEqual(new[] { 2, 3 }, draft.Blueprint.Slots(draft.Blueprint.Copies(1), out _));
            draft.Remove(1);
            Assert.AreEqual((0, 0, 0), (draft.Blueprint.Parts[1].Group, draft.Blueprint.Parts[1].Ring, draft.Blueprint.Parts[1].Slot), "The last one");
        }

        // Four with one more on each, or three of them. What keeps its place keeps what hangs on it, and nothing else of it stays.
        [TestCase(true, 4, 1, new[] { 1, 3, 4 }, 1)]
        [TestCase(true, 4, 3, new[] { 3, 1, 4 }, 1)]
        [TestCase(false, 3, 1, new[] { 1 }, 2)]
        [TestCase(false, 2, 1, new[] { 1, 2 }, 0)]
        [TestCase(false, 1, 4, new[] { 4 }, 0)]
        public void AnotherCountKeepsWhatHasAPlaceInTheNewRing(bool gap, int count, int part, int[] stay, int fresh)
        {
            var draft = Draft();
            Assert.IsTrue(draft.TryAdd("tank.standard", Around(1.62f)));
            Assert.IsTrue(draft.TryAdd("tank.standard", Around(2.52f)));
            var kept = stay.Concat(stay.Select(each => each + 4)).Prepend(0).Select(each => draft.Blueprint.Parts[each].Position).ToArray();
            if (gap)
            {
                draft.Remove(2, new[] { 6 });
            }
            var before = JsonUtility.ToJson(draft.Blueprint);
            var chosen = part - (gap && part > 2 ? 1 : 0);
            var plan = CopyPlan.Of(draft.Blueprint, chosen, count);
            Assert.AreEqual(before, JsonUtility.ToJson(draft.Blueprint), "Only a plan");
            Assert.IsTrue(draft.TryCopy(ref chosen, plan.Others, plan.Gone));
            var places = draft.Blueprint.Parts.Select(each => each.Position).ToArray();
            CollectionAssert.IsSubsetOf(kept, places);
            Assert.AreEqual(kept.Length + fresh, places.Length);
            Assert.AreEqual(kept[1], draft.Blueprint.Parts[chosen].Position);
            Assert.AreEqual((count, false), (draft.Blueprint.Places(chosen, out var free), free), "A full ring");
            draft.Undo();
            Assert.AreEqual(before, JsonUtility.ToJson(draft.Blueprint), "One step");
        }

        // In the air, where each place is known exactly. The two beside the chosen one stand closer, as the build area is not high enough
        // for a ring this wide. Only the place across from it is free, and one of the others carries something.
        [Test]
        public void OnlyTheMissingPlaceIsFilledAndMustHaveRoom()
        {
            var line = CoreLine.Ship.At(Vector3.zero).Point.y;
            var draft = Draft(Tank(0, line + 1.5f, 0), Tank(0, line - 1.5f, 0), Tank(0, line, 3), Tank(0.9f, line + 1.5f, 0));
            foreach (var (part, slot) in new[] { (1, 1), (2, 3), (3, 2) })
            {
                var copy = draft.Blueprint.Parts[part];
                (copy.Group, copy.Ring, copy.Slot, copy.Rotation) = (1, 4, slot, Quaternion.AngleAxis(90 * slot, Vector3.right));
            }
            // In the order of the list their places go up.
            (draft.Blueprint.Parts[2], draft.Blueprint.Parts[3]) = (draft.Blueprint.Parts[3], draft.Blueprint.Parts[2]);
            var before = JsonUtility.ToJson(draft.Blueprint);
            var kept = draft.Blueprint.Parts.Select(part => part.Position).ToArray();
            var chosen = 2;
            var plan = CopyPlan.Of(draft.Blueprint, chosen, 4);
            Assert.IsNotNull(plan, "Those that stay need no other place");
            Assert.IsEmpty(plan.Gone);
            Assert.IsTrue(draft.TryCopy(ref chosen, plan.Others, plan.Gone));
            Assert.AreEqual(kept[2], draft.Blueprint.Parts[chosen].Position);
            var added = draft.Blueprint.Parts.Select(part => part.Position).Except(kept).Single();
            Assert.Less(Vector3.Distance(new Vector3(0, line, -3), added), 1e-3f, $"{added}");
            CollectionAssert.IsSubsetOf(kept, draft.Blueprint.Parts.Select(part => part.Position));
            draft.Undo();
            Assert.AreEqual(before, JsonUtility.ToJson(draft.Blueprint), "One step");
        }

        // A mirror image is where a ring of four has a place only if both stand at 45 degrees, and as far along the ship.
        [TestCase(1.5f, 0.05f, true)]
        [TestCase(2.5f, 0, false)]
        [TestCase(0, 0.2f, false)]
        public void APairStaysInARingIfItStandsNearEnough(float off, float aft, bool stays)
        {
            var line = CoreLine.Ship.At(Vector3.zero).Point.y;
            var (high, wide) = (2.1f * math.cos(math.radians(45 + off)), 2.1f * math.sin(math.radians(45 + off)));
            var draft = Draft(Tank(0, line + high, wide), Tank(aft, line + high, -wide));
            draft.Blueprint.Parts[1].Group = draft.Blueprint.Parts[2].Group = 1;
            var plan = CopyPlan.Of(draft.Blueprint, 1, 4);
            Assert.IsNotNull(plan, $"No room, with the line at {line}");
            Assert.AreEqual((stays, !stays), (plan.Others.Contains(draft.Blueprint.Parts[2]), plan.Gone.Contains(draft.Blueprint.Parts[2])));
            Assert.AreEqual(3, plan.Others.Count);
        }

        // Four become two, and only the exact mirror image is one of them.
        [TestCase(0, true)]
        [TestCase(0.05f, true)]
        [TestCase(0.2f, false)]
        [TestCase(1, false)]
        public void OfFourOnlyTheMirrorImageStays(float aft, bool stays)
        {
            var line = CoreLine.Ship.At(Vector3.zero).Point.y;
            var draft = Draft(Tank(0, line + 1.5f, 1.5f), Tank(aft, line + 1.5f, -1.5f), Tank(0, line - 1.5f, -1.5f), Tank(0, line - 1.5f, 1.5f));
            draft.Blueprint.Parts.Skip(1).ToList().ForEach(part => part.Group = 1);
            var (before, mirror) = (JsonUtility.ToJson(draft.Blueprint), draft.Blueprint.Parts[2]);
            var chosen = 1;
            var plan = CopyPlan.Of(draft.Blueprint, chosen, 2);
            Assert.IsNotNull(plan);
            Assert.AreEqual((1, stays, !stays), (plan.Others.Count, plan.Others.Contains(mirror), plan.Gone.Contains(mirror)));
            AssertNear(new float3(stays ? aft : 0, line + 1.5f, -1.5f), plan.Others[0].Position);
            Assert.IsTrue(draft.TryCopy(ref chosen, plan.Others, plan.Gone));
            Assert.AreEqual(3, draft.Blueprint.Parts.Count);
            draft.Undo();
            Assert.AreEqual(before, JsonUtility.ToJson(draft.Blueprint), "One step");
        }

        // The two others of three hold a part that neither carries alone. It goes with them, and that makes room in the list.
        [Test]
        public void WhatTheCopiesHeldTogetherMakesRoomForNewOnes()
        {
            var first = Around(1.62f)[0];
            var draft = Draft(ShipLaunchTests.Part("tank.standard", first.position, first.rotation), Tank(-1.25f, -0.14f, 1.6f), Tank(0.55f, -0.14f, 1.6f),
                Tank(-0.35f, -0.14f, 2.4f));
            draft.Blueprint.Parts.Skip(1).Take(3).ToList().ForEach(part => part.Group = 1);
            // Far out, where they are in nobody's way.
            while (draft.Blueprint.Parts.Count < ShipBlueprint.MaxParts)
            {
                draft.Blueprint.Parts.Add(Tank(5, -1, -5));
            }
            CollectionAssert.DoesNotContain(CarryCheck.On(draft.Blueprint, 2), 4);
            CollectionAssert.DoesNotContain(CarryCheck.On(draft.Blueprint, 3), 4);
            var (before, held) = (JsonUtility.ToJson(draft.Blueprint), draft.Blueprint.Parts[4]);
            var chosen = 1;
            var plan = CopyPlan.Of(draft.Blueprint, chosen, 4);
            Assert.IsNotNull(plan, "Three go and three come");
            CollectionAssert.AreEquivalent(new[] { draft.Blueprint.Parts[2], draft.Blueprint.Parts[3], held }, plan.Gone);
            Assert.IsTrue(draft.TryCopy(ref chosen, plan.Others, plan.Gone));
            Assert.AreEqual((ShipBlueprint.MaxParts, 4), (draft.Blueprint.Parts.Count, draft.Blueprint.Copies(chosen).Count));
            CollectionAssert.DoesNotContain(draft.Blueprint.Parts, held);
            draft.Undo();
            Assert.AreEqual(before, JsonUtility.ToJson(draft.Blueprint), "One step");
        }

        private static void CheckGap(ShipBlueprint ship)
        {
            foreach (var part in new[] { 1, 4 })
            {
                CollectionAssert.AreEqual(new[] { 0, 2, 3 }, ship.Slots(ship.Copies(part), out var ring));
                Assert.AreEqual(4, ring);
            }
        }

        // Four around the hull.
        private static Pose[] Around(float width)
        {
            return Enumerable.Range(0, 4).Select(i => Quaternion.AngleAxis(45 + 90 * i, Vector3.right))
                .Select(turn => new Pose(new Vector3(0, -0.14f, 0) + turn * new Vector3(0, 0, width), turn)).ToArray();
        }

        private static Pose[] Sides(float width)
        {
            return new[] { new Pose(new Vector3(0, -0.14f, width), Quaternion.identity), new Pose(new Vector3(0, -0.14f, -width), Quaternion.identity) };
        }

        // The edge of the build area holds for all of them.
        [Test]
        public void ALoadStopsWithItsOutermostPart()
        {
            var reach = ShipBlueprint.Reach.z;
            var draft = Draft(Tank(0, -0.14f, 1.62f), Tank(0, -0.14f, 2.52f));
            var load = new ShipLoad(draft.Blueprint, 1, new[] { 2 });
            draft.Place(load, new Vector3(1, -0.14f, 100), Quaternion.identity);
            AssertNear(new float3(1, -0.14f, reach - 0.9f), draft.Blueprint.Parts[1].Position);
            AssertNear(new float3(1, -0.14f, reach), draft.Blueprint.Parts[2].Position);
            // The other way the part in hand is the outermost one.
            draft.Place(load, new Vector3(1, -0.14f, -100), Quaternion.identity);
            AssertNear(new float3(1, -0.14f, -reach), draft.Blueprint.Parts[1].Position);
            AssertNear(new float3(1, -0.14f, 0.9f - reach), draft.Blueprint.Parts[2].Position);
            var there = JsonUtility.ToJson(draft.Blueprint);
            Assert.IsFalse(draft.Place(load, draft.Blueprint.Parts[1].Position, Quaternion.Euler(0, 180, 0)),
                "A turn that leads out of the area does not happen");
            Assert.AreEqual(there, JsonUtility.ToJson(draft.Blueprint));
            Assert.IsTrue(draft.Blueprint.TryDerive(ShipBlueprintTests.Catalog(), out _, out var error), error);
        }

        // The answer is asked for once as a part is picked up and at each step of a key, the moves once a frame. For the
        // answer no pair of parts is compared twice, and a move takes along what it carries and nothing else.
        [Test]
        public void ALargeShipAnswersQuickly()
        {
            foreach (var ship in new[] { BigShipTests.Loaded(), BigShipTests.Frame() })
            {
                AssertEachPairOnce(ship);
                Carried(ship, 1);
                var asked = Times(40, i => Carried(ship, 1 + 3 * i));
                var draft = new ShipDraft(ShipBlueprintTests.Catalog(), Copy(ship));
                draft.Begin();
                var load = new ShipLoad(draft.Blueprint, 1, Enumerable.Range(2, 60));
                var from = load.From;
                var moved = Times(200, i => draft.Place(load, from.position * (1 - 0.001f * i), from.rotation));
                TestContext.WriteLine($"{ship.Name}, {ship.Parts.Count} parts, median and longest in ms: asked {asked}, moved with 60 {moved}");
                float3 way = draft.Blueprint.Parts[1].Position - ship.Parts[1].Position;
                Assert.Greater(math.length(way), 0.01f, "It moved");
                for (var i = 0; i < ship.Parts.Count; i++)
                {
                    AssertNear((float3)ship.Parts[i].Position + (i is >= 1 and < 62 ? way : 0), draft.Blueprint.Parts[i].Position);
                }
                MachineTime.Under(4, asked.x, $"{ship.Name}, asked");
                MachineTime.Under(0.5, moved.x, $"{ship.Name}, moved with 60");
            }
        }

        // The two answers that CarryCheck compares, with a piece and without it. Only the hull is asked again.
        private static void AssertEachPairOnce(ShipBlueprint ship)
        {
            var field = ShipClay.Build(ship);
            var without = new PartSet();
            without.Add(0);
            var attachment = new ShipAttachment(field);
            attachment.Attach();
            attachment.Attach(without);
            var most = ShipCheckNeighbourTests.Neighbours(field) + 2 * field.Pieces.Length;
            TestContext.WriteLine($"{ship.Name}: {attachment.Pairs} pairs of at most {most}, {attachment.Contacts.Steps} steps, {attachment.Boxes} boxes");
            Assert.Greater(attachment.Pairs, 0);
            Assert.LessOrEqual(attachment.Pairs, most, $"{ship.Name}: pairs compared");
        }

        private static float2 Times(int count, System.Action<int> act)
        {
            var times = new List<float>();
            for (var i = 0; i < count; i++)
            {
                var clock = Stopwatch.StartNew();
                act(i);
                times.Add((float)clock.Elapsed.TotalMilliseconds);
            }
            times.Sort();
            return new float2(times[count / 2], times[^1]);
        }

        // Each part farther out beside one of the last two, so that chains and forks grow away from the hull. Closer together
        // nearly every part is held twice. Few of them are loose.
        private static ShipBlueprint Grown(ref Unity.Mathematics.Random random)
        {
            var ship = Ship();
            ship.Blend = random.NextBool() ? ShipBlueprint.SoftBlend : 0.1f;
            while (ship.Parts.Count < 12)
            {
                var beside = random.NextInt(math.max(0, ship.Parts.Count - 2), ship.Parts.Count);
                float3 from = ship.Parts[beside].Position;
                var away = math.normalizesafe(new float3(from.x, 0, from.z)) + random.NextFloat3Direction() * new float3(1, 0.5f, 1);
                var step = beside == 0 ? random.NextFloat(1.6f, 2.4f) : random.NextFloat(0.8f, 1.3f);
                var place = math.clamp(from + step * math.normalizesafe(away), -ShipBlueprint.Reach, ShipBlueprint.Reach);
                var part = ShipLaunchTests.Part(random.NextInt(10) == 0 ? ShipClay.Wing : Ids[random.NextInt(Ids.Length)], place,
                    random.NextQuaternionRotation());
                part.Join = random.NextBool() ? ClayJoin.Hard : ClayJoin.Soft;
                ship.Parts.Add(part);
                if (random.NextInt(20) != 0 && Loose(ship).Contains(ship.Parts.Count - 1))
                {
                    ship.Parts.RemoveAt(ship.Parts.Count - 1);
                }
            }
            return ship;
        }

        private static List<int> Carried(ShipBlueprint ship, int part)
        {
            return new CarryCheck(ship, part).Finish(ship);
        }

        private static PartSet Loose(ShipBlueprint ship)
        {
            var inspection = new ShipInspection();
            new ShipCheck(ship, ShipBlueprintTests.Catalog()).Finish(ship, ref inspection);
            return inspection.Loose;
        }

        // From the first part to the others, as it sees them, and how they are turned towards it.
        private static List<(float3 Arm, quaternion Turn)> Arms(ShipBlueprint ship)
        {
            var back = math.inverse(ship.Parts[1].Rotation);
            return ship.Parts.Skip(2).Select(part => (math.rotate(back, (float3)(part.Position - ship.Parts[1].Position)),
                math.mul(back, part.Rotation))).ToList();
        }

        private static void AssertSame(List<(float3 Arm, quaternion Turn)> expected, List<(float3 Arm, quaternion Turn)> actual)
        {
            for (var i = 0; i < expected.Count; i++)
            {
                AssertNear(expected[i].Arm, actual[i].Arm);
                Assert.AreEqual(1, math.abs(math.dot(expected[i].Turn.value, actual[i].Turn.value)), 1e-5f);
            }
        }

        private static void AssertNear(float3 expected, float3 actual)
        {
            Assert.Less(math.distance(expected, actual), 1e-5f, $"{actual} instead of {expected}");
        }

        private static ShipDraft Draft(params ShipPart[] parts)
        {
            return new ShipDraft(ShipBlueprintTests.Catalog(), Ship(parts));
        }

        private static ShipBlueprint Copy(ShipBlueprint ship)
        {
            return JsonUtility.FromJson<ShipBlueprint>(JsonUtility.ToJson(ship));
        }

        private static ShipPart Tank(float x, float y, float z)
        {
            var tank = ShipLaunchTests.Part("tank.standard", new Vector3(x, y, z));
            tank.Join = ClayJoin.Hard;
            return tank;
        }

        private static ShipBlueprint Ship(params ShipPart[] parts)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != ShipClay.Hull);
            ship.Parts.AddRange(parts);
            return ship;
        }
    }
}
