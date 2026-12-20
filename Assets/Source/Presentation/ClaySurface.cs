using System;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // Samples come in cubes. Only cubes that the surface passes through take up memory, and each one looks only at the
    // pieces that can change it.
    internal sealed class ClaySurface : IDisposable
    {
        internal const float MaxBlend = ShipBlueprint.MaxBlend;
        private const float Step = 0.05f;
        private const float Diagonal = 1.7321f;
        // Samples along one side of a cube.
        private const int Side = 8;
        private const int Volume = Side * Side * Side;
        // No piece reaches farther than this from its centre, however it is turned.
        private const float Farthest = 1.37f;
        internal static readonly float3 Travel = ShipBlueprint.Reach;
        // Cubes from the middle to each end of the workspace, enough for any design. Jobs get it from here: Burst keeps a
        // copy of static values, which went stale when the workspace changed size.
        private static readonly int3 Half = (int3)math.ceil((Travel + Farthest + MaxBlend) / (Side * Step));

        // The place of each cube in the lists below, or -1 if the surface stays away from it.
        private NativeArray<int> _slots;
        // Where each row of cubes starts in the list of cubes.
        private NativeArray<int> _rows;
        private NativeList<int> _cubes;
        private NativeList<float> _samples;
        private NativeList<int> _cells;
        private NativeList<float3> _vertices;
        private NativeList<float3> _normals;
        private NativeList<float4> _paint;
        private NativeList<int> _indices;
        private JobHandle _build;
        private bool _pending;

        internal ClaySurface()
        {
            const int cubes = 1024;
            var size = 2 * Half;
            _slots = new NativeArray<int>(size.x * size.y * size.z, Allocator.Persistent);
            _rows = new NativeArray<int>(size.y * size.z + 1, Allocator.Persistent);
            _cubes = new NativeList<int>(cubes, Allocator.Persistent);
            _samples = new NativeList<float>(cubes * Volume, Allocator.Persistent);
            _cells = new NativeList<int>(cubes * Volume, Allocator.Persistent);
            _vertices = new NativeList<float3>(40000, Allocator.Persistent);
            _normals = new NativeList<float3>(40000, Allocator.Persistent);
            _paint = new NativeList<float4>(40000, Allocator.Persistent);
            _indices = new NativeList<int>(240000, Allocator.Persistent);
        }

        public void Dispose()
        {
            // Scene unload may interrupt a drag. The workers still own these buffers.
            _build.Complete();
            _slots.Dispose();
            _rows.Dispose();
            _cubes.Dispose();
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

                // Return ownership to the main thread only once all jobs are done.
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

        private void Schedule(in ClayField field)
        {
            foreach (var piece in field.Pieces)
            {
                // The grid would cut it off. Negated so that it also catches NaN.
                if (!math.all(math.abs(piece.Center) <= Travel))
                {
                    throw new ArgumentOutOfRangeException(nameof(field), $"A part at {piece.Center} is outside the workspace");
                }
            }
            var find = new FindJob { Field = field, Half = Half, Slots = _slots }.Schedule(_slots.Length, 64);
            var list = new ListJob
            {
                Half = Half, Slots = _slots, Rows = _rows, Cubes = _cubes, Samples = _samples, Cells = _cells
            }.Schedule(find);
            var sample = new SampleJob
            {
                Field = field, Half = Half, Cubes = _cubes.AsDeferredJobArray(),
                Samples = _samples.AsDeferredJobArray(), Cells = _cells.AsDeferredJobArray()
            }.Schedule(_cubes, 4, list);
            var extract = new SurfaceNetsJob
            {
                Half = Half, Slots = _slots, Rows = _rows, Cubes = _cubes.AsDeferredJobArray(),
                Samples = _samples.AsDeferredJobArray(), Cells = _cells.AsDeferredJobArray(), Vertices = _vertices,
                Normals = _normals, Paint = _paint, Indices = _indices
            }.Schedule(sample);
            _build = new FinishJob
            {
                Field = field, Half = Half, Cubes = _cubes.AsDeferredJobArray(), Cells = _cells.AsDeferredJobArray(),
                Vertices = _vertices.AsDeferredJobArray(), Normals = _normals.AsDeferredJobArray(),
                Paint = _paint.AsDeferredJobArray()
            }.Schedule(_cubes, 4, extract);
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

        // The first sample of a cube, counted in steps from the middle of the workspace.
        private static int3 Corner(int cube, int3 half)
        {
            var size = 2 * half;
            var row = cube / size.x;
            return (new int3(cube % size.x, row % size.y, row / size.y) - half) * Side;
        }

        private static int3 Local(int index)
        {
            return new int3(index % Side, index / Side % Side, index / (Side * Side));
        }

        [BurstCompile]
        private struct FindJob : IJobParallelFor
        {
            public ClayField Field;
            public int3 Half;
            [WriteOnly] public NativeArray<int> Slots;

            public void Execute(int index)
            {
                // Only cells that the surface cuts count, and their corners lie within one diagonal of it.
                const float half = (Side - 1) / 2f;
                var distance = Field.Distance((Corner(index, Half) + new float3(half)) * Step);
                Slots[index] = math.abs(distance) <= (half + 1) * Step * Diagonal + ClayField.Rounding ? 0 : -1;
            }
        }

        [BurstCompile]
        private struct ListJob : IJob
        {
            public int3 Half;
            public NativeArray<int> Slots;
            [WriteOnly] public NativeArray<int> Rows;
            public NativeList<int> Cubes;
            public NativeList<float> Samples;
            public NativeList<int> Cells;

            public void Execute()
            {
                Cubes.Clear();
                for (var i = 0; i < Slots.Length; i++)
                {
                    if (i % (2 * Half.x) == 0)
                    {
                        Rows[i / (2 * Half.x)] = Cubes.Length;
                    }
                    if (Slots[i] >= 0)
                    {
                        Slots[i] = Cubes.Length;
                        Cubes.Add(i);
                    }
                }
                Rows[^1] = Cubes.Length;
                Samples.ResizeUninitialized(Cubes.Length * Volume);
                Cells.ResizeUninitialized(Cubes.Length * Volume);
            }
        }

        [BurstCompile]
        private struct SampleJob : IJobParallelForDefer
        {
            public ClayField Field;
            public int3 Half;
            [ReadOnly] public NativeArray<int> Cubes;
            [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<float> Samples;
            [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<int> Cells;

            public void Execute(int slot)
            {
                const float half = (Side - 1) / 2f;
                var corner = Corner(Cubes[slot], Half);
                var near = Field.Near((corner + new float3(half)) * Step, half * Step * Diagonal);
                for (var i = 0; i < Volume; i++)
                {
                    Samples[slot * Volume + i] = near.Distance((float3)(corner + Local(i)) * Step);
                    Cells[slot * Volume + i] = -1;
                }
            }
        }

        [BurstCompile]
        private struct SurfaceNetsJob : IJob
        {
            public int3 Half;
            [ReadOnly] public NativeArray<int> Slots;
            [ReadOnly] public NativeArray<int> Rows;
            [ReadOnly] public NativeArray<int> Cubes;
            [ReadOnly] public NativeArray<float> Samples;
            public NativeArray<int> Cells;
            public NativeList<float3> Vertices;
            public NativeList<float3> Normals;
            public NativeList<float4> Paint;
            public NativeList<int> Indices;

            // Goes through the whole workspace line by line, so the order of the vertices does not depend on the cubes.
            public void Execute()
            {
                Vertices.Clear();
                Indices.Clear();
                var size = 2 * Half;
                for (var z = 0; z < size.z * Side; z++)
                {
                    for (var y = 0; y < size.y * Side; y++)
                    {
                        var row = z / Side * size.y + y / Side;
                        for (var slot = Rows[row]; slot < Rows[row + 1]; slot++)
                        {
                            EmitLine(slot, (z % Side * Side + y % Side) * Side);
                        }
                    }
                }
                Normals.ResizeUninitialized(Vertices.Length);
                Paint.ResizeUninitialized(Vertices.Length);
            }

            private void EmitLine(int slot, int start)
            {
                for (var i = start; i < start + Side; i++)
                {
                    // A distance greater than the cell diagonal cannot cross zero here.
                    if (math.abs(Samples[slot * Volume + i]) <= 1.733f * Step)
                    {
                        EmitCell(Corner(Cubes[slot], Half) + Local(i), slot * Volume + i);
                    }
                }
            }

            private void EmitCell(int3 cell, int index)
            {
                if (!Corners(cell, 0, out var lower) || !Corners(cell, 1, out var upper) ||
                    math.all(math.min(lower, upper) >= 0) || math.all(math.max(lower, upper) < 0))
                {
                    return;
                }

                // Process the four parallel edges of each axis together.
                var count = Crossings(lower, upper, out var z);
                count += Crossings(new float4(lower.xz, upper.xz), new float4(lower.yw, upper.yw), out var x);
                count += Crossings(new float4(lower.xy, upper.xy), new float4(lower.zw, upper.zw), out var y);
                var sum = x.zxy + y.xzy + z;

                // One vertex per crossing cell. All four cells at each low edge now exist.
                Cells[index] = Vertices.Length;
                Vertices.Add((float3)cell * Step + sum * (Step / count));
                var right = new int3(1, 0, 0);
                Quad(cell, lower.x, lower.y, right.yxz, right.yzx);
                Quad(cell, lower.x, lower.z, right.yzx, right);
                Quad(cell, lower.x, upper.x, right, right.yxz);
            }

            // Four corners of a cell. Without a sample for one of them the surface cannot cut this cell.
            private readonly bool Corners(int3 cell, int z, out float4 corners)
            {
                var places = new int4(Find(cell + new int3(0, 0, z)), Find(cell + new int3(1, 0, z)),
                    Find(cell + new int3(0, 1, z)), Find(cell + new int3(1, 1, z)));
                var found = math.all(places >= 0);
                corners = found
                    ? new float4(Samples[places.x], Samples[places.y], Samples[places.z], Samples[places.w])
                    : default;
                return found;
            }

            private readonly int Find(int3 cell)
            {
                cell += Half * Side;
                var cube = cell / Side;
                if (math.any(cell < 0 | cube >= 2 * Half))
                {
                    return -1;
                }
                var slot = Slots[(cube.z * 2 * Half.y + cube.y) * 2 * Half.x + cube.x];
                var local = cell - cube * Side;
                return slot < 0 ? -1 : slot * Volume + (local.z * Side + local.y) * Side + local.x;
            }

            private static float Crossings(float4 a, float4 b, out float3 sum)
            {
                var crosses = (a < 0) != (b < 0);
                var mask = math.select(0f, 1f, crosses);
                var t = a / math.select(1f, a - b, crosses);
                sum = new float3(mask.y + mask.w, mask.z + mask.w, math.dot(t, mask));
                return math.csum(mask);
            }

            private void Quad(int3 cell, float from, float to, int3 u, int3 v)
            {
                var inside = from < 0;
                if (inside == (to < 0))
                {
                    return;
                }

                var a = Cells[Find(cell)];
                var b = Cells[Find(cell - (inside ? u : v))];
                var c = Cells[Find(cell - u - v)];
                var d = Cells[Find(cell - (inside ? v : u))];
                Indices.Add(a);
                Indices.Add(b);
                Indices.Add(c);
                Indices.Add(a);
                Indices.Add(c);
                Indices.Add(d);
            }
        }

        // Normals and paint for the vertices in each cube.
        [BurstCompile]
        private struct FinishJob : IJobParallelForDefer
        {
            public ClayField Field;
            public int3 Half;
            [ReadOnly] public NativeArray<int> Cubes;
            [ReadOnly] public NativeArray<int> Cells;
            [ReadOnly] public NativeArray<float3> Vertices;
            [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<float3> Normals;
            [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<float4> Paint;

            public void Execute(int slot)
            {
                // The last cells end one step past the last samples, and normals look a little further still.
                const float half = Side / 2f;
                var near = Field.Near((Corner(Cubes[slot], Half) + new float3(half)) * Step,
                    (half * Step + ClayField.NormalStep) * Diagonal);
                for (var i = slot * Volume; i < (slot + 1) * Volume; i++)
                {
                    var vertex = Cells[i];
                    if (vertex >= 0)
                    {
                        Normals[vertex] = near.Normal(Vertices[vertex]);
                        Paint[vertex] = near.PaintCoordinates(Vertices[vertex]);
                    }
                }
            }
        }
    }
}
