using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;
using Unity.Mathematics;
using Unity.Profiling;

namespace SpaceJunkyard.Presentation
{
    // The samples and surface of the clay in bricks of 8 x 8 x 8 samples, kept between edits. Only bricks that the surface
    // passes through exist, found from the bounds of the pieces. An edit samples a brick again only where the pieces that
    // shape it changed, and meshes it again only where its samples, or those of a brick just above it, really changed.
    // While parts are edited, only the units of bricks that an edit reached are put together again, to be drawn on their
    // own. Once the edits stop, the bricks are merged in the order of the whole grid, so that mesh is the same, byte for
    // byte, as one made in a single pass over every sample.
    internal struct ClayBricks : IDisposable
    {
        private const float Step = 0.05f;
        // Samples along one side of a brick.
        private const int Side = 8;
        // A brick is sampled and finished in eight blocks, each this many samples or cells along a side.
        private const int BlockSide = Side / 2;
        // Up to this many pieces in a brick, looking for fewer in each block costs more than it saves.
        private const int FewSampled = 2;
        private const int FewFinished = 2;
        private const int Volume = Side * Side * Side;
        private const int LineCount = Side * Side;
        private const float Diagonal = 1.7321f;
        // A sample farther from the surface than the diagonal of a cell is not a corner of any cell that it cuts first.
        private const float CellReach = 1.733f * Step;
        // Bricks along one side of a unit, as a shift.
        private const int UnitShift = 3;
        private const int UnitSide = 1 << UnitShift;

        // The slot of each brick, by its place in the grid counted in bricks from the middle of the workspace.
        private NativeHashMap<int3, int> _slots;
        // Slots in the order of the grid: by z, then y, then x.
        private NativeList<int> _active;
        private NativeList<int3> _candidates;
        private NativeList<byte> _activity;
        private NativeHashSet<int3> _found;
        private NativeHashSet<int3> _removed;
        private NativeList<int> _free;
        private NativeReference<int> _generation;
        // Everything below has an entry for each slot, or a run of entries of fixed length.
        private NativeList<int3> _places;
        private NativeList<int> _seen;
        private NativeList<float> _samples;
        // The pieces that shape the samples, and those that give the normals and paint with where they sit in the field.
        private NativeList<NearPieces> _sampled;
        // The same for each block of a brick, one after another.
        private NativeList<NearPieces> _sampledBlocks;
        private NativeList<NearPieces> _finished;
        private NativeList<NearPieces> _finishedBlocks;
        // The field of the last edit, and which of its pieces this one changed.
        private NativeReference<ClayField> _before;
        private NativeReference<PartSet> _moved;
        // Each changed piece as it was and as it is, and how far the nearest pieces of each kind are from each brick.
        private NativeList<PieceChange> _changes;
        private NativeList<float4> _nearest;
        private NativeList<int2> _soft;
        private NativeList<BrickMesh> _meshes;
        // Where each line of cells starts in the vertices and quads of its brick.
        private NativeList<int2> _lines;
        // One more than the vertex of each cell in its brick, or 0. Then where that vertex went in the merged mesh.
        private NativeList<ushort> _cellVertex;
        private NativeList<int> _cellIndex;
        private NativeList<byte> _new;
        private NativeList<byte> _changed;
        private NativeList<byte> _refinish;
        private NativeList<byte> _remesh;
        // Units of bricks, by their place counted in units, and the ones the last edit changed, one after another.
        private NativeHashMap<int3, int> _unitSlots;
        private NativeList<UnitRange> _dirtyUnits;
        private NativeList<ClayVertex> _unitVertices;
        private NativeList<int> _unitIndices;
        // Only while a job runs, but kept so that no edit has to ask for it.
        private ClayScratch _scratch;

        internal ClayBricks(int capacity)
        {
            _slots = new NativeHashMap<int3, int>(capacity, Allocator.Persistent);
            _active = new NativeList<int>(capacity, Allocator.Persistent);
            _candidates = new NativeList<int3>(4 * capacity, Allocator.Persistent);
            _activity = new NativeList<byte>(4 * capacity, Allocator.Persistent);
            _found = new NativeHashSet<int3>(4 * capacity, Allocator.Persistent);
            _removed = new NativeHashSet<int3>(capacity, Allocator.Persistent);
            _free = new NativeList<int>(capacity, Allocator.Persistent);
            _generation = new NativeReference<int>(Allocator.Persistent);
            _places = new NativeList<int3>(capacity, Allocator.Persistent);
            _seen = new NativeList<int>(capacity, Allocator.Persistent);
            _samples = new NativeList<float>(capacity * Volume, Allocator.Persistent);
            _sampled = new NativeList<NearPieces>(capacity, Allocator.Persistent);
            _sampledBlocks = new NativeList<NearPieces>(8 * capacity, Allocator.Persistent);
            _finished = new NativeList<NearPieces>(capacity, Allocator.Persistent);
            _finishedBlocks = new NativeList<NearPieces>(8 * capacity, Allocator.Persistent);
            _before = new NativeReference<ClayField>(Allocator.Persistent);
            _moved = new NativeReference<PartSet>(Allocator.Persistent);
            _changes = new NativeList<PieceChange>(8, Allocator.Persistent);
            _nearest = new NativeList<float4>(capacity, Allocator.Persistent);
            _soft = new NativeList<int2>(capacity, Allocator.Persistent);
            _meshes = new NativeList<BrickMesh>(capacity, Allocator.Persistent);
            _lines = new NativeList<int2>(capacity * (LineCount + 1), Allocator.Persistent);
            _cellVertex = new NativeList<ushort>(capacity * Volume, Allocator.Persistent);
            _cellIndex = new NativeList<int>(capacity * Volume, Allocator.Persistent);
            _new = new NativeList<byte>(capacity, Allocator.Persistent);
            _changed = new NativeList<byte>(capacity, Allocator.Persistent);
            _refinish = new NativeList<byte>(capacity, Allocator.Persistent);
            _remesh = new NativeList<byte>(capacity, Allocator.Persistent);
            _unitSlots = new NativeHashMap<int3, int>(64, Allocator.Persistent);
            _dirtyUnits = new NativeList<UnitRange>(64, Allocator.Persistent);
            _unitVertices = new NativeList<ClayVertex>(16 * capacity, Allocator.Persistent);
            _unitIndices = new NativeList<int>(96 * capacity, Allocator.Persistent);
            _scratch = new ClayScratch(BlockSide * BlockSide, JobsUtility.ThreadIndexCount, Allocator.Persistent);
        }

        internal int Active
        {
            get { return _active.Length; }
        }

        // Units there have ever been, and the ones the last edit changed. Once its work is done.
        internal int Units
        {
            get { return _unitSlots.Count; }
        }

        internal NativeArray<UnitRange> DirtyUnits
        {
            get { return _dirtyUnits.AsArray(); }
        }

        // The vertices and triangles of the units the last edit changed, each unit's after the one before.
        internal NativeList<ClayVertex> UnitVertices
        {
            get { return _unitVertices; }
        }

        internal NativeList<int> UnitIndices
        {
            get { return _unitIndices; }
        }

        // Bricks that the last edit looked at, the surface may or may not pass through them.
        internal int Candidates
        {
            get { return _candidates.Length; }
        }

