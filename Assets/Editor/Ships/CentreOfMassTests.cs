using System.IO;
using NUnit.Framework;
using SpaceJunkyard.Tests.Yard.Checks;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Tests.Ships
{
    public class CentreOfMassTests
    {
        // Worked out by hand from the parts' places and weights: 7.6 t empty, 2 t of fuel and 2.4 t of cargo.
        [TestCase(0, 0, 0.040789, -0.146053)]
        [TestCase(0, 0.15, -0.009375, -0.301042)]
        [TestCase(24, 0, 0.535, -0.1446)]
        [TestCase(24, 0.15, 0.4125, -0.268833)]
        [TestCase(12, 0.075, 0.268367, -0.221224)]
        public void MochiBalancesWhereItsPartsAndLoadPutIt(int cells, double fuel, double x, double y)
        {
            AssertNear(new double3(x, y, 0), Of(ShipBlueprintTests.Mochi()).At(cells, fuel));
        }

        [Test]
        public void ALoadSpreadsOverEveryTankAndHold()
        {
            var ship = ShipBlueprintTests.Mochi();
            var before = Of(ship).At(0, 0);
            ship.Parts.Add(ShipLaunchTests.Part("tank.standard", new Vector3(-0.2f, -0.75f, 2)));
            ship.Parts.Add(ShipLaunchTests.Part("hold.large", new Vector3(2.1f, -0.14f, -3)));
            var centre = Of(ship);
            // The tank adds 0.4 t and the hold 1.4 t. Then half of 4 t of fuel, and 40 of 64 cells of 0.1 t.
            Assert.AreEqual((0.4 * 2 - 1.4 * 3) / 9.4, centre.At(0, 0).z, 1e-5);
            Assert.AreEqual((0.4 * 2 - 1.4 * 3 + 2 * 2) / 13.4, centre.At(0, 0.3).z, 1e-5);
            Assert.AreEqual((0.4 * 2 - 1.4 * 3 - 4 * 3) / 15.8, centre.At(64, 0).z, 1e-5);
            Assert.AreEqual(0, before.z, 1e-6);
        }

        [Test]
        public void AShipWithoutTankOrHoldStillHasACentre()
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != "hull.command");
            AssertNear(0, Of(ship).At(0, 0));
            AssertNear(0, Of(ship).At(5, 1));
        }

        [Test]
        public void APartTurnedOnTheSpotLeavesTheCentreWhereItIs()
        {
            var ship = ShipBlueprintTests.Mochi();
            var before = Of(ship);
            foreach (var part in ship.Parts)
            {
                part.Rotation = Quaternion.Euler(35, 80, -20) * part.Rotation;
                Assert.AreEqual(before.At(0, 0), Of(ship).At(0, 0), part.Id);
                Assert.AreEqual(before.At(24, 0.15), Of(ship).At(24, 0.15), part.Id);
            }
        }

        [Test]
        public void ASavedDesignBalancesInExactlyTheSamePlace()
        {
            var ship = ShipBlueprintTests.Mochi("hold.large");
            ship.Parts[1].Position = new Vector3(0.1f, -1f / 3, 2.7182817f);
            ship.Parts[1].Rotation = Quaternion.Euler(13.7f, -41.3f, 88.1f);
            var catalog = ShipBlueprintTests.Catalog();
            var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            try
            {
                Assert.IsTrue(ShipBlueprintFile.TrySave(path, ship, catalog, out var error), error);
                Assert.IsTrue(ShipBlueprintFile.TryLoad(path, catalog, out var loaded, out error), error);
                Assert.AreEqual(Of(ship).At(40, 0.15), Of(loaded).At(40, 0.15));
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static CentreOfMass Of(ShipBlueprint ship)
        {
            return CentreOfMass.Of(ship, ShipBlueprintTests.Catalog());
        }

        private static void AssertNear(double3 expected, double3 actual)
        {
            Assert.Less(math.cmax(math.abs(expected - actual)), 1e-5, $"{expected} against {actual}");
        }
    }
}
