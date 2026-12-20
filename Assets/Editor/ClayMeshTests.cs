using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceJunkyard.Tests
{
    // The clay once the edits stop: within its budget wherever the parts are, and still the surface of the field.
    public class ClayMeshTests
    {
        // Upright boosters along the far edges of the workspace, as far apart as a design can be.
        internal static ShipBlueprint Corners()
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Name = "Corners";
            ship.Parts.RemoveAll(part => part.Id != "hull.command");
            foreach (var x in new[] { 2.8f, -2.8f, 1.2f, -1.2f })
            {
                foreach (var (y, z) in new[] { (2f, 2.75f), (2f, -2.75f), (-2f, 2.75f), (-2f, -2.75f) })
                {
                    if (ship.Parts.Count < ShipBlueprint.MaxParts)
                    {
                        ship.Parts.Add(ShipLaunchTests.Part("drive.booster", new Vector3(x, y, z), Quaternion.Euler(0, 0, 90)));
                    }
                }
            }
            return ship;
        }

        // Vertices in flight at the default view. Each vertex takes 12 bytes and about six 16-bit indices.
        [TestCase("starter", 4000)]
        [TestCase("full", 10000)]
        [TestCase("corners", 16000)]
        public void ShipsStayWithinTheirBudget(string name, int most)
        {
            WithLight(ShipClay.Build(Design(name)), mesh =>
            {
                Assert.LessOrEqual(mesh.vertexCount, most);
                Assert.AreEqual(IndexFormat.UInt16, mesh.indexFormat);
                Assert.AreEqual(12, mesh.GetVertexBufferStride(0));
                // Each handle in the surface adds two triangles, a few bytes over in all.
                Assert.LessOrEqual(12 + 2.0 * mesh.GetIndexCount(0) / mesh.vertexCount, 24.05);
            });
        }

        [TestCase("starter")]
        [TestCase("full")]
        [TestCase("corners")]
        [TestCase("mixed")]
        public void TheLightMeshIsStillTheSurfaceOfTheField(string name)
        {
            AssertFollows(ShipClay.Build(Design(name)));
        }

        [Test]
        public void TheSameDesignAlwaysGivesTheSameMesh()
        {
            var full = ShipClay.Build(BigShipTests.Full());
            string expected = null;
            WithLight(full, mesh => expected = BigShipTests.Fingerprint(mesh));
            var surface = new ClaySurface();
            var again = new Mesh();
            try
            {
                surface.Finish(again, ShipClay.Build(Corners()), true);
                surface.Finish(again, full, true);
                Assert.AreEqual(expected, BigShipTests.Fingerprint(again), "After another design");
                surface.Finish(again, full, true);
                Assert.AreEqual(expected, BigShipTests.Fingerprint(again), "Built again");
            }
            finally
            {
                surface.Dispose();
                UnityEngine.Object.DestroyImmediate(again);
            }
        }

        // While a part is dragged, each edit shows the whole surface as soon as it can. The lighter mesh follows once
        // the edits stop, and then nothing more is built.
        [Test]
        public void AnEditShowsTheWholeSurfaceAndThenTheLighterOne()
        {
            var ship = BigShipTests.Full();
            var field = ShipClay.Build(ship);
            string light = null;
            WithLight(field, mesh => light = BigShipTests.Fingerprint(mesh));
            var surface = new ClaySurface();
            var mesh = new Mesh();
            try
            {
                var dirty = surface.Update(mesh, field, true);
                Await(surface, mesh, field, ref dirty, () => mesh.vertexCount > 0);
                Assert.Greater(mesh.vertexCount, 40000, "The whole surface comes first");
                var whole = mesh.vertexCount;
                Await(surface, mesh, field, ref dirty, () => mesh.vertexCount != whole);
                Assert.AreEqual(light, BigShipTests.Fingerprint(mesh));
                for (var i = 0; i < 20; i++)
                {
                    Assert.IsFalse(surface.Update(mesh, field, false));
                    JobHandle.ScheduleBatchedJobs();
                }
                Assert.AreEqual(light, BigShipTests.Fingerprint(mesh), "Nothing is built once the mesh is light");

                // An edit that arrives while the mesh is being made lighter waits for it.
                ship.Parts[1].Position.y += 0.1f;
                var moved = ShipClay.Build(ship);
                dirty = surface.Update(mesh, field, true);
                Await(surface, mesh, field, ref dirty, () => mesh.vertexCount > 40000);
                dirty = surface.Update(mesh, moved, true);
                Await(surface, mesh, moved, ref dirty, () => mesh.vertexCount < 10000);
                surface.Finish(mesh, moved, dirty);
                WithLight(moved, fresh => Assert.AreEqual(BigShipTests.Fingerprint(fresh), BigShipTests.Fingerprint(mesh)));
            }
            finally
            {
                surface.Dispose();
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        // The cost follows the detail of the shape, not its size: a ball twice as wide has four times the surface but
        // needs only about twice the vertices.
        [Test]
        public void TwiceTheSizeCostsAboutTwiceAsMuch()
        {
            var small = Reduce(0.6f, 4, out var smallInput);
            var large = Reduce(1.2f, 5, out var largeInput);
            Assert.AreEqual(4, (float)largeInput / smallInput, 0.01f);
            Assert.Less(large, 2.5f * small, $"{small} vertices for the small ball, {large} for the large one");
            Assert.Greater(large, 1.5f * small, "A larger ball still needs more vertices to stay round");
        }

        internal static ShipBlueprint Design(string name)
        {
            return name switch
            {
                "starter" => ShipBlueprintTests.Mochi(),
                "full" => BigShipTests.Full(),
                "corners" => Corners(),
                "mixed" => Mixed(),
                _ => throw new ArgumentOutOfRangeException(nameof(name))
            };
        }

        // A full ship where every third part is hard.
        private static ShipBlueprint Mixed()
        {
            var ship = BigShipTests.Full();
            for (var i = 1; i < ship.Parts.Count; i += 3)
            {
                ship.Parts[i].Join = ClayJoin.Hard;
            }
            return ship;
        }

        // Closed, every vertex on the surface with the field's normal and paint, the triangles between them close to it,
        // the same bounds and as many separate pieces as the whole surface.
        internal static void AssertFollows(ClayField field)
        {
            var whole = default(Bounds);
            var pieces = 0;
            var farthest = 0f;
            var corners = new HashSet<ClayVertex>();
            WithWhole(field, mesh =>
            {
                whole = mesh.bounds;
                farthest = Farthest(field, mesh);
                pieces = Pieces(mesh);
                using var data = Mesh.AcquireReadOnlyMeshData(mesh);
                corners.UnionWith(data[0].GetVertexData<ClayVertex>());
            });
            WithLight(field, mesh =>
            {
                AssertClosed(mesh);
                Assert.AreEqual(pieces, Pieces(mesh), "Parts that touch or stand apart stay that way");
                Assert.Less(Vector3.Distance(whole.min, mesh.bounds.min), 0.005f, "The bounds of the whole surface");
                Assert.Less(Vector3.Distance(whole.max, mesh.bounds.max), 0.005f, "The bounds of the whole surface");
                AssertVertices(field, mesh, corners);
                // The lighter mesh may stray by its tolerance where the whole one lay on the clay.
                Assert.Less(Farthest(field, mesh), farthest + 0.02f, "The triangles stray from the clay");
            });
        }

        // Every vertex left is one of the whole surface, with the place, normal and paint the field gave it.
        private static void AssertVertices(ClayField field, Mesh mesh, HashSet<ClayVertex> whole)
        {
            var vertices = mesh.vertices;
            var normals = mesh.normals;
            using var data = Mesh.AcquireReadOnlyMeshData(mesh);
            var packed = data[0].GetVertexData<ClayVertex>();
            var creases = 0;
            for (var v = 0; v < vertices.Length; v++)
            {
                var point = (float3)vertices[v];
                Assert.IsTrue(whole.Contains(packed[v]), $"Vertex {v} at {point} is not one of the whole surface");
                // Surface Nets cuts sharp creases by up to about a cell.
                Assert.Less(math.abs(field.Distance(point)), 0.05f, $"Vertex {v} at {point}");
                var facing = Facing(field, point, math.normalize(normals[v]));
                Assert.Greater(facing, 0.9f, $"Normal of vertex {v} at {point}");
                creases += facing > 0.995f ? 0 : 1;
                Assert.IsTrue(Painted(field, point, packed[v]), $"Vertex {v} at {point} has paint {packed[v].Weight} of " +
                    $"piece {packed[v].Piece}, which the field shows nowhere near it");
            }
            Assert.LessOrEqual(creases, vertices.Length / 100, "Normals that differ from the field away from creases");
        }

        // On a crease, half precision may move the vertex to where the field already turns the other way, so the best
        // agreement close by counts.
        private static float Facing(ClayField field, float3 point, float3 normal)
        {
            var random = new Unity.Mathematics.Random(7);
            var best = -1f;
            for (var i = 0; i < 65 && best <= 0.995f; i++)
            {
                best = math.max(best, math.dot(normal, field.Normal(i == 0 ? point : point + random.NextFloat3Direction() * 0.003f)));
            }
            return best;
        }

        // Where two pieces are equally close, or where a hard part's paint ends, half precision may tip the vertex to
        // the other side.
        private static bool Painted(ClayField field, float3 point, ClayVertex vertex)
        {
            var random = new Unity.Mathematics.Random(7);
            for (var i = 0; i < 65; i++)
            {
                var paint = field.PaintCoordinates(i == 0 ? point : point + random.NextFloat3Direction() * 0.003f, out var owner);
                if (math.max(owner, 0) == vertex.Piece && math.abs(math.abs(paint.w) - vertex.Weight) < 0.03f)
                {
                    return true;
                }
            }
            return false;
        }

        // How far the middle of a triangle or one of its edges strays from the clay, at most.
        private static float Farthest(ClayField field, Mesh mesh)
        {
            var vertices = mesh.vertices;
            var indices = mesh.triangles;
            var farthest = 0f;
            for (var t = 0; t < indices.Length; t += 3)
            {
                float3 a = vertices[indices[t]];
                float3 b = vertices[indices[t + 1]];
                float3 c = vertices[indices[t + 2]];
                foreach (var point in new[] { (a + b + c) / 3, (a + b) / 2, (b + c) / 2, (a + c) / 2 })
                {
                    farthest = math.max(farthest, math.abs(field.Distance(point)));
                }
            }
            return farthest;
        }

        // Every edge has two triangles, one each way.
        private static void AssertClosed(Mesh mesh)
        {
            var indices = mesh.triangles;
            Assert.Greater(indices.Length, 0);
            var edges = new Dictionary<(int, int), int>();
            for (var i = 0; i < indices.Length; i++)
            {
                var a = indices[i];
                var b = indices[i % 3 == 2 ? i - 2 : i + 1];
                Assert.AreNotEqual(a, b, "A triangle with two equal corners");
                var key = (math.min(a, b), math.max(a, b));
                edges.TryGetValue(key, out var balance);
                edges[key] = balance + (a < b ? 1 : -1);
            }
            foreach (var balance in edges.Values)
            {
                Assert.AreEqual(0, balance, "Open edge in the surface");
            }
        }

        private static int Pieces(Mesh mesh)
        {
            var roots = new int[mesh.vertexCount];
            for (var i = 0; i < roots.Length; i++)
            {
                roots[i] = i;
            }
            var indices = mesh.triangles;
            for (var i = 0; i < indices.Length; i += 3)
            {
                var root = Root(roots, indices[i]);
                roots[Root(roots, indices[i + 1])] = root;
                roots[Root(roots, indices[i + 2])] = root;
            }
            var count = 0;
            for (var i = 0; i < roots.Length; i++)
            {
                count += roots[i] == i ? 1 : 0;
            }
            return count;
        }

        private static int Root(int[] roots, int index)
        {
            while (roots[index] != index)
            {
                roots[index] = roots[roots[index]];
                index = roots[index];
            }
            return index;
        }

        internal static void WithLight(in ClayField field, Action<Mesh> check)
        {
            var mesh = new Mesh();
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

        // The whole surface, as shown while a part is dragged.
        internal static void WithWhole(in ClayField field, Action<Mesh> check)
        {
            var mesh = new Mesh();
            var surface = new ClaySurface();
            try
            {
                var dirty = surface.Update(mesh, field, true);
                Await(surface, mesh, field, ref dirty, () => mesh.vertexCount > 0);
                check(mesh);
            }
            finally
            {
                surface.Dispose();
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        private static void Await(ClaySurface surface, Mesh mesh, in ClayField field, ref bool dirty, Func<bool> done)
        {
            var clock = Stopwatch.StartNew();
            while (!done())
            {
                Assert.Less(clock.Elapsed.TotalSeconds, 60, "The clay surface was not built");
                JobHandle.ScheduleBatchedJobs();
                System.Threading.Thread.Yield();
                dirty = surface.Update(mesh, field, dirty);
            }
        }

        // A ball of triangles about as long as the cells of the surface, made lighter. Returns the vertices left.
        private static int Reduce(float radius, int divisions, out int input)
        {
            var (vertices, indices) = Ball(divisions);
            using var points = new NativeList<float3>(Allocator.TempJob);
            using var normals = new NativeList<float3>(Allocator.TempJob);
            using var owners = new NativeList<int>(Allocator.TempJob);
            using var weights = new NativeList<float>(Allocator.TempJob);
            using var triangles = new NativeList<int>(Allocator.TempJob);
            foreach (var direction in vertices)
            {
                points.Add(direction * radius);
                normals.Add(direction);
                owners.Add(0);
                weights.Add(1);
            }
            foreach (var index in indices)
            {
                triangles.Add(index);
            }
            input = points.Length;
            new ClayReductionJob
            {
                Error = ClaySurface.Tolerance, Facing = ClaySurface.Facing, Vertices = points, Normals = normals, Owners = owners, Weights = weights,
                Indices = triangles
            }.Run();
            return points.Length;
        }

        // An icosahedron with each triangle split in four, again and again, pushed out onto the unit sphere.
        private static (List<float3>, List<int>) Ball(int divisions)
        {
            var t = (1 + math.sqrt(5f)) / 2;
            var vertices = new List<float3>();
            foreach (var corner in new[]
                     {
                         new float3(-1, t, 0), new float3(1, t, 0), new float3(-1, -t, 0), new float3(1, -t, 0),
                         new float3(0, -1, t), new float3(0, 1, t), new float3(0, -1, -t), new float3(0, 1, -t),
                         new float3(t, 0, -1), new float3(t, 0, 1), new float3(-t, 0, -1), new float3(-t, 0, 1)
                     })
            {
                vertices.Add(math.normalize(corner));
            }
            var indices = new List<int>
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1
            };
            for (var d = 0; d < divisions; d++)
            {
                indices = Split(vertices, indices);
            }
            return (vertices, indices);
        }

        private static List<int> Split(List<float3> vertices, List<int> indices)
        {
            var middles = new Dictionary<(int, int), int>();
            var split = new List<int>();
            for (var i = 0; i < indices.Count; i += 3)
            {
                var a = indices[i];
                var b = indices[i + 1];
                var c = indices[i + 2];
                var ab = Middle(vertices, middles, a, b);
                var bc = Middle(vertices, middles, b, c);
                var ca = Middle(vertices, middles, c, a);
                split.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            return split;
        }

        private static int Middle(List<float3> vertices, Dictionary<(int, int), int> middles, int a, int b)
        {
            var key = (math.min(a, b), math.max(a, b));
            if (!middles.TryGetValue(key, out var middle))
            {
                middle = vertices.Count;
                vertices.Add(math.normalize(vertices[a] + vertices[b]));
                middles[key] = middle;
            }
            return middle;
        }
    }
}
