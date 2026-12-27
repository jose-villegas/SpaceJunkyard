using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    // Ships twice as long and wide as before, with beams to span the distance. Old designs stay as they were.
    public class LargerAreaTests
    {
        private static readonly Quaternion Across = Quaternion.Euler(0, 90, 0);

        // Price, then the fingerprints of the lighter and the whole mesh, as made before the area grew. Taken again when the
        // collector became a bucket and the holds crates, and when the bands of the holds got dips, which only changed the
        // shape of those parts.
        private static readonly Dictionary<string, (int Price, string Light, string Whole)> OldDesigns = new()
        {
            ["starter"] = (800, "68AF4CD7AE245E49", "2FC1201148EEEE2B"),
            ["full"] = (2150, "BFB32EFB7BA7D8F0", "EC3DFF03FE0F405E"),
            ["corners"] = (1875, "9DA3E1773C63CA1F", "B03F0C008BA43A48"),
            ["version 1"] = (800, "1E327CC2020B9084", "0CD3EFF25156E8AE"),
            ["many wings"] = (1650, "6B17FD1E431F55E4", "928C94FA89BE74DF")
        };

        // Two boosters far out on beams to each side and a large hold behind, with the wings above it.
        internal static ShipBlueprint Outrigger()
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Name = "Outrigger";
            ship.Parts.RemoveAll(part => part.Id is "drive.booster" or "hold.standard" or ShipClay.Wing);
            foreach (var (id, place, turn) in new[]
                     {
                         ("frame.beam", new Vector3(1.5f, -0.15f, 2.3f), Across), ("frame.beam", new Vector3(1.5f, -0.15f, -2.3f), Across),
                         ("drive.booster", new Vector3(2.1f, -0.15f, 4f), Quaternion.identity),
                         ("drive.booster", new Vector3(2.1f, -0.15f, -4f), Quaternion.identity),
                         ("frame.beam", new Vector3(3.1f, -0.2f, 0), Quaternion.identity),
                         // Across, so that both wings stand on it.
                         ("hold.large", new Vector3(5.1f, -0.2f, 0), Across)
                     })
            {
                ship.Parts.Add(ShipLaunchTests.Part(id, place, turn));
            }
            ship.Parts.AddRange(ShipLaunchTests.Wings(new Vector3(5.1f, 0.3f, 0)));
            return ship;
        }

        [Test]
        public void TheAreaIsTwiceAsLongAndAsWideAsBefore()
        {
            // Length along x, width along z, and the same height.
            Assert.AreEqual(new float3(5.6f, 2, 5.5f), ShipBlueprint.Reach);
            var catalog = ShipBlueprintTests.Catalog();
            foreach (var (place, fits) in new[]
                     {
                         (new Vector3(5.6f, 2, 5.5f), true), (new Vector3(-5.6f, -2, -5.5f), true), (new Vector3(5.61f, 0, 0), false),
                         (new Vector3(0, 0, -5.51f), false), (new Vector3(0, 2.01f, 0), false)
                     })
            {
                var ship = ShipBlueprintTests.Mochi();
                ship.Parts.Add(ShipLaunchTests.Part("frame.beam", place));
                Assert.AreEqual(fits, ship.TryDerive(catalog, out _, out var error), $"{place}: {error}");
            }
        }

        [Test]
        public void OldDesignsLookAndCostTheSame()
        {
            var designs = new Dictionary<string, ShipBlueprint>
            {
                ["starter"] = ShipBlueprintTests.Mochi(), ["full"] = BigShipTests.Full(), ["corners"] = ClayMeshTests.Corners(),
                ["version 1"] = ShipBlueprintTests.Harden(ShipBlueprintTests.Mochi()), ["many wings"] = BigShipTests.ManyWings()
            };
            var found = new List<string>();
            foreach (var (name, design) in designs)
            {
                var field = ShipClay.Build(design);
                var light = "";
                var whole = "";
                ClayMeshTests.WithLight(field, mesh => light = BigShipTests.Fingerprint(mesh));
                ClayMeshTests.WithWhole(field, mesh => whole = BigShipTests.Fingerprint(mesh));
                var price = ShipBlueprintTests.Derive(design).Price;
                if ((price, light, whole) != OldDesigns[name])
                {
                    found.Add($"[\"{name}\"] = ({price}, \"{light}\", \"{whole}\")");
                }
                // They also keep the station's own berth. Only parts at the very corners of the old area reach a little
                // farther than the full ship.
                if (name != "corners")
                {
                    Assert.AreEqual(3.5, StationBerth.Dock(3.5, ShipClay.FlightReach(field)), name);
                }
            }
            Assert.IsEmpty(found, string.Join(",\n", found));
        }

        [Test]
        public void BeamIsACheapBarWithFiveRaisedBands()
        {
            Assert.IsTrue(ShipBlueprintTests.Catalog().TryFind("frame.beam", out var beam));
            Assert.AreEqual(50, beam.Price);
            Assert.IsFalse(beam.Root);
            Assert.IsTrue(beam.HasJoin, "Soft or hard like any clay part");
            var adds = new ShipModule { Id = beam.Id, Price = beam.Price, Weight = beam.Weight, Kind = PartKind.Beam };
            Assert.AreEqual(JsonUtility.ToJson(adds), JsonUtility.ToJson(beam), "Nothing but its price, weight and kind");

            var part = ShipLaunchTests.Part("frame.beam", Vector3.zero);
            var field = ShipClay.Alone(part).Value;
            var bounds = ShipBlueprintTests.Measure(field);
            // 2.38 long and 0.4 across the bands.
            Assert.AreEqual(2.38f, bounds.size.x, 0.03f);
            Assert.AreEqual(0.4f, bounds.size.y, 0.03f);
            Assert.AreEqual(0.4f, bounds.size.z, 0.03f);
            for (var band = -2; band <= 2; band++)
            {
                var x = 0.55f * band;
                Assert.Less(field.Distance(new float3(x, 0.19f, 0)), 0, $"Band at {x}");
                Assert.Less(field.Distance(new float3(x, 0.14f, 0.14f)), 0, $"Square band at {x}");
                if (band < 2)
                {
                    // 0.3 thick between the bands.
                    var between = x + 0.275f;
                    Assert.Greater(field.Distance(new float3(between, 0.17f, 0)), 0, $"Between bands at {between}");
                    Assert.Less(field.Distance(new float3(between, 0.13f, 0)), 0, $"Bar at {between}");
                }
            }
            var piece = field.Pieces[0];
            Assert.Less(math.cmax(math.abs(new float3(1.19f, 0.2f, 0.2f) - piece.Size())), 1e-5f, "Its own box");
            Assert.AreEqual(1.19f, piece.Extent(new float3(1, 0, 0)), 1e-5f);
            Assert.LessOrEqual(math.cmax(piece.Size()), 1.37f, "Within the room the clay grid leaves around a part");
        }

        [Test]
        public void BeamsWearTheirOwnPaint()
        {
            var ship = Outrigger();
            var brushes = ClayBrushes.Create();
            try
            {
                var field = ShipClay.Build(ship);
                ClayBrushes.Write(brushes, field);
                var texels = brushes.GetPixelData<float4>(0);
                Assert.IsTrue(PartLibrary.TryFind(ShipClay.Wing, out var wing));
                for (var i = 0; i < field.Pieces.Length; i++)
                {
                    if (field.Pieces[i].Part == wing)
                    {
                        // Its foot is younger than these shapes.
                        continue;
                    }
                    // The shape row chooses the paint.
                    var shape = ShapeReference.Of(field.Pieces[i]);
                    Assert.AreEqual((float)shape, texels[2 * ClayField.MaxPieces + i].x, $"{shape}");
                }
            }
            finally
            {
                Object.DestroyImmediate(brushes);
            }
        }

        [Test]
        public void ShipsLargerThanBeforeBerthFartherOut()
        {
            Assert.AreEqual(3.5, StationBerth.Dock(3.5, 0));
            Assert.AreEqual(3.5, StationBerth.Dock(3.5, StationBerth.SnugReach));
            Assert.AreEqual(4.38, StationBerth.Dock(3.5, 2.38f), 1e-6);

            var outrigger = Outrigger();
            var reach = ShipClay.FlightReach(ShipClay.Build(outrigger));
            Assert.Greater(reach, StationBerth.SnugReach);
            var station = new Orbiter(44, 1);
            var dock = StationBerth.Dock(3.5, reach);
            Assert.AreEqual(1 + 3.5 / 44, new CargoBuyer { DockDistance = 3.5f }.Berth(station).CurrentAngle, 1e-9);
            Assert.AreEqual(1 + dock / 44, new CargoBuyer { DockDistance = 3.5f }.Berth(station, reach).CurrentAngle, 1e-6);
            Assert.AreEqual(1 + dock / 44, new FuelDepot { DockDistance = 3.5f }.Berth(station, reach).CurrentAngle, 1e-6);
            Assert.AreEqual(44, new FuelDepot { DockDistance = 3.5f }.Berth(station, reach).Radius);
            for (var i = 0; i < FirstTrip.Stations; i++)
            {
                var ahead = FirstTrip.Berth(i, reach).CurrentAngle - FirstTrip.Berth(i).CurrentAngle;
                Assert.AreEqual((dock - 3.5) / FirstTrip.RingRadius, ahead, 1e-6);
            }
            var specs = ShipBlueprintTests.Derive(outrigger);
            Assert.IsTrue(FirstTrip.CanFinish(specs, reach), "It finishes its first trip from the farther berths");
        }

        [Test]
        public void TappedPartsLookForRoomOnlyAroundTheHull()
        {
            var example = ShipBlueprintTests.Mochi();
            var full = BigShipTests.Full();
            while (full.Parts.Count < ShipBlueprint.MaxParts)
            {
                full.Parts.Add(ShipLaunchTests.Part("tank.standard", Vector3.zero));
            }
            Assert.AreEqual(ShipBlueprint.MaxParts, full.Parts.Count);
            Shipyard.FreeSpot(ShipBlueprintTests.Catalog(), "tank.standard", full, example, out var tried);
            Assert.AreEqual(0, tried, "A full ship has no room to look for");

            // Every good spot taken. The search covers the hull and a little around it, however large the area.
            var crowded = ShipBlueprintTests.Mochi();
            crowded.Parts.RemoveAll(part => part.Id != "hull.command");
            crowded.Parts.Add(ShipLaunchTests.Part("tank.standard", example.Parts.Find(part => part.Id == "tank.standard").Position));
            var spares = (Vector3[])typeof(Shipyard).GetField("SpareSpots", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            foreach (var spot in spares)
            {
                crowded.Parts.Add(ShipLaunchTests.Part("tank.standard", spot));
            }
            Assert.Less(crowded.Parts.Count, ShipBlueprint.MaxParts);
            var found = Shipyard.FreeSpot(ShipBlueprintTests.Catalog(), "tank.standard", crowded, example, out tried).position;
            Assert.LessOrEqual(tried, example.Parts.Count + spares.Length + 4000, "Hull box and margin, in steps of 0.25");
            Assert.Less(math.abs(ShipSolid.Hull.Distance(found)), 0.2f, $"{found} is on the hull");
            foreach (var part in crowded.Parts)
            {
                Assert.IsTrue(part.Id == "hull.command" || Vector3.Distance(part.Position, found) >= 0.5f, $"{found} is taken");
            }
        }

        [Test]
        public void SoftSeamsStayWithinTheOutlineThatTheViewFrames()
        {
            // Soft tanks in one place swell all round, two by a quarter of the blend, the most that one seam can, and
            // three farther still. Above and behind the hull, so the clay's far sides are theirs.
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != "hull.command");
            foreach (var (count, swell) in new[] { (2, 0.1f), (3, 0.16f) })
            {
                while (ship.Parts.Count <= count)
                {
                    ship.Parts.Add(ShipLaunchTests.Part("tank.standard", new Vector3(2.5f, 1, 0)));
                }
                var clay = ShipBlueprintTests.Measure(ShipClay.Build(ship));
                Assert.Greater(clay.max.x, 2.5f + 0.77f + swell, $"{count} swell");
                Assert.Greater(clay.max.y, 1 + 0.55f + swell, $"{count} swell up too");
                var outline = Shipyard.PartsInView(ship, Quaternion.identity);
                Assert.LessOrEqual(clay.max.x, outline.xMax + 0.01f, $"Right of {count}");
                Assert.LessOrEqual(clay.max.y - 0.26f, outline.yMax + 0.01f, $"Top of {count}");
            }
            // Hard parts never swell.
            foreach (var part in ship.Parts)
            {
                part.Join = ClayJoin.Hard;
            }
            Assert.AreEqual(2.5f + 0.77f, Shipyard.PartsInView(ship, Quaternion.identity).xMax, 1e-4f);
        }
    }
}
