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
            var found = SpotSearch.TryFind(ShipBlueprintTests.Catalog(), id, ship, ShipBlueprintTests.Mochi(), out var pose);
            if (found)
            {
                ship.Parts.Add(ShipLaunchTests.Part(id, pose.position, pose.rotation));
            }
            return found;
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
