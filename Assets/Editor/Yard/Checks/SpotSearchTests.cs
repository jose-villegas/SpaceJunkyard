using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Yard.Checks;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using UnityEngine;

namespace SpaceJunkyard.Tests.Yard.Checks
{
    // A tap on the tray only ever puts a part where it may stay, or says that there is no room.
    public class SpotSearchTests
    {
        private static readonly string[] Ids =
        {
            ShipClay.Booster, ShipClay.Tank, "collector.scoop", "hold.standard", "hold.large", "frame.beam", ShipClay.Wing
        };

        [Test]
        public void EveryTappedPartMayStayUntilThereIsNoRoom([ValueSource(nameof(Ids))] string id, [Values(false, true)] bool mochi)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => !mochi && part.Id != ShipClay.Hull);
            var before = ship.Parts.Count;
            while (Tap(ship, id))
            {
                AssertLastMayStay(ship);
            }
            // Mochi takes one or two more of the largest, and no more wings than can unfold.
            Assert.GreaterOrEqual(ship.Parts.Count - before, id == ShipClay.Wing ? 0 : mochi ? 2 : 6);
        }

        [Test]
        public void ManyDifferentPartsFindRoom()
        {
            var ship = ShipBlueprintTests.Mochi();
            for (var i = 0; i < 12; i++)
            {
                var id = i % 2 == 0 ? ShipClay.Tank : ShipClay.Booster;
                Assert.IsTrue(Tap(ship, id), $"{i}");
                AssertLastMayStay(ship);
            }
        }

        // The loose tank is just beside one of the usual spots, where a hard part reaches it but not the hull.
        [Test]
        public void ATappedPartNeverHangsOnALooseOne([ValueSource(nameof(Ids))] string id, [Values] bool hard)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != ShipClay.Hull);
            ship.Join = hard ? ClayJoin.Hard : ClayJoin.Soft;
            ship.Parts.Add(ShipLaunchTests.Part(ShipClay.Tank, new Vector3(0.55f, -0.13f, 2.4f)));
            ship.Parts[1].Join = ship.Join;
            Assert.AreEqual(0b10u, ShipLaunchTests.Inspect(ship).Loose.Mask);
            for (var i = 0; i < 6; i++)
            {
                Assert.IsTrue(Tap(ship, id), $"{i}");
                Assert.IsFalse(ShipLaunchTests.Inspect(ship).Loose.Contains(ship.Parts.Count - 1), $"{i} at {ship.Parts[^1].Position}");
            }
        }

        [Test]
        public void AFullShipHasNoRoom()
        {
            var ship = ShipBlueprintTests.Mochi();
            while (ship.Parts.Count < ShipBlueprint.MaxParts)
            {
                ship.Parts.Add(ShipLaunchTests.Part(ShipClay.Tank, new Vector3(4, 0, 4)));
            }
            Assert.IsFalse(Tap(ship, ShipClay.Tank));
        }

        // What a tap costs goes with the places that it looks at.
        [Test]
        public void ATapLooksAtFewPlacesAndNeverAtMoreThanTheHullHas()
        {
            var ship = ShipBlueprintTests.Mochi();
            foreach (var id in Ids)
            {
                Assert.LessOrEqual(Find(ship, id).Tried, 20, id);
            }
            var hull = 0;
            for (var cell = 0; SpotSearch.OnHull(ref cell, out _);)
            {
                hull++;
            }
            while (Tap(ship, ShipClay.Booster))
            {
            }
            var last = Find(ship, ShipClay.Booster);
            Assert.IsFalse(last.Found);
            Assert.Greater(last.Tried, 2 * hull, "No place is left out, neither at first nor on the closer look");
            Assert.LessOrEqual(last.Tried, 2 * (hull + 20));
            Assert.Less(hull, 600, "Only around the hull");
        }

        [Test]
        public void CopiesOfEveryPartFindRoomTogether([ValueSource(nameof(Ids))] string id, [Values(2, 3, 4, 6)] int count)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != ShipClay.Hull);
            Assert.IsTrue(Tap(ship, id, count));
            Assert.AreEqual(1 + count, ship.Parts.Count);
            var (field, bodies, all) = (ShipClay.Build(ship), new FixedList512Bytes<PartSet>(), new PartSet());
            for (var i = 0; i < field.Pieces.Length; i++)
            {
                var body = new PartSet();
                body.Add(i);
                all.Add(i);
                bodies.Add(body);
            }
            Assert.IsTrue(Seat.Check(field, ~all, bodies).Valid);
            // All of them or none.
            while (ship.Parts.Count + count <= ShipBlueprint.MaxParts)
            {
                ship.Parts.Add(ShipLaunchTests.Part(ShipClay.Tank, new Vector3(4, 0, 4)));
            }
            Assert.IsFalse(Tap(ship, id, count));
        }

        // The last hold that Mochi has room for takes more corrections than a quick try makes.
        [Test]
        public void ATapNeverRefusesWhatTheFullSearchFindsAPlaceFor()
        {
            var ship = ShipBlueprintTests.Mochi();
            while (Tap(ship, "hold.standard"))
            {
            }
            var full = SpotSearch.Find(ShipBlueprintTests.Catalog(), "hold.standard", ship, ShipBlueprintTests.Mochi(), hasty: false);
            Assert.IsFalse(full.Found, $"{ship.Parts.Count} parts, {full.Pose.position}");
        }

        [Test]
        public void EveryPairIsEvenUntilThereIsNoRoom([ValueSource(nameof(Ids))] string id, [Values] bool mochi)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => !mochi && part.Id != ShipClay.Hull);
            for (var spot = Find(ship, id, 2); spot.Found; spot = Find(ship, id, 2))
            {
                Assert.AreEqual(1, spot.Copies.Length, $"{ship.Parts.Count}");
                var (one, other) = (spot.Pose.position, spot.Copies[0].position);
                Assert.Less(Vector3.Distance(one, new Vector3(other.x, other.y, -other.z)), 0.001f, $"{ship.Parts.Count}: {one} and {other}");
                ship.Parts.Add(ShipLaunchTests.Part(id, one, spot.Pose.rotation));
                ship.Parts.Add(ShipLaunchTests.Part(id, other, spot.Copies[0].rotation));
                AssertLastMayStay(ship, 2);
            }
        }

        // Where the second one lies on the first, all of its parts do.
        [Test]
        public void ASecondRingIsAsEvenAsTheFirst([ValueSource(nameof(Ids))] string id)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != ShipClay.Hull);
            for (var ring = 0; ring < 2; ring++)
            {
                Assert.IsTrue(Tap(ship, id, 4));
                var (right, left) = (ship.Parts[^4].Position, ship.Parts[^3].Position);
                Assert.Less(Vector3.Distance(right, new Vector3(left.x, left.y, -left.z)), 0.05f, $"{ring}: {right} and {left}");
            }
        }

        // Alone an engine pushes from the tail, also behind a hold, but never into the flame of another one.
        [Test]
        public void OneBoosterGoesBehindTheShip([Values] bool hold)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != ShipClay.Hull && !(hold && part.Id == "hold.standard"));
            Assert.IsTrue(Tap(ship, ShipClay.Booster));
            Assert.AreEqual(0, ship.Parts[^1].Position.z, 0.01f);
            Assert.Greater(ship.Parts[^1].Position.x, hold ? 3.7f : 3);
            Assert.IsTrue(Tap(ship, ShipClay.Booster));
            Assert.Less(ship.Parts[^1].Position.x, 2);
        }

        // Tapped together in its own order, Mochi's engines, collector and hold stand as they do on Mochi.
        [Test]
        public void MochisPartsLandWhereMochiHasThem()
        {
            var mochi = ShipBlueprintTests.Mochi();
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != ShipClay.Hull);
            foreach (var part in mochi.Parts)
            {
                if (part.Id is not (ShipClay.Booster or "collector.scoop" or "hold.standard"))
                {
                    continue;
                }
                if (part.Id == ShipClay.Booster && ship.Parts.Exists(other => other.Id == part.Id))
                {
                    // It came with the first one.
                    continue;
                }
                Assert.IsTrue(Tap(ship, part.Id, part.Id == ShipClay.Booster ? 2 : 1));
                if (part.Id == ShipClay.Booster)
                {
                    var other = mochi.Parts.FindLast(booster => booster.Id == part.Id);
                    Assert.Less(Vector3.Distance(other.Position, ship.Parts[^1].Position), 0.01f);
                    ship.Parts.Reverse(ship.Parts.Count - 2, 2);
                }
                Assert.Less(Vector3.Distance(part.Position, ship.Parts[^1].Position), 0.01f, part.Id);
                Assert.Less(Quaternion.Angle(part.Rotation, ship.Parts[^1].Rotation), 0.1f, part.Id);
            }
        }

        private static bool Tap(ShipBlueprint ship, string id, int count = 1)
        {
            var spot = Find(ship, id, count);
            for (var i = 0; i < count && spot.Found; i++)
            {
                var pose = i == 0 ? spot.Pose : spot.Copies[i - 1];
                ship.Parts.Add(ShipLaunchTests.Part(id, pose.position, pose.rotation));
                ship.Parts[^1].Join = ship.Join;
            }
            return spot.Found;
        }

        private static SpotSearch.Spot Find(ShipBlueprint ship, string id, int count = 1)
        {
            return SpotSearch.Find(ShipBlueprintTests.Catalog(), id, ship, ShipBlueprintTests.Mochi(), count);
        }

        private static void AssertLastMayStay(ShipBlueprint ship, int count = 1)
        {
            var (field, last, bodies) = (ShipClay.Build(ship), new PartSet(), new FixedList512Bytes<PartSet>());
            for (var i = 1; i <= count; i++)
            {
                var body = new PartSet();
                body.Add(field.Pieces.Length - i);
                last |= body;
                bodies.Add(body);
            }
            Assert.IsTrue(Seat.Check(field, ~last, bodies).Valid, $"{ship.Parts[^1].Id} {ship.Parts.Count} at {ship.Parts[^1].Position}");
        }
    }
}
