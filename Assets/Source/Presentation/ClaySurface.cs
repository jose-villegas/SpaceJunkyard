using System;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    internal sealed class ClaySurface : IDisposable
    {
        private const float Step = 0.05f;
        internal const float MaxBlend = ShipBlueprint.MaxBlend;
        // Leave an empty border around the largest brush, including the smooth union.
        internal static readonly float3 Travel = ShipBlueprint.Reach;
        private static readonly float3 PieceRadius = new(1.34f, 0.655f, 0.655f);
        private static readonly float3 HullRadius = new(2.27f, 1.045f, 1.27f);

        private NativeArray<float> _samples;
        private NativeArray<int> _cells;
        private NativeList<float3> _vertices;
        private NativeList<float3> _normals;
        private NativeList<float4> _paint;
        private NativeList<int> _indices;
        private JobHandle _build;
        private bool _pending;

        internal ClaySurface()
        {
            Allocate(GridSize(math.max(HullRadius, Travel + PieceRadius) + MaxBlend));
            _vertices = new NativeList<float3>(40000, Allocator.Persistent);
            _normals = new NativeList<float3>(40000, Allocator.Persistent);
            _paint = new NativeList<float4>(40000, Allocator.Persistent);
            _indices = new NativeList<int>(240000, Allocator.Persistent);
        }

        public void Dispose()
        {
            // Scene unload may interrupt a drag. The workers still own these buffers.
            _build.Complete();
            _samples.Dispose();
            _cells.Dispose();
            _vertices.Dispose();
            _normals.Dispose();
            _paint.Dispose();
            _indices.Dispose();
        }

        // Keep only the latest edit queued while a previous snapshot is being extracted.
        internal bool Update(Mesh mesh, in ClayField field, bool dirty)
        {
            if (_pending)
            {
                if (!_build.IsCompleted)
                {
                    return dirty;
                }

                // Return ownership to the main thread only once both jobs are done.
                _build.Complete();
                Upload(mesh);
                _pending = false;
            }
            if (dirty)
            {
                Schedule(field);
            }
            return false;
        }

        // Waits for the workers, so the mesh shows the latest edit when this returns.
        internal void Finish(Mesh mesh, in ClayField field, bool dirty)
        {
            if (dirty)
            {
                _build.Complete();
                Schedule(field);
            }
            if (_pending)
            {
                _build.Complete();
                Upload(mesh);
                _pending = false;
            }
        }

        private static int3 GridSize(float3 radius)
        {
            return (int3)math.ceil(radius / Step) * 2 + 5;
        }

        private void Allocate(int3 size)
        {
            var count = size.x * size.y * size.z;
            _samples = new NativeArray<float>(count, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            _cells = new NativeArray<int>(count, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
        }

        private void Schedule(in ClayField field)
        {
            // The hull takes part in every soft seam.
            var reach = HullRadius + field.Blend;
            var room = reach;
            for (var i = 0; i < field.Pieces.Length; i++)
            {
                var piece = field.Pieces[i];
                var edge = math.abs(piece.Center) + piece.Extents();
                reach = math.max(reach, edge + field.Margin(piece));
                room = math.max(room, edge + field.Blend);
            }
            var size = GridSize(reach);
            if (size.x * size.y * size.z > _samples.Length)
            {
                // A piece turned on end needs a taller grid. No job owns the old buffers here.
                _samples.Dispose();
                _cells.Dispose();
                // Leave room around hard pieces too, or a soft one dragged past them would outgrow it at every step.
                Allocate(GridSize(room));
            }
            var sample = new SampleJob { Field = field, Samples = _samples, Size = size };
            var extract = new SurfaceNetsJob
            {
                Size = size, Field = field, Samples = _samples, Cells = _cells, Vertices = _vertices,
                Normals = _normals, Paint = _paint, Indices = _indices
            };
            _build = extract.Schedule(sample.Schedule(size.x * size.y * size.z, 512));
            _pending = true;
        }

        private void Upload(Mesh mesh)
        {
            mesh.Clear();
            mesh.SetVertices(_vertices.AsArray());
            mesh.SetNormals(_normals.AsArray());
            mesh.SetUVs(0, _paint.AsArray());
            mesh.SetIndices(_indices.AsArray(), MeshTopology.Triangles, 0);
        }

        private static float3 Position(int index, int3 size)
        {
            var row = index / size.x;
            var cell = new int3(index % size.x, row % size.y, row / size.y);
            return (float3)(cell - size / 2) * Step;
        }

        [BurstCompile]
        private struct SampleJob : IJobParallelFor
        {
            public int3 Size;
            public ClayField Field;
            [WriteOnly] public NativeArray<float> Samples;

            public void Execute(int index)
            {
                Samples[index] = Field.Distance(Position(index, Size));
            }
        }

        [BurstCompile]
        private struct SurfaceNetsJob : IJob
        {
            public int3 Size;
            [ReadOnly] public NativeArray<float> Samples;
            public NativeArray<int> Cells;
            public ClayField Field;
            public NativeList<float3> Vertices;
            public NativeList<float3> Normals;
            public NativeList<float4> Paint;
            public NativeList<int> Indices;

            public void Execute()
            {
                Vertices.Clear();
                Normals.Clear();
                Paint.Clear();
                Indices.Clear();
                var plane = Size.x * Size.y;
                for (var z = 0; z < Size.z - 1; z++)
                {
                    for (var y = 0; y < Size.y - 1; y++)
                    {
                        var start = z * plane + y * Size.x;
                        for (var i = start; i < start + Size.x - 1; i++)
                        {
                            // A distance greater than the cell diagonal cannot cross zero here.
                            if (math.abs(Samples[i]) <= 1.733f * Step)
                            {
                                EmitCell(i, plane);
                            }
                        }
                    }
                }
            }

            private void EmitCell(int i, int plane)
            {
                var row = Size.x;
                var lower = new float4(Samples[i], Samples[i + 1], Samples[i + row], Samples[i + row + 1]);
                var upper = new float4(Samples[i + plane], Samples[i + plane + 1],
                    Samples[i + plane + row], Samples[i + plane + row + 1]);
                if (math.all(math.min(lower, upper) >= 0) || math.all(math.max(lower, upper) < 0))
                {
                    return;
                }

                // Process the four parallel edges of each axis together.
                var count = Crossings(lower, upper, out var z);
                count += Crossings(new float4(lower.xz, upper.xz), new float4(lower.yw, upper.yw), out var x);
                count += Crossings(new float4(lower.xy, upper.xy), new float4(lower.zw, upper.zw), out var y);
                var sum = x.zxy + y.xzy + z;

                // One vertex per crossing cell. All four cells at each low edge now exist.
                var p = Position(i, Size) + sum * (Step / count);
                Cells[i] = Vertices.Length;
                Vertices.Add(p);
                Normals.Add(Field.Normal(p));
                Paint.Add(Field.PaintCoordinates(p));
                Quad(i, 1, Size.x, plane);
                Quad(i, Size.x, plane, 1);
                Quad(i, plane, 1, Size.x);
            }

            private static float Crossings(float4 a, float4 b, out float3 sum)
            {
                var crosses = (a < 0) != (b < 0);
                var mask = math.select(0f, 1f, crosses);
                var t = a / math.select(1f, a - b, crosses);
                sum = new float3(mask.y + mask.w, mask.z + mask.w, math.dot(t, mask));
                return math.csum(mask);
            }

            private void Quad(int i, int axis, int u, int v)
            {
                var inside = Samples[i] < 0;
                if (inside == (Samples[i + axis] < 0))
                {
                    return;
                }

                var a = Cells[i];
                var b = Cells[i - (inside ? u : v)];
                var c = Cells[i - u - v];
                var d = Cells[i - (inside ? v : u)];
                Indices.Add(a);
                Indices.Add(b);
                Indices.Add(c);
                Indices.Add(a);
                Indices.Add(c);
                Indices.Add(d);
            }
        }
    }
}