        // Bricks that the last edit meshed again.
        internal int Meshed
        {
            get
            {
                var count = 0;
                foreach (var slot in _active)
                {
                    count += _remesh[slot];
                }
                return count;
            }
        }

        // Bytes held between edits: every list at its capacity, each brick's own lists, and the hash tables by entry.
        internal readonly long RetainedBytes()
        {
            var bytes = _scratch.Bytes + (long)_samples.Capacity * sizeof(float);
            bytes += (long)(_sampled.Capacity + _finished.Capacity) * UnsafeUtility.SizeOf<NearPieces>();
            bytes += (long)(_sampledBlocks.Capacity + _finishedBlocks.Capacity) * UnsafeUtility.SizeOf<NearPieces>();
            bytes += UnsafeUtility.SizeOf<ClayField>() + UnsafeUtility.SizeOf<PartSet>();
            bytes += (long)_changes.Capacity * UnsafeUtility.SizeOf<PieceChange>() + (long)_nearest.Capacity * 16;
            bytes += (long)_soft.Capacity * 8;
            bytes += (long)_lines.Capacity * UnsafeUtility.SizeOf<int2>();
            bytes += (long)_cellVertex.Capacity * sizeof(ushort) + (long)_cellIndex.Capacity * sizeof(int);
            bytes += (long)_places.Capacity * UnsafeUtility.SizeOf<int3>() + (long)_seen.Capacity * sizeof(int);
            bytes += _new.Capacity + _changed.Capacity + _refinish.Capacity + _remesh.Capacity;
            bytes += (long)(_active.Capacity + _free.Capacity) * sizeof(int);
            bytes += (long)_candidates.Capacity * UnsafeUtility.SizeOf<int3>() + _activity.Capacity;
            bytes += (long)_meshes.Capacity * UnsafeUtility.SizeOf<BrickMesh>();
            foreach (var mesh in _meshes)
            {
                bytes += (long)mesh.Vertices.Capacity * UnsafeUtility.SizeOf<BrickVertex>();
                bytes += (long)mesh.Quads.Capacity * UnsafeUtility.SizeOf<int4>();
            }
            bytes += (long)_dirtyUnits.Capacity * UnsafeUtility.SizeOf<UnitRange>();
            bytes += (long)_unitVertices.Capacity * UnsafeUtility.SizeOf<ClayVertex>() + (long)_unitIndices.Capacity * sizeof(int);
            // A key, a value or none, the next entry and two buckets for each.
            const int link = 3 * sizeof(int);
            bytes += (long)_slots.Capacity * (UnsafeUtility.SizeOf<int3>() + sizeof(int) + link);
            bytes += (long)(_found.Capacity + _removed.Capacity) * (UnsafeUtility.SizeOf<int3>() + link);
            bytes += (long)_unitSlots.Capacity * (UnsafeUtility.SizeOf<int3>() + sizeof(int) + link);
            return bytes;
        }

        public void Dispose()
        {
            foreach (var mesh in _meshes)
            {
                mesh.Dispose();
            }
            _unitSlots.Dispose();
            _dirtyUnits.Dispose();
            _unitVertices.Dispose();
            _unitIndices.Dispose();
            _scratch.Dispose();
            _slots.Dispose();
            _active.Dispose();
            _candidates.Dispose();
            _activity.Dispose();
            _found.Dispose();
            _removed.Dispose();
            _free.Dispose();
            _generation.Dispose();
            _places.Dispose();
            _seen.Dispose();
            _samples.Dispose();
            _sampled.Dispose();
            _sampledBlocks.Dispose();
            _finished.Dispose();
            _finishedBlocks.Dispose();
            _before.Dispose();
            _moved.Dispose();
            _changes.Dispose();
            _nearest.Dispose();
            _soft.Dispose();
            _meshes.Dispose();
            _lines.Dispose();
            _cellVertex.Dispose();
            _cellIndex.Dispose();
            _new.Dispose();
            _changed.Dispose();
            _refinish.Dispose();
            _remesh.Dispose();
        }

        // Brings the bricks and the units they changed up to this field, once whoever still reads the bricks is done.
        internal readonly JobHandle Schedule(in ClayField field, int3 half, JobHandle reading)
        {
            var candidates = new CandidateJob
            {
                Field = field, Half = half, Candidates = _candidates, Activity = _activity, Found = _found, Before = _before,
                Moved = _moved, Changes = _changes
            }.Schedule(reading);
            var measure = new MeasureJob
            {
                Field = field, Candidates = _candidates.AsDeferredJobArray(), Activity = _activity.AsDeferredJobArray()
            }.Schedule(_candidates, 16, candidates);
            var slots = new SlotJob
            {
                Candidates = _candidates, Activity = _activity, Slots = _slots, Active = _active, Removed = _removed,
                Free = _free, Generation = _generation, Places = _places, Seen = _seen, Samples = _samples,
                Sampled = _sampled, SampledBlocks = _sampledBlocks, Finished = _finished,
                FinishedBlocks = _finishedBlocks, Nearest = _nearest, Soft = _soft, Meshes = _meshes, Lines = _lines,
                CellVertex = _cellVertex, CellIndex = _cellIndex, New = _new, Changed = _changed, Refinish = _refinish,
                Remesh = _remesh
            }.Schedule(measure);
            var sample = new SampleJob
            {
                Field = field, Active = _active.AsDeferredJobArray(), Places = _places.AsDeferredJobArray(),
                New = _new.AsDeferredJobArray(), Samples = _samples.AsDeferredJobArray(),
                Sampled = _sampled.AsDeferredJobArray(), SampledBlocks = _sampledBlocks.AsDeferredJobArray(),
                Finished = _finished.AsDeferredJobArray(), Moved = _moved,
                Changes = _changes.AsDeferredJobArray(), Nearest = _nearest.AsDeferredJobArray(),
                Soft = _soft.AsDeferredJobArray(),
                Changed = _changed.AsDeferredJobArray(), Refinish = _refinish.AsDeferredJobArray(), Scratch = _scratch
            }.Schedule(_active, 4, slots);
            var mark = new MarkJob
            {
                Active = _active.AsDeferredJobArray(), Places = _places.AsDeferredJobArray(), Slots = _slots,
                Removed = _removed, Changed = _changed.AsDeferredJobArray(), Remesh = _remesh.AsDeferredJobArray()
            }.Schedule(_active, 16, sample);
            var mesh = new MeshJob
            {
                Field = field, Active = _active.AsDeferredJobArray(), Places = _places.AsDeferredJobArray(), Slots = _slots,
                Samples = _samples.AsDeferredJobArray(), Finished = _finished.AsDeferredJobArray(),
                FinishedBlocks = _finishedBlocks.AsDeferredJobArray(), Moved = _moved,
                Meshes = _meshes.AsDeferredJobArray(),
                Lines = _lines.AsDeferredJobArray(), CellVertex = _cellVertex.AsDeferredJobArray(),
                Refinish = _refinish.AsDeferredJobArray(), Remesh = _remesh.AsDeferredJobArray(), Scratch = _scratch
            }.Schedule(_active, 2, mark);
            var units = new UnitMarkJob
            {
                Active = _active, Places = _places, Removed = _removed, Refinish = _refinish, Remesh = _remesh,
                UnitSlots = _unitSlots, Dirty = _dirtyUnits
            }.Schedule(mesh);
            var room = new UnitRoomJob
            {
                Dirty = _dirtyUnits.AsDeferredJobArray(), Slots = _slots, Meshes = _meshes.AsDeferredJobArray()
            }.Schedule(_dirtyUnits, 1, units);
            var start = new UnitStartJob { Dirty = _dirtyUnits, Vertices = _unitVertices, Indices = _unitIndices }.Schedule(room);
            return new UnitJob
            {
                Dirty = _dirtyUnits.AsDeferredJobArray(), Slots = _slots, Meshes = _meshes.AsDeferredJobArray(),
                CellVertex = _cellVertex.AsDeferredJobArray(), Vertices = _unitVertices.AsDeferredJobArray(),
                Indices = _unitIndices.AsDeferredJobArray()
            }.Schedule(_dirtyUnits, 1, start);
        }

