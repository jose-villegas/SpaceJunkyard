using System;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceJunkyard.Tests
{
    // Each part has a look of its own, cut into the same box as before.
    public class PartShapeTests
    {
        private const int Side = 64;
        private static readonly ClayShape[] Shapes = (ClayShape[])Enum.GetValues(typeof(ClayShape));

        // Half sizes along each part's own axes, unchanged since designs were first saved. Booster, tank, collector, hold
        // and large hold.
        [TestCase(0, 1.34f, 0.655f, 0.655f)]
        [TestCase(1, 0.77f, 0.55f, 0.55f)]
        [TestCase(2, 0.32f, 0.26f, 0.46f)]
        [TestCase(3, 0.72f, 0.5f, 0.62f)]
        [TestCase(4, 1.09f, 0.64f, 0.84f)]
        public void EveryShapeFillsTheSameBoxAsBefore(int kind, float x, float y, float z)
        {
            var shape = (ClayShape)kind;
            var piece = Piece(shape);
            var size = new float3(x, y, z);
            Assert.That(math.all(math.abs(piece.Size() - size) < 1e-5f), $"{piece.Size()}");
            var random = new Unity.Mathematics.Random(7);
            for (var i = 0; i < 20000; i++)
            {
                var point = random.NextFloat3(-1.3f * size, 1.3f * size);
                if (piece.Distance(point) <= 0)
                {
                    Assert.That(math.all(math.abs(point) <= size + 1e-4f), $"{shape} has clay at {point}");
                }
            }
            // Each face of the box still touches the clay somewhere.
            for (var axis = 0; axis < 3; axis++)
            {
                foreach (var end in new[] { -1, 1 })
                {
                    var nearest = float.MaxValue;
                    for (var i = 0; i < 4000; i++)
                    {
                        var point = random.NextFloat3(-size, size);
                        point[axis] = end * size[axis];
                        nearest = math.min(nearest, piece.Distance(point));
                    }
                    Assert.Less(nearest, 0.01f, $"{shape} leaves the face {end * (axis + 1)} of its box");
                }
            }
        }

        // The ship check and the flood through the clay both start from there.
        [Test]
        public void TheMiddleOfEveryPartIsClay()
        {
            foreach (var shape in Shapes)
            {
                Assert.Less(Piece(shape).Distance(0), -0.05f, $"{shape}");
            }
        }

        // Each band of a hold lies in a dip, on every long side but not at the ends.
        [TestCase(3, new[] { -0.25f, 0.25f })]
        [TestCase(4, new[] { -0.55f, 0, 0.55f })]
        public void AHoldDipsUnderEachBand(int kind, float[] bands)
        {
            var piece = Piece((ClayShape)kind);
            var size = piece.Size();
            for (var x = -size.x + 0.17f; x < size.x - 0.17f; x += 0.01f)
            {
                var away = float.MaxValue;
                foreach (var band in bands)
                {
                    away = math.min(away, math.abs(x - band));
                }
                var depth = 0.03f * math.pow(math.saturate(1 - away * away / 0.015625f), 2);
                foreach (var side in new[] { -1, 1 })
                {
                    Assert.AreEqual(0, piece.Distance(new float3(x, side * (size.y - depth), 0)), 1e-5f, $"Top or bottom at {x}");
                    Assert.AreEqual(0, piece.Distance(new float3(x, 0, side * (size.z - depth))), 1e-5f, $"Side at {x}");
                }
            }
            Assert.AreEqual(0, piece.Distance(new float3(size.x, 0, 0)), 1e-5f, "The end is flat");
        }

        // Which clay is near enough to matter is told from this, so nothing may change faster, least of all in a dip.
        [Test]
        public void NoDistanceChangesFasterThanThePointMoves()
        {
            var random = new Unity.Mathematics.Random(13);
            foreach (var shape in Shapes)
            {
                var piece = Piece(shape);
                var size = piece.Size();
                for (var i = 0; i < 20000; i++)
                {
                    var from = random.NextFloat3(-1.2f * size, 1.2f * size);
                    var step = random.NextFloat3Direction() * 0.01f;
                    var change = math.abs(piece.Distance(from + step) - piece.Distance(from));
                    Assert.LessOrEqual(change, 0.01f + 2e-6f, $"{shape} at {from}");
                }
            }
        }

        // A bowl or a dip is empty space, whatever the box around it says.
        [Test]
        public void APointIsExactlyAsFarFromAPartAsItsClay()
        {
            var random = new Unity.Mathematics.Random(11);
            foreach (var shape in Shapes)
            {
                var piece = Piece(shape);
                piece.Center = random.NextFloat3(-1, 1);
                piece.Rotation = random.NextQuaternionRotation();
                var group = new ClayGroup();
                group.Pieces.Add(piece);
                for (var i = 0; i < 4000; i++)
                {
                    var point = piece.Center + random.NextFloat3(-1.2f, 1.2f);
                    Assert.AreEqual(piece.Distance(point), group.Nearest(point, default), 1e-6f, $"{shape} at {point}");
                    // Never further than any point of a box around it.
                    var sides = math.mul(new float3x3(random.NextQuaternionRotation()),
                        float3x3.Scale(random.NextFloat3(0, 0.2f)));
                    var inside = point + math.mul(sides, random.NextFloat3(-1, 1));
                    Assert.LessOrEqual(piece.Nearest(point, sides), piece.Distance(inside) + 1e-5f, $"{shape} at {inside}");
                }
            }
        }

        // The projected clay draws every shape from the same distances as the mesh.
        [Test]
        public void TheGpuMeasuresEveryShapeLikeTheCpu()
        {
            var shader = Shader.Find("Hidden/SpaceJunkyard/Brush Distance Probe");
            Assert.IsNotNull(shader);
            Assert.IsTrue(shader.isSupported);
            var points = new float4[Side * Side];
            var random = new Unity.Mathematics.Random(5);
            for (var i = 0; i < points.Length; i++)
            {
                var shape = Shapes[i % Shapes.Length];
                var size = Piece(shape).Size();
                points[i] = new float4(random.NextFloat3(-1.2f * size, 1.2f * size), (int)shape + 8 * i);
            }
            var input = new Texture2D(Side, Side, TextureFormat.RGBAFloat, false, true) { filterMode = FilterMode.Point };
            var output = new RenderTexture(Side, Side, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var read = new Texture2D(Side, Side, TextureFormat.RGBAFloat, false, true);
            var material = new Material(shader);
            var commands = new CommandBuffer();
            var active = RenderTexture.active;
            try
            {
                input.SetPixelData(points, 0);
                input.Apply(false);
                material.SetTexture("_Points", input);
                commands.SetRenderTarget(output);
                commands.DrawProcedural(Matrix4x4.identity, material, 0, MeshTopology.Triangles, 3);
                Graphics.ExecuteCommandBuffer(commands);
                RenderTexture.active = output;
                read.ReadPixels(new Rect(0, 0, Side, Side), 0, 0, false);
                var measured = read.GetPixelData<float4>(0);
                var seen = new bool[points.Length];
                for (var i = 0; i < measured.Length; i++)
                {
                    var index = (int)measured[i].x / 8;
                    var point = points[index];
                    seen[index] = true;
                    var expected = Piece((ClayShape)((int)point.w % 8)).Distance(point.xyz);
                    Assert.AreEqual(expected, measured[i].w, 1e-4f, $"{(ClayShape)((int)point.w % 8)} at {point.xyz}");
                }
                CollectionAssert.DoesNotContain(seen, false, "Every point was measured");
            }
            finally
            {
                RenderTexture.active = active;
                commands.Release();
                UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(read);
                output.Release();
                UnityEngine.Object.DestroyImmediate(output);
                UnityEngine.Object.DestroyImmediate(input);
            }
        }

        private static ClayPiece Piece(ClayShape shape)
        {
            return new ClayPiece { Shape = shape, Rotation = quaternion.identity };
        }
    }
}
