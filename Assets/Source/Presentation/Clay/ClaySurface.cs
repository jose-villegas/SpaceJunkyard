using System;
using System.Collections.Generic;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceJunkyard.Presentation.Clay
{
    // The surface of the clay, from bricks of samples kept between edits, and a lighter mesh made of it once the edits stop.
    // While edits come, the clay is drawn in units of bricks, and an edit uploads only the units it reached. The whole
    // surface is put together in the order of the grid only to be made lighter, and to leave with a ship.
    internal sealed class ClaySurface : IDisposable
    {
        internal const float MaxBlend = ShipBlueprint.MaxBlend;
        private const float Step = 0.05f;
        // Samples along one side of a brick.
        private const int Side = 8;
        // No piece reaches farther than this from its centre, however it is turned.
        internal const float Farthest = 1.45f;
        // The quadric threshold of the lighter mesh: the root of the weighted mean squared distance, in units, from a
        // merged vertex to the planes merged into it. Not a bound on how far any point moves; ClayMeshTests measures that.
        // And the least cosine between a triangle and the clay's normals at its corners.
        internal const float Tolerance = 0.005f;
        internal const float Facing = 0.8f;
        // Seconds without an edit, and without a part in hand, before the mesh is made lighter. Nudges in a row then share
        // one lighter mesh instead of each waiting behind the last.
        internal const float Rest = 0.2f;
        // Vertices the lighter mesh may keep for each piece of clay, the hull included, and at least and at most for a
        // vessel. Most ships stay within it at the usual error. Dozens of large holds don't, whatever their number: a ship
        // over its budget is loosened further, and one that is still over at the widest error keeps the rest.
        internal const int VerticesPerPiece = 250;
        internal const int LeastBudget = 16000;
        internal const int MostBudget = 32000;
        internal static readonly float3 Travel = ShipBlueprint.Reach;
        // Bricks from the middle to each end of the workspace, enough for any design. Jobs get it from here: Burst keeps a
        // copy of static values, which went stale when the workspace changed size.
        private static readonly int3 Half = (int3)math.ceil((Travel + Farthest + MaxBlend) / (Side * Step));
        private static readonly ProfilerMarker UploadMarker = new("Clay.Upload");
        // Lighter meshes still being made for clay that left with its ship, after the surface that began them is gone.
        private static readonly List<Delivery> Deliveries = new();

        private readonly Renderer _renderer;
        private readonly Texture2D _brushes;
        // The units as drawn: their meshes, and their renderers when there is a renderer to copy.
        private readonly List<Mesh> _unitMeshes = new();
        private readonly List<MeshRenderer> _unitRenderers = new();
        private ClayBricks _bricks;
        // Every cell the surface crosses, and the lighter mesh made from it once the edits stop. Each has its own packed
        // copy, so an edit never waits for the lighter mesh of the one before.
        private MeshLists _full;
        private MeshLists _light;
        private PackedMesh _wholePacked;
        private PackedMesh _lightPacked;
        private ClayField _buildField;
        private ClayField _reduceField;
        private JobHandle _build;
        // The whole surface in the order of the grid, packed. It reads the bricks, so the next edit waits for it.
        private JobHandle _merge;
        // The lighter mesh reads the full lists first. The next merge only waits for that copy.
        private JobHandle _copied;
        private JobHandle _reduce;
        private bool _building;
        private bool _merging;
        private bool _reducing;
        private int _uploaded;
        private bool _showingUnits;
        // Counts the edits. A lighter mesh made for an older one is thrown away.
        private int _revision;
        private int _reduceRevision;
        private int _lightRevision;
        // The edit last drawn in units, the one being merged whole, and the one whose whole surface is packed.
        private int _drawnRevision;
        private int _mergeRevision;
        private int _wholeRevision;
        // The lighter mesh of the latest edit belongs to a delivery now.
        private bool _handedOff;
        // Whether the mesh shows the full surface of the latest edit, which still waits to be made lighter.
        private bool _heavy;
        private float _editedAt;

        // The mesh shows the lighter mesh of the latest edit, and nothing is being built.
        internal bool Light => !_building && !_heavy && _revision > 0 && _lightRevision == _revision;
        // The latest edit is ready to leave with a ship, whole or lighter, and nothing is being built.
        internal bool Built => !_building && !_merging && _revision > 0 &&
            (_wholeRevision == _revision || _lightRevision == _revision);
        // Lighter meshes still to be delivered to clay that left.
        internal static int Undelivered => Deliveries.Count;
        // Bricks the surface passes through, and how many of them the last edit meshed again. Once the build is done.
        internal int ActiveBricks => _bricks.Active;
        internal int MeshedBricks => _bricks.Meshed;
        internal int CandidateBricks => _bricks.Candidates;
        internal long BrickBytes => _bricks.RetainedBytes();
        // The latest edit is drawn, in units while edits come, and how many units there are and how many it uploaded.
        internal bool Drawn => !_building && _revision > 0 && (_drawnRevision == _revision || _lightRevision == _revision);
        // The latest edit by its number, and the latest that is drawn.
        internal int Edit => _revision;
        internal int DrawnEdit => math.max(_drawnRevision, _lightRevision);
        internal int Units => _unitMeshes.Count;
        internal int UploadedUnits => _uploaded;
        // Changes with all that is drawn: an edit, and later the lighter mesh of the same edit.
        internal int Drawings { get; private set; }
        // Whether the units are drawn instead of the mesh.
        internal bool ShowingUnits => _showingUnits;
        // The renderer, if any, gets the brushes that paint the mesh.
        internal ClaySurface(Renderer renderer = null)
        {
            const int bricks = 1024;
            const int vertices = 40000;
            _bricks = new ClayBricks(bricks);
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
            // Scene unload may interrupt a drag. The workers still own these buffers. A lighter mesh may take them long yet,
            // so nothing here waits for it.
            _build.Complete();
            _merge.Complete();
            _copied.Complete();
            _bricks.Dispose();
            _full.Dispose();
            _wholePacked.Dispose();
            if (!_handedOff)
            {
                DropLight();
            }
            if (_brushes != null)
            {
                // The renderer may already be gone with its scene.
                if (_renderer != null)
                {
                    _renderer.SetPropertyBlock(null);
                }
                CoreUtils.Destroy(_brushes);
            }
            foreach (var unit in _unitRenderers)
            {
                if (unit != null)
                {
                    CoreUtils.Destroy(unit.gameObject);
                }
            }
            foreach (var unit in _unitMeshes)
            {
                CoreUtils.Destroy(unit);
            }
        }

        // The mesh of one unit, by its place in the list.
        internal Mesh UnitMesh(int unit)
        {
            return _unitMeshes[unit];
        }

        // Keep only the latest edit queued while a previous snapshot is being extracted. An edit is drawn in full as soon
        // as it can be. Once edits have stopped for the given seconds, the lighter mesh replaces it: never while a part is
        // held, at once when the ship leaves.
        internal bool Update(Mesh mesh, in ClayField field, bool dirty, float rest = Rest)
        {
            Collect(mesh, dirty, rest);
            if (dirty)
            {
                if (_building)
                {
                    return true;
                }
                Schedule(field);
                return false;
            }
            if (_heavy && !_building && Time.realtimeSinceStartup - _editedAt >= rest)
            {
                // Whole, the edit can leave with a ship even while the lighter mesh of an older one is still being made.
                Merge();
                if (!_reducing)
                {
                    Lighten();
                }
            }
            return false;
        }

        // Takes back whatever the workers finished, returning ownership to the main thread only once all its jobs are done.
        private void Collect(Mesh mesh, bool dirty, float rest)
        {
            if (_building && _build.IsCompleted)
            {
                FinishBuild();
                ShowUnits(true);
                _heavy = true;
            }
            if (_merging && _merge.IsCompleted)
            {
                _merge.Complete();
                _merging = false;
                _wholeRevision = _mergeRevision;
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
        }

        // Shows the latest edit on the mesh, whole if it is not yet lighter, so a ship can leave with it. Once Built.
        internal void ShowBuilt(Mesh mesh)
        {
            if (Light)
            {
                return;
            }
            if (_lightRevision == _revision)
            {
                ShowLight(mesh);
                return;
            }
            Upload(mesh, _wholePacked, _buildField);
            ShowUnits(false);
        }

        // Waits for the workers, so the mesh shows the latest edit, made lighter, when this returns. Shows nothing on the
        // way there. For tools and tests; the yard waits across frames instead.
        internal void Finish(Mesh mesh, in ClayField field, bool dirty)
        {
            var whole = _building || _heavy;
            FinishBuild();
            _merge.Complete();
            _merging = false;
            _reduce.Complete();
            var reduced = _reducing && _reduceRevision == _revision;
            _reducing = false;
            if (dirty)
            {
                Schedule(field);
                FinishBuild();
                whole = true;
                reduced = false;
            }
            if (whole && !reduced)
            {
                Lighten();
                _reduce.Complete();
                _reducing = false;
                _merging = false;
                _wholeRevision = _mergeRevision;
            }
            // Shown even if nothing changed: the mesh may be a new one.
            _lightRevision = _revision;
            Upload(mesh, _lightPacked, _reduceField);
            ShowUnits(false);
            _heavy = false;
        }

        // Most vertices of the lighter mesh of this field.
        internal static int Budget(in ClayField field)
        {
            return math.clamp(VerticesPerPiece * (field.Pieces.Length + 1), LeastBudget, MostBudget);
        }

        // The mesh left with a ship showing the latest edit, perhaps not yet made lighter. The lighter mesh is then made
        // and put on it after this surface is gone, unless the mesh is gone first. Call before Dispose.
        internal void HandOff(Mesh mesh)
        {
            if (Light || _revision == 0)
            {
                return;
            }
            FinishBuild();
            if (_reduceRevision != _revision)
            {
                // A lighter mesh of an older edit is no use to anyone, but may still be on its way.
                if (_reducing)
                {
                    DropLight();
                    _light = new MeshLists(LeastBudget);
                    _lightPacked = new PackedMesh(LeastBudget);
                }
                Lighten();
                JobHandle.ScheduleBatchedJobs();
            }
            Deliveries.Add(new Delivery { Mesh = mesh, Job = _reduce, Light = _light, Packed = _lightPacked });
            _handedOff = true;
            _reducing = false;
        }

        // Puts every lighter mesh that is ready on its clay, or all of them, waiting if need be.
        internal static void Deliver(bool all)
        {
            for (var i = Deliveries.Count - 1; i >= 0; i--)
            {
                var delivery = Deliveries[i];
                if (!all && !delivery.Job.IsCompleted)
                {
                    continue;
                }
                delivery.Job.Complete();
                if (delivery.Mesh != null)
                {
                    using var timing = UploadMarker.Auto();
                    Upload(delivery.Mesh, delivery.Packed);
                }
                delivery.Light.Dispose();
                delivery.Packed.Dispose();
                Deliveries.RemoveAt(i);
            }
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

        // The whole surface of the latest edit, in the order of the grid, without making it lighter. For tests.
        internal void ShowWhole(Mesh mesh)
        {
            FinishBuild();
            if (_wholeRevision != _revision && (!_merging || _mergeRevision != _revision))
            {
                _merge.Complete();
                _copied.Complete();
                _merge = new PackJob { Mesh = _full, Packed = _wholePacked }.Schedule(_bricks.Merge(_full, default));
                _mergeRevision = _revision;
            }
            _merge.Complete();
            _merging = false;
            _wholeRevision = _mergeRevision;
            Upload(mesh, _wholePacked);
        }

        // Takes back the bricks and units of the latest build and uploads the units it changed.
        private void FinishBuild()
        {
            _build.Complete();
            if (!_building)
            {
                return;
            }
            _building = false;
            using var timing = UploadMarker.Auto();
            var dirty = _bricks.DirtyUnits;
            _uploaded = dirty.Length;
            foreach (var unit in dirty)
            {
                while (_unitMeshes.Count <= unit.Unit)
                {
                    AddUnit();
                }
                Upload(_unitMeshes[unit.Unit], unit);
            }
            if (_brushes != null)
            {
                ClayBrushes.Write(_brushes, _buildField);
            }
            _drawnRevision = _revision;
        }

        // A mesh for one more unit, drawn like the renderer if there is one.
        private void AddUnit()
        {
            var mesh = new Mesh { name = "Clay unit", indexFormat = IndexFormat.UInt32 };
            mesh.MarkDynamic();
            _unitMeshes.Add(mesh);
            if (_renderer == null)
            {
                return;
            }
            var unit = new GameObject("Clay unit") { hideFlags = HideFlags.DontSave, layer = _renderer.gameObject.layer };
            unit.transform.SetParent(_renderer.transform, false);
            unit.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = unit.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = _renderer.sharedMaterials;
            renderer.shadowCastingMode = _renderer.shadowCastingMode;
            renderer.receiveShadows = _renderer.receiveShadows;
            renderer.renderingLayerMask = _renderer.renderingLayerMask;
            var block = new MaterialPropertyBlock();
            _renderer.GetPropertyBlock(block);
            renderer.SetPropertyBlock(block);
            renderer.enabled = _showingUnits;
            _unitRenderers.Add(renderer);
        }

        // Draws the units instead of the mesh, or the other way round.
        private void ShowUnits(bool units)
        {
            Drawings++;
            if (_showingUnits == units)
            {
                return;
            }
            _showingUnits = units;
            if (_renderer == null)
            {
                return;
            }
            _renderer.forceRenderingOff = units;
            foreach (var renderer in _unitRenderers)
            {
                renderer.enabled = units;
            }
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
            ShowUnits(false);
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
            // A merge of the last edit may still be reading the bricks.
            _build = _bricks.Schedule(field, Half, _merge);
            _buildField = field;
            _building = true;
            _revision++;
            _editedAt = Time.realtimeSinceStartup;
        }

        // Puts the whole surface of the latest edit together, once. Works from the bricks already built, so the samples are
        // not taken again.
        private void Merge()
        {
            if (_mergeRevision == _revision)
            {
                return;
            }
            // The lighter mesh of the last edit may still be copying the full lists.
            var merged = _bricks.Merge(_full, JobHandle.CombineDependencies(_build, _copied));
            _merge = new PackJob { Mesh = _full, Packed = _wholePacked }.Schedule(merged);
            _merging = true;
            _mergeRevision = _revision;
        }

        // Frees the lists of the lighter mesh once the workers are done with them, without waiting for that.
        private void DropLight()
        {
            _light.Dispose(_reduce);
            _lightPacked.Dispose(_reduce);
            JobHandle.ScheduleBatchedJobs();
        }

        private void Lighten()
        {
            Merge();
            _copied = new CopyJob { From = _full, To = _light }.Schedule(_merge);
            var reduce = new ClayReductionJob
            {
                Field = _buildField, Error = Tolerance, Facing = Facing, Budget = Budget(_buildField),
                Vertices = _light.Vertices, Normals = _light.Normals, Owners = _light.Owners, Weights = _light.Weights,
                Indices = _light.Indices
            }.Schedule(_copied);
            _reduce = new PackJob { Mesh = _light, Packed = _lightPacked }.Schedule(reduce);
            PartLibrary.Watch(_reduce);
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

        // One unit, from its range in the lists of the units the last edit changed.
        private void Upload(Mesh mesh, in ClayBricks.UnitRange unit)
        {
            const MeshUpdateFlags quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
            var vertices = unit.Vertices;
            var indices = unit.Indices;
            mesh.Clear();
            mesh.SetVertexBufferParams(vertices.y, ClayVertex.Layout);
            mesh.SetVertexBufferData(_bricks.UnitVertices.AsArray(), vertices.x, 0, vertices.y, 0, quiet);
            mesh.SetIndexBufferParams(indices.y, IndexFormat.UInt32);
            mesh.SetIndexBufferData(_bricks.UnitIndices.AsArray(), indices.x, 0, indices.y, quiet);
            var bounds = new Bounds();
            if (vertices.y > 0)
            {
                bounds.SetMinMax(unit.Lower, unit.Upper);
            }
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, indices.y) { bounds = bounds, vertexCount = vertices.y }, quiet);
            mesh.bounds = bounds;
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

        // A lighter mesh on its way to clay that has left.
        private struct Delivery
        {
            internal Mesh Mesh;
            internal JobHandle Job;
            internal MeshLists Light;
            internal PackedMesh Packed;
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

            internal void Dispose(JobHandle after)
            {
                Vertices.Dispose(after);
                ShortIndices.Dispose(after);
                WideIndices.Dispose(after);
                Bounds.Dispose(after);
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
        internal struct MeshLists : IDisposable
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

            internal void Dispose(JobHandle after)
            {
                Vertices.Dispose(after);
                Normals.Dispose(after);
                Owners.Dispose(after);
                Weights.Dispose(after);
                Indices.Dispose(after);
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
