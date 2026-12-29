using System.Collections.Generic;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Tests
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
                    Assert.IsTrue((check.Outside | check.TooDeep).IsEmpty, $"{across}, {up}");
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
                var stay = HandStay.New(held);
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

        private static ShipBlueprint Bare()
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != ShipClay.Hull);
            return ship;
        }

        private static int Add(ShipBlueprint ship, string id)
        {
            ship.Parts.Add(ShipLaunchTests.Part(id, Vector3.zero));
            return ship.Parts.Count - 1;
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