        // Fills the full lists with the whole surface, in the order of the grid, after the given work.
        internal readonly JobHandle Merge(ClaySurface.MeshLists full, JobHandle after)
        {
            return new MergeJob
            {
                Active = _active, Places = _places, Slots = _slots, Meshes = _meshes, Lines = _lines,
                CellVertex = _cellVertex, CellIndex = _cellIndex, Full = full
            }.Schedule(after);
        }


        // The first sample of a brick, counted in steps from the middle of the workspace.
        private static int3 Corner(int3 place)
        {
            return place * Side;
        }

        private static int3 Local(int index)
        {
            return new int3(index % Side, index / Side % Side, index / (Side * Side));
        }

        // One step up or down along each axis whose bit is set: x, y, z.
        private static int3 Offset(int code)
        {
            return new int3(code & 1, code >> 1 & 1, code >> 2 & 1);
        }

        // Every brick whose middle may lie near the surface. Each soft piece can pull the melted surface out by a quarter
        // of the blend at most, and all of them together by less than one blend: below the nearest piece or the hull, the
        // gap that melting opens closes in on the blend but never reaches it. So the bounds of every piece and of the hull
        // grow by the smaller of the two.
        [BurstCompile]
        private struct CandidateJob : IJob
        {
            public ClayField Field;
            public int3 Half;
            public NativeList<int3> Candidates;
            public NativeList<byte> Activity;
            public NativeHashSet<int3> Found;
            public NativeReference<ClayField> Before;
            public NativeReference<PartSet> Moved;
            public NativeList<PieceChange> Changes;

            public void Execute()
            {
                var before = Before.Value;
                var moved = Field.Moved(before);
                Moved.Value = moved;
                Changes.Clear();
                // A change to the whole field leaves nothing to compare piece by piece.
                for (var i = moved.Next(-1); i < PartSet.Capacity - 1; i = moved.Next(i))
                {
                    Changes.Add(new PieceChange
                    {
                        Place = i, Was = i < before.Pieces.Length, Is = i < Field.Pieces.Length,
                        Before = i < before.Pieces.Length ? before.Pieces[i] : default,
                        After = i < Field.Pieces.Length ? Field.Pieces[i] : default
                    });
                }
                Before.Value = Field;
                Candidates.Clear();
                Found.Clear();
                var soft = 0;
                foreach (var piece in Field.Pieces)
                {
                    soft += piece.Hard ? 0 : 1;
                }
                var margin = (Side + 1) / 2f * Step * Diagonal + math.min(soft * Field.Blend / 4, Field.Blend) + 2 * Step;
                if (Field.HasHull)
                {
                    var hull = ClayField.HullBlock.xyz + ClayField.HullBlock.w;
                    Add(ClayField.HullCenter - hull, ClayField.HullCenter + hull, margin);
                }
                foreach (var piece in Field.Pieces)
                {
                    var extents = piece.Extents();
                    Add(piece.Center - extents, piece.Center + extents, margin);
                }
                Activity.ResizeUninitialized(Candidates.Length);
            }

            private void Add(float3 lower, float3 upper, float margin)
            {
                const float middle = (Side - 1) / 2f;
                var from = math.max((int3)math.ceil(((lower - margin) / Step - middle) / Side), -Half);
                var to = math.min((int3)math.floor(((upper + margin) / Step - middle) / Side), Half - 1);
                for (var z = from.z; z <= to.z; z++)
                {
                    for (var y = from.y; y <= to.y; y++)
                    {
                        for (var x = from.x; x <= to.x; x++)
                        {
                            if (Found.Add(new int3(x, y, z)))
                            {
                                Candidates.Add(new int3(x, y, z));
                            }
                        }
                    }
                }
            }
        }

        // Only cells that the surface cuts count, and their corners lie within one diagonal of it.
        [BurstCompile]
        private struct MeasureJob : IJobParallelForDefer
        {
            public ClayField Field;
            [ReadOnly] public NativeArray<int3> Candidates;
            [WriteOnly] public NativeArray<byte> Activity;

            public void Execute(int index)
            {
                const float half = (Side - 1) / 2f;
                var distance = Field.Distance((Corner(Candidates[index]) + new float3(half)) * Step);
                Activity[index] = (byte)(math.abs(distance) <= (half + 1) * Step * Diagonal + ClayField.Rounding ? 1 : 0);
            }
        }

        // Gives each brick the surface passes through a slot, frees the slots of the others, and puts them in grid order.
        [BurstCompile]
        private struct SlotJob : IJob
        {
            [ReadOnly] public NativeList<int3> Candidates;
            [ReadOnly] public NativeList<byte> Activity;
            public NativeHashMap<int3, int> Slots;
            public NativeList<int> Active;
            public NativeHashSet<int3> Removed;
            public NativeList<int> Free;
            public NativeReference<int> Generation;
            public NativeList<int3> Places;
            public NativeList<int> Seen;
            public NativeList<float> Samples;
            public NativeList<NearPieces> Sampled;
            public NativeList<NearPieces> SampledBlocks;
            public NativeList<NearPieces> Finished;
            public NativeList<NearPieces> FinishedBlocks;
            public NativeList<float4> Nearest;
            public NativeList<int2> Soft;
            public NativeList<BrickMesh> Meshes;
            public NativeList<int2> Lines;
            public NativeList<ushort> CellVertex;
            public NativeList<int> CellIndex;
            public NativeList<byte> New;
            public NativeList<byte> Changed;
            public NativeList<byte> Refinish;
            public NativeList<byte> Remesh;

            public void Execute()
            {
                var generation = ++Generation.Value;
                Removed.Clear();
                for (var i = 0; i < Candidates.Length; i++)
                {
                    if (Activity[i] != 0 && Slots.TryGetValue(Candidates[i], out var slot))
                    {
                        New[slot] = 0;
                        Seen[slot] = generation;
                    }
                }
                // Bricks the surface left go first, so the new ones take their slots instead of growing the lists.
                foreach (var slot in Active)
                {
                    if (Seen[slot] != generation)
                    {
                        Slots.Remove(Places[slot]);
                        Removed.Add(Places[slot]);
                        Free.Add(slot);
                    }
                }
                for (var i = 0; i < Candidates.Length; i++)
                {
                    if (Activity[i] != 0 && !Slots.ContainsKey(Candidates[i]))
                    {
                        var slot = Allocate(Candidates[i]);
                        New[slot] = 1;
                        Seen[slot] = generation;
                    }
                }
                var order = new NativeList<long>(Slots.Count, Allocator.Temp);
                foreach (var pair in Slots)
                {
                    order.Add(Order(pair.Key, pair.Value));
                }
                order.Sort();
                Active.Clear();
                foreach (var key in order)
                {
                    Active.Add((int)(key & uint.MaxValue));
                }
            }

