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
            var steps = 0;
            for (var seed = 1u; seed <= Ships; seed++)
            {
                var ship = RandomShip(seed);
                var expected = ShipCheckReference.Run(ship);
                var inspection = default(ShipInspection);
                new ShipCheck(ship, ShipBlueprintTests.Catalog()).Finish(ship, ref inspection);
                Assert.AreEqual(expected.Loose, Loose(inspection), $"Loose parts of ship {seed}");
                Assert.AreEqual(expected.Blocked, inspection.WingsBlocked, $"Wings of ship {seed}");
                Assert.AreEqual(expected.Work, inspection.Work, $"Wing work of ship {seed}");
                Assert.AreEqual(0, inspection.Contacts.Undecided, $"Undecided contacts of ship {seed}");
                steps += inspection.Contacts.Steps;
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
            // The count of undecided contacts means nothing if the counts get lost on the way.
            Assert.Greater(steps, Ships);
        }

        // A part is only compared with the hull, the deck or the fin if their boxes come close, so no part of these may
        // stick out. The box that wings stay clear of ends 0.05 short of the deck.
        [Test]
        public void TheirBoxesHoldTheHullTheDeckAndTheFin()
        {
            foreach (var (name, solid) in new[] { ("Hull", ShipSolid.Hull), ("Deck", ShipSolid.Deck), ("Fin", ShipSolid.Fin) })
            {
                var random = new Unity.Mathematics.Random(30);
                var extents = solid.Extents();
                var farthest = float3.zero;
                for (var i = 0; i < 200000; i++)
                {
                    // On a face of the box a little larger than the solid's, then straight in to the surface.
                    var face = i % 3;
                    var offset = random.NextFloat3(-1.1f, 1.1f) * extents;
                    offset[face] = (i % 2 == 0 ? 1.1f : -1.1f) * extents[face];
                    var way = float3.zero;
                    way[face] = -math.sign(offset[face]);
                    for (var step = 0; step < 60 && math.dot(offset, way) < 0; step++)
                    {
                        var gap = solid.Distance(solid.Piece.Center + offset);
                        if (gap < 0.0001f)
                        {
                            farthest = math.max(farthest, math.abs(offset));
                            break;
                        }
                        offset += gap * way;
                    }
                }
                TestContext.WriteLine($"{name}: reaches {farthest} within {extents}");
                Assert.IsTrue(math.all(farthest <= extents + 0.0002f), $"{name} reaches {farthest}, but its box {extents}");
                Assert.IsTrue(math.all(farthest > 0.9f * extents), $"{name} reaches only {farthest} of its box {extents}");
            }
        }

        // Beams turned every way, tanks on their raised bands and wings held through them, as PR #34 brought them.
        [Test]
        public void DesignsWithBeamsGetTheSameVerdictAsBefore()
        {
            foreach (var (name, ship) in LargerClayDesigns.All())
            {
                AssertSameVerdict(name, ship);
            }
        }

        // As many parts as a ship may have: a frame, clusters clear of the hull, modules crowded between wings, parts
        // anywhere, and one that may launch.
        [Test]
        public void ShipsOfTheMostPartsGetTheSameVerdictAsBefore()
        {
            foreach (var (name, ship) in new[]
                     {
                         ("frame", BigShipTests.Frame()), ("clusters", BigShipTests.Clusters()),
                         ("crowded wings", BigShipTests.CrowdedWings()), ("loaded", BigShipTests.Loaded()),
                         ("scattered 1", BigShipTests.Scattered(1, parts: ShipBlueprint.MaxParts)),
                         ("scattered 2", BigShipTests.Scattered(2, parts: ShipBlueprint.MaxParts))
                     })
            {
                Assert.AreEqual(ShipBlueprint.MaxParts, ship.Parts.Count, name);
                AssertSameVerdict(name, ship);
            }
        }

        private static void AssertSameVerdict(string name, ShipBlueprint ship)
        {
            var expected = ShipCheckReference.Run(ship);
            var inspection = default(ShipInspection);
            new ShipCheck(ship, ShipBlueprintTests.Catalog()).Finish(ship, ref inspection);
            TestContext.WriteLine($"{name}: loose {expected.Loose}, blocked {expected.Blocked}, {inspection.Pairs} contact tests");
            Assert.AreEqual(expected.Loose, Loose(inspection), $"Loose parts of {name}");
            Assert.AreEqual(expected.Blocked, inspection.WingsBlocked, $"Wings of {name}");
            Assert.AreEqual(expected.Work, inspection.Work, $"Wing work of {name}");
        }

        // Once some wings are found blocked, the tasks after them have nothing to add and end at once. The verdict and the
        // work counted stay those of one thread that stops at the first.
        [TestCase(15, 100000)]
        [TestCase(127, 1000000)]
        public void BlockedWingsEndTheSearch(int count, int most)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != ShipClay.Hull);
            for (var i = 0; i < count; i++)
            {
                ship.Parts.Add(ShipLaunchTests.Part(ShipClay.Wings, new Vector3(-5.6f + 11.2f * i / (count - 1), 0.4f, 0)));
            }
            var expected = ShipCheckReference.Run(ship);
            Assert.IsTrue(expected.Blocked);
            var check = new ShipCheck(ship, ShipBlueprintTests.Catalog());
            var done = Done(check);
            var inspection = default(ShipInspection);
            check.Finish(ship, ref inspection);
            TestContext.WriteLine($"{count} wings: {inspection.Work} calculations counted, {done} done");
            Assert.IsTrue(inspection.WingsBlocked);
            Assert.AreEqual(expected.Work, inspection.Work);
            Assert.Less(done, most);
        }

        // Every calculation of the wings' tasks, those after the first blocked one included.
        private static long Done(object check)
        {
            const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            ((Unity.Jobs.JobHandle)typeof(ShipCheck).GetField("_job", hidden).GetValue(check)).Complete();
            var done = 0L;
            foreach (var task in (Unity.Collections.NativeArray<int2>)typeof(ShipCheck).GetField("_wings", hidden).GetValue(check))
            {
                done += task.y;
            }
            return done;
        }

        // Parts far apart are never compared, and no pair twice: the costly contact tests stay within the pairs that touch.
        [TestCase("tall mochi")]
        [TestCase("far from the hull")]
        public void OnlyNeighboursAreCompared(string name)
        {
            var ship = name == "far from the hull" ? Spread() : BigShipTests.Full();
            var field = ShipClay.Build(ship);
            var neighbours = Neighbours(field);
            var inspection = default(ShipInspection);
            new ShipCheck(ship, ShipBlueprintTests.Catalog()).Finish(ship, ref inspection);
            TestContext.WriteLine($"{name}: {inspection.Pairs} contact tests, {neighbours} neighbouring pairs, " +
                $"{field.Pieces.Length} pieces");
            // Each neighbouring pair once and each piece against the hull once. Each arm of a wing may also meet the hull
            // and every piece once; the far design has no wings, so for it this is exactly the pairs and the pieces.
            var arms = 2 * ship.Parts.FindAll(part => part.Id == ShipClay.Wings).Count;
            Assert.LessOrEqual(inspection.Pairs, neighbours + field.Pieces.Length + arms * (field.Pieces.Length + 1));
        }

        // Pairs near enough to each other to be compared.
        internal static int Neighbours(in ClayField field)
        {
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
            return neighbours;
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

        private static PartSet Loose(in ShipInspection inspection)
        {
            return inspection.Loose;
        }
    }
}
