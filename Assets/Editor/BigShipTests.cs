using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    // Sixteen parts, up to two units above and below the hull.
    public class BigShipTests
    {
        private const float Step = 0.05f;
        // What the bricks may keep between edits once a part has been dragged across the whole workspace.
        private const long MostBrickBytes = 24L * 1024 * 1024;

        // A ring of six boosters with tanks and holds around the hull, and nothing left over.
        internal static ShipBlueprint Full()
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Name = "Tall Mochi";
            ship.Parts.RemoveAll(part => part.Id != "hull.command");
            foreach (var (y, z) in new[] { (-0.13f, 1.84f), (-0.13f, -1.84f), (1.3f, 0.85f), (1.3f, -0.85f), (-1.5f, 0.85f), (-1.5f, -0.85f) })
            {
                ship.Parts.Add(ShipLaunchTests.Part("drive.booster", new Vector3(0.75f, y, z)));
            }
            foreach (var place in new[]
                     {
                         new Vector3(-1.35f, -0.2f, 1.6f), new Vector3(-1.35f, -0.2f, -1.6f), new Vector3(-1.2f, -1.2f, 0.7f),
                         new Vector3(-1.2f, -1.2f, -0.7f), new Vector3(-0.85f, 1.95f, 0)
                     })
            {
                ship.Parts.Add(ShipLaunchTests.Part("tank.standard", place));
            }
            ship.Parts.Add(ShipLaunchTests.Part("solar.wings", new Vector3(-0.14f, 0.305f, 0)));
            ship.Parts.Add(ShipLaunchTests.Part("collector.scoop", new Vector3(-2.2f, -0.45f, 0)));
            ship.Parts.Add(ShipLaunchTests.Part("hold.standard", new Vector3(2.1f, -0.14f, 0)));
            ship.Parts.Add(ShipLaunchTests.Part("hold.large", new Vector3(-0.4f, -1.95f, 0)));
            return ship;
        }

        // As many parts as a ship may have, and ready to fly: the full ship with tanks fore and aft of it, out of the wings'
        // way.
        internal static ShipBlueprint Loaded()
        {
            var ship = Full();
            ship.Name = "Loaded";
            for (var i = 0; ship.Parts.Count < ShipBlueprint.MaxParts; i++)
            {
                var x = 2.9f + 1.3f * (i / 2 % 3);
                ship.Parts.Add(ShipLaunchTests.Part("tank.standard", new Vector3(i % 2 == 0 ? -x : x, i < 60 ? -0.6f : 0.4f, i / 6 % 10 - 4.5f)));
            }
            return ship;
        }

        // A column of tanks and holds with three pairs of wings that clear it and each other.
        internal static ShipBlueprint ManyWings()
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Name = "Many wings";
            ship.Parts.RemoveAll(part => part.Id != "hull.command");
            foreach (var (id, x, y, z) in new[]
                     {
                         ("tank.standard", -0.4f, 0.97f, 0), ("tank.standard", -0.4f, 1.9f, 0), ("hold.large", -0.2f, -1.2f, 0),
                         ("tank.standard", 0.4f, -1.95f, 0), ("drive.booster", 0.75f, -1.1f, 0.85f),
                         ("drive.booster", 0.75f, -1.1f, -0.85f), ("collector.scoop", -2.2f, -0.45f, 0), ("hold.standard", 2.1f, -0.14f, 0)
                     })
            {
                ship.Parts.Add(ShipLaunchTests.Part(id, new Vector3(x, y, z)));
            }
            foreach (var place in new[] { new Vector3(-0.14f, 0.31f, 0), new Vector3(1.91f, -1.19f, 0), new Vector3(-2.21f, -0.15f, 0) })
            {
                ship.Parts.Add(ShipLaunchTests.Part("solar.wings", place));
            }
            return ship;
        }

        // Clay pieces anywhere in the workspace, turned any way, with mixed joins: fifteen unless told otherwise.
        internal static ShipBlueprint Scattered(uint seed, float blend = ShipBlueprint.SoftBlend, int parts = ShipBlueprintTests.OldMaxParts)
        {
            var random = new Unity.Mathematics.Random(seed);
            var ids = new[] { "tank.standard", "drive.booster", "collector.scoop", "hold.standard", "hold.large" };
            var ship = ShipBlueprintTests.Mochi();
            ship.Blend = blend;
            ship.Parts.RemoveAll(part => part.Id != "hull.command");
            while (ship.Parts.Count < parts)
            {
                var reach = ShipBlueprint.Reach * (ship.Parts.Count % 2 == 0 ? 1 : 0.5f);
                var part = ShipLaunchTests.Part(ids[random.NextInt(ids.Length)], random.NextFloat3(-reach, reach), random.NextQuaternionRotation());
                part.Join = random.NextInt(3) == 0 ? ClayJoin.Hard : ClayJoin.Soft;
                ship.Parts.Add(part);
            }
            return ship;
        }

        // The ship with tanks added in sheets above and below the hull, up to this many parts: as many as it may hold
        // unless told otherwise.
        internal static ShipBlueprint Brimful(ShipBlueprint ship, int parts = ShipBlueprint.MaxParts)
        {
            for (var i = 0; ship.Parts.Count < parts; i++)
            {
                ship.Parts.Add(ShipLaunchTests.Part("tank.standard", new Vector3(i % 10 - 4.5f, i < 100 ? 1.8f : -1.8f, i / 10 % 10 - 4.5f)));
            }
            return ship;
        }

        // A frame of beams across the whole workspace, end to end and band to band, hung with modules: a station.
        internal static ShipBlueprint Frame()
        {
            var ship = Bare("Frame");
            var random = new Unity.Mathematics.Random(128);
            var across = Quaternion.Euler(0, 90, 0);
            // Rows along the length at five widths, and columns across at four lengths.
            foreach (var z in new[] { -4.6f, -2.3f, 0f, 2.3f, 4.6f })
            {
                foreach (var x in new[] { -4.4f, -2.2f, 2.2f, 4.4f })
                {
                    ship.Parts.Add(Mixed("frame.beam", new float3(x, -0.15f, z), Quaternion.identity, ref random));
                }
            }
            foreach (var x in new[] { -3.3f, -1.1f, 1.1f, 3.3f })
            {
                foreach (var z in new[] { -3.45f, -1.15f, 1.15f, 3.45f })
                {
                    ship.Parts.Add(Mixed("frame.beam", new float3(x, 0.15f, z), across, ref random));
                }
            }
            // Modules resting on the beams above and below.
            while (ship.Parts.Count < ShipBlueprint.MaxParts)
            {
                var beam = ship.Parts[1 + random.NextInt(ship.Parts.Count - 1)];
                var along = (float3)(beam.Rotation * Vector3.right) * 0.55f * random.NextInt(-2, 3);
                var place = (float3)beam.Position + along + new float3(0, random.NextBool() ? 0.75f : -0.75f, 0);
                if (beam.Id == "frame.beam" && math.all(math.abs(place) <= (float3)ShipBlueprint.Reach) && math.abs(place.x) > 1.6f)
                {
                    ship.Parts.Add(Mixed(Modules[random.NextInt(Modules.Length)], place, Quaternion.Euler(0, 90 * random.NextInt(4), 0), ref random));
                }
            }
            return ship;
        }

        // The three pairs of wings of ManyWings, and touching grids of modules between their arms, out of their way.
        internal static ShipBlueprint CrowdedWings()
        {
            var ship = ManyWings();
            ship.Name = "Crowded wings";
            var random = new Unity.Mathematics.Random(7);
            // The pleats unfold about 1.7 outwards from hinges three units along each arm.
            for (var i = 0; ship.Parts.Count < ShipBlueprint.MaxParts; i++)
            {
                var column = i % 15;
                var x = column < 10 ? 2.7f + 0.55f * (column % 5) : -2.75f - 0.55f * (column % 5);
                var z = -0.825f + 0.55f * (i / 75 * 2 + (column >= 5 && column < 10 ? 1 : 0));
                var place = new float3(x, -1.1f + 0.55f * (i / 15 % 5), z);
                ship.Parts.Add(Mixed(Modules[random.NextInt(Modules.Length)], place, Quaternion.Euler(0, 90 * random.NextInt(4), 0), ref random));
            }
            return ship;
        }

        // Sixteen clusters of eight modules that hold each other but not the hull.
        internal static ShipBlueprint Clusters()
        {
            var ship = Bare("Clusters");
            var random = new Unity.Mathematics.Random(16);
            for (var group = 0; group < 16; group++)
            {
                var center = new float3(-4.5f + 3f * (group % 4), group / 4 % 2 == 0 ? -1.2f : 1.2f, group / 8 == 0 ? -4f : 4f);
                center.z += group / 4 % 2 == 0 ? 0 : 1.6f * math.sign(-center.z);
                for (var i = 0; i < 8 && ship.Parts.Count < ShipBlueprint.MaxParts; i++)
                {
                    var place = center + new float3(0.6f * (i % 2), 0.55f * (i / 2 % 2) - 0.3f, 0.6f * (i / 4));
                    ship.Parts.Add(Mixed(Modules[random.NextInt(Modules.Length)], place, Quaternion.identity, ref random));
                }
            }
            return ship;
        }

        private static readonly string[] Modules = { "drive.booster", "tank.standard", "collector.scoop", "hold.standard", "hold.large" };

        // A third of them hard.
        private static ShipPart Mixed(string id, float3 place, Quaternion turn, ref Unity.Mathematics.Random random)
        {
            var part = ShipLaunchTests.Part(id, place, turn);
            part.Join = random.NextInt(3) == 0 ? ClayJoin.Hard : ClayJoin.Soft;
            return part;
        }

        private static ShipBlueprint Bare(string name)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Name = name;
            ship.Parts.RemoveAll(part => part.Id != "hull.command");
            return ship;
        }

        // Designs saved before ships grew, with every blend they could have, are still drawn as their field.
        [TestCase("\"Blend\":0.48,", 5)]
        [TestCase("\"Blend\":0,", 5)]
        [TestCase("\"Blend\":0.48,", 7)]
        [TestCase("\"Blend\":0.2,", 7)]
        [TestCase("\"Blend\":0,", 7)]
        public void OldDesignsAreStillTheSurfaceOfTheirClay(string blend, int pieces)
        {
            var json = File.ReadAllText("Assets/Ships/Mochi.json").Replace("\"Name\"", blend + "\"Name\"");
            Assert.IsTrue(ShipBlueprintFile.TryParse(json, ShipBlueprintTests.Catalog(), out var ship, out var error), error);
            if (pieces == 7)
            {
                ship.Parts.RemoveAll(part => part.Id == "solar.wings");
                var join = ship.Join;
                ship.Parts.Insert(4, ShipLaunchTests.Part("tank.standard", new Vector3(-1.25f, -0.2f, 1.55f)));
                ship.Parts.Add(ShipLaunchTests.Part("hold.standard", new Vector3(-1.25f, -0.2f, -1.55f), new Quaternion(0, 0.3826834f, 0, 0.9238795f)));
                ship.Parts[4].Join = ship.Parts[^1].Join = join;
            }
            var field = ShipClay.Build(ship);
            Assert.AreEqual(pieces, field.Pieces.Length);
            ClayMeshTests.AssertFollows(field);
        }

        [TestCase(1u, 0.48f)]
        [TestCase(2u, 0.48f)]
        [TestCase(3u, 0.5f)]
        [TestCase(4u, 0.1f)]
        public void LeavingOutDistantPiecesChangesNothing(uint seed, float blend)
        {
            var field = ShipClay.Build(Scattered(seed, blend));
            var random = new Unity.Mathematics.Random(seed);
            var left = 0;
            for (var i = 0; i < 1500; i++)
            {
                var center = random.NextFloat3(-4, 4);
                var radius = random.NextFloat(0.1f, 0.5f);
                var near = field.Near(center, radius);
                left += near.Pieces.Length;
                for (var n = 0; n < 12; n++)
                {
                    var point = center + random.NextFloat3Direction() * radius * random.NextFloat(0.5f, 1);
                    Assert.IsTrue(field.Distance(point).Equals(near.Distance(point)), $"{point} from {center}");
                    Assert.IsTrue(field.PaintCoordinates(point).Equals(near.PaintCoordinates(point)), $"{point} from {center}");
                }
            }
            Assert.Less(left, 1500 * 8, "Most pieces are too far away to matter");
        }

        // A brick's pieces are pruned again for each block in it. At the most parts too, every distance, paint and owner
        // within the block stays the same to the last bit.
        [TestCase("scattered 128")]
        [TestCase("frame")]
        [TestCase("crowded wings")]
        [TestCase("clusters")]
        public void PruningABrickAgainForEachBlockChangesNothing(string name)
        {
            var field = ShipClay.Build(ClayMeshTests.Design(name));
            var random = new Unity.Mathematics.Random(9);
            var kept = 0;
            var left = 0;
            for (var i = 0; i < 1500; i++)
            {
                var center = field.Pieces[random.NextInt(field.Pieces.Length)].Center + random.NextFloat3(-0.8f, 0.8f);
                var brick = field.Near(center, 0.4f, out var inBrick);
                // The block and the brick touch in a corner.
                var middle = center + random.NextFloat3Direction() * 0.2f;
                var block = brick.Near(middle, 0.2f, out var inBlock);
                kept += brick.Pieces.Length;
                left += block.Pieces.Length;
                for (var n = 0; n < 12; n++)
                {
                    var point = middle + random.NextFloat3Direction() * 0.2f * random.NextFloat(0.5f, 1);
                    // Only a fault has a text, as there are many points.
                    if (!field.Distance(point).Equals(block.Distance(point)))
                    {
                        Assert.Fail($"Distance at {point} from {middle}");
                    }
                    if (!field.PaintCoordinates(point, out var owner).Equals(block.PaintCoordinates(point, out var own)))
                    {
                        Assert.Fail($"Paint at {point} from {middle}");
                    }
                    if (owner != Place(inBrick, Place(inBlock, own)))
                    {
                        Assert.Fail($"Owner at {point}: {owner}, not {Place(inBrick, Place(inBlock, own))}");
                    }
                    // A normal looks a little past its point, so that has to lie within the block too.
                    var inner = middle + (point - middle) * 0.85f;
                    if (!field.Normal(inner).Equals(block.Normal(inner)))
                    {
                        Assert.Fail($"Normal at {inner}");
                    }
                }
            }
            TestContext.WriteLine($"{name}: {kept / 1500f:0.0} pieces a brick, {left / 1500f:0.0} a block");
            Assert.Less(left, kept);
        }

        // Hard clay buried in soft clay, or soft clay behind hard clay, neither shows nor paints, so it is left out. With no
        // soft piece near, a hard piece inside the hull still tells whose paint it is.
        [Test]
        public void ClayHiddenBehindOtherClayIsLeftOut()
        {
            var soft = new ClayPiece { Center = new float3(4, 0, 0), Part = ShapeReference.Part(ClayShape.LargeHold), Rotation = quaternion.identity };
            var hard = new ClayPiece { Center = new float3(4, 0, 0), Part = ShapeReference.Part(ClayShape.Collector), Hard = true, Rotation = quaternion.identity };
            var field = new ClayField { Blend = ShipBlueprint.SoftBlend };
            field.Pieces.Add(soft);
            field.Pieces.Add(hard);
            field.Near(new float3(4, 0.64f, 0), 0.1f, out var kept);
            Assert.AreEqual("{0}", kept.ToString(), "The small hard piece lies deep inside the soft one");

            field = new ClayField { Blend = ShipBlueprint.SoftBlend };
            soft.Part = ShapeReference.Part(ClayShape.Collector);
            hard.Part = ShapeReference.Part(ClayShape.LargeHold);
            field.Pieces.Add(soft);
            field.Pieces.Add(hard);
            var near = field.Near(new float3(4, 0.64f, 0), 0.1f, out kept);
            Assert.AreEqual("{1}", kept.ToString(), "The small soft piece lies deep inside the hard one");
            Assert.IsTrue(near.ClearOfHull);

            field = new ClayField { Blend = ShipBlueprint.SoftBlend };
            hard.Part = ShapeReference.Part(ClayShape.Collector);
            hard.Center = ShapeReference.HullCenter;
            field.Pieces.Add(hard);
            field.Near(ShapeReference.HullCenter + new float3(0, 0.9f, 0), 0.1f, out kept);
            Assert.AreEqual("{0}", kept.ToString(), "Nothing else can own the paint");
        }

        private static int Place(in PartSet kept, int index)
        {
            var place = kept.Next(-1);
            for (; index > 0; index--)
            {
                place = kept.Next(place);
            }
            return place;
        }

        // Walks every cell of the workspace and looks at every piece, the slow way.
        [TestCase(11u)]
        [TestCase(12u)]
        [TestCase(0u)]
        public void TheWholeSurfaceIsFoundInTheOldOrder(uint seed)
        {
            var field = ShipClay.Build(seed == 0 ? Full() : Scattered(seed));
            // Wide enough for any piece at any edge.
            var half = (int3)math.ceil((ShipBlueprint.Reach + 2) / Step);
            using var samples = new NativeArray<float>(8 * half.x * half.y * half.z, Allocator.TempJob);
            using var expected = new NativeList<float3x2>(Allocator.TempJob);
            var sample = new SampleJob { Field = field, Half = half, Samples = samples }.Schedule(samples.Length, 4096);
            new CellJob { Field = field, Half = half, Samples = samples, Vertices = expected }.Schedule(sample).Complete();
            // The whole surface, as shown while a part is dragged.
            ClayMeshTests.WithWhole(field, mesh =>
            {
                Assert.AreEqual(expected.Length, mesh.vertexCount);
                var vertices = mesh.vertices;
                var normals = mesh.normals;
                for (var i = 0; i < vertices.Length; i++)
                {
                    // Kept just over half a half precision step inside its cell, then rounded: at most a step along each
                    // axis. The normal is the field's where the vertex is drawn, in steps of 1/127.
                    var size = math.asfloat(math.asuint(math.abs(expected[i].c0) + 0.05f) & 0x7F800000u);
                    var slack = 1.01f * math.max(size / 1024, 1f / (1 << 24)) + 1e-6f;
                    // Only a fault has a text, as there are many vertices.
                    if (!math.all(math.abs(expected[i].c0 - (float3)vertices[i]) <= slack))
                    {
                        Assert.Fail($"Vertex {i}: {expected[i].c0} drawn at {vertices[i]}");
                    }
                    var turned = math.distance(field.Normal(vertices[i]), normals[i]);
                    if (!(turned < 0.03f))
                    {
                        Assert.Fail($"Normal {i} is {turned} off");
                    }
                }
            });
        }

        // Upright, level and turned boosters in all corners. Nothing is cut off at the edges.
        [TestCase(0, 0)]
        [TestCase(0, 90)]
        [TestCase(90, 0)]
        [TestCase(37, 52)]
        public void PartsAtEveryLimitAreDrawnWhole(float yaw, float roll)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != "hull.command");
            for (var corner = 0; corner < 8; corner++)
            {
                var side = new float3((corner & 1) * 2 - 1, (corner >> 1 & 1) * 2 - 1, (corner >> 2) * 2 - 1);
                ship.Parts.Add(ShipLaunchTests.Part("drive.booster", side * ShipBlueprint.Reach, Quaternion.Euler(0, yaw, roll)));
            }
            ShipBlueprintTests.Derive(ship);
            // Also checks that the surface is closed.
            var bounds = ShipBlueprintTests.Measure(ShipClay.Build(ship));
            foreach (var piece in ShipClay.Build(ship).Pieces)
            {
                var axis = math.abs(math.rotate(piece.Rotation, new float3(0.95f, 0, 0)));
                var tip = math.abs(piece.Center) + axis + 0.39f;
                Assert.IsTrue(math.all((float3)bounds.max > tip - 0.03f), $"{bounds} cuts off {tip}");
                Assert.IsTrue(math.all((float3)bounds.min < 0.03f - tip), $"{bounds} cuts off {-tip}");
            }
        }

        [Test]
        public void DraggingAPartThroughTheWholeWorkspaceSettlesOnOneSetOfBuffers()
        {
            var ship = Full();
            var part = ship.Parts[1];
            var surface = new ClaySurface();
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            try
            {
                var replaced = 0;
                var last = Capacity(surface);
                // Both ends with their first small step, the middle, and halfway to it. The first build grows the buffers.
                foreach (var step in new[] { 0, 1, 15, 30, 45, 59, 60 })
                {
                    part.Position = math.lerp(-ShipBlueprint.Reach, ShipBlueprint.Reach, step / 60f);
                    part.Rotation = Quaternion.Euler(0, 0, 3 * step);
                    surface.Finish(mesh, ShipClay.Build(ship), true);
                    replaced += Capacity(surface) == last ? 0 : 1;
                    last = Capacity(surface);
                }
                Assert.AreEqual(1, replaced, "A drag must not replace its buffers over and over");
                // Everything the bricks keep between edits, at its real capacity. A smaller design afterwards reuses it.
                // Bricks reused by another design may still grow their own lists to the most that design needs.
                var dragged = surface.BrickBytes;
                var slots = Slots(surface);
                surface.Finish(mesh, ShipClay.Build(ShipBlueprintTests.Mochi()), true);
                var smaller = surface.BrickBytes;
                TestContext.WriteLine($"Bricks keep {dragged / 1048576.0:F2} MiB in {slots} slots after the drag, " +
                    $"{smaller / 1048576.0:F2} MiB with a smaller design using {surface.ActiveBricks} of them");
                Assert.AreEqual(slots, Slots(surface), "A smaller design takes no new bricks");
                Assert.LessOrEqual(dragged, MostBrickBytes);
                Assert.LessOrEqual(smaller, MostBrickBytes);
            }
            finally
            {
                surface.Dispose();
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void PartsOutsideTheWorkspaceAreRefusedBeforeABuildStarts([Values(0.1f, float.NaN)] float beyond)
        {
            var inside = ShipClay.Build(Full());
            var outside = inside;
            var piece = outside.Pieces[0];
            piece.Center.y = ShipBlueprint.Reach.y + beyond;
            outside.Pieces[0] = piece;
            WithMesh(inside, mesh =>
            {
                var expected = Fingerprint(mesh);
                var surface = new ClaySurface();
                try
                {
                    Assert.Throws<ArgumentOutOfRangeException>(() => surface.Finish(mesh, outside, true));
                    Assert.Throws<ArgumentOutOfRangeException>(() => surface.Update(mesh, outside, true));
                    Assert.AreEqual(expected, Fingerprint(mesh), "The mesh stays as it was");
                    surface.Finish(mesh, inside, true);
                    Assert.AreEqual(expected, Fingerprint(mesh));
                }
                finally
                {
                    surface.Dispose();
                }
            });
        }

        [Test]
        public void EditsDuringABuildWaitForItAndTheLastOneWins()
        {
            var ship = Full();
            var surface = new ClaySurface();
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            try
            {
                var dirty = false;
                for (var i = 0; i <= 200; i++)
                {
                    // Every size of ship, so each build fills its lists differently from the last.
                    ship.Parts[1].Position.y = -2 + 0.02f * i;
                    var field = ShipClay.Build(ship);
                    field.Pieces.Length = 1 + i % field.Pieces.Length;
                    dirty = surface.Update(mesh, field, true);
                    JobHandle.ScheduleBatchedJobs();
                    if (i % 20 == 0)
                    {
                        surface.Finish(mesh, field, dirty);
                        var latest = Fingerprint(mesh);
                        WithMesh(field, fresh => Assert.AreEqual(Fingerprint(fresh), latest, $"Edit {i}"));
                    }
                }
            }
            finally
            {
                surface.Dispose();
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void FullShipSurvivesSaveAndReopenAndOneMorePartIsRefused()
        {
            var folder = Path.Combine(Path.GetTempPath(), "sj-big-" + Guid.NewGuid().ToString("N"));
            try
            {
                var catalog = ShipBlueprintTests.Catalog();
                var ship = Full();
                ship.Parts[3].Join = ship.Parts[9].Join = ClayJoin.Hard;
                Brimful(ship);
                Assert.AreEqual(128, ship.Parts.Count);
                var path = Path.Combine(folder, "draft.json");
                Assert.IsTrue(ShipBlueprintFile.TrySave(path, ship, catalog, out _, out var error), error);
                Assert.IsTrue(ShipBlueprintFile.TryLoad(path, catalog, out var loaded, out error), error);
                Assert.AreEqual(JsonUtility.ToJson(ship), JsonUtility.ToJson(loaded));
                Assert.AreEqual(2, loaded.Version);

                var draft = new ShipDraft(catalog, loaded);
                Assert.IsTrue(draft.Full);
                Assert.IsFalse(draft.TryAdd("tank.standard", Vector3.zero));
                Assert.IsFalse(draft.CanUndo, "A refusal leaves nothing behind");
                ship.Parts.Add(ShipLaunchTests.Part("tank.standard", Vector3.zero));
                var saved = File.ReadAllText(path);
                Assert.IsFalse(ShipBlueprintFile.TrySave(path, ship, catalog, out _, out error));
                StringAssert.Contains("up to 128", error);
                Assert.AreEqual(saved, File.ReadAllText(path));
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        [TestCase(2f, true)]
        [TestCase(-2f, true)]
        [TestCase(2.001f, false)]
        [TestCase(-2.001f, false)]
        public void HeightEndsTwoAboveAndBelowTheHull(float height, bool valid)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts[3].Position.y = height;
            Assert.AreEqual(valid, ship.TryDerive(ShipBlueprintTests.Catalog(), out _, out _));
            var draft = ShipDraftTests.Draft(true);
            draft.Place(3, new Vector3(0, 3 * height, 0), Quaternion.identity);
            Assert.AreEqual(math.sign(height) * 2, draft.Blueprint.Parts[3].Position.y);
        }

        // Written by the build before this one.
        [Test]
        public void SavesFromTheLastVersionLoadAndSaveUnchanged()
        {
            const string saved = "{\"Version\":2,\"Name\":\"Comet\",\"Blend\":0.48,\"Join\":1,\"Parts\":[" +
                "{\"Id\":\"hull.command\",\"Position\":{\"x\":0.0,\"y\":0.0,\"z\":0.0},\"Rotation\":{\"x\":0.0,\"y\":0.0,\"z\":0.0,\"w\":1.0},\"Join\":0}," +
                "{\"Id\":\"drive.booster\",\"Position\":{\"x\":0.55,\"y\":0.75,\"z\":1.84},\"Rotation\":{\"x\":0.0,\"y\":0.0,\"z\":0.0,\"w\":1.0},\"Join\":1}," +
                "{\"Id\":\"tank.standard\",\"Position\":{\"x\":-0.2,\"y\":-0.75,\"z\":0.0},\"Rotation\":{\"x\":0.0,\"y\":0.0,\"z\":0.0,\"w\":1.0},\"Join\":0}]}";
            Assert.IsTrue(ShipBlueprintFile.TryParse(saved, ShipBlueprintTests.Catalog(), out var ship, out var error), error);
            var again = JsonUtility.ToJson(ship);
            Assert.IsTrue(ShipBlueprintFile.TryParse(again, ShipBlueprintTests.Catalog(), out var loaded, out error), error);
            Assert.AreEqual(again, JsonUtility.ToJson(loaded));
            Assert.AreEqual(ClayJoin.Hard, ship.Join);
            Assert.AreEqual(ClayJoin.Hard, ship.Parts[1].Join);
            Assert.AreEqual(new Vector3(0.55f, 0.75f, 1.84f), ship.Parts[1].Position);
            Assert.AreEqual(2, ship.Version);
        }

        // Six tanks melt into one row that just misses the hard tank beside the hull.
        [Test]
        public void ALooseGroupIsSearchedOnlyOnce()
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != "hull.command");
            var hard = ShipLaunchTests.Part("tank.standard", new Vector3(0, -0.14f, 1.435f));
            hard.Join = ClayJoin.Hard;
            ship.Parts.Add(hard);
            foreach (var x in new[] { -0.36f, 0.36f, -1.54f, 1.54f, -2.72f, 2.72f })
            {
                ship.Parts.Add(ShipLaunchTests.Part("tank.standard", new Vector3(x, -0.14f, 2.65f)));
            }
            var inspection = ShipLaunchTests.Inspect(ship);
            Assert.AreEqual(0b11111100u, inspection.Loose.Mask);
            Assert.Greater(inspection.Boxes, 0);
            Assert.Less(inspection.Boxes, 1500);
        }

        // One essential of each kind and ten more of one of them.
        [TestCase("drive.booster", 1, 24)]
        [TestCase("tank.standard", 19, 24)]
        [TestCase("hold.large", 0, 424)]
        [TestCase("solar.wings", 2, 24)]
        [TestCase("collector.scoop", 2, 24)]
        public void FullShipsOfOneKindHaveSensibleNumbers(string id, int flights, int cargo)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAt(1);
            const int added = 10;
            for (var i = 0; i < added; i++)
            {
                ship.Parts.Add(ShipLaunchTests.Part(id, Vector3.zero));
            }
            Assert.AreEqual(ShipBlueprintTests.OldMaxParts, ship.Parts.Count);
            var specs = ShipBlueprintTests.Derive(ship);
            ShipBlueprintTests.Catalog().TryFind(id, out var module);
            Assert.AreEqual(675 + added * module.Price, specs.Price);
            Assert.AreEqual(flights, specs.FlightsPerRefuel);
            Assert.AreEqual(cargo, specs.CargoCapacity);
            Assert.IsTrue(specs.Flightworthy);
            Assert.IsTrue(FirstTrip.CanFinish(specs));
            Assert.AreEqual(8, specs.PanelFoldSeconds);
            Assert.Greater(specs.BurnSeconds, 1);
            Assert.Greater(specs.SecondsPerPiece, 0.02f);

            // More engines shorten the burns, not the orbit.
            var mochi = ShipBlueprintTests.Derive(ShipBlueprintTests.Mochi());
            for (var station = 0; station < FirstTrip.Stations; station++)
            {
                var start = new Orbiter(FirstTrip.ParkingRadius);
                var flight = OrbitTransfer.Plan(start, FirstTrip.Pocket(station), FirstTrip.Mass, specs.BurnSeconds, specs.PanelFoldSeconds);
                var usual = OrbitTransfer.Plan(start, FirstTrip.Pocket(station), FirstTrip.Mass, mochi.BurnSeconds, mochi.PanelFoldSeconds);
                Assert.AreEqual(usual.TotalDeltaV, flight.TotalDeltaV, 1e-9);
                Assert.Greater(flight.Remaining, 0);
                Assert.Less(flight.Remaining, usual.Remaining + 1.5 * new Orbiter(FirstTrip.RingRadius).Period(FirstTrip.Mass));
            }
        }

        [Test]
        public void FullShipIsReadyToFly()
        {
            var ship = Full();
            var specs = ShipBlueprintTests.Derive(ship);
            Assert.AreEqual(16, ship.Parts.Count);
            Assert.AreEqual(2150, specs.Price);
            Assert.AreEqual(64, specs.CargoCapacity);
            Assert.AreEqual(7, specs.FlightsPerRefuel);
            Assert.AreEqual(16f / 6, specs.BurnSeconds, 1e-5f);
            var inspection = ShipLaunchTests.Inspect(ship);
            Assert.AreEqual(0u, inspection.Loose.Mask);
            Assert.IsFalse(inspection.WingsBlocked);
            Assert.IsFalse(inspection.Stranded);
        }

        [Test]
        public void SeveralPairsOfWingsFitATallShipUntilOneGetsInTheWay()
        {
            var ship = ManyWings();
            var inspection = ShipLaunchTests.Inspect(ship);
            Assert.AreEqual(0u, inspection.Loose.Mask);
            Assert.IsFalse(inspection.WingsBlocked);
            ship.Parts[^1].Position = ship.Parts[^3].Position + new Vector3(0.4f, 0, 0);
            Assert.IsTrue(ShipLaunchTests.Inspect(ship).WingsBlocked);
        }

        private static int Slots(ClaySurface surface)
        {
            return ShipBlueprintTests.Kept<NativeList<int3>>(surface, "_places").Length;
        }

        private static int Capacity(ClaySurface surface)
        {
            return ShipBlueprintTests.Kept<NativeList<float>>(surface, "_samples").Capacity;
        }

        private static void WithMesh(in ClayField field, Action<Mesh> check)
        {
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            var surface = new ClaySurface();
            try
            {
                surface.Finish(mesh, field, true);
                check(mesh);
            }
            finally
            {
                surface.Dispose();
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        internal static string Fingerprint(Mesh mesh)
        {
            using var bytes = new MemoryStream();
            using var writer = new BinaryWriter(bytes);
            using (var data = Mesh.AcquireReadOnlyMeshData(mesh))
            {
                writer.Write(data[0].GetVertexData<byte>().ToArray());
            }
            foreach (var index in mesh.triangles)
            {
                writer.Write(index);
            }
            writer.Flush();
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes.ToArray()), 0, 8).Replace("-", "");
        }


        private static int3 Cell(int index, int3 half)
        {
            var row = index / (2 * half.x);
            return new int3(index % (2 * half.x), row % (2 * half.y), row / (2 * half.y)) - half;
        }

        [BurstCompile(CompileSynchronously = true)]
        private struct SampleJob : IJobParallelFor
        {
            internal ClayField Field;
            internal int3 Half;
            [WriteOnly] internal NativeArray<float> Samples;

            public void Execute(int index)
            {
                Samples[index] = Field.Distance((float3)Cell(index, Half) * Step);
            }
        }

        // The vertex of every cell that the surface cuts: the mean of where it crosses the cell's edges.
        [BurstCompile(CompileSynchronously = true)]
        private struct CellJob : IJob
        {
            internal ClayField Field;
            internal int3 Half;
            [ReadOnly] internal NativeArray<float> Samples;
            internal NativeList<float3x2> Vertices;

            public void Execute()
            {
                for (var i = 0; i < Samples.Length; i++)
                {
                    var cell = Cell(i, Half);
                    if (math.all(cell < Half - 1))
                    {
                        Visit(cell, i);
                    }
                }
            }

            private void Visit(int3 cell, int index)
            {
                var strides = new int3(1, 2 * Half.x, 4 * Half.x * Half.y);
                var inside = 0;
                for (var corner = 0; corner < 8; corner++)
                {
                    inside += Samples[index + math.dot(strides, new int3(corner & 1, corner >> 1 & 1, corner >> 2))] < 0 ? 1 : 0;
                }
                if (inside is 0 or 8)
                {
                    return;
                }
                var sums = float3.zero;
                var count = 0;
                for (var axis = 0; axis < 3; axis++)
                {
                    var (u, v) = ((axis + 1) % 3, (axis + 2) % 3);
                    var low = float4.zero;
                    var high = float4.zero;
                    for (var edge = 0; edge < 4; edge++)
                    {
                        var corner = int3.zero;
                        corner[math.min(u, v)] = edge & 1;
                        corner[math.max(u, v)] = edge >> 1;
                        low[edge] = Samples[index + math.dot(strides, corner)];
                        corner[axis] = 1;
                        high[edge] = Samples[index + math.dot(strides, corner)];
                    }
                    var crosses = (low < 0) != (high < 0);
                    var mask = math.select(0f, 1f, crosses);
                    sums[axis] += math.dot(low / math.select(1f, low - high, crosses), mask);
                    sums[math.min(u, v)] += mask.y + mask.w;
                    sums[math.max(u, v)] += mask.z + mask.w;
                    count += (int)math.csum(mask);
                }
                var place = (float3)cell * Step + sums * (Step / count);
                Vertices.Add(new float3x2(place, Field.Normal(place)));
            }
        }
    }
}