            private int Allocate(int3 place)
            {
                int slot;
                if (Free.Length > 0)
                {
                    slot = Free[^1];
                    Free.Length--;
                }
                else
                {
                    slot = Places.Length;
                    Places.Add(default);
                    Seen.Add(0);
                    Samples.ResizeUninitialized(Samples.Length + Volume);
                    Sampled.Add(default);
                    SampledBlocks.ResizeUninitialized(SampledBlocks.Length + 8);
                    Finished.Add(default);
                    FinishedBlocks.ResizeUninitialized(FinishedBlocks.Length + 8);
                    Nearest.Add(default);
                    Soft.Add(default);
                    Meshes.Add(new BrickMesh(Allocator.Persistent));
                    Lines.ResizeUninitialized(Lines.Length + LineCount + 1);
                    CellVertex.Resize(CellVertex.Length + Volume, NativeArrayOptions.ClearMemory);
                    CellIndex.ResizeUninitialized(CellIndex.Length + Volume);
                    New.Add(0);
                    Changed.Add(0);
                    Refinish.Add(0);
                    Remesh.Add(0);
                }
                for (var block = 0; block < 8; block++)
                {
                    SampledBlocks[slot * 8 + block] = NearPieces.Unknown;
                    FinishedBlocks[slot * 8 + block] = NearPieces.Unknown;
                }
                Places[slot] = place;
                Slots.Add(place, slot);
                return slot;
            }

            // Grid order as one number: z, then y, then x, each with room for 512 bricks either side of the middle.
            private static long Order(int3 place, int slot)
            {
                var key = (long)(place.z + 512) << 20 | (long)(place.y + 512) << 10 | (long)(place.x + 512);
                return key << 32 | (uint)slot;
            }
        }

