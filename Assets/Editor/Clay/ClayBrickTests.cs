using System.Collections.Generic;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.Tests.Yard.Checks;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Tests.Clay
{
    // The surface keeps what it built between edits and redoes only the bricks of samples that an edit reaches.
    public class ClayBrickTests
    {
        private static readonly string[] Modules =
            { "drive.booster", "tank.standard", "collector.scoop", "hold.standard", "hold.large" };

        // Moving, turning, adding, removing and rejoining parts on one surface always gives exactly what a fresh surface
        // gives for the same design, both the whole surface and the lighter one. An equality test: it holds whether or
        // not anything is kept between edits.
        [Test]
        public void AnyRunOfEditsEndsWithTheSameClayAsAFreshStart()
        {
            var random = new Unity.Mathematics.Random(7);
            var ship = BigShipTests.Full();
            var surface = new ClaySurface();
            var mesh = new Mesh();
            var added = 0;
            var removed = 0;
            try
            {
                for (var edit = 0; edit < 45; edit++)
                {
                    var parts = ship.Parts;
                    var index = 1 + random.NextInt(parts.Count - 1);
                    switch (edit % 5)
                    {
                        case 0:
                        case 1:
                            parts[index].Position += (Vector3)random.NextFloat3(-0.3f, 0.3f);
                            parts[index].Position = math.clamp((float3)parts[index].Position, -ShipBlueprint.Reach, ShipBlueprint.Reach);
                            break;
                        case 2:
                            parts[index].Rotation = random.NextQuaternionRotation();
                            break;
                        case 3:
                            parts[index].Join = parts[index].Join == ClayJoin.Soft ? ClayJoin.Hard : ClayJoin.Soft;
                            break;
                        default:
                            // Removes and adds in turn, so the list both shrinks and grows again.
                            if (edit / 5 % 2 == 0 && parts.Count > 8 || parts.Count >= ShipBlueprintTests.OldMaxParts)
                            {
                                parts.RemoveAt(index);
                                removed++;
                            }
                            else
                            {
                                var part = ShipLaunchTests.Part(Modules[random.NextInt(Modules.Length)], random.NextFloat3(-2, 2),
                                    random.NextQuaternionRotation());
                                part.Join = random.NextBool() ? ClayJoin.Hard : ClayJoin.Soft;
                                parts.Insert(index, part);
                                added++;
                            }
                            break;
                    }
                    ship.Blend = edit == 30 ? 0.2f : ship.Blend;
                    AssertFresh(surface, mesh, ShipClay.Build(ship), $"Edit {edit}");
                }
            }
            finally
            {
                surface.Dispose();
                Object.DestroyImmediate(mesh);
            }
            Assert.Greater(added, 2);
            Assert.Greater(removed, 2);
        }

        // Taking a part away frees the bricks around it and moves every later piece one place down, which changes who
        // paints the clay everywhere. Putting a part back takes freed bricks again instead of new ones.
        [Test]
        public void RemovingAndRestoringPartsReusesBricksAndRepaints()
        {
            var ship = BigShipTests.Full();
            var surface = new ClaySurface();
            var mesh = new Mesh();
            try
            {
                AssertFresh(surface, mesh, ShipClay.Build(ship), "Start");
                var slots = 0;
                for (var round = 0; round < 3; round++)
                {
                    var active = surface.ActiveBricks;
                    // An early part, so every piece after it changes place, and a far one, so whole bricks go.
                    var early = ship.Parts[2];
                    var far = ship.Parts[^1];
                    ship.Parts.RemoveAt(ship.Parts.Count - 1);
                    ship.Parts.RemoveAt(2);
                    AssertFresh(surface, mesh, ShipClay.Build(ship), $"Removed, round {round}");
                    Assert.Less(surface.ActiveBricks, active, "The far part's bricks are freed");
                    ship.Parts.Insert(2, early);
                    ship.Parts.Add(far);
                    AssertFresh(surface, mesh, ShipClay.Build(ship), $"Restored, round {round}");
                    // The first round may still take a few new bricks; after that the freed ones are always enough.
                    if (round > 0)
                    {
                        Assert.AreEqual(slots, Slots(surface), $"Bricks reused, round {round}");
                    }
                    slots = Slots(surface);
                }
            }
            finally
            {
                surface.Dispose();
                Object.DestroyImmediate(mesh);
            }
        }

        // The kept surface shows the same whole and lighter clay as a surface that starts from nothing.
        private static void AssertFresh(ClaySurface surface, Mesh mesh, in ClayField field, string step)
        {
            surface.Finish(mesh, field, true);
            var light = ClayGoldenTests.Hash(mesh);
            var whole = WholeOf(surface);
            var fresh = ClayGoldenTests.Hashes(field);
            Assert.AreEqual(fresh.Whole, whole, $"{step}: whole surface");
            Assert.AreEqual(fresh.Light, light, $"{step}: lighter mesh");
        }

        // Every slot the bricks ever took, in use or free.
        private static int Slots(ClaySurface surface)
        {
            return ShipBlueprintTests.Kept<NativeList<int3>>(surface, "_places").Length;
        }

        // The whole surface shown while a part is held also matches a fresh one after every step of a drag.
        [Test]
        public void EveryStepOfADragShowsTheSameWholeSurfaceAsAFreshStart()
        {
            var ship = BigShipTests.Full();
            var surface = new ClaySurface();
            var mesh = new Mesh();
            try
            {
                for (var step = 0; step <= 12; step++)
                {
                    ship.Parts[3].Position = new Vector3(-1.35f + 0.1f * step, -0.2f, 1.6f - 0.05f * step);
                    var field = ShipClay.Build(ship);
                    var dirty = surface.Update(mesh, field, true, float.PositiveInfinity);
                    surface.Finish(mesh, field, dirty);
                    var held = WholeOf(surface);
                    Assert.AreEqual(ClayGoldenTests.Whole(field), held, $"Step {step}");
                }
            }
            finally
            {
                surface.Dispose();
                Object.DestroyImmediate(mesh);
            }
        }

        // The same among as many parts as a ship may hold, crowded or spread out, where most of each brick keeps its samples
        // and vertices. The part goes out and comes back, and jumps once, so blocks lose their surface and get it again.
        [TestCase("wings", 40)]
        [TestCase("wings", 90)]
        [TestCase("clusters", 64)]
        [TestCase("frame", 100)]
        public void DraggingAPartOfAFullShipKeepsNothingThatChanged(string name, int index)
        {
            var ship = name switch
            {
                "wings" => BigShipTests.CrowdedWings(),
                "clusters" => BigShipTests.Clusters(),
                _ => BigShipTests.Frame()
            };
            Assert.AreEqual(ShipBlueprint.MaxParts, ship.Parts.Count);
            var part = ship.Parts[index];
            var start = part.Position;
            // Towards the middle, so that the jump stays within the workspace.
            var way = new Vector3(start.x > 0 ? -1 : 1, 0, start.z > 0 ? -0.5f : 0.5f);
            var surface = new ClaySurface();
            var mesh = new Mesh();
            // From a fresh start, once for each place: the part comes back to most of them.
            var fresh = new Dictionary<float, string>();
            try
            {
                foreach (var along in new[] { 0, 0.05f, 0.1f, 0.15f, 0.1f, 0.05f, 0, 0.9f, 0 })
                {
                    part.Position = start + along * way;
                    var field = ShipClay.Build(ship);
                    var dirty = surface.Update(mesh, field, true, float.PositiveInfinity);
                    surface.Finish(mesh, field, dirty);
                    if (!fresh.ContainsKey(along))
                    {
                        fresh[along] = ClayGoldenTests.Whole(field);
                    }
                    Assert.AreEqual(fresh[along], WholeOf(surface), $"{along} along");
                }
            }
            finally
            {
                surface.Dispose();
                Object.DestroyImmediate(mesh);
            }
        }

        // A beam turned where it stands, and parts that become another shape in place, both while held and let go, end
        // like a fresh start. Only the pieces' shapes and turns change, never where they are.
        [Test]
        public void TurningBeamsAndChangingShapesInPlaceEndLikeAFreshStart()
        {
            var ship = BigShipTests.Full();
            var surface = new ClaySurface();
            var mesh = new Mesh();
            var steps = new (int Part, string Id, Quaternion Turn, ClayJoin Join)[]
            {
                (2, "frame.beam", Quaternion.identity, ClayJoin.Soft), (2, "frame.beam", Quaternion.Euler(0, 90, 0), ClayJoin.Soft),
                (2, "frame.beam", Quaternion.Euler(20, 45, 70), ClayJoin.Soft), (5, "frame.beam", Quaternion.identity, ClayJoin.Hard),
                (5, "frame.beam", Quaternion.Euler(0, 0, 90), ClayJoin.Hard), (2, "drive.booster", Quaternion.Euler(20, 45, 70), ClayJoin.Soft),
                (5, "tank.standard", Quaternion.Euler(0, 0, 90), ClayJoin.Soft), (9, "frame.beam", Quaternion.Euler(0, 37, 52), ClayJoin.Soft)
            };
            try
            {
                surface.Finish(mesh, ShipClay.Build(ship), true);
                for (var step = 0; step < steps.Length; step++)
                {
                    var part = ship.Parts[steps[step].Part];
                    part.Id = steps[step].Id;
                    part.Rotation = steps[step].Turn;
                    part.Join = steps[step].Join;
                    var field = ShipClay.Build(ship);
                    if (step % 2 == 0)
                    {
                        var dirty = surface.Update(mesh, field, true, float.PositiveInfinity);
                        surface.Finish(mesh, field, dirty);
                        Assert.AreEqual(ClayGoldenTests.Whole(field), WholeOf(surface), $"Held, step {step}");
                    }
                    AssertFresh(surface, mesh, field, $"Step {step}");
                }
            }
            finally
            {
                surface.Dispose();
                Object.DestroyImmediate(mesh);
            }
        }

        // One small drag step of a part near the middle of a full ship leaves most of the clay as it was.
        [TestCase(3)]
        [TestCase(8)]
        [TestCase(14)]
        public void ANudgeRemeshesOnlyTheBricksAroundThePart(int index)
        {
            var ship = BigShipTests.Full();
            var surface = new ClaySurface();
            var mesh = new Mesh();
            try
            {
                surface.Finish(mesh, ShipClay.Build(ship), true);
                Assert.AreEqual(surface.ActiveBricks, surface.MeshedBricks, "A first build meshes every brick");
                ship.Parts[index].Position += new Vector3(0.25f, 0, 0);
                surface.Finish(mesh, ShipClay.Build(ship), true);
                TestContext.WriteLine($"{surface.MeshedBricks} of {surface.ActiveBricks} bricks meshed again");
                Assert.Greater(surface.MeshedBricks, 0);
                Assert.Less(surface.MeshedBricks, 0.4f * surface.ActiveBricks, "Only the bricks the part reaches");
            }
            finally
            {
                surface.Dispose();
                Object.DestroyImmediate(mesh);
            }
        }

        // However many pieces melt together, the surface never lies more than one blend outside all of them and the hull.
        // An equality of bounds, with no surface involved: the reason the bricks need only look one blend around each.
        [Test]
        public void MeltingNeverReachesMoreThanOneBlendPastEveryPiece()
        {
            var random = new Unity.Mathematics.Random(31);
            var closest = float.MaxValue;
            for (var seed = 1u; seed <= 40; seed++)
            {
                var ship = BigShipTests.Scattered(seed, random.NextFloat(0.05f, ShipBlueprint.MaxBlend));
                foreach (var part in ship.Parts)
                {
                    part.Join = seed % 4 == 0 && random.NextBool() ? ClayJoin.Hard : ClayJoin.Soft;
                }
                var field = ShipClay.Build(ship);
                for (var point = 0; point < 500; point++)
                {
                    var p = random.NextFloat3(-(float3)ShipBlueprint.Reach - 1, (float3)ShipBlueprint.Reach + 1);
                    var nearest = ClayPiece.RoundedBlock(p - ShapeReference.HullCenter, ShapeReference.HullBlock.xyz, ShapeReference.HullBlock.w);
                    foreach (var piece in field.Pieces)
                    {
                        nearest = math.min(nearest, piece.Distance(p));
                    }
                    var below = nearest - field.Distance(p);
                    Assert.Less(below, field.Blend, $"Ship {seed} at {p}");
                    closest = math.min(closest, field.Blend - below);
                }
            }
            TestContext.WriteLine($"Closest to the bound: {closest} under a blend");
        }

        // Bricks are only looked at within one blend of the pieces, so making more pieces soft does not widen the search.
        [Test]
        public void MoreSoftPiecesDoNotWidenTheSearchForBricks()
        {
            var counts = new int[2];
            var active = new int[2];
            for (var mixed = 0; mixed < 2; mixed++)
            {
                var ship = BigShipTests.Scattered(5, ShipBlueprint.MaxBlend);
                for (var i = 1; i < ship.Parts.Count; i++)
                {
                    ship.Parts[i].Join = mixed == 0 || i <= 4 ? ClayJoin.Soft : ClayJoin.Hard;
                }
                var surface = new ClaySurface();
                var mesh = new Mesh();
                try
                {
                    surface.Finish(mesh, ShipClay.Build(ship), true);
                    counts[mixed] = surface.CandidateBricks;
                    active[mixed] = surface.ActiveBricks;
                }
                finally
                {
                    surface.Dispose();
                    Object.DestroyImmediate(mesh);
                }
            }
            TestContext.WriteLine($"All soft: {counts[0]} looked at, {active[0]} used; four soft: {counts[1]} looked at, {active[1]} used");
            Assert.AreEqual(counts[1], counts[0], "Bricks looked at");
        }

        // While parts are edited, the clay is drawn in units of 8 x 8 x 8 bricks. A drag step uploads only the units its
        // part reaches, and together the units hold exactly the triangles of the whole surface.
        [TestCase(3)]
        [TestCase(10)]
        public void ADragStepUploadsOnlyTheUnitsItReaches(int index)
        {
            var ship = BigShipTests.Scattered(5);
            var surface = new ClaySurface();
            var mesh = new Mesh();
            var whole = new Mesh();
            try
            {
                Drag(surface, mesh, ShipClay.Build(ship));
                var all = surface.Units;
                Assert.AreEqual(all, surface.UploadedUnits, "A first build uploads every unit");
                ship.Parts[index].Position += new Vector3(0.05f, 0, 0.02f);
                Drag(surface, mesh, ShipClay.Build(ship));
                TestContext.WriteLine($"{surface.UploadedUnits} of {all} units uploaded again");
                Assert.Greater(surface.UploadedUnits, 0);
                Assert.Less(surface.UploadedUnits, all / 2, "Only the units the part reaches");
                surface.ShowWhole(whole);
                var expected = Triangles(whole);
                var drawn = new List<string>();
                for (var unit = 0; unit < surface.Units; unit++)
                {
                    drawn.AddRange(Triangles(surface.UnitMesh(unit)));
                }
                drawn.Sort(string.CompareOrdinal);
                Assert.Greater(expected.Count, 0);
                Assert.AreEqual(expected.Count, drawn.Count, "Triangles");
                CollectionAssert.AreEqual(expected, drawn, "The units are the whole surface");
            }
            finally
            {
                surface.Dispose();
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(whole);
            }
        }

        // An edit shown whole, as while a part is held.
        private static void Drag(ClaySurface surface, Mesh mesh, in ClayField field)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var dirty = surface.Update(mesh, field, true, float.PositiveInfinity);
            while (dirty || !surface.Drawn)
            {
                Assert.Less(clock.Elapsed.TotalSeconds, 60, "Never drawn");
                Unity.Jobs.JobHandle.ScheduleBatchedJobs();
                System.Threading.Thread.Yield();
                dirty = surface.Update(mesh, field, dirty, float.PositiveInfinity);
            }
        }

        // Each triangle as its three corners from the lowest, in their turn, so the order of vertices does not matter.
        private static List<string> Triangles(Mesh mesh)
        {
            var corners = mesh.vertices;
            var indices = mesh.triangles;
            var triangles = new List<string>();
            for (var i = 0; i < indices.Length; i += 3)
            {
                var names = new[] { Name(corners[indices[i]]), Name(corners[indices[i + 1]]), Name(corners[indices[i + 2]]) };
                var first = 0;
                for (var k = 1; k < 3; k++)
                {
                    first = string.CompareOrdinal(names[k], names[first]) < 0 ? k : first;
                }
                triangles.Add($"{names[first]} {names[(first + 1) % 3]} {names[(first + 2) % 3]}");
            }
            triangles.Sort(string.CompareOrdinal);
            return triangles;
        }

        private static string Name(Vector3 corner)
        {
            return $"{math.asuint(corner.x):X8}{math.asuint(corner.y):X8}{math.asuint(corner.z):X8}";
        }

        // The whole surface of the latest edit, from a copy of the surface's own lists, without making it lighter.
        private static string WholeOf(ClaySurface surface)
        {
            var mesh = new Mesh();
            try
            {
                surface.ShowWhole(mesh);
                return ClayGoldenTests.Hash(mesh);
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }
    }
}
