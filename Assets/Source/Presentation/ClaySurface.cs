using System;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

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
        // The quadric threshold of the lighter mesh: the root of the weighted mean squared distance, in units, from a
        // merged vertex to the planes merged into it. Not a bound on how far any point moves; ClayMeshTests measures that.
        // And the least cosine between a triangle and the clay's normals at its corners.
        internal const float Tolerance = 0.005f;
        internal const float Facing = 0.8f;
        // Seconds without an edit, and without a part in hand, before the mesh is made lighter. Nudges in a row then share
        // one lighter mesh instead of each waiting behind the last.
        internal const float Rest = 0.2f;
        internal static readonly float3 Travel = ShipBlueprint.Reach;
        // Cubes from the middle to each end of the workspace, enough for any design. Jobs get it from here: Burst keeps a
        // copy of static values, which went stale when the workspace changed size.
        private static readonly int3 Half = (int3)math.ceil((Travel + Farthest + MaxBlend) / (Side * Step));
        private static readonly ProfilerMarker UploadMarker = new("Clay.Upload");

        private readonly Renderer _renderer;
        private readonly Texture2D _brushes;
        // The place of each cube in the lists below, or -1 if the surface stays away from it.
        private NativeArray<int> _slots;
        // Where each row of cubes starts in the list of cubes.
        private NativeArray<int> _rows;
        private NativeList<int> _cubes;
        private NativeList<float> _samples;
        private NativeList<int> _cells;
        // Every cell the surface crosses, and the lighter mesh made from it once the edits stop. Each has its own packed
        // copy, so an edit never waits for the lighter mesh of the one before.
        private MeshLists _full;
        private MeshLists _light;
        private PackedMesh _wholePacked;
        private PackedMesh _lightPacked;
        private ClayField _buildField;
        private ClayField _reduceField;
        private JobHandle _build;
        // The lighter mesh reads the full lists first. The next edit only waits for that copy.
        private JobHandle _copied;
        private JobHandle _reduce;
        private bool _building;
        private bool _reducing;
        // Counts the edits. A lighter mesh made for an older one is thrown away.
        private int _revision;
        private int _reduceRevision;
        private int _lightRevision;
        // Whether the mesh shows the full surface of the latest edit, which still waits to be made lighter.
        private bool _heavy;
        private float _editedAt;

        // The mesh shows the lighter mesh of the latest edit, and nothing is being built.
        internal bool Light => !_building && !_heavy && _revision > 0 && _lightRevision == _revision;
        // Cubes the surface passes through, and how many of them the last edit meshed again.
        internal int ActiveBricks => _cubes.Length;
        internal int MeshedBricks => _cubes.Length;
        // The renderer, if any, gets the brushes that paint the mesh.
        internal ClaySurface(Renderer renderer = null)
        {
            const int cubes = 1024;
            const int vertices = 40000;
            var size = 2 * Half;
            _slots = new NativeArray<int>(size.x * size.y * size.z, Allocator.Persistent);
            _rows = new NativeArray<int>(size.y * size.z + 1, Allocator.Persistent);
            _cubes = new NativeList<int>(cubes, Allocator.Persistent);
            _samples = new NativeList<float>(cubes * Volume, Allocator.Persistent);
            _cells = new NativeList<int>(cubes * Volume, Allocator.Persistent);
            _full = new MeshLists(vertices);
            _light = new MeshLists(vertices / 4);
            _wholePacked = new PackedMesh(vertices);
            _lightPacked = new PackedMesh(vertices / 4);
            if (renderer != null)
            {
                _renderer = renderer;
                _brushes = ClayBrushes.Create();
                var block = new MaterialPropertyBlock();
                block.SetTexture(ClayBrushes.Property, _brushes);
                renderer.SetPropertyBlock(block);
            }
        }


        public void Dispose()
        {
            // Scene unload may interrupt a drag. The workers still own these buffers.
            _build.Complete();
            _reduce.Complete();
            _slots.Dispose();
            _rows.Dispose();
            _cubes.Dispose();
            _samples.Dispose();
            _cells.Dispose();
            _full.Dispose();
            _light.Dispose();
            _wholePacked.Dispose();
            _lightPacked.Dispose();
            if (_brushes != null)
            {
                // The renderer may already be gone with its scene.
                if (_renderer != null)
                {
                    _renderer.SetPropertyBlock(null);
                }
                CoreUtils.Destroy(_brushes);
            }
        }

        // Keep only the latest edit queued while a previous snapshot is being extracted. An edit shows the full surface
        // as soon as it can. Once edits have stopped for the given seconds, the lighter mesh replaces it: never while a
        // part is held, at once when the ship leaves.
        internal bool Update(Mesh mesh, in ClayField field, bool dirty, float rest = Rest)
        {
            if (_building && _build.IsCompleted)
            {
                // Return ownership to the main thread only once all jobs are done.
                _build.Complete();
                _building = false;
                Upload(mesh, _wholePacked, _buildField);
                _heavy = true;
            }
            if (_reducing && _reduce.IsCompleted)
            {
                _reduce.Complete();
                _reducing = false;
                // An edit on its way makes it old news, and a part in hand may make it so any moment. Made again later.
                if (!dirty && !float.IsPositiveInfinity(rest))
                {
                    ShowLight(mesh);
                }
            }
            if (dirty)
            {
                if (_building)
                {
                    return true;
                }
                Schedule(field);
                return false;
            }
            if (_heavy && !_reducing && !_building && Time.realtimeSinceStartup - _editedAt >= rest)
            {
                Lighten();
            }
            return false;
        }

        // Waits for the workers, so the mesh shows the latest edit, made lighter, when this returns. Shows nothing on the
        // way there. For tools and tests; the yard waits across frames instead.
        internal void Finish(Mesh mesh, in ClayField field, bool dirty)
        {
            _build.Complete();
            _reduce.Complete();
            var whole = _building || _heavy;
            _building = false;
            var reduced = _reducing && _reduceRevision == _revision;
            _reducing = false;
            if (dirty)
            {
                Schedule(field);
                _build.Complete();
                _building = false;
                whole = true;
                reduced = false;
            }
            if (whole && !reduced)
            {
                Lighten();
                _reduce.Complete();
                _reducing = false;
            }
            // Shown even if nothing changed: the mesh may be a new one.
            _lightRevision = _revision;
            Upload(mesh, _lightPacked, _reduceField);
            _heavy = false;
        }

        // Packs and uploads a mesh made elsewhere, as the surface would. For tests of the packing.
        internal static void Write(Mesh mesh, NativeList<float3> vertices, NativeList<float3> normals, NativeList<int> owners,
            NativeList<float> weights, NativeList<int> indices)
        {
            var packed = new PackedMesh(vertices.Length);
            try
            {
                new PackJob
                {
                    Mesh = new MeshLists
                    {
                        Vertices = vertices, Normals = normals, Owners = owners, Weights = weights, Indices = indices
                    },
                    Packed = packed
                }.Run();
                Upload(mesh, packed);
            }
            finally
            {
                packed.Dispose();
            }
        }

        // The whole surface of the latest finished build, without making it lighter. For tests.
        internal void ShowWhole(Mesh mesh)
        {
            _build.Complete();
            Upload(mesh, _wholePacked);
        }

        // Only the lighter mesh of the latest edit is shown. One made for an older edit is thrown away.
        private void ShowLight(Mesh mesh)
        {
            if (_reduceRevision != _revision || _building)
            {
                return;
            }
            _lightRevision = _revision;
            Upload(mesh, _lightPacked, _reduceField);
            _heavy = false;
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
            // The lighter mesh may still be copying the last full lists.
            var find = new FindJob { Field = field, Half = Half, Slots = _slots }.Schedule(_slots.Length, 64, _copied);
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
                Samples = _samples.AsDeferredJobArray(), Cells = _cells.AsDeferredJobArray(), Vertices = _full.Vertices,
                Normals = _full.Normals, Owners = _full.Owners, Weights = _full.Weights, Indices = _full.Indices
            }.Schedule(sample);
            var finish = new FinishJob
            {
                Field = field, Half = Half, Cubes = _cubes.AsDeferredJobArray(), Cells = _cells.AsDeferredJobArray(),
                Vertices = _full.Vertices.AsDeferredJobArray(), Normals = _full.Normals.AsDeferredJobArray(),
                Owners = _full.Owners.AsDeferredJobArray(), Weights = _full.Weights.AsDeferredJobArray()
            }.Schedule(_cubes, 4, extract);
            _build = new PackJob { Mesh = _full, Packed = _wholePacked }.Schedule(finish);
            _buildField = field;
            _building = true;
            _revision++;
            _editedAt = Time.realtimeSinceStartup;
        }

        // Works from the full surface already built, so the samples are not taken again.
        private void Lighten()
        {
            _copied = new CopyJob { From = _full, To = _light }.Schedule(_build);
            var reduce = new ClayReductionJob
            {
                Error = Tolerance, Facing = Facing, Vertices = _light.Vertices, Normals = _light.Normals,
                Owners = _light.Owners, Weights = _light.Weights, Indices = _light.Indices
            }.Schedule(_copied);
            _reduce = new PackJob { Mesh = _light, Packed = _lightPacked }.Schedule(reduce);
            _reduceField = _buildField;
            _reduceRevision = _revision;
            _reducing = true;
        }

        private void Upload(Mesh mesh, in PackedMesh packed, in ClayField field)
        {
            using var timing = UploadMarker.Auto();
            Upload(mesh, packed);
            if (_brushes != null)
            {
                ClayBrushes.Write(_brushes, field);
            }
        }

        private static void Upload(Mesh mesh, in PackedMesh packed)
        {
            const MeshUpdateFlags quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
            var count = packed.Vertices.Length;
            var wide = packed.WideIndices.Length > 0;
            var indices = wide ? packed.WideIndices.Length : packed.ShortIndices.Length;
            mesh.Clear();
            mesh.SetVertexBufferParams(count, ClayVertex.Layout);
            mesh.SetVertexBufferData(packed.Vertices.AsArray(), 0, 0, count, 0, quiet);
            if (wide)
            {
                mesh.SetIndexBufferParams(indices, IndexFormat.UInt32);
                mesh.SetIndexBufferData(packed.WideIndices.AsArray(), 0, 0, indices, quiet);
            }
            else
            {
                mesh.SetIndexBufferParams(indices, IndexFormat.UInt16);
                mesh.SetIndexBufferData(packed.ShortIndices.AsArray(), 0, 0, indices, quiet);
            }
            var bounds = new Bounds();
            bounds.SetMinMax(packed.Bounds[0], packed.Bounds[1]);
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, indices) { bounds = bounds, vertexCount = count }, quiet);
            mesh.bounds = bounds;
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
            private static readonly ProfilerMarker Marker = new("Clay.Sample");
            public ClayField Field;
            public int3 Half;
            [ReadOnly] public NativeArray<int> Cubes;
            [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<float> Samples;
            [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<int> Cells;

            public void Execute(int slot)
            {
                using var timing = Marker.Auto();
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
            private static readonly ProfilerMarker Marker = new("Clay.SurfaceNets");
            public int3 Half;
            [ReadOnly] public NativeArray<int> Slots;
            [ReadOnly] public NativeArray<int> Rows;
            [ReadOnly] public NativeArray<int> Cubes;
            [ReadOnly] public NativeArray<float> Samples;
            public NativeArray<int> Cells;
            public NativeList<float3> Vertices;
            public NativeList<float3> Normals;
            public NativeList<int> Owners;
            public NativeList<float> Weights;
            public NativeList<int> Indices;

            // Goes through the whole workspace line by line, so the order of the vertices does not depend on the cubes.
            public void Execute()
            {
                using var timing = Marker.Auto();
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
                Owners.ResizeUninitialized(Vertices.Length);
                Weights.ResizeUninitialized(Vertices.Length);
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
                Vertices.Add(Snap(cell, sum * (Step / count)));
                var right = new int3(1, 0, 0);
                Quad(cell, lower.x, lower.y, right.yxz, right.yzx);
                Quad(cell, lower.x, lower.z, right.yzx, right);
                Quad(cell, lower.x, upper.x, right, right.yxz);
            }

            // Where the vertex is drawn: in half precision, and first kept just over half a rounding step inside its own
            // cell, so that vertices of neighbouring cells stay more than a step apart and never meet once rounded. Every
            // later check, the normal and the bounds see these positions.
            private static float3 Snap(int3 cell, float3 offset)
            {
                var low = (float3)cell * Step;
                var margin = 0.51f * HalfStep(math.max(math.abs(low), math.abs(low + Step)));
                return new half3(low + math.clamp(offset, margin, Step - margin));
            }

            // The gap between neighbouring half values below this size.
            private static float3 HalfStep(float3 size)
            {
                var power = math.asfloat(math.asuint(size) & 0x7F800000u);
                return math.max(power / 1024, 1f / (1 << 24));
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
            private static readonly ProfilerMarker Marker = new("Clay.Finish");
            public ClayField Field;
            public int3 Half;
            [ReadOnly] public NativeArray<int> Cubes;
            [ReadOnly] public NativeArray<int> Cells;
            [ReadOnly] public NativeArray<float3> Vertices;
            [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<float3> Normals;
            [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<int> Owners;
            [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<float> Weights;

            public void Execute(int slot)
            {
                using var timing = Marker.Auto();
                // The last cells end one step past the last samples, and normals look a little further still.
                const float half = Side / 2f;
                var near = Field.Near((Corner(Cubes[slot], Half) + new float3(half)) * Step,
                    (half * Step + ClayField.NormalStep) * Diagonal, out var kept);
                for (var i = slot * Volume; i < (slot + 1) * Volume; i++)
                {
                    var vertex = Cells[i];
                    if (vertex >= 0)
                    {
                        Normals[vertex] = near.Normal(Vertices[vertex]);
                        Weights[vertex] = math.abs(near.PaintCoordinates(Vertices[vertex], out var owner).w);
                        Owners[vertex] = Original(kept, owner);
                    }
                }
            }

            // Where the owner of a pruned field sits among all pieces. Without pieces, the first, which paints nothing.
            private static int Original(int kept, int owner)
            {
                for (var i = 0; i < ClayField.MaxPieces; i++)
                {
                    if ((kept >> i & 1) != 0 && owner-- == 0)
                    {
                        return i;
                    }
                }
                return 0;
            }
        }

        // Positions are already in half precision, so the bounds are those of the drawn vertices. Index 0xFFFF restarts
        // strips on some GPUs, so 16-bit indices only go up to 65,535 vertices.
        [BurstCompile]
        private struct PackJob : IJob
        {
            private static readonly ProfilerMarker Marker = new("Clay.Pack");
            public MeshLists Mesh;
            public PackedMesh Packed;

            public void Execute()
            {
                using var timing = Marker.Auto();
                var vertices = Mesh.Vertices;
                var lower = new float3(float.MaxValue);
                var upper = new float3(float.MinValue);
                Packed.Vertices.ResizeUninitialized(vertices.Length);
                for (var i = 0; i < vertices.Length; i++)
                {
                    Packed.Vertices[i] = new ClayVertex(vertices[i], Mesh.Weights[i], Mesh.Normals[i], Mesh.Owners[i]);
                    lower = math.min(lower, vertices[i]);
                    upper = math.max(upper, vertices[i]);
                }
                Packed.Bounds[0] = vertices.Length > 0 ? lower : float3.zero;
                Packed.Bounds[1] = vertices.Length > 0 ? upper : float3.zero;
                Packed.ShortIndices.Clear();
                Packed.WideIndices.Clear();
                if (vertices.Length > ushort.MaxValue)
                {
                    Packed.WideIndices.CopyFrom(Mesh.Indices);
                    return;
                }
                Packed.ShortIndices.ResizeUninitialized(Mesh.Indices.Length);
                for (var i = 0; i < Mesh.Indices.Length; i++)
                {
                    Packed.ShortIndices[i] = (ushort)Mesh.Indices[i];
                }
            }
        }

        // A mesh ready to upload.
        private struct PackedMesh : IDisposable
        {
            public NativeList<ClayVertex> Vertices;
            public NativeList<ushort> ShortIndices;
            public NativeList<int> WideIndices;
            public NativeArray<float3> Bounds;

            internal PackedMesh(int capacity)
            {
                Vertices = new NativeList<ClayVertex>(capacity, Allocator.Persistent);
                ShortIndices = new NativeList<ushort>(6 * capacity, Allocator.Persistent);
                WideIndices = new NativeList<int>(Allocator.Persistent);
                Bounds = new NativeArray<float3>(2, Allocator.Persistent);
            }

            public void Dispose()
            {
                Vertices.Dispose();
                ShortIndices.Dispose();
                WideIndices.Dispose();
                Bounds.Dispose();
            }
        }

        [BurstCompile]
        private struct CopyJob : IJob
        {
            public MeshLists From;
            public MeshLists To;

            public void Execute()
            {
                To.Vertices.CopyFrom(From.Vertices);
                To.Normals.CopyFrom(From.Normals);
                To.Owners.CopyFrom(From.Owners);
                To.Weights.CopyFrom(From.Weights);
                To.Indices.CopyFrom(From.Indices);
            }
        }

        // A mesh before packing: positions, field normals, the piece that paints each vertex and how much, triangles.
        private struct MeshLists : IDisposable
        {
            public NativeList<float3> Vertices;
            public NativeList<float3> Normals;
            public NativeList<int> Owners;
            public NativeList<float> Weights;
            public NativeList<int> Indices;

            internal MeshLists(int capacity)
            {
                Vertices = new NativeList<float3>(capacity, Allocator.Persistent);
                Normals = new NativeList<float3>(capacity, Allocator.Persistent);
                Owners = new NativeList<int>(capacity, Allocator.Persistent);
                Weights = new NativeList<float>(capacity, Allocator.Persistent);
                Indices = new NativeList<int>(6 * capacity, Allocator.Persistent);
            }

            public void Dispose()
            {
                Vertices.Dispose();
                Normals.Dispose();
                Owners.Dispose();
                Weights.Dispose();
                Indices.Dispose();
            }
        }
    }

    // Twelve bytes: position and paint weight in half precision, then the normal and the piece that paints it.
    internal readonly struct ClayVertex : IEquatable<ClayVertex>
    {
        internal static readonly VertexAttributeDescriptor[] Layout =
        {
            new(VertexAttribute.Position, VertexAttributeFormat.Float16, 4),
            new(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4)
        };

        private readonly half4 _position;
        private readonly uint _normal;

        internal float Weight => _position.w;

        internal int Piece => (sbyte)(_normal >> 24);

        internal ClayVertex(float3 position, float weight, float3 normal, int owner)
        {
            _position = new half4(new float4(position, weight));
            var bytes = (uint4)(int4)math.round(new float4(normal * 127, owner)) & 0xff;
            _normal = bytes.x | bytes.y << 8 | bytes.z << 16 | bytes.w << 24;
        }

        public bool Equals(ClayVertex other)
        {
            return _position.Equals(other._position) && _normal == other._normal;
        }

        public override bool Equals(object other)
        {
            return other is ClayVertex vertex && Equals(vertex);
        }

        public override int GetHashCode()
        {
            return (int)math.hash(new uint3(math.hash(_position), _normal, 0));
        }
    }
}