        // Samples a brick again only if the pieces that shape it changed, and tells whether any sample did. Also finds the
        // pieces that give its normals and paint. Each edit looks at every brick, so the pieces a brick kept are those of
        // the edit before: the same places, none of them changed, means the same pieces. Where every changed piece stays
        // far, before and after, the near fields are not even made again: they cannot have changed.
        [BurstCompile]
        private struct SampleJob : IJobParallelForDefer
        {
            private static readonly ProfilerMarker Marker = new("Clay.Sample");
            public ClayField Field;
            public ClayScratch Scratch;
            [ReadOnly] public NativeArray<int> Active;
            [ReadOnly] public NativeArray<int3> Places;
            [ReadOnly] public NativeArray<byte> New;
            [NativeDisableParallelForRestriction] public NativeArray<float> Samples;
            [NativeDisableParallelForRestriction] public NativeArray<NearPieces> Sampled;
            [NativeDisableParallelForRestriction] public NativeArray<NearPieces> SampledBlocks;
            [NativeDisableParallelForRestriction] public NativeArray<NearPieces> Finished;
            [ReadOnly] public NativeReference<PartSet> Moved;
            [ReadOnly] public NativeArray<PieceChange> Changes;
            [NativeDisableParallelForRestriction] public NativeArray<float4> Nearest;
            [NativeDisableParallelForRestriction] public NativeArray<int2> Soft;
            [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<byte> Changed;
            [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<byte> Refinish;

            public void Execute(int index)
            {
                using var timing = Marker.Auto();
                const float half = (Side - 1) / 2f;
                var slot = Active[index];
                var corner = Corner(Places[slot]);
                var fresh = New[slot] != 0;
                var moved = Moved.Value;
                var whole = moved.Contains(PartSet.Capacity - 1);
                var nearest = Nearest[slot];
                var soft = Soft[slot];
                var center = (corner + new float3(half)) * Step;
                var radius = half * Step * Diagonal;
                var changed = fresh;
                if (fresh || whole || !Left(center, radius, nearest.xy, soft.x))
                {
                    var near = Field.Near(center, radius, out var shaping, out var shaped, out soft.x);
                    nearest.xy = shaped;
                    var sampled = new NearPieces { Kept = shaping, ClearOfHull = near.ClearOfHull };
                    if (fresh || !sampled.Same(Sampled[slot], moved))
                    {
                        Sampled[slot] = sampled;
                        changed |= Resample(slot, corner, near, moved);
                    }
                }
                Changed[slot] = (byte)(changed ? 1 : 0);
                // The last cells end one step past the last samples, and normals look a little further still.
                const float edge = Side / 2f;
                center = (corner + new float3(edge)) * Step;
                radius = (edge * Step + ClayField.NormalStep) * Diagonal;
                var refinish = fresh;
                if (fresh || whole || !Left(center, radius, nearest.zw, soft.y))
                {
                    var finished = Field.Near(center, radius, out var kept, out var finishing, out soft.y);
                    nearest.zw = finishing;
                    var pieces = new NearPieces { Kept = kept, ClearOfHull = finished.ClearOfHull };
                    refinish |= !pieces.Same(Finished[slot], moved);
                    if (refinish)
                    {
                        Finished[slot] = pieces;
                    }
                }
                Nearest[slot] = nearest;
                Soft[slot] = soft;
                Refinish[slot] = (byte)(refinish ? 1 : 0);
            }

            // Samples a brick block by block, from only the pieces that matter in each where it has many: where parts are
            // crowded, far fewer matter within a block than somewhere in the brick. A block that lies clear of the surface
            // only needs to tell its side, and one whose own pieces are all as they were keeps its samples. Tells whether
            // the surface may have changed.
            private bool Resample(int slot, int3 corner, in ClayField brick, in PartSet moved)
            {
                var first = slot * Volume;
                const float half = (BlockSide - 1) / 2f;
                const float radius = half * Step * Diagonal;
                var changed = false;
                for (var block = 0; block < 8; block++)
                {
                    var low = Offset(block) * BlockSide;
                    var center = (corner + low + new float3(half)) * Step;
                    var before = SampledBlocks[slot * 8 + block];
                    SampledBlocks[slot * 8 + block] = NearPieces.Unknown;
                    var away = brick.Distance(center);
                    if (math.abs(away) > radius + CellReach + ClayField.Rounding)
                    {
                        changed |= Clear(first, low, math.select(1f, -1f, away < 0));
                    }
                    else if (brick.Pieces.Length <= FewSampled)
                    {
                        changed |= Fill(first, corner, low, brick);
                    }
                    else
                    {
                        var near = brick.Near(center, radius, out var within);
                        var pieces = new NearPieces { Kept = Sampled[slot].Kept.Pick(within), ClearOfHull = near.ClearOfHull };
                        SampledBlocks[slot * 8 + block] = pieces;
                        changed |= !pieces.Same(before, moved) && Fill(first, corner, low, near);
                    }
                }
                return changed;
            }

            // The samples of one block.
            private bool Fill(int first, int3 corner, int3 low, in ClayField near)
            {
                // A row along x in each entry, which is as long as a block is wide.
                const int rows = BlockSide * BlockSide;
                var run = Scratch.Run(near, rows, JobsUtility.ThreadIndex);
                var points = run.Points;
                for (var row = 0; row < rows; row++)
                {
                    var from = corner + low + InBlock(row * BlockSide);
                    points[row] = new float4x3((float4)(from.x + new int4(0, 1, 2, 3)) * Step, from.y * Step, from.z * Step);
                }
                run.Measure();
                var changed = false;
                for (var i = 0; i < rows * BlockSide; i++)
                {
                    changed |= Set(first + Index(low + InBlock(i)), run.Distances[i / BlockSide][i % BlockSide]);
                }
                return changed;
            }

            // The same value all over a block that the surface stays clear of.
            private bool Clear(int first, int3 low, float side)
            {
                var changed = false;
                for (var i = 0; i < BlockSide * BlockSide * BlockSide; i++)
                {
                    changed |= Set(first + Index(low + InBlock(i)), side);
                }
                return changed;
            }

            // Tells whether the surface may see the difference. It never does while a sample stays on its side and out of
            // reach: no cell starts there, and no edge from there crosses it.
            private bool Set(int index, float sample)
            {
                var before = Samples[index];
                Samples[index] = sample;
                var same = math.asuint(sample) == math.asuint(before);
                var apart = math.min(sample, before) > CellReach | math.max(sample, before) < -CellReach;
                return !(same | apart);
            }

            private static int3 InBlock(int index)
            {
                return new int3(index % BlockSide, index / BlockSide % BlockSide, index / (BlockSide * BlockSide));
            }

            private static int Index(int3 local)
            {
                return (local.z * Side + local.y) * Side + local.x;
            }

            // Whether Near leaves out every changed piece, where it was and where it is.
            private readonly bool Left(float3 center, float radius, float2 nearest, int soft)
            {
                foreach (var change in Changes)
                {
                    if (change.Was && !Field.Leaves(change.Before, change.Place, center, radius, nearest, soft) ||
                        change.Is && !Field.Leaves(change.After, change.Place, center, radius, nearest, soft))
                    {
                        return false;
                    }
                }
                return true;
            }
        }

        // A brick's cells read the samples of the bricks just above it along each axis, so it is meshed again when any
        // of those changed, came or went.
        [BurstCompile]
        private struct MarkJob : IJobParallelForDefer
        {
            [ReadOnly] public NativeArray<int> Active;
            [ReadOnly] public NativeArray<int3> Places;
            [ReadOnly] public NativeHashMap<int3, int> Slots;
            [ReadOnly] public NativeHashSet<int3> Removed;
            [ReadOnly] public NativeArray<byte> Changed;
            [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<byte> Remesh;

            public void Execute(int index)
            {
                var slot = Active[index];
                var remesh = Changed[slot] != 0;
                for (var code = 1; code < 8 && !remesh; code++)
                {
                    var above = Places[slot] + Offset(code);
                    remesh = Removed.Contains(above) || Slots.TryGetValue(above, out var other) && Changed[other] != 0;
                }
                Remesh[slot] = (byte)(remesh ? 1 : 0);
            }
        }

        // Surface Nets within one brick, then normals and paint for its vertices. Quads name their corners by cell, so
        // they can be put together in any order.
        [BurstCompile]
        private struct MeshJob : IJobParallelForDefer
        {
            private static readonly ProfilerMarker SurfaceNetsMarker = new("Clay.SurfaceNets");
            private static readonly ProfilerMarker FinishMarker = new("Clay.Finish");
            public ClayScratch Scratch;
            [ReadOnly] public NativeArray<int> Active;
            [ReadOnly] public NativeArray<int3> Places;
            [ReadOnly] public NativeHashMap<int3, int> Slots;
            public ClayField Field;
            [ReadOnly] public NativeArray<float> Samples;
            [ReadOnly] public NativeArray<NearPieces> Finished;
            [NativeDisableParallelForRestriction] public NativeArray<NearPieces> FinishedBlocks;
            [ReadOnly] public NativeReference<PartSet> Moved;
            [NativeDisableParallelForRestriction] public NativeArray<BrickMesh> Meshes;
            [NativeDisableParallelForRestriction] public NativeArray<int2> Lines;
            [NativeDisableParallelForRestriction] public NativeArray<ushort> CellVertex;
            [ReadOnly] public NativeArray<byte> Refinish;
            [ReadOnly] public NativeArray<byte> Remesh;

            public void Execute(int index)
            {
                var slot = Active[index];
                if (Remesh[slot] == 0 && Refinish[slot] == 0)
                {
                    return;
                }
                var mesh = Meshes[slot];
                var before = default(UnsafeList<BrickVertex>);
                if (Remesh[slot] != 0)
                {
                    using var timing = SurfaceNetsMarker.Auto();
                    before = new UnsafeList<BrickVertex>(math.max(1, mesh.Vertices.Length), Allocator.Temp);
                    before.CopyFrom(mesh.Vertices);
                    Extract(slot, ref mesh);
                }
                using (FinishMarker.Auto())
                {
                    Finish(slot, mesh, before);
                }
                Meshes[slot] = mesh;
            }

            private void Extract(int slot, ref BrickMesh mesh)
            {
                var place = Places[slot];
                // This brick and the ones above it, by the same bits as Offset.
                var above = new FixedList64Bytes<int> { slot };
                for (var code = 1; code < 8; code++)
                {
                    above.Add(Slots.TryGetValue(place + Offset(code), out var other) ? other : -1);
                }
                mesh.Vertices.Clear();
                mesh.Quads.Clear();
                for (var line = 0; line < LineCount; line++)
                {
                    Lines[slot * (LineCount + 1) + line] = new int2(mesh.Vertices.Length, mesh.Quads.Length);
                    for (var i = line * Side; i < (line + 1) * Side; i++)
                    {
                        CellVertex[slot * Volume + i] = 0;
                        // A distance greater than the cell diagonal cannot cross zero here.
                        if (math.abs(Samples[slot * Volume + i]) <= CellReach)
                        {
                            EmitCell(Corner(place), i, above, ref mesh, slot);
                        }
                    }
                }
                Lines[slot * (LineCount + 1) + LineCount] = new int2(mesh.Vertices.Length, mesh.Quads.Length);
            }

            private void EmitCell(int3 corner, int index, in FixedList64Bytes<int> above, ref BrickMesh mesh, int slot)
            {
                var local = Local(index);
                if (!Corners(local, 0, above, out var lower) || !Corners(local, 1, above, out var upper) ||
                    math.all(math.min(lower, upper) >= 0) || math.all(math.max(lower, upper) < 0))
                {
                    return;
                }

                // Process the four parallel edges of each axis together.
                var count = Crossings(lower, upper, out var z);
                count += Crossings(new float4(lower.xz, upper.xz), new float4(lower.yw, upper.yw), out var x);
                count += Crossings(new float4(lower.xy, upper.xy), new float4(lower.zw, upper.zw), out var y);
                var sum = x.zxy + y.xzy + z;

                // One vertex per crossing cell. All four cells at each low edge come earlier in the grid.
                CellVertex[slot * Volume + index] = (ushort)(mesh.Vertices.Length + 1);
                var quads = mesh.Quads.Length;
                var right = new int3(1, 0, 0);
                Quad(ref mesh, local, lower.x, lower.y, right.yxz, right.yzx);
                Quad(ref mesh, local, lower.x, lower.z, right.yzx, right);
                Quad(ref mesh, local, lower.x, upper.x, right, right.yxz);
                mesh.Vertices.Add(new BrickVertex
                {
                    Position = Snap(corner + local, sum * (Step / count)), Cell = (short)index,
                    Quads = (byte)(mesh.Quads.Length - quads)
                });
            }

            // Four corners of a cell. Without a sample for one of them the surface cannot cut this cell.
            private readonly bool Corners(int3 local, int z, in FixedList64Bytes<int> above, out float4 corners)
            {
                var places = new int4(Sample(local + new int3(0, 0, z), above), Sample(local + new int3(1, 0, z), above),
                    Sample(local + new int3(0, 1, z), above), Sample(local + new int3(1, 1, z), above));
                var found = math.all(places >= 0);
                corners = found
                    ? new float4(Samples[places.x], Samples[places.y], Samples[places.z], Samples[places.w])
                    : default;
                return found;
            }

            // A sample of this brick or one above it, from its place counted from this brick's first sample.
            private static int Sample(int3 local, in FixedList64Bytes<int> above)
            {
                var slot = above[local.x / Side | local.y / Side << 1 | local.z / Side << 2];
                local %= Side;
                return slot < 0 ? -1 : slot * Volume + (local.z * Side + local.y) * Side + local.x;
            }

            private static void Quad(ref BrickMesh mesh, int3 cell, float from, float to, int3 u, int3 v)
            {
                var inside = from < 0;
                if (inside == (to < 0))
                {
                    return;
                }
                mesh.Quads.Add(new int4(Cell(cell), Cell(cell - (inside ? u : v)), Cell(cell - u - v),
                    Cell(cell - (inside ? v : u))));
            }

            // A cell of this brick or one below it: its place in that brick, and which way that brick lies.
            private static int Cell(int3 local)
            {
                var below = math.select(int3.zero, new int3(1), local < 0);
                local &= Side - 1;
                return (local.z * Side + local.y) * Side + local.x | (below.x | below.y << 1 | below.z << 2) << 9;
            }

            // Before holds the vertices from the last time, if the surface was extracted again since.
            private void Finish(int slot, BrickMesh mesh, in UnsafeList<BrickVertex> before)
            {
                var kept = Finished[slot].Kept;
                var brick = Field.Subset(kept, Finished[slot].ClearOfHull);
                if (brick.Pieces.Length > FewFinished)
                {
                    for (var block = 0; block < 8; block++)
                    {
                        FinishBlock(slot, mesh, before, brick, block);
                    }
                    return;
                }
                var run = Scratch.Run(brick, 2, JobsUtility.ThreadIndex);
                for (var i = 0; i < mesh.Vertices.Length; i++)
                {
                    ref var vertex = ref mesh.Vertices.ElementAt(i);
                    vertex.Owner = Original(kept, Paint(ref vertex, brick, run));
                }
                for (var block = 0; block < 8; block++)
                {
                    FinishedBlocks[slot * 8 + block] = NearPieces.Unknown;
                }
            }

            // The vertices of one block, from only the pieces that matter to their normals and paint. While those are all as
            // they were, so is every vertex that was there before.
            private void FinishBlock(int slot, BrickMesh mesh, in UnsafeList<BrickVertex> before, in ClayField brick, int block)
            {
                const float edge = BlockSide / 2f;
                var near = default(ClayField);
                var run = default(ClayRun);
                var pieces = NearPieces.Unknown;
                var made = false;
                var ready = false;
                var same = false;
                var old = 0;
                for (var i = 0; i < mesh.Vertices.Length; i++)
                {
                    ref var vertex = ref mesh.Vertices.ElementAt(i);
                    var place = Local(vertex.Cell) / BlockSide;
                    if ((place.x | place.y << 1 | place.z << 2) != block)
                    {
                        continue;
                    }
                    if (!made)
                    {
                        made = true;
                        near = brick.Near((Corner(Places[slot]) + Offset(block) * BlockSide + new float3(edge)) * Step,
                            (edge * Step + ClayField.NormalStep) * Diagonal, out var within);
                        pieces = new NearPieces { Kept = Finished[slot].Kept.Pick(within), ClearOfHull = near.ClearOfHull };
                        same = pieces.Same(FinishedBlocks[slot * 8 + block], Moved.Value);
                        if (same && !before.IsCreated)
                        {
                            break;
                        }
                    }
                    if (!same || !Keep(ref vertex, before, ref old))
                    {
                        // Most blocks of an edit keep every vertex and never need it.
                        run = ready ? run : Scratch.Run(near, 2, JobsUtility.ThreadIndex);
                        ready = true;
                        vertex.Owner = Original(pieces.Kept, Paint(ref vertex, near, run));
                    }
                }
                FinishedBlocks[slot * 8 + block] = pieces;
            }

            // Takes the normal and paint of the vertex from the one in the same cell and place before, if there was one.
            // Both lists are in the order of the cells, and old only moves on.
            private static bool Keep(ref BrickVertex vertex, in UnsafeList<BrickVertex> before, ref int old)
            {
                while (old < before.Length && before[old].Cell < vertex.Cell)
                {
                    old++;
                }
                if (old == before.Length || before[old].Cell != vertex.Cell ||
                    math.any(math.asuint(before[old].Position) != math.asuint(vertex.Position)))
                {
                    return false;
                }
                vertex.Normal = before[old].Normal;
                vertex.Weight = before[old].Weight;
                vertex.Owner = before[old].Owner;
                return true;
            }

            // Gives the vertex its normal and paint, and returns the place in this field of the piece it is painted by.
            private static int Paint(ref BrickVertex vertex, in ClayField near, in ClayRun run)
            {
                vertex.Normal = run.Normal(vertex.Position);
                vertex.Weight = near.PaintCoordinates(vertex.Position, out var owner).w;
                return owner;
            }

            // Where the owner of a pruned field sits among all pieces. Without pieces, the first, which paints nothing.
            private static int Original(in PartSet kept, int owner)
            {
                for (var i = kept.Next(-1); i < PartSet.Capacity; i = kept.Next(i))
                {
                    if (owner-- == 0)
                    {
                        return i;
                    }
                }
                return 0;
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

            private static float Crossings(float4 a, float4 b, out float3 sum)
            {
                var crosses = (a < 0) != (b < 0);
                var mask = math.select(0f, 1f, crosses);
                var t = a / math.select(1f, a - b, crosses);
                sum = new float3(mask.y + mask.w, mask.z + mask.w, math.dot(t, mask));
                return math.csum(mask);
            }
        }

        // A brick that changed or went changes its own unit, and those of the bricks just above it: their quads reach
        // into it. Units are made as the surface first reaches them, and kept.
        [BurstCompile]
        private struct UnitMarkJob : IJob
        {
            [ReadOnly] public NativeList<int> Active;
            [ReadOnly] public NativeList<int3> Places;
            [ReadOnly] public NativeHashSet<int3> Removed;
            [ReadOnly] public NativeList<byte> Refinish;
            [ReadOnly] public NativeList<byte> Remesh;
            public NativeHashMap<int3, int> UnitSlots;
            public NativeList<UnitRange> Dirty;

            public void Execute()
            {
                var marked = new NativeHashSet<int3>(64, Allocator.Temp);
                foreach (var slot in Active)
                {
                    if (Remesh[slot] != 0 || Refinish[slot] != 0)
                    {
                        Mark(Places[slot], ref marked);
                    }
                }
                foreach (var place in Removed)
                {
                    Mark(place, ref marked);
                }
                Dirty.Clear();
                foreach (var unit in marked)
                {
                    if (!UnitSlots.TryGetValue(unit, out var slot))
                    {
                        slot = UnitSlots.Count;
                        UnitSlots.Add(unit, slot);
                    }
                    Dirty.Add(new UnitRange { Unit = slot, Place = unit });
                }
                Dirty.Sort();
            }

            private static void Mark(int3 place, ref NativeHashSet<int3> marked)
            {
                for (var code = 0; code < 8; code++)
                {
                    marked.Add(place + Offset(code) >> UnitShift);
                }
            }
        }

        // Most that a unit can take: every vertex of its own bricks and of those just below them, and two triangles for
        // each quad of its own.
        [BurstCompile]
        private struct UnitRoomJob : IJobParallelForDefer
        {
            [NativeDisableParallelForRestriction] public NativeArray<UnitRange> Dirty;
            [ReadOnly] public NativeHashMap<int3, int> Slots;
            [ReadOnly] public NativeArray<BrickMesh> Meshes;

            public void Execute(int index)
            {
                var unit = Dirty[index];
                var origin = unit.Place * UnitSide;
                unit.Vertices.y = 0;
                unit.Indices.y = 0;
                for (var i = 0; i < (UnitSide + 1) * (UnitSide + 1) * (UnitSide + 1); i++)
                {
                    var local = new int3(i % (UnitSide + 1), i / (UnitSide + 1) % (UnitSide + 1),
                        i / ((UnitSide + 1) * (UnitSide + 1))) - 1;
                    if (Slots.TryGetValue(origin + local, out var slot))
                    {
                        unit.Vertices.y += Meshes[slot].Vertices.Length;
                        unit.Indices.y += math.all(local >= 0) ? 6 * Meshes[slot].Quads.Length : 0;
                    }
                }
                Dirty[index] = unit;
            }
        }

        // Where each unit's room starts, one after another, and the lists grown to hold them all.
        [BurstCompile]
        private struct UnitStartJob : IJob
        {
            public NativeList<UnitRange> Dirty;
            public NativeList<ClayVertex> Vertices;
            public NativeList<int> Indices;

            public void Execute()
            {
                var vertices = 0;
                var indices = 0;
                for (var d = 0; d < Dirty.Length; d++)
                {
                    var unit = Dirty[d];
                    unit.Vertices.x = vertices;
                    unit.Indices.x = indices;
                    vertices += unit.Vertices.y;
                    indices += unit.Indices.y;
                    Dirty[d] = unit;
                }
                Vertices.ResizeUninitialized(vertices);
                Indices.ResizeUninitialized(indices);
            }
        }

        // The vertices of a unit's own bricks, then their quads, with a copy of each vertex they share with a brick of
        // a unit below. Each quad belongs to one brick, so the units together hold every triangle once. Each unit fills
        // the start of its own room, so they go side by side.
        [BurstCompile]
        private struct UnitJob : IJobParallelForDefer
        {
            private static readonly ProfilerMarker Marker = new("Clay.Units");
            [NativeDisableParallelForRestriction] public NativeArray<UnitRange> Dirty;
            [ReadOnly] public NativeHashMap<int3, int> Slots;
            [ReadOnly] public NativeArray<BrickMesh> Meshes;
            [ReadOnly] public NativeArray<ushort> CellVertex;
            [NativeDisableParallelForRestriction] public NativeArray<ClayVertex> Vertices;
            [NativeDisableParallelForRestriction] public NativeArray<int> Indices;

            public void Execute(int index)
            {
                using var timing = Marker.Auto();
                var unit = Dirty[index];
                unit.Lower = new float3(float.MaxValue);
                unit.Upper = new float3(float.MinValue);
                // Where each vertex of the unit went, by its slot and cell, and how many vertices and indices it has.
                var local = new NativeHashMap<int, int>(1024, Allocator.Temp);
                var counts = int2.zero;
                Emit(ref unit, ref local, ref counts);
                unit.Vertices.y = counts.x;
                unit.Indices.y = counts.y;
                Dirty[index] = unit;
            }

            private void Emit(ref UnitRange unit, ref NativeHashMap<int, int> local, ref int2 counts)
            {
                var origin = unit.Place * UnitSide;
                for (var i = 0; i < UnitSide * UnitSide * UnitSide; i++)
                {
                    if (Slots.TryGetValue(origin + Unit(i), out var slot))
                    {
                        var mesh = Meshes[slot];
                        for (var v = 0; v < mesh.Vertices.Length; v++)
                        {
                            Add(ref unit, ref local, ref counts, slot * Volume + mesh.Vertices[v].Cell, mesh.Vertices[v]);
                        }
                    }
                }
                var below = new FixedList64Bytes<int>();
                for (var i = 0; i < UnitSide * UnitSide * UnitSide; i++)
                {
                    var place = origin + Unit(i);
                    if (!Slots.TryGetValue(place, out var slot))
                    {
                        continue;
                    }
                    below.Clear();
                    for (var code = 0; code < 8; code++)
                    {
                        below.Add(code == 0 ? slot : Slots.TryGetValue(place - Offset(code), out var other) ? other : -1);
                    }
                    var mesh = Meshes[slot];
                    for (var q = 0; q < mesh.Quads.Length; q++)
                    {
                        var corners = mesh.Quads[q];
                        var a = Find(ref unit, ref local, ref counts, below, corners.x);
                        var c = Find(ref unit, ref local, ref counts, below, corners.z);
                        var b = Find(ref unit, ref local, ref counts, below, corners.y);
                        var d = Find(ref unit, ref local, ref counts, below, corners.w);
                        var at = unit.Indices.x + counts.y;
                        Indices[at] = a;
                        Indices[at + 1] = b;
                        Indices[at + 2] = c;
                        Indices[at + 3] = a;
                        Indices[at + 4] = c;
                        Indices[at + 5] = d;
                        counts.y += 6;
                    }
                }
            }

            private static int3 Unit(int index)
            {
                return new int3(index % UnitSide, index / UnitSide % UnitSide, index / (UnitSide * UnitSide));
            }

            // The vertex of a cell of this brick or one below it, copied in if it belongs to another unit. Counted from
            // the unit's first vertex.

            private int Find(ref UnitRange unit, ref NativeHashMap<int, int> local, ref int2 counts,
                in FixedList64Bytes<int> below, int cell)
            {
                var slot = below[cell >> 9];
                var key = slot * Volume + (cell & (Volume - 1));
                if (slot < 0 || CellVertex[key] == 0)
                {
                    return -1;
                }
                return local.TryGetValue(key, out var found)
                    ? found
                    : Add(ref unit, ref local, ref counts, key, Meshes[slot].Vertices[CellVertex[key] - 1]);
            }

            private int Add(ref UnitRange unit, ref NativeHashMap<int, int> local, ref int2 counts, int key,
                in BrickVertex vertex)
            {
                var index = counts.x++;
                Vertices[unit.Vertices.x + index] = new ClayVertex(vertex.Position, vertex.Weight, vertex.Normal, vertex.Owner);
                unit.Lower = math.min(unit.Lower, vertex.Position);
                unit.Upper = math.max(unit.Upper, vertex.Position);
                local.Add(key, index);
                return index;
            }
        }

        // Goes through the whole grid line by line, so the order of the vertices and triangles does not depend on the
        // bricks: the same as one pass over every sample.
        [BurstCompile]
        private struct MergeJob : IJob
        {
            private static readonly ProfilerMarker Marker = new("Clay.Merge");
            [ReadOnly] public NativeList<int> Active;
            [ReadOnly] public NativeList<int3> Places;
            [ReadOnly] public NativeHashMap<int3, int> Slots;
            [ReadOnly] public NativeList<BrickMesh> Meshes;
            [ReadOnly] public NativeList<int2> Lines;
            [ReadOnly] public NativeList<ushort> CellVertex;
            public NativeList<int> CellIndex;
            public ClaySurface.MeshLists Full;

            public void Execute()
            {
                using var timing = Marker.Auto();
                Full.Vertices.Clear();
                Full.Normals.Clear();
                Full.Owners.Clear();
                Full.Weights.Clear();
                Full.Indices.Clear();
                // Each brick and the ones below it, by the same bits as Offset.
                var below = new NativeArray<int>(Active.Length * 8, Allocator.Temp);
                for (var i = 0; i < Active.Length; i++)
                {
                    for (var code = 0; code < 8; code++)
                    {
                        below[i * 8 + code] = code == 0 ? Active[i]
                            : Slots.TryGetValue(Places[Active[i]] - Offset(code), out var other) ? other : -1;
                    }
                }
                // A slab is every brick at one height along z; a row, those of a slab at one height along y.
                for (var slab = 0; slab < Active.Length;)
                {
                    var slabEnd = End(slab, Active.Length, 2);
                    for (var z = 0; z < Side; z++)
                    {
                        for (var row = slab; row < slabEnd;)
                        {
                            var rowEnd = End(row, slabEnd, 1);
                            EmitRow(row, rowEnd, z, below);
                            row = rowEnd;
                        }
                    }
                    slab = slabEnd;
                }
            }

            // The first brick past this one that lies elsewhere along this axis.
            private readonly int End(int start, int end, int axis)
            {
                var next = start;
                while (next < end && Places[Active[next]][axis] == Places[Active[start]][axis])
                {
                    next++;
                }
                return next;
            }

            private void EmitRow(int row, int rowEnd, int z, NativeArray<int> below)
            {
                for (var y = 0; y < Side; y++)
                {
                    for (var brick = row; brick < rowEnd; brick++)
                    {
                        EmitLine(brick, z * Side + y, below);
                    }
                }
            }

            private void EmitLine(int brick, int line, NativeArray<int> below)
            {
                var slot = Active[brick];
                var mesh = Meshes[slot];
                var start = Lines[slot * (LineCount + 1) + line];
                var end = Lines[slot * (LineCount + 1) + line + 1].x;
                var quad = start.y;
                for (var i = start.x; i < end; i++)
                {
                    var vertex = mesh.Vertices[i];
                    CellIndex[slot * Volume + vertex.Cell] = Full.Vertices.Length;
                    Full.Vertices.Add(vertex.Position);
                    Full.Normals.Add(vertex.Normal);
                    Full.Owners.Add(vertex.Owner);
                    Full.Weights.Add(vertex.Weight);
                    for (var j = 0; j < vertex.Quads; j++)
                    {
                        var corners = mesh.Quads[quad++];
                        var a = Find(brick, corners.x, below);
                        var c = Find(brick, corners.z, below);
                        Full.Indices.Add(a);
                        Full.Indices.Add(Find(brick, corners.y, below));
                        Full.Indices.Add(c);
                        Full.Indices.Add(a);
                        Full.Indices.Add(c);
                        Full.Indices.Add(Find(brick, corners.w, below));
                    }
                }
            }

            // The merged vertex of a cell that came earlier in the grid.
            private readonly int Find(int brick, int cell, NativeArray<int> below)
            {
                var slot = below[brick * 8 + (cell >> 9)];
                var at = slot * Volume + (cell & (Volume - 1));
                return slot < 0 || CellVertex[at] == 0 ? -1 : CellIndex[at];
            }
        }

        private struct BrickVertex
        {
            internal float3 Position;
            internal float3 Normal;
            internal int Owner;
            internal float Weight;
            // Its cell in the brick, and how many quads follow it.
            internal short Cell;
            internal byte Quads;
        }

        // A unit that an edit changed: which it is, where, where its vertices and indices start and how many there are,
        // and the corners of its bounds. Sorted by unit.
        internal struct UnitRange : IComparable<UnitRange>
        {
            internal int Unit;
            internal int3 Place;
            internal int2 Vertices;
            internal int2 Indices;
            internal float3 Lower;
            internal float3 Upper;

            public readonly int CompareTo(UnitRange other)
            {
                return Unit.CompareTo(other.Unit);
            }
        }

        // A piece that changed since the edit before: as it was and as it is, if it was or is there at all.
        internal struct PieceChange
        {
            internal ClayPiece Before;
            internal ClayPiece After;
            internal int Place;
            internal bool Was;
            internal bool Is;
        }

        // The pieces that Near kept for a brick, by their places in the field, and whether it left out the hull.
        internal struct NearPieces
        {
            internal PartSet Kept;
            internal bool ClearOfHull;

            // Never the same as any near field: the last place is never a piece.
            internal static NearPieces Unknown
            {
                get { return new NearPieces { Kept = ~new PartSet() }; }
            }

            // The same near field, bit for bit, as long as none of the kept pieces moved since this one was made. The last
            // place, never a piece, stands for a change to the whole field.
            internal readonly bool Same(in NearPieces before, in PartSet moved)
            {
                return Kept == before.Kept && ClearOfHull == before.ClearOfHull && (Kept & moved).IsEmpty &&
                    !moved.Contains(PartSet.Capacity - 1);
            }
        }

        // What Surface Nets made of one brick, in the order of its cells.
        private struct BrickMesh : IDisposable
        {
            internal UnsafeList<BrickVertex> Vertices;
            internal UnsafeList<int4> Quads;

            internal BrickMesh(Allocator allocator)
            {
                Vertices = new UnsafeList<BrickVertex>(64, allocator);
                Quads = new UnsafeList<int4>(128, allocator);
            }

            public void Dispose()
            {
                Vertices.Dispose();
                Quads.Dispose();
            }
        }
    }
}
