using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using Random = Unity.Mathematics.Random;

namespace SpaceJunkyard.Tests.Clay
{
    public class PartLaneTests
    {
        // Both ways as Burst compiles them, which is what the clay is made with.
        [BurstCompile(CompileSynchronously = true)]
        private struct CompareJob : IJob
        {
            internal ClayField Field;
            internal uint Seed;
            internal NativeArray<int> Off;

            public void Execute()
            {
                CountWithoutBurst(ref Off);
                var random = new Random(Seed);
                var run = new ClayScratch(5000, 1, Allocator.Temp).Run(Field, 5000, 0);
                var points = run.Points;
                for (var i = 0; i < points.Length; i++)
                {
                    points[i] = new float4x3(random.NextFloat4(-4, 4), random.NextFloat4(-4, 4), random.NextFloat4(-4, 4));
                }
                run.Measure();
                // The place of the second worker, as in a parallel job.
                var normal = new ClayScratch(16, 2, Allocator.Temp).Run(Field, 2, 1);
                for (var i = 0; i < 4 * points.Length; i++)
                {
                    var (four, lane) = (points[i / 4], i % 4);
                    var point = new float3(four.c0[lane], four.c1[lane], four.c2[lane]);
                    Off[0] += math.asuint(Field.Distance(point)) != math.asuint(run.Distances[i / 4][lane]) ? 1 : 0;
                    Off[1] += math.any(math.asuint(Field.Normal(point)) != math.asuint(normal.Normal(point))) ? 1 : 0;
                }
            }

            // Left out by Burst, so it only counts where the job fell back to plain C#.
            [BurstDiscard]
            private static void CountWithoutBurst(ref NativeArray<int> off)
            {
                off[2]++;
            }
        }

        [Test]
        public void FourPointsAtOnceMeasureTheSameBits([Values(0, 0.2f, 0.48f)] float blend, [Values(1u, 2u, 3u)] uint seed)
        {
            Compare(blend, seed);
        }

        // What a definition can say and none of ours does yet: melts, soft cuts, copies along y and z, dents off the middle.
        [Test]
        public void PartsUnlikeOursMeasureTheSameBitsToo()
        {
            var hull = Part(new PartShape { Place = ShapeReference.HullCenter, Inner = ShapeReference.HullBlock.xyz, Round = 0.81f, Copies = 1 });
            hull.Hull = true;
            var melted = Part(new PartShape { Inner = new float3(0.3f, 0, 0), Disc = 0.2f, Round = 0.1f, Copies = 1 },
                new PartShape { Place = new float3(0, 0.3f, 0), Inner = 0.1f, Round = 0.1f, Copies = 4, Step = new float3(0, 0, 0.3f), Soft = 0.2f },
                new PartShape { Place = new float3(0.3f, 0, 0), Round = 0.2f, Copies = 1, Soft = 0.1f, Cuts = true },
                new PartShape { Ring = 0.4f, Round = 0.1f, Copies = 1 });
            var dented = Part(new PartShape { Inner = new float3(0.8f, 0.2f, 0.3f), Round = 0.1f, Copies = 1 });
            dented.Dents = new[]
            {
                new PartDent { Place = 0.2f, Step = 0.4f, Copies = 2, Flat = 0.02f, Soft = 0.125f, Depth = 0.05f, Slope = 1.2f },
                new PartDent { Place = -0.5f, Copies = 1, Soft = 0.2f, Depth = 0.03f, Slope = 1.05f }
            };
            var copied = Part(new PartShape { Inner = 0.1f, Round = 0.05f, Copies = 3, Step = new float3(0, 0.4f, 0) });
            try
            {
                PartTable.Fill(new[] { hull, melted, dented, copied, melted, dented, copied });
                Compare(0.2f, 4);
            }
            finally
            {
                PartLibrary.Load();
                foreach (var part in new[] { hull, melted, dented, copied })
                {
                    Object.DestroyImmediate(part);
                }
            }
        }

        internal static BakedPart Part(params PartShape[] shapes)
        {
            var part = ScriptableObject.CreateInstance<BakedPart>();
            (part.Shapes, part.Dents, part.Solids, part.HalfFilled) = (shapes, new PartDent[0], new SolidPart[0], new SolidPart[0]);
            (part.Bound, part.Size) = (1.5f, 1);
            return part;
        }

        private static void Compare(float blend, uint seed)
        {
            var random = new Random(seed);
            var field = new ClayField { Blend = blend };
            for (var i = 0; i < 18; i++)
            {
                field.Pieces.Add(new ClayPiece
                {
                    Part = (ushort)(1 + i % 6), Hard = random.NextBool(), Center = random.NextFloat3(-3, 3),
                    Rotation = i % 5 == 0 ? quaternion.identity : random.NextQuaternionRotation()
                });
            }
            using var off = new NativeArray<int>(3, Allocator.TempJob);
            new CompareJob { Field = field, Seed = seed, Off = off }.Schedule().Complete();
            Assert.AreEqual(0, off[2], "Burst did not compile the comparison");
            Assert.AreEqual(0, off[0], "Distances that differ");
            Assert.AreEqual(0, off[1], "Normals that differ");
        }
    }
}
