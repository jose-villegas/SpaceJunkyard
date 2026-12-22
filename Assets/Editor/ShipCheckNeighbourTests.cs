using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    // The ship check compares a part only with the parts around it, and still reaches the same verdict as when it
    // compared every pair.
    public class ShipCheckNeighbourTests
    {
        private const uint Ships = 600;
        private static readonly string[] Modules =
            { "drive.booster", "tank.standard", "collector.scoop", "hold.standard", "hold.large", "solar.wings", "frame.beam" };

        // An equality test against the check as it was: loose parts, blocked wings and the work the wings took.
        [Test]
        public void EveryRandomShipGetsTheSameVerdictAsBefore()
        {
            var loose = 0;
            var blocked = 0;
            var beams = 0;
            for (var seed = 1u; seed <= Ships; seed++)
            {
                var ship = RandomShip(seed);
                var expected = ShipCheckReference.Run(ship);
                var inspection = default(ShipInspection);
                new ShipCheck(ship).Finish(ship, ref inspection);
                Assert.AreEqual(expected.Loose, Loose(inspection), $"Loose parts of ship {seed}");
                Assert.AreEqual(expected.Blocked, inspection.WingsBlocked, $"Wings of ship {seed}");
                Assert.AreEqual(expected.Work, inspection.Work, $"Wing work of ship {seed}");
                loose += expected.Loose.IsEmpty ? 0 : 1;
                blocked += expected.Blocked ? 1 : 0;
                beams += ship.Parts.Exists(part => part.Id == "frame.beam") ? 1 : 0;
            }
            TestContext.WriteLine($"{loose} ships with loose parts, {blocked} with blocked wings, {beams} with beams, of {Ships}");
            // Both verdicts must come up often enough to mean something.
            Assert.Greater(loose, Ships / 10);
            Assert.Less(loose, Ships * 9 / 10);
            Assert.Greater(blocked, Ships / 40);
            Assert.Greater(beams, Ships / 3);
        }

        // Beams turned every way, tanks on their raised bands and wings held through them, as PR #34 brought them.
        [Test]
        public void DesignsWithBeamsGetTheSameVerdictAsBefore()
        {
            foreach (var (name, ship) in LargerClayDesigns.All())
            {
                var expected = ShipCheckReference.Run(ship);
                var inspection = default(ShipInspection);
                new ShipCheck(ship).Finish(ship, ref inspection);
                TestContext.WriteLine($"{name}: loose {Convert(expected.Loose)}, blocked {expected.Blocked}, {inspection.Pairs} contact tests");
                Assert.AreEqual(expected.Loose, Loose(inspection), $"Loose parts of {name}");
                Assert.AreEqual(expected.Blocked, inspection.WingsBlocked, $"Wings of {name}");
                Assert.AreEqual(expected.Work, inspection.Work, $"Wing work of {name}");
            }
        }

        // Parts far apart are never compared, and no pair twice: the costly contact tests stay within the pairs that touch.
        [TestCase("tall mochi")]
        [TestCase("far from the hull")]
        public void OnlyNeighboursAreCompared(string name)
        {
            var ship = name == "far from the hull" ? Spread() : BigShipTests.Full();
            var field = ShipClay.Build(ship);
            var neighbours = 0;
            for (var i = 0; i < field.Pieces.Length; i++)
            {
                for (var j = i + 1; j < field.Pieces.Length; j++)
                {
                    var a = field.Pieces[i];
                    var b = field.Pieces[j];
                    var gap = math.cmax(math.abs(a.Center - b.Center) - a.Extents() - b.Extents());
                    neighbours += gap <= 0.5f ? 1 : 0;
                }
            }
            var inspection = default(ShipInspection);
            new ShipCheck(ship).Finish(ship, ref inspection);
            TestContext.WriteLine($"{name}: {inspection.Pairs} contact tests, {neighbours} neighbouring pairs, " +
                $"{field.Pieces.Length} pieces");
            // Each neighbouring pair once and each piece against the hull once. Each arm of a wing may also meet the hull
            // and every piece once; the far design has no wings, so for it this is exactly the pairs and the pieces.
            var arms = 2 * ship.Parts.FindAll(part => part.Id == ShipClay.Wings).Count;
            Assert.LessOrEqual(inspection.Pairs, neighbours + field.Pieces.Length + arms * (field.Pieces.Length + 1));
        }

        // Fifteen tanks in rows away from the hull, end to end along each row, so most of them are loose.
        private static ShipBlueprint Spread()
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != ShipClay.Hull);
            for (var i = 0; i < 15; i++)
            {
                var side = i % 2 == 0 ? 1 : -1;
                var part = ShipLaunchTests.Part("tank.standard", new Vector3(-2.6f + 1.3f * (i / 3), -1.6f + 1.6f * (i % 3), 2.6f * side));
                part.Join = i % 4 == 0 ? ClayJoin.Hard : ClayJoin.Soft;
                ship.Parts.Add(part);
            }
            return ship;
        }
        // Up to fifteen parts around the hull, some touching and some not, any join and blend, a few wings, beams. One ship in
        // four spreads over the larger area.
        internal static ShipBlueprint RandomShip(uint seed)
        {
            var random = new Unity.Mathematics.Random(seed * 7919);
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != ShipClay.Hull);
            ship.Blend = new[] { ShipBlueprint.SoftBlend, 0.2f, ShipBlueprint.MaxBlend, 0.1f }[random.NextInt(4)];
            var count = 2 + random.NextInt(14);
            var wide = random.NextInt(4) == 0;
            var wings = 0;
            for (var i = 0; i < count; i++)
            {
                var id = Modules[random.NextInt(Modules.Length)];
                if (id == ShipClay.Wings && wings++ >= 3)
                {
                    id = "tank.standard";
                }
                var reach = wide ? (float3)ShipBlueprint.Reach * 0.7f : new float3(2.8f, 2, 2.75f) * (random.NextFloat() < 0.7f ? 0.4f : 0.8f);
                var rotation = random.NextInt(3) == 0 ? (Quaternion)random.NextQuaternionRotation()
                    : Quaternion.Euler(0, 90 * random.NextInt(4), 90 * random.NextInt(2));
                var part = ShipLaunchTests.Part(id, random.NextFloat3(-reach, reach), rotation);
                part.Join = random.NextInt(3) == 0 ? ClayJoin.Hard : ClayJoin.Soft;
                ship.Parts.Add(part);
            }
            return ship;
        }

        private static string Convert(PartSet parts)
        {
            return System.Convert.ToString(parts.Mask, 2);
        }

        private static PartSet Loose(in ShipInspection inspection)
        {
            return inspection.Loose;
        }
    }
}
