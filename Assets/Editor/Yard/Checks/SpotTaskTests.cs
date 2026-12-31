using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Yard.Checks;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.World.Ships;
using UnityEngine;

namespace SpaceJunkyard.Tests.Yard.Checks
{
    // The workers find just the place that the search finds alone.
    public class SpotTaskTests
    {
        // Until there is no room, with a balance to keep and without.
        [TestCase("hold.standard", 1, true)]
        [TestCase("hold.standard", 2, false)]
        [TestCase("hold.large", 1, true)]
        [TestCase("drive.booster", 4, false)]
        public void OnManyCoresATapEndsAtTheSamePlace(string id, int count, bool mochi)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => !mochi && part.Id != ShipClay.Hull);
            for (var found = true; found;)
            {
                var alone = SpotSearch.Find(ShipBlueprintTests.Catalog(), id, ship, ShipBlueprintTests.Mochi(), count);
                var spot = Run(ship, id, count);
                var step = $"{ship.Parts.Count} parts";
                Assert.AreEqual((alone.Found, alone.Tried), (spot.Found, spot.Tried), step);
                found = spot.Found;
                if (found)
                {
                    Assert.AreEqual(alone.Pose, spot.Pose, step);
                    Assert.IsTrue(alone.Copies == spot.Copies, step);
                    Add(ship, id, spot);
                }
            }
        }

        [Test]
        public void AShipWithTheMostPartsHasNoRoom()
        {
            var ship = ShipBlueprintTests.Mochi();
            while (ship.Parts.Count < ShipBlueprint.MaxParts)
            {
                ship.Parts.Add(ShipLaunchTests.Part(ShipClay.Tank, new Vector3(4, 0, 4)));
            }
            Assert.IsFalse(Run(ship, ShipClay.Tank, 1).Found);
        }

        [Test]
        public void ASearchThatNobodyWantsAnyMoreIsForgotten()
        {
            var task = Start(ShipBlueprintTests.Mochi(), "hold.large", 1);
            Assert.IsTrue(task.Running);
            task.Dispose();
            Assert.IsFalse(task.Running || task.Done);
            task.Dispose();
        }

        private static SpotSearch.Spot Run(ShipBlueprint ship, string id, int count)
        {
            var task = Start(ship, id, count);
            return task.Finish();
        }

        private static SpotTask Start(ShipBlueprint ship, string id, int count)
        {
            return new SpotTask(ShipBlueprintTests.Catalog(), id, ship, ShipBlueprintTests.Mochi(), count);
        }

        private static void Add(ShipBlueprint ship, string id, in SpotSearch.Spot spot)
        {
            ship.Parts.Add(ShipLaunchTests.Part(id, spot.Pose.position, spot.Pose.rotation));
            foreach (var copy in spot.Copies)
            {
                ship.Parts.Add(ShipLaunchTests.Part(id, copy.position, copy.rotation));
            }
        }
    }
}
