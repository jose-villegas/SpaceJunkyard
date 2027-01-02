using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Yard.Checks;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Tests.Yard.Checks
{
    // A part in hand stands on the clay under the finger, never in other clay and never apart from it, and does not jump.
    public class HandSeatTests
    {
        // Of the panel, in the opening view.
        private const float Point = 2 * 3.94f / 900;
        private const float Caught = 24 * Point;
        private const float Freed = 32 * Point;

        private static readonly string[] Ids =
        {
            ShipClay.Booster, ShipClay.Tank, "collector.scoop", "hold.standard", "hold.large", "frame.beam", ShipClay.Wing
        };
        // The opening view, from the side, from below and from the tail.
        private static readonly float2[] Views = { new(39, 23), new(5, 0), new(-39, 23), new(10, -80) };

        [Test]
        public void TakenUpAndHeldStillNothingMoves([ValueSource(nameof(Views))] float2 view)
        {
            var ship = ShipBlueprintTests.Mochi();
            for (var i = 0; i < ship.Parts.Count; i++)
            {
                if (ship.Parts[i].Id == ShipClay.Hull)
                {
                    continue;
                }
                var (seat, eye) = (Take(ship, i), new Eye(view));
                var held = seat.Take(eye.Sight);
                var still = seat.Follow(held, held.Stance.Place - 20 * eye.Sight, eye.Sight, Freed);
                Assert.Less(math.distance(ship.Parts[i].Position, still.Pose.position), 0.05f, $"{ship.Parts[i].Id} {i}");
                Assert.Less(Quaternion.Angle(ship.Parts[i].Rotation, still.Pose.rotation), 1, $"{ship.Parts[i].Id} {i}");
                Assert.IsTrue(still.Fits, $"{ship.Parts[i].Id} {i}");
            }
        }

        // All over Mochi and beside it: what is let go there passes the check of the whole ship, and holds just where it seemed to.
        [Test]
        public void WhereAPartFitsItMayStay([ValueSource(nameof(Ids))] string id, [ValueSource(nameof(Views))] float2 view)
        {
            var ship = ShipBlueprintTests.Mochi();
            var part = Add(ship, id);
            var (seat, eye) = (Take(ship, part), new Eye(view));
            var (on, fits) = (0, 0);
            for (var up = -1.6f; up < 1.7f; up += 0.3f)
            {
                var held = seat.New(eye.Middle);
                for (var across = -3.5f; across < 3.5f; across += 0.1f)
                {
                    held = seat.Follow(held, eye.At(across, up), eye.Sight, held.OnClay ? Freed : Caught);
                    on += held.OnClay ? 1 : 0;
                    (ship.Parts[part].Position, ship.Parts[part].Rotation) = (held.Pose.position, held.Pose.rotation);
                    Assert.AreEqual(held.Check.Apart.IsEmpty, ShipAttachment.Loose(ship).IsEmpty, $"{across}, {up}: Launch says the same");
                    if (!held.Fits)
                    {
                        continue;
                    }
                    fits++;
                    var field = ShipClay.Build(ship);
                    var moved = new PartSet();
                    moved.Add(field.Pieces.Length - 1);
                    var bodies = new FixedList512Bytes<PartSet>();
                    bodies.Add(moved);
                    var check = Seat.Check(field, ~moved, bodies);
                    var deep = check.TooDeep.Next(-1);
                    Assert.IsTrue((check.Outside | check.TooDeep).IsEmpty, $"{across}, {up}: {deep} of {field.Pieces.Length}, " +
                        $"{(check.TooDeep.IsEmpty ? default : new SeatSearch(field, ~moved).Hidden(deep, moved, default))} hidden");
                }
            }
            Assert.Greater(on, 100);
            Assert.Greater(fits, on / 3, "Most of the ship takes it");
        }

        [Test]
        public void NothingShowsTooDeepInOtherClay([ValueSource(nameof(Ids))] string id, [ValueSource(nameof(Views))] float2 view)
        {
            var ship = ShipBlueprintTests.Mochi();
            var (seat, eye) = (Take(ship, Add(ship, id)), new Eye(view));
            for (var up = -1.5f; up < 1.6f; up += 0.5f)
            {
                // From the list a part comes in far from the ship.
                var held = seat.Follow(seat.New(eye.Middle), eye.At(-5.4f, up), eye.Sight, Caught);
                Assert.IsFalse(held.OnClay);
                var stay = new HandStay();
                stay.TakeNew(held);
                for (var across = -5.4f; across < 3.5f; across += 2 * Point)
                {
                    held = seat.Follow(held, eye.At(across, up), eye.Sight, held.OnClay ? Freed : Caught);
                    stay.Follow(held);
                    Assert.IsFalse(stay.Shown.Blocked, $"{across}, {up}");
                    Assert.IsTrue(held.Blocked || stay.Shown.Pose == held.Pose, $"{across}, {up}: under the finger again at once");
                }
            }
        }

        [Test]
        public void OnTheFirstMochiPartsAreTooDeepButHold()
        {
            var ship = ShipBlueprintTests.FirstMochi();
            var tank = ship.Parts.FindIndex(part => part.Id == ShipClay.Tank);
            var held = Take(ship, tank).Stand(new Pose(ship.Parts[tank].Position, ship.Parts[tank].Rotation));
            Assert.AreEqual((true, true), (held.Blocked, held.Holds), "So it is not see-through in the hand");
            Assert.IsTrue(ShipAttachment.Loose(ship).IsEmpty);
        }

        // By small steps too, which must not add up. The hull is above it.
        [Test]
        public void TooDeepAlreadyAPartOnlyComesOut()
        {
            var ship = ShipBlueprintTests.FirstMochi();
            var tank = ship.Parts.FindIndex(part => part.Id == ShipClay.Tank);
            var seat = Take(ship, tank);
            var start = seat.Stand(new Pose(ship.Parts[tank].Position, ship.Parts[tank].Rotation));
            Assert.IsFalse(start.Stops(start));
            var held = start;
            for (var i = 0; i < 50; i++)
            {
                var next = seat.Stand(new Pose(held.Pose.position + 0.002f * Vector3.up, held.Pose.rotation));
                held = next.Stops(held) ? seat.Push(held, next.Pose) : next;
            }
            Assert.Less(held.Pose.position.y, start.Pose.position.y + 0.005f);
            held = start;
            for (var i = 0; i < 30; i++)
            {
                var next = seat.Stand(new Pose(held.Pose.position + 0.01f * Vector3.down, held.Pose.rotation));
                Assert.IsFalse(next.Stops(held), $"Step {i} outwards");
                held = next;
            }
            Assert.IsFalse(held.Blocked);
            Assert.IsTrue(start.Stops(held), "Once it fits it may not go back in");
        }

        // Pushed on, it does not creep.
        [Test]
        public void PushedIntoTheHullAPartStopsAsDeepAsItMayGo()
        {
            var ship = ShipBlueprintTests.Mochi();
            var tank = ship.Parts.FindIndex(part => part.Id == ShipClay.Tank);
            var seat = Take(ship, tank);
            var free = seat.Stand(new Pose(ship.Parts[tank].Position, ship.Parts[tank].Rotation));
            Assert.IsTrue(free.Fits);
            var inwards = new Pose(free.Pose.position + 0.3f * Vector3.up, free.Pose.rotation);
            Assert.IsTrue(seat.Stand(inwards).Blocked);
            var deepest = seat.Push(free, inwards);
            Assert.IsTrue(deepest.Fits);
            var deeper = new Pose(deepest.Pose.position + 0.01f * Vector3.up, inwards.rotation);
            Assert.IsTrue(seat.Stand(deeper).Blocked);
            deeper.position += 0.04f * Vector3.up;
            var again = seat.Push(deepest, deeper);
            Assert.AreEqual(again.Pose, seat.Push(again, deeper).Pose);
        }

        // Lying flat, the other end always comes out. On one end, most of it follows into the hull.
        [TestCase(ShipClay.Tank, 0, false)]
        [TestCase("hold.large", 90, true)]
        public void AtTheLimitATurnGoesOnWhileAThirdStaysInSight(string id, float upright, bool stops)
        {
            var ship = Bare();
            var start = new Pose(new Vector3(0, -0.14f, 2.4f), Quaternion.Euler(0, upright, 0));
            ship.Parts.Add(ShipLaunchTests.Part(id, start.position, start.rotation));
            var seat = Take(ship, 1);
            var held = seat.Push(seat.Stand(start), new Pose(new Vector3(0, -0.14f, 0), start.rotation));
            // Closer, as an arrow comes by small steps.
            held = seat.Push(held, new Pose(held.Pose.position + 0.1f * Vector3.back, start.rotation));
            Assert.AreEqual(Seat.Most, Hidden(ship, held.Pose), 0.01f);
            (ship.Parts[1].Position, ship.Parts[1].Rotation) = (held.Pose.position, held.Pose.rotation);
            seat = Take(ship, 1);
            var angle = 0;
            for (; angle < 180; angle++)
            {
                var next = seat.Stand(About(ship.Parts[1], Quaternion.AngleAxis(angle + 1, Vector3.up)), true);
                if (next.Stops(held))
                {
                    break;
                }
                held = next;
                Assert.Less(Hidden(ship, held.Pose), Seat.Most + Seat.Room + 2 * Seat.Tolerance, $"{angle}");
            }
            Assert.AreEqual(stops, angle < 180, $"{angle}");
            Assert.Greater(angle, 20, "It does not get stuck at once");
        }

        // The hull is above it.
        [Test]
        public void TooDeepAlreadyAPartTurnsButGoesNoDeeper()
        {
            var ship = ShipBlueprintTests.FirstMochi();
            var tank = ship.Parts.FindIndex(part => part.Id == ShipClay.Tank);
            var seat = Take(ship, tank);
            var held = seat.Stand(new Pose(ship.Parts[tank].Position, ship.Parts[tank].Rotation));
            Assert.IsTrue(held.Blocked);
            for (var angle = 15; angle <= 180; angle += 15)
            {
                var next = seat.Stand(About(ship.Parts[tank], Quaternion.AngleAxis(angle, Vector3.up)), true);
                Assert.IsFalse(next.Stops(held), $"{angle}");
                held = next;
            }
            seat.Rest(held.Pose);
            Assert.IsTrue(seat.Stand(new Pose(held.Pose.position + 0.05f * Vector3.up, held.Pose.rotation)).Stops(held));
            Assert.IsFalse(seat.Stand(new Pose(held.Pose.position + 0.05f * Vector3.down, held.Pose.rotation)).Stops(held));
        }

        // The room of a turn is for that alone. An arrow takes the part up again, and the wheel goes on with the ring still held.
        [Test]
        public void AfterATurnAPushHidesNoMore([Values("hold.standard", "hold.large")] string id, [Values] bool ringHeld)
        {
            var (ship, seat, turned) = Turned(id);
            var before = Hidden(ship, turned.Pose);
            Assert.Greater(before, Seat.Most + 2 * Seat.Tolerance, "In the room of the turn");
            Assert.Less(before, Seat.Most + Seat.Room - 2 * Seat.Tolerance, "There would be more");
            if (ringHeld)
            {
                seat.Rest(turned.Pose);
            }
            else
            {
                (ship.Parts[1].Position, ship.Parts[1].Rotation) = (turned.Pose.position, turned.Pose.rotation);
                seat = Take(ship, 1);
            }
            var held = seat.Stand(turned.Pose);
            Assert.IsTrue(held.Fits, "It stays as it was left");
            for (var i = 0; i < 20; i++)
            {
                held = seat.Push(held, new Pose(held.Pose.position + 0.05f * Vector3.back, held.Pose.rotation));
                Assert.Less(Hidden(ship, held.Pose), before + 0.001f, $"Push {i}");
            }
            Assert.IsTrue(seat.Stand(new Pose(turned.Pose.position + 0.05f * Vector3.forward, turned.Pose.rotation)).Fits, "Out again");
        }

        // As deep as turns can lead, and then taken up anew for each stroke. Not even a hair may add up.
        [Test]
        public void HoweverOftenAPartIsTurnedAndPushedAQuarterStaysInSight([Values("hold.standard", "hold.large")] string id)
        {
            var (ship, seat, held) = Turned(id);
            for (var step = 0.1f; step > 1e-5f; step /= 2)
            {
                var next = seat.Stand(new Pose(held.Pose.position + step * Vector3.back, held.Pose.rotation), true);
                held = next.Fits ? next : held;
            }
            Assert.AreEqual(Seat.Most + Seat.Tolerance + Seat.Room, Hidden(ship, held.Pose), 0.001f);
            for (var i = 0; i < 40; i++)
            {
                (ship.Parts[1].Position, ship.Parts[1].Rotation) = (held.Pose.position, held.Pose.rotation);
                seat = Take(ship, 1);
                held = seat.Stand(held.Pose, true);
                Assert.IsTrue(held.Fits, $"Stroke {i}");
                var (best, most) = (held, Hidden(ship, held.Pose));
                var axis = new[] { Vector3.up, Vector3.right, Vector3.forward }[i % 3] * (i % 6 < 3 ? 1 : -1);
                for (var angle = 1; angle <= 10; angle++)
                {
                    var next = seat.Stand(About(ship.Parts[1], Quaternion.AngleAxis(angle, axis)), true);
                    if (next.Stops(held))
                    {
                        break;
                    }
                    held = next;
                    var hidden = Hidden(ship, held.Pose);
                    (best, most) = hidden > most ? (held, hidden) : (best, most);
                }
                seat.Rest(best.Pose);
                held = seat.Push(seat.Stand(best.Pose), new Pose(best.Pose.position + 0.05f * Vector3.back, best.Pose.rotation));
                Assert.Less(Hidden(ship, held.Pose), Seat.Deepest, $"Stroke {i}");
            }
        }

        // They hide each other, which the hull alone does not show.
        [TestCase(2, "hold.standard", -1.2f, -1.1f, 0.55f)]
        [TestCase(3, ShipClay.Tank, 1.8f, 0.1f, 0.45f)]
        public void TakenUpAfterATurnCopiesStayAsDeepInEachOther(int count, string id, float x, float y, float z)
        {
            var symmetry = new Symmetry { Count = count, Core = CoreLine.Ship };
            var start = new Pose(new Vector3(x, y, z), Quaternion.identity);
            var line = CoreLine.Ship.At(start.position);
            var way = count == 2 ? Vector3.back : -((Vector3)line.Off(start.position)).normalized;
            Pose[] Moved(Pose[] from, Pose to) => from.Select((pose, i) => i == 0 ? to : symmetry.Move(from[0], to, pose, i, Stand(id).Mass)).ToArray();
            var poses = Enumerable.Range(0, count).Select(i => count == 2
                ? new Pose(Vector3.Scale(start.position, new Vector3(1, 1, i == 0 ? 1 : -1)), start.rotation)
                : new Pose(line.Point + math.rotate(symmetry.Round(line, i), (float3)start.position - line.Point), symmetry.Round(line, i))).ToArray();
            for (var step = 0.4f; step > 1e-4f; step /= 2)
            {
                var next = Moved(poses, new Pose(poses[0].position + step * way, poses[0].rotation));
                poses = Shares(id, next).Max() < Seat.Most + 0.004f ? next : poses;
            }
            var seats = Taken(id, poses, symmetry);
            var turned = poses;
            for (var angle = 1; angle < 40 && Shares(id, turned).Max() < Seat.Most + 0.01f; angle++)
            {
                var turn = Quaternion.AngleAxis(angle, count == 2 ? Vector3.left : Vector3.up);
                turned = Moved(poses, About(ShipLaunchTests.Part(id, poses[0].position, poses[0].rotation), turn));
            }
            Assert.IsTrue(Shares(id, turned).Max() > Seat.Most + 2 * Seat.Tolerance, "In the room of the turn");
            var held = new Held[count];
            HandSeat.Stand(seats, turned, held, true);
            Assert.IsTrue(held.All(each => each.Check.TooDeep.IsEmpty), "Turned as far as it may");
            seats = Taken(id, turned, symmetry);
            HandSeat.Stand(seats, turned, held);
            Assert.IsTrue(held.All(each => each.Check.TooDeep.IsEmpty), "Taken up again");
            HandSeat.Stand(seats, Moved(turned, new Pose(turned[0].position - 0.002f * way, turned[0].rotation)), held);
            Assert.IsTrue(held.All(each => each.Check.TooDeep.IsEmpty), "A hair apart");
            HandSeat.Stand(seats, Moved(turned, new Pose(turned[0].position + 0.02f * way, turned[0].rotation)), held);
            Assert.IsFalse(held.All(each => each.Check.TooDeep.IsEmpty), "No closer");
            // The pair from below, the ring from behind.
            var sight = count == 2 ? math.up() : math.left();
            held[0] = seats[0].Take(sight);
            HandSeat.TakeUp(seats, held[0]);
            held[0] = seats[0].Follow(held[0], held[0].Stance.Place - 20 * sight, sight, Freed);
            Assert.IsTrue(HandSeat.TryCopy(seats, held));
            for (var i = 0; i < count; i++)
            {
                Assert.IsFalse(held[i].Blocked, $"{i}");
                Assert.Less(Vector3.Distance(turned[i].position, held[i].Pose.position), 0.03f, $"{i}");
            }
        }

        // Behind the hull, just placed or turned since then. Neither the one under the finger nor a copy moves before the finger does.
        [TestCase(0.55f, 0)]
        [TestCase(0.55f, 16)]
        [TestCase(0.7f, 16)]
        public void PickedUpByFingerARingStaysAsItWas(float up, int angle)
        {
            const string id = "hold.standard";
            var (symmetry, sight) = (new Symmetry { Count = 3, Core = CoreLine.Ship }, math.left());
            var seats = Taken(id, Enumerable.Repeat(Pose.identity, 3).ToArray(), symmetry);
            var middle = CoreLine.Ship.At(new float3(1.8f, 0, 0)).Point.y;
            var placed = Follow(seats, seats[0].New(float3.zero), new float3(0, middle + up, 0) - 20 * sight, sight).Select(copy => copy.Pose).ToArray();
            var to = About(ShipLaunchTests.Part(id, placed[0].position, placed[0].rotation), Quaternion.AngleAxis(angle, Vector3.up));
            var poses = placed.Select((pose, i) => i == 0 ? to : symmetry.Move(placed[0], to, pose, i, Stand(id).Mass)).ToArray();
            seats = Taken(id, poses, symmetry);
            var held = seats[0].Take(sight);
            HandSeat.TakeUp(seats, held);
            var from = held.Stance.Place - 20 * sight;
            var taken = Follow(seats, held, from, sight);
            AssertSame(poses, taken, 0.01f, "Picked up");
            var away = Follow(seats, taken[0], from + 0.3f * math.forward(), sight);
            Assert.Greater(Vector3.Distance(poses[1].position, away[1].Pose.position), 0.1f, "They go along");
            if (angle != 0)
            {
                // Clay that faces straight back does not tell how a part should roll, so one just placed keeps the roll of the way.
                AssertSame(poses, Follow(seats, away[0], from, sight), 0.01f, "Back again");
            }
            taken[0].Stance.Depth += 0.03f;
            var lifted = Follow(seats, taken[0], from, sight);
            for (var i = 0; i < 3; i++)
            {
                Assert.AreEqual(0.03f, Vector3.Distance(taken[i].Pose.position, lifted[i].Pose.position), 0.005f, $"Lifted {i}");
            }
        }

        // One of them was moved and turned by itself. They were let go behind the ship, and hold on to nothing.
        [Test]
        public void PickedUpInTheAirAnUnevenRingStaysAsItWas()
        {
            var (symmetry, sight) = (new Symmetry { Count = 3, Core = CoreLine.Ship }, math.down());
            var first = new Pose(new Vector3(4.5f, CoreLine.Ship.At(new float3(4.5f, 0, 0)).Point.y, 1.2f), Quaternion.Euler(0, 20, 0));
            var poses = Ring(symmetry, first, first.position, Uneven);
            var seats = Taken(ShipClay.Tank, poses, symmetry, true);
            var held = seats[0].Take(sight);
            Assert.IsFalse(held.OnClay);
            HandSeat.TakeUp(seats, held);
            var from = held.Stance.Place - 20 * sight;
            var taken = Follow(seats, held, from, sight);
            AssertSame(poses, taken, 0.001f, "Picked up");
            var away = Follow(seats, taken[0], from + new float3(-0.3f, 0, 0.2f), sight);
            Assert.AreEqual(0.36f, Vector3.Distance(first.position, away[0].Pose.position), 0.01f);
            AssertSame(Ring(symmetry, away[0].Pose, away[0].Stance.Place, Uneven), away, 0.001f, "Carried");
            AssertSame(poses, Follow(seats, away[0], from, sight), 0.001f, "Back again");
        }

        // An arrow has moved it off the hull. How far the copies are off even places there is only the shape of the hull.
        [TestCase(0, 0, -1)]
        [TestCase(0, -1, 0)]
        [TestCase(-1, 0, 0)]
        public void BroughtBackFromTheAirARingStandsAsWhenItWasPlaced(float x, float y, float z)
        {
            var (symmetry, sight) = (new Symmetry { Count = 3, Core = CoreLine.Ship }, new float3(x, y, z));
            var seats = Taken(ShipClay.Tank, Enumerable.Repeat(Pose.identity, 3).ToArray(), symmetry);
            var middle = CoreLine.Ship.At(new float3(0.3f, 0, 0)).Point.y;
            var from = (x < 0 ? new float3(0, middle + 0.7f, 0) : new float3(0.3f, y < 0 ? 0 : middle, 0)) - 20 * sight;
            var placed = Follow(seats, seats[0].New(float3.zero), from, sight).Select(copy => copy.Pose).ToArray();
            var off = new Pose(placed[0].position - 0.4f * (Vector3)sight, placed[0].rotation);
            var poses = placed.Select((pose, i) => i == 0 ? off : symmetry.Move(placed[0], off, pose, i, Stand(ShipClay.Tank).Mass)).ToArray();
            seats = Taken(ShipClay.Tank, poses, symmetry, true);
            var held = seats[0].Take(sight);
            HandSeat.TakeUp(seats, held);
            var back = Follow(seats, held, from, sight);
            Assert.IsTrue(back[0].OnClay);
            AssertSame(placed, back, 0.01f, "Back on the hull");
        }

        // The same from the side of the hull, past the tail.
        [Test]
        public void DraggedOffTheHullAnUnevenRingStaysUneven()
        {
            var (symmetry, sight) = (new Symmetry { Count = 3, Core = CoreLine.Ship }, math.back());
            var seats = Taken(ShipClay.Tank, Enumerable.Repeat(Pose.identity, 3).ToArray(), symmetry);
            var spot = new float3(0.3f, CoreLine.Ship.At(new float3(0.3f, 0, 0)).Point.y, 0) - 20 * sight;
            var poses = Follow(seats, seats[0].New(float3.zero), spot, sight).Select(copy => copy.Pose).ToArray();
            poses[1] = Off(poses[1], Uneven);
            seats = Taken(ShipClay.Tank, poses, symmetry);
            var held = seats[0].Take(sight);
            HandSeat.TakeUp(seats, held);
            var taken = Follow(seats, held, held.Stance.Place - 20 * sight, sight);
            AssertSame(poses, taken, 0.01f, "Picked up");
            var away = Follow(seats, taken[0], held.Stance.Place - 20 * sight + 4.2f * math.right(), sight);
            Assert.IsFalse(away[0].OnClay);
            AssertSame(Ring(symmetry, away[0].Pose, away[0].Stance.Place, Uneven), away, 0.01f, "In the air");
        }

        // An arrow has put it there. On top it is beside the middle as well.
        [TestCase(0.3f, 1.8f, 0, 0, 0.07f)]
        [TestCase(0.3f, 0, 1.8f, 0.07f, 0)]
        public void PickedUpBesideAStepAPartStays(float x, float y, float z, float up, float side)
        {
            var sight = -math.normalize(new float3(0, y, z));
            var symmetry = new Symmetry { Count = 1, Core = CoreLine.Ship };
            var seats = Taken(ShipClay.Tank, new[] { Pose.identity }, symmetry);
            var pose = seats[0].Follow(seats[0].New(float3.zero), new float3(x, 0, 0) - 20 * sight, sight, Freed).Pose;
            pose.position += new Vector3(0, up, side);
            seats = Taken(ShipClay.Tank, new[] { pose }, symmetry);
            var held = seats[0].Take(sight);
            HandSeat.TakeUp(seats, held);
            var from = held.Stance.Place - 20 * sight;
            held = seats[0].Follow(held, from, sight, Freed);
            AssertSame(new[] { pose }, new[] { held }, 0.01f, "Picked up");
            Assert.AreEqual(0, Lit(seats[0].Steps(held)), "On no step");
            held = seats[0].Follow(held, from + 0.2f * math.normalize(new float3(0, up, side)), sight, Freed);
            Assert.AreEqual(0, math.abs(Angle(held) - math.round(Angle(held) / Symmetry.Step) * Symmetry.Step), 2, "On a step from there on");
            Assert.AreEqual(1, Lit(seats[0].Steps(held)));
        }

        // Arrows have pushed them that near. Only the finger makes one of them.
        [Test]
        public void PickedUpNearTheMiddleAPairStaysTwo()
        {
            var symmetry = new Symmetry { Count = 2, Joins = true, Core = CoreLine.Ship };
            var (seats, sight) = (Copies(ShipClay.Tank, 2), math.down());
            var pose = seats[0].Follow(seats[0].New(float3.zero), new float3(0.3f, 20, 0), sight, Freed).Pose;
            pose.position += 0.25f * Vector3.forward;
            seats = Taken(ShipClay.Tank, new[] { pose, new Pose(Vector3.Scale(pose.position, new Vector3(1, 1, -1)), pose.rotation) }, symmetry);
            var held = seats[0].Take(sight);
            HandSeat.TakeUp(seats, held);
            var from = held.Stance.Place - 20 * sight;
            var both = Follow(seats, held, from, sight);
            Assert.IsFalse(both[0].Middle);
            Assert.Less(Vector3.Distance(pose.position, both[0].Pose.position), 0.01f);
            Assert.IsTrue(Follow(seats, both[0], new float3(from.x, from.y, 0.05f), sight)[0].Middle);
        }

        // Hardly any of the hold is hidden, but the beam would be.
        [Test]
        public void ALargePartLeavesAThirdOfASmallOneInSight()
        {
            var ship = Bare();
            ship.Parts.Add(ShipLaunchTests.Part("frame.beam", new Vector3(0, -0.14f, 1.42f)));
            ship.Parts.Add(ShipLaunchTests.Part("hold.large", new Vector3(0, -0.14f, 2.9f)));
            var (seat, beam) = (Take(ship, 2), new PartSet());
            beam.Add(0);
            var start = new Pose(ship.Parts[2].Position, Quaternion.identity);
            var held = seat.Push(seat.Stand(start), new Pose(new Vector3(0, -0.14f, 1.4f), Quaternion.identity));
            ship.Parts[2].Position = held.Pose.position;
            var search = new SeatSearch(ShipClay.Build(ship), default);
            Assert.AreEqual(Seat.Most, search.Hidden(0, beam, default).x, 0.02f);
            Assert.Less(search.Hidden(1, ~beam, default).x, 0.2f);
        }

        // What hides the rest of the ship is counted once, as a part is picked up. That leads to the same as a look at all of it.
        [Test]
        public void WhatIsTooDeepIsTheSameAsWithoutACountAhead([Values(1, 3)] int count)
        {
            var random = new Unity.Mathematics.Random(7);
            var (over, clear) = (0, 0);
            for (var i = 0; i < 400; i++)
            {
                var ship = ShipBlueprintTests.Mochi();
                var id = Ids[i % Ids.Length];
                var (copies, poses) = (new PartSet(), new Pose[count]);
                for (var n = 0; n < count; n++)
                {
                    copies.Add(Add(ship, id));
                    var by = (float3)ship.Parts[random.NextInt(1, ship.Parts.Count - n - 1)].Position;
                    poses[n] = new Pose(by + random.NextFloat3(-0.5f, 0.5f), random.NextQuaternionRotation());
                }
                var first = ship.Parts.Count - count;
                var seats = Enumerable.Range(first, count).Select(part => HandSeat.Of(ship, new[] { part }, ~default(PartSet), false, copies)).ToArray();
                var field = ShipClay.Build(ship);
                var piece = field.Pieces[field.Pieces.Length - 1];
                field.Pieces.Length -= count;
                var held = Stand(seats, poses);
                for (var n = 0; n < count; n++)
                {
                    var (whole, body) = (field, new PartSet());
                    body.Add(whole.Pieces.Length);
                    (piece.Center, piece.Rotation) = (poses[n].position, poses[n].rotation);
                    whole.Pieces.Add(piece);
                    var deep = new SeatSearch(whole, default).TooDeep(body);
                    Assert.AreEqual(deep, held[n].Check.TooDeep, $"{id} {i}, {n}");
                    over += (deep & ~body).IsEmpty ? 0 : 1;
                    clear += deep.IsEmpty ? 1 : 0;
                    field = deep.IsEmpty ? whole : field;
                }
            }
            Assert.Greater(over, 20, "Some go over others");
            Assert.Greater(clear, 20);
        }

        [Test]
        public void AFingerThatRestsMovesNothing([ValueSource(nameof(Ids))] string id, [ValueSource(nameof(Views))] float2 view)
        {
            var ship = ShipBlueprintTests.Mochi();
            var (seat, eye) = (Take(ship, Add(ship, id)), new Eye(view));
            for (var up = -1.5f; up < 1.6f; up += 0.5f)
            {
                var held = seat.New(eye.Middle);
                for (var across = -3.4f; across < 3.5f; across += 0.2f)
                {
                    held = seat.Follow(held, eye.At(across, up), eye.Sight, held.OnClay ? Freed : Caught);
                    var next = seat.Follow(held, eye.At(across, up), eye.Sight, held.OnClay ? Freed : Caught);
                    Assert.AreEqual(held.OnClay, next.OnClay, $"{across}, {up}");
                    Assert.AreEqual(held.Fits, next.Fits, $"{across}, {up}");
                    Assert.Less(Vector3.Distance(held.Pose.position, next.Pose.position), Point, $"{across}, {up}");
                    Assert.Less(Quaternion.Angle(held.Pose.rotation, next.Pose.rotation), 1, $"{across}, {up}");
                }
            }
        }

        // Along the flank from the side, two points at a time.
        [Test]
        public void AlongTheHullAPartGlides([ValueSource(nameof(Ids))] string id)
        {
            var ship = Bare();
            var (seat, eye) = (Take(ship, Add(ship, id)), new Eye(new float2(5, 0)));
            var held = seat.New(eye.Middle);
            for (var across = -0.9f; across < 0.9f; across += 2 * Point)
            {
                var next = seat.Follow(held, eye.At(across, -0.4f), eye.Sight, Freed);
                Assert.IsTrue(next.Fits, $"{across}");
                if (held.OnClay)
                {
                    Assert.Less(Vector3.Distance(held.Pose.position, next.Pose.position), 5 * Point, $"{across}");
                    Assert.Less(Quaternion.Angle(held.Pose.rotation, next.Pose.rotation), 3, $"{across}");
                }
                held = next;
            }
        }

        // All over Mochi, as seen on the screen. Round an edge, from one piece of clay to the next and past what is in the
        // way there is no even path.
        [Test]
        public void OnOneFaceNothingLeaps([ValueSource(nameof(Ids))] string id, [ValueSource(nameof(Views))] float2 view)
        {
            var ship = ShipBlueprintTests.Mochi();
            var (seat, eye, free) = (Take(ship, Add(ship, id)), new Eye(view), 0);
            for (var up = -1.5f; up < 1.6f; up += 0.5f)
            {
                var held = seat.New(eye.Middle);
                for (var across = -3.4f; across < 3.5f; across += 2 * Point)
                {
                    var last = held;
                    held = seat.Follow(held, eye.At(across, up), eye.Sight, held.OnClay ? Freed : Caught);
                    if (!held.Fits || !last.Fits || math.any(held.Off != 0) || math.any(last.Off != 0) ||
                        math.distance(held.Stance.Place, last.Stance.Place) > 8 * Point ||
                        Vector3.Angle(held.Stance.Normal, last.Stance.Normal) > 4)
                    {
                        continue;
                    }
                    free++;
                    float3 moved = held.Pose.position - last.Pose.position;
                    Assert.Less(math.length(moved - math.dot(moved, eye.Sight) * eye.Sight), 12 * Point, $"{across}, {up}");
                }
            }
            Assert.Greater(free, 100);
        }

        // Beside the ship it is caught a little nearer than it is let go, so it cannot flicker at the edge.
        [Test]
        public void PastTheEdgeAPartHoldsOnAndThenStaysUnderTheFinger()
        {
            var ship = Bare();
            var (seat, eye) = (Take(ship, Add(ship, ShipClay.Tank)), new Eye(new float2(5, 0)));
            var held = seat.Follow(seat.New(eye.Middle), eye.At(0, -1), eye.Sight, Freed);
            Assert.IsTrue(held.Fits);
            var (edge, left, caught) = (0f, 0f, 0f);
            for (var up = -1f; left == 0; up -= Point / 2)
            {
                var from = eye.At(0, up);
                edge = new Footing().Look(from, eye.Sight, 0, 60, out _, out _) ? up : edge;
                var turn = held.Pose.rotation;
                held = seat.Follow(held, from, eye.Sight, Freed);
                left = held.OnClay ? 0 : up;
                if (left != 0)
                {
                    Assert.AreEqual(float3.zero, held.Off, "Nothing draws it to the clay any more");
                    Assert.AreEqual(turn, held.Pose.rotation, "As it was turned");
                    var off = held.Stance.Place - from;
                    Assert.Less(math.length(off - math.dot(off, eye.Sight) * eye.Sight), 1e-3f, "Under the finger");
                }
            }
            for (var up = left; caught == 0; up += Point / 2)
            {
                held = seat.Follow(held, eye.At(0, up), eye.Sight, Caught);
                caught = held.OnClay ? up : 0;
            }
            Assert.AreEqual(32, (edge - left) / Point, 2);
            Assert.AreEqual(24, (edge - caught) / Point, 2);
            Assert.IsTrue(held.Fits, "It stands on the clay beside the finger again");
        }

        [Test]
        public void AtTheEdgeOfTheBuildAreaAPartStandsStill()
        {
            var ship = Bare();
            var (seat, eye) = (Take(ship, Add(ship, ShipClay.Tank)), new Eye(new float2(5, 0)));
            var there = seat.Follow(seat.New(eye.Middle), eye.At(3, 1.2f), eye.Sight, Caught);
            var held = there;
            for (var across = 3f; across < 9; across += 0.5f)
            {
                held = seat.Follow(held, eye.At(across, 1.2f), eye.Sight, Caught);
                Assert.IsTrue(math.all(math.abs(held.Pose.position) <= ShipBlueprint.Reach), $"{across}");
            }
            Assert.AreEqual(ShipBlueprint.Reach.x, held.Pose.position.x, 0.001f);
            Assert.IsFalse(held.Fits);
            held = seat.Follow(held, eye.At(3, 1.2f), eye.Sight, Caught);
            Assert.Less(Vector3.Distance(there.Pose.position, held.Pose.position), 0.001f, "Under the finger again");
        }

        [Test]
        public void OnTheFarSideItStaysThere()
        {
            var ship = Bare();
            var part = Add(ship, ShipClay.Tank);
            PartLibrary.TryFindStand(ShipClay.Tank, out var stand);
            var home = new Footing().At(new float3(0.2f, -0.14f, 3), Quaternion.identity, stand);
            (ship.Parts[part].Position, ship.Parts[part].Rotation) = (home.position, home.rotation);
            var (seat, eye) = (Take(ship, part), new Eye(new float2(5, 0)));
            var held = seat.Take(eye.Sight);
            Assert.IsTrue(held.Behind);
            var from = held.Stance.Place - 20 * eye.Sight;
            for (var i = 1; i <= 20; i++)
            {
                held = seat.Follow(held, from + i * 2 * Point * eye.Right, eye.Sight, Freed);
                Assert.IsTrue(held.Fits, $"{i}");
                Assert.Greater(held.Pose.position.z, 1, $"{i}");
            }
        }

        // However far away that was, it stands as deep in the clay as a new one, and turned the same way.
        [Test]
        public void WhatLostItsHoldCanBeSeatedAgain([ValueSource(nameof(Ids))] string id)
        {
            var ((seat, _), eye) = (Left(id), new Eye(new float2(5, 0)));
            for (var across = -0.9f; across < 1; across += 0.3f)
            {
                var from = eye.At(across, -0.4f);
                var held = seat.Follow(seat.Take(eye.Sight), from, eye.Sight, Caught);
                var fresh = seat.Follow(seat.New(eye.Middle), from, eye.Sight, Caught);
                Assert.IsTrue(held.Fits, $"{across}");
                Assert.Less(Vector3.Distance(fresh.Pose.position, held.Pose.position), 0.01f, $"{across}");
                Assert.Less(Quaternion.Angle(fresh.Pose.rotation, held.Pose.rotation), 1, $"{across}");
            }
        }

        // Soft clay bridges a small gap, and hard clay does not. The hull ends at z 1.27 and the tank is 0.55 thick.
        [Test]
        public void OnlyWhatLaunchCallsLooseIsOffTheClay([Values] bool hard)
        {
            var ship = Bare();
            ship.Parts.Add(ShipLaunchTests.Part(ShipClay.Tank, new Vector3(-0.9f, -0.14f, 1.95f)));
            ship.Parts[1].Join = hard ? ClayJoin.Hard : ClayJoin.Soft;
            Assert.AreEqual(hard, ShipLaunchTests.Inspect(ship).Loose.Contains(1));
            Assert.AreEqual(!hard, Take(ship, 1).Take(new Eye(new float2(5, 0)).Sight).OnClay);
        }

        [Test]
        public void WhatHoldsNowhereStaysUnderTheFinger([ValueSource(nameof(Ids))] string id)
        {
            var ((seat, home), eye) = (Left(id), new Eye(new float2(5, 0)));
            var held = seat.Take(eye.Sight);
            Assert.AreEqual(home, held.Pose);
            var by = 4 * eye.Right;
            var next = seat.Follow(held, held.Stance.Place - 20 * eye.Sight + by, eye.Sight, Caught);
            Assert.IsFalse(next.OnClay);
            Assert.Less(Vector3.Distance(home.position + (Vector3)by, next.Pose.position), 0.001f);
            Assert.AreEqual(home.rotation, next.Pose.rotation);
        }

        // The hull alone, and a tank that sits on it with a beam on its far end.
        [Test]
        public void WhatHangsOnAPartIsSeatedWithIt()
        {
            var ship = Bare();
            PartLibrary.TryFindStand(ShipClay.Tank, out var stand);
            var tank = new Footing().At(new float3(0, -0.14f, -3), Quaternion.identity, stand);
            ship.Parts.Add(ShipLaunchTests.Part(ShipClay.Tank, tank.position, tank.rotation));
            var beam = tank.position + new Vector3(0, 0, -0.5f);
            ship.Parts.Add(ShipLaunchTests.Part("frame.beam", beam));
            var (seat, eye) = (HandSeat.Of(ship, new[] { 1, 2 }, default, false), new Eye(new float2(5, 0)));
            var held = seat.Take(eye.Sight);
            var from = held.Stance.Place - 20 * eye.Sight;
            held = seat.Follow(held, from + 0.3f * eye.Right, eye.Sight, Freed);
            Assert.IsTrue(held.Fits, "Both hold, and neither is too deep");
        }

        // On the bare hull, held at the side before the fin.
        [Test]
        public void CopiesStandAroundTheHullEachOnItsOwnClay([Values(ShipClay.Booster, ShipClay.Tank, ShipClay.Wing)] string id,
            [Values(2, 3, 4, 6)] int count)
        {
            var (seats, eye) = (Copies(id, count), new Eye(new float2(0, 0)));
            var held = Follow(seats, seats[0].New(eye.Middle), new float3(-0.6f, -0.3f, 0) - 20 * eye.Sight, eye.Sight);
            PartLibrary.TryFindStand(id, out var stand);
            for (var i = 0; i < count; i++)
            {
                Assert.IsTrue(held[i].Fits, $"Copy {i}");
                var (one, other) = (Angle(held[i]), Angle(held[(i + 1) % count]));
                // A pair is a mirror image, wherever it is held.
                Assert.IsTrue(count == 2 || math.abs(360f / count - math.abs(Mathf.DeltaAngle(one, other))) < 3, $"Copy {i}: {one} and {other}");
                Assert.AreEqual(0, new Footing().TryTouch(held[i].Pose, stand, out _) ? 0 : 1, $"Copy {i} is in the clay");
                if (stand.Engine)
                {
                    Assert.Greater(math.dot(math.rotate(held[i].Pose.rotation, stand.Front), -FoldLine.Along), 0.999f, "Pushes ahead");
                }
            }
            if (count == 2)
            {
                Assert.AreEqual(Vector3.Scale(held[0].Pose.position, new Vector3(1, 1, -1)), held[1].Pose.position);
            }
        }

        // Up along the side of the hull, a part and its copies go from one even step to the next, and the dots tell where they are.
        [Test]
        public void PartsGoAroundInSteps([Values(1, 2, 4)] int count)
        {
            var (seats, eye) = (Copies(ShipClay.Tank, count), new Eye(new float2(0, 0)));
            var held = seats[0].New(eye.Middle);
            var steps = new HashSet<float>();
            for (var y = -0.6f; y < 0.6f; y += 0.05f)
            {
                var all = Follow(seats, held, new float3(0.6f, y, 0) - 20 * eye.Sight, eye.Sight);
                held = all[0];
                var step = math.round(Angle(held) / Symmetry.Step) * Symmetry.Step;
                Assert.AreEqual(step, Angle(held), 2, $"{y}");
                steps.Add(step);
                var dots = seats[0].Steps(held);
                Assert.AreEqual(360 / Symmetry.Step, dots.Length);
                var taken = 0;
                foreach (var dot in dots)
                {
                    Assert.AreEqual(0, math.min(ShipSolid.Hull.Distance(dot.xyz), math.min(ShipSolid.Deck.Distance(dot.xyz), ShipSolid.Fin.Distance(dot.xyz))), 0.02f);
                    taken += dot.w > 0 ? 1 : 0;
                }
                Assert.AreEqual(count, taken);
            }
            Assert.Greater(steps.Count, 1);
        }

        // Out there the steps around the hull would be far apart. Seen from above, along a tank at the side.
        [Test]
        public void OnAnotherPartThereAreNoSteps()
        {
            var ship = Bare();
            ship.Parts.Add(ShipLaunchTests.Part(ShipClay.Tank, new Vector3(0.2f, -0.14f, 1.7f)));
            var (free, sight) = (Take(ship, Add(ship, "frame.beam")), new float3(0, -1, 0));
            var stepped = free;
            stepped.Symmetry = new Symmetry { Count = 1, Core = CoreLine.Ship };
            for (var z = 1.6f; z < 1.95f; z += 0.05f)
            {
                var from = new float3(0.2f, 20, z);
                var held = stepped.Follow(stepped.New(float3.zero), from, sight, Freed);
                Assert.IsTrue(held.OnClay, $"{z}");
                Assert.AreEqual(free.Follow(free.New(float3.zero), from, sight, Freed).Pose, held.Pose, $"{z}");
                Assert.AreEqual(0, stepped.Steps(held).Length, $"{z}");
            }
        }

        // Up the side of the fin the next step is at its top or down on the hull. A finger that trembles does not make it flicker.
        [Test]
        public void WhereTheNextStepIsFarAPartStaysUnderTheFinger()
        {
            var (seats, eye) = (Copies(ShipClay.Tank, 1), new Eye(new float2(0, 0)));
            var (held, changes, free) = (seats[0].New(eye.Middle), 0, 0);
            for (var i = 0; i < 160; i++)
            {
                var from = new float3(1.8f, 0.45f + 0.005f * i + 0.01f * (i % 2), 0) - 20 * eye.Sight;
                var last = held;
                held = seats[0].Follow(held, from, eye.Sight, Freed);
                var off = held.Stance.Place - from;
                Assert.Less(math.length(off - math.dot(off, eye.Sight) * eye.Sight), 0.31f, $"{i}");
                changes += i > 0 && held.Stepped != last.Stepped ? 1 : 0;
                free += held.Stepped ? 0 : 1;
            }
            Assert.Greater(free, 40);
            Assert.AreEqual(1, changes, "It lets go once");
        }

        // Under the hull from one side to the other and back. Both ways it is one part for a while, and does not flicker.
        [Test]
        public void InTheMiddleAPairIsOnePart()
        {
            var (seats, sight) = (Copies(ShipClay.Booster, 2), new float3(0, 1, 0));
            var held = seats[0].New(float3.zero);
            foreach (var side in new[] { 1, -1 })
            {
                var changes = 0;
                for (var z = 1.1f; z > -1.1f; z -= 0.02f)
                {
                    var last = held;
                    var both = Follow(seats, held, new float3(-0.6f, -20, side * z), sight);
                    held = both[0];
                    Assert.AreEqual(held.Middle ? 0 : 2 * math.abs(held.Pose.position.z),
                        Vector3.Distance(held.Pose.position, both[1].Pose.position), 0.001f, $"{z}");
                    changes += held.Middle != last.Middle ? 1 : 0;
                }
                Assert.AreEqual(2, changes);
            }
        }

        // There both are in one place. That may not hold them back.
        [Test]
        public void FromTheMiddleAPairGoesOffIntoTheAir()
        {
            var (seats, sight) = (Copies(ShipClay.Tank, 2), new float3(0, 1, 0));
            var held = Follow(seats, seats[0].New(float3.zero), new float3(-0.6f, -20, 0), sight);
            Assert.IsTrue(held[0].Middle && held[0].Fits);
            held = Follow(seats, held[0], new float3(-5, -20, 0), sight);
            Assert.IsFalse(held[0].OnClay);
            Assert.AreEqual(held[0].Pose.position, held[1].Pose.position);
            Assert.IsFalse(HandStay.IsBlocked(held));
        }

        // Let go there, too deep in each other, they may go along together or apart, but not farther into each other.
        [Test]
        public void TooDeepInEachOtherAPairStillMovesByAHandle()
        {
            var (ship, copies, home) = (Bare(), new PartSet(), new Vector3(4, 0, 0.1f));
            foreach (var side in new[] { 1, -1 })
            {
                copies.Add(ship.Parts.Count);
                ship.Parts.Add(ShipLaunchTests.Part(ShipClay.Tank, new Vector3(home.x, home.y, side * home.z)));
            }
            var seats = new[] { 1, 2 }.Select(part => HandSeat.Of(ship, new[] { part }, default, true, copies)).ToArray();
            Held[] At(Vector3 one) => Stand(seats, new[] { new Pose(one, Quaternion.identity), new Pose(Vector3.Scale(one, new Vector3(1, 1, -1)), Quaternion.identity) });
            var start = At(home);
            Assert.IsTrue(HandStay.IsBlocked(start));
            Assert.IsFalse(HandStay.Stops(At(home + 0.3f * Vector3.right), start), "Along");
            Assert.IsFalse(HandStay.Stops(At(home + 0.1f * Vector3.forward), start), "Apart");
            Assert.IsTrue(HandStay.Stops(At(home + 0.08f * Vector3.back), start), "Into each other");
        }

        // Beside the ship, where there is only the other one to run into.
        [Test]
        public void AnArrowPushesAPairNoDeeperThanIntoEachOther()
        {
            var seats = Copies(ShipClay.Tank, 2);
            Held[] At(Pose one) => Stand(seats, new[] { one, new Pose(Vector3.Scale(one.position, new Vector3(1, 1, -1)), one.rotation) });
            var (free, blocked) = (new Pose(new Vector3(0, 1.9f, 1.5f), Quaternion.identity), new Pose(new Vector3(0, 1.9f, 0.05f), Quaternion.identity));
            Assert.IsFalse(HandStay.IsBlocked(At(free)));
            Assert.IsTrue(HandStay.IsBlocked(At(blocked)));
            var pushed = new Held[2];
            Assert.IsTrue(HandSeat.TryPush(At(free), pushed, new Held[2], blocked, (one, held) =>
            {
                At(one).CopyTo(held, 0);
                return true;
            }));
            Assert.IsFalse(HandStay.IsBlocked(pushed));
            Assert.Less(pushed[0].Pose.position.z, 1.4f);
            Assert.AreEqual(pushed[0].Pose.position.z, -pushed[1].Pose.position.z);
        }

        // A hold is in the middle of the place where the second one would go.
        [Test]
        public void TheChainPutsNoCopyIntoOtherClay([Values(2, 3)] int count)
        {
            var ship = Bare();
            PartLibrary.TryFindStand(ShipClay.Booster, out var stand);
            var place = new Footing().At(new float3(0, -0.14f, 2), Quaternion.identity, stand);
            ship.Parts.Add(ShipLaunchTests.Part(ShipClay.Booster, place.position, place.rotation));
            Assert.IsTrue(HandSeat.TryCopies(ship, 1, new Pose?[count], out var copies));
            Assert.AreEqual(count - 1, copies.Length);
            ship.Parts.Add(ShipLaunchTests.Part("hold.large", copies[0].position, copies[0].rotation));
            Assert.IsFalse(HandSeat.TryCopies(ship, 1, new Pose?[count], out _));
        }

        // In an old design the chosen one may be too deep in the cabin. The sixth would be in it, but in nothing else.
        [Test]
        public void TheChainPutsNoCopyIntoAPartThatIsTooDeepItself()
        {
            var ship = Bare();
            ship.Parts.Add(ShipLaunchTests.Part("hold.large", new Vector3(-0.6f, 1.2f, 0.35f)));
            Assert.IsFalse(Take(ship, 1).Stand(new Pose(ship.Parts[1].Position, ship.Parts[1].Rotation)).Check.TooDeep.IsEmpty);
            Assert.IsFalse(HandSeat.TryCopies(ship, 1, new Pose?[6], out _));
        }

        // The leave that a turn gave is for the part that is there. In a ring each new one finds a place of its own, but a mirror
        // image would be just as deep.
        [Test]
        public void TheChainGivesNoCopyTheRoomOfATurn([Values(2, 3)] int count)
        {
            var (ship, _, turned) = Turned("hold.standard");
            (ship.Parts[1].Position, ship.Parts[1].Rotation) = (turned.Pose.position, turned.Pose.rotation);
            Assert.AreEqual(count > 2, HandSeat.TryCopies(ship, 1, new Pose?[count], out var copies));
            if (count == 2)
            {
                return;
            }
            var shares = Shares("hold.standard", copies.Prepend(turned.Pose).ToArray());
            Assert.Greater(shares[0], Seat.Most + 2 * Seat.Tolerance, "It stays as it was left");
            Assert.LessOrEqual(shares.Skip(1).Max(), Seat.Most + Seat.Tolerance);
        }

        // The one on top of the cabin has no room to stand as high as the others. It goes straight into the clay, and where that is
        // not enough, on the fin, none of them moves.
        [Test]
        public void OnTheClayTheEdgeOfTheBuildAreaMovesNoCopyAside()
        {
            var (seats, eye) = (Copies(ShipClay.Booster, 4), new Eye(new float2(0, 0)));
            var ring = Follow(seats, seats[0].New(eye.Middle), new float3(-0.8f, -0.3f, 0) - 20 * eye.Sight, eye.Sight);
            foreach (var copy in ring)
            {
                var off = (float3)copy.Pose.position - copy.Stance.Place;
                Assert.IsTrue(copy.Fits);
                Assert.Less(math.length(off - math.dot(off, copy.Stance.Normal) * copy.Stance.Normal), 0.01f);
            }
            for (var i = 0; i < 4; i++)
            {
                Assert.AreEqual(90, math.abs(Mathf.DeltaAngle(Angle(ring[i]), Angle(ring[(i + 1) % 4]))), 0.5f, "The feet stay even");
            }
            var all = new Held[4];
            all[0] = seats[0].Follow(seats[0].New(eye.Middle), new float3(1.4f, 0, 0) - 20 * eye.Sight, eye.Sight, Freed);
            Assert.IsTrue(all[0].OnClay);
            Assert.IsFalse(HandSeat.TryCopy(seats, all));
        }

        // Four in the air, moved out past the side of the build area. All stop where the first one meets it, and slide on along it.
        [Test]
        public void AtTheEdgeOfTheBuildAreaARingKeepsItsShape()
        {
            var (seats, sight) = (Copies(ShipClay.Tank, 4), new float3(0, 1, 0));
            var held = seats[0].New(float3.zero);
            for (var z = 1f; z < 7; z += 0.5f)
            {
                var all = Follow(seats, held, new float3(4 + z / 10, -20, z), sight);
                held = all[0];
                Assert.IsFalse(held.OnClay);
                var side = Vector3.Distance(all[0].Pose.position, all[1].Pose.position);
                for (var i = 0; i < 4; i++)
                {
                    Assert.AreEqual(side, Vector3.Distance(all[i].Pose.position, all[(i + 1) % 4].Pose.position), 0.001f, $"{z}: {i}");
                    Assert.IsTrue(math.all(math.abs((float3)all[i].Pose.position) <= ShipBlueprint.Reach), $"{z}: {i} is inside");
                }
                Assert.AreEqual(4 + z / 10, held.Pose.position.x, 0.1f, "Along the edge it goes on");
            }
            Assert.Greater(math.cmax(math.abs(held.Over)), 1);
        }

        // The second of four is gone, and the first or the third is in hand. The other two stay a quarter and half a turn from it.
        [Test]
        public void WhereACopyIsGoneItsPlaceStaysFree([Values(0, 1)] int first)
        {
            var (seats, eye) = (Copies(ShipClay.Tank, 3), new Eye(new float2(0, 0)));
            var symmetry = Symmetry.Around(4, new[] { 0, 2, 3 }, first);
            (symmetry.Joins, symmetry.Core) = (true, CoreLine.Ship);
            for (var i = 0; i < seats.Length; i++)
            {
                seats[i].Symmetry = symmetry;
            }
            var held = Follow(seats, seats[0].New(eye.Middle), new float3(-0.6f, -0.3f, 0) - 20 * eye.Sight, eye.Sight);
            var turns = held.Skip(1).Select(copy => math.abs(Mathf.DeltaAngle(Angle(held[0]), Angle(copy)))).ToArray();
            Assert.AreEqual(first == 0 ? 180 : 90, turns[0], 3);
            Assert.AreEqual(first == 0 ? 90 : 180, turns[1], 3);
            var taken = 0;
            foreach (var dot in seats[0].Steps(held[0]))
            {
                taken += dot.w > 0 ? 1 : 0;
            }
            Assert.AreEqual(3, taken);
        }

        private static Held[] Stand(HandSeat[] seats, Pose[] poses)
        {
            var held = new Held[seats.Length];
            HandSeat.Stand(seats, poses, held);
            return held;
        }

        private static PartStand Stand(string id)
        {
            Assert.IsTrue(PartLibrary.TryFindStand(id, out var stand));
            return stand;
        }

        // How much of each of these is hidden by the hull and the others.
        private static float[] Shares(string id, Pose[] poses)
        {
            var ship = Bare();
            ship.Parts.AddRange(poses.Select(pose => ShipLaunchTests.Part(id, pose.position, pose.rotation)));
            var search = new SeatSearch(ShipClay.Build(ship), default);
            return Enumerable.Range(0, poses.Length).Select(i =>
            {
                var body = new PartSet();
                body.Add(i);
                return search.Hidden(i, body, default).x;
            }).ToArray();
        }

        // How the second one of a ring stands beside its place, seen from there.
        private static Pose Uneven => new(new Vector3(0.05f, 0.03f, 0.08f), Quaternion.Euler(0, 12, 0));

        private static Pose Off(Pose place, Pose by)
        {
            return new Pose(place.position + place.rotation * by.position, place.rotation * by.rotation);
        }

        // Turned around the line at this spot, and the second one off its place by this.
        private static Pose[] Ring(Symmetry symmetry, Pose first, float3 spot, Pose second)
        {
            var line = CoreLine.Ship.At(spot);
            return Enumerable.Range(0, symmetry.Count).Select(i =>
            {
                Quaternion round = symmetry.Round(line, i);
                var place = new Pose((Vector3)line.Point + round * (first.position - (Vector3)line.Point), round * first.rotation);
                return i == 1 ? Off(place, second) : place;
            }).ToArray();
        }

        private static int Lit(FixedList512Bytes<float4> dots)
        {
            var lit = 0;
            foreach (var dot in dots)
            {
                lit += dot.w > 0 ? 1 : 0;
            }
            return lit;
        }

        private static void AssertSame(Pose[] poses, Held[] held, float near, string when)
        {
            for (var i = 0; i < poses.Length; i++)
            {
                Assert.Less(Vector3.Distance(poses[i].position, held[i].Pose.position), near, $"{when}: {i}");
                Assert.Less(Quaternion.Angle(poses[i].rotation, held[i].Pose.rotation), 1, $"{when}: {i}");
            }
        }

        // Copies on the bare hull, all in hand.
        private static HandSeat[] Taken(string id, Pose[] poses, Symmetry symmetry, bool loose = false)
        {
            var (ship, copies) = (Bare(), new PartSet());
            ship.Parts.AddRange(poses.Select(pose => ShipLaunchTests.Part(id, pose.position, pose.rotation)));
            for (var i = 0; i < poses.Length; i++)
            {
                copies.Add(1 + i);
            }
            var seats = poses.Select((_, i) => HandSeat.Of(ship, new[] { 1 + i }, default, loose, copies)).ToArray();
            for (var i = 0; i < seats.Length; i++)
            {
                seats[i].Symmetry = symmetry;
            }
            HandSeat.Rest(seats, poses);
            return seats;
        }

        private static float Angle(in Held held)
        {
            var off = CoreLine.Ship.At(held.Stance.Place).Off(held.Stance.Place);
            return math.degrees(math.atan2(off.y, off.z));
        }

        private static Held[] Follow(HandSeat[] seats, in Held held, float3 from, float3 sight)
        {
            var all = new Held[seats.Length];
            all[0] = seats[0].Follow(held, from, sight, Freed);
            Assert.IsTrue(HandSeat.TryCopy(seats, all));
            return all;
        }

        private static HandSeat[] Copies(string id, int count)
        {
            var (ship, copies) = (Bare(), new PartSet());
            for (var i = 0; i < count; i++)
            {
                copies.Add(Add(ship, id));
            }
            var seats = new HandSeat[count];
            for (var i = 0; i < count; i++)
            {
                seats[i] = HandSeat.Of(ship, new[] { ship.Parts.Count - count + i }, default, false, copies);
                seats[i].Symmetry = new Symmetry { Count = count, Joins = true, Core = CoreLine.Ship };
            }
            return seats;
        }

        private static ShipBlueprint Bare()
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != ShipClay.Hull);
            return ship;
        }

        // How much of the last part is hidden with it here.
        private static float Hidden(ShipBlueprint ship, Pose pose)
        {
            var (field, last) = (ShipClay.Build(ship), new PartSet());
            last.Add(field.Pieces.Length - 1);
            (field.Pieces.ElementAt(field.Pieces.Length - 1).Center, field.Pieces.ElementAt(field.Pieces.Length - 1).Rotation) = (pose.position, pose.rotation);
            return new SeatSearch(field, default).Hidden(field.Pieces.Length - 1, last, default).x;
        }

        // Turned like this about its centre of mass.
        private static Pose About(ShipPart part, Quaternion turn)
        {
            PartLibrary.TryFindStand(part.Id, out var stand);
            var arm = part.Rotation * (Vector3)stand.Mass;
            return new Pose(part.Position + arm - turn * arm, turn * part.Rotation);
        }

        private static int Add(ShipBlueprint ship, string id)
        {
            ship.Parts.Add(ShipLaunchTests.Part(id, Vector3.zero));
            return ship.Parts.Count - 1;
        }

        // In the hull as far as it may go, and then turned until that hides a little more.
        private static (ShipBlueprint Ship, HandSeat Seat, Held Held) Turned(string id)
        {
            var ship = Bare();
            var start = new Pose(new Vector3(0, -0.14f, 2.4f), Quaternion.identity);
            ship.Parts.Add(ShipLaunchTests.Part(id, start.position, start.rotation));
            var seat = Take(ship, 1);
            var held = seat.Push(seat.Stand(start), new Pose(new Vector3(0, -0.14f, 0), start.rotation));
            held = seat.Push(held, new Pose(held.Pose.position + 0.1f * Vector3.back, start.rotation));
            (ship.Parts[1].Position, ship.Parts[1].Rotation) = (held.Pose.position, held.Pose.rotation);
            seat = Take(ship, 1);
            for (var angle = 1; angle < 90 && Hidden(ship, held.Pose) < Seat.Most + 0.015f; angle++)
            {
                held = seat.Stand(About(ship.Parts[1], Quaternion.AngleAxis(angle, new Vector3(1, 1, 0).normalized)), true);
            }
            return (ship, seat, held);
        }

        // Alone, with all the others where they are.
        private static HandSeat Take(ShipBlueprint ship, int part)
        {
            new CarryCheck(ship, part).Finish(ship, out _, out var loose);
            return HandSeat.Of(ship, new List<int> { part }, ~default(PartSet), loose);
        }

        // On the far side of a tank that is gone since, so nothing holds it.
        private static (HandSeat Seat, Pose Pose) Left(string id)
        {
            var ship = Bare();
            var (at, turn) = (new float3(0, -0.14f, -3), Quaternion.identity);
            foreach (var stands in new[] { ShipClay.Tank, id })
            {
                PartLibrary.TryFindStand(stands, out var stand);
                var pose = new Footing { Clay = ShipClay.Build(ship) }.At(at, turn, stand);
                ship.Parts.Add(ShipLaunchTests.Part(stands, pose.position, pose.rotation));
                at.z = -5;
            }
            ship.Parts.RemoveAt(1);
            return (Take(ship, 1), new Pose(ship.Parts[1].Position, ship.Parts[1].Rotation));
        }

        // A view of the ship, and the places where a finger looks from.
        private readonly struct Eye
        {
            internal readonly float3 Middle;
            internal readonly float3 Sight;
            internal readonly float3 Right;
            private readonly float3 _up;

            internal Eye(float2 view)
            {
                var turn = quaternion.EulerZXY(math.radians(new float3(view, 0)));
                Middle = new float3(0, 0.26f, 0);
                (Sight, Right, _up) = (math.rotate(turn, math.forward()), math.rotate(turn, math.right()), math.rotate(turn, math.up()));
            }

            internal float3 At(float across, float up)
            {
                return Middle - 20 * Sight + across * Right + up * _up;
            }
        }
    }
}
