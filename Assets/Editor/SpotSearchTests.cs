using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using UnityEngine;

namespace SpaceJunkyard.Tests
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
            Assert.Greater(last.Tried, hull, "No place is left out");
            Assert.LessOrEqual(last.Tried, hull + 20);
            Assert.Less(hull, 600, "Only around the hull");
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
                Assert.IsTrue(Tap(ship, part.Id));
                Assert.Less(Vector3.Distance(part.Position, ship.Parts[^1].Position), 0.01f, part.Id);
                Assert.Less(Quaternion.Angle(part.Rotation, ship.Parts[^1].Rotation), 0.1f, part.Id);
            }
        }

        private static bool Tap(ShipBlueprint ship, string id)
        {
            var spot = Find(ship, id);
            if (spot.Found)
            {
                ship.Parts.Add(ShipLaunchTests.Part(id, spot.Pose.position, spot.Pose.rotation));
                ship.Parts[^1].Join = ship.Join;
            }
            return spot.Found;
        }

        private static SpotSearch.Spot Find(ShipBlueprint ship, string id)
        {
            return SpotSearch.Find(ShipBlueprintTests.Catalog(), id, ship, ShipBlueprintTests.Mochi());
        }

        private static void AssertLastMayStay(ShipBlueprint ship)
        {
            var field = ShipClay.Build(ship);
            var last = new PartSet();
            last.Add(field.Pieces.Length - 1);
            var bodies = new FixedList512Bytes<PartSet>();
            bodies.Add(last);
            Assert.IsTrue(Seat.Check(field, ~last, bodies).Valid, $"{ship.Parts[^1].Id} {ship.Parts.Count} at {ship.Parts[^1].Position}");
        }
    }
}
