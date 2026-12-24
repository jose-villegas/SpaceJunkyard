using System;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation
{
    // Room for one run on each worker, for as long as its owner lives. Temporary memory of a parallel job is only freed once the
    // whole job ends, so runs that took their own would pile up over all the bricks.
    internal struct ClayScratch : IDisposable
    {
        private readonly int _entries;
        [NativeDisableParallelForRestriction] private NativeArray<float4x3> _points;
        // The hard pieces' distances follow those of the soft ones.
        [NativeDisableParallelForRestriction] private NativeArray<float4> _distances;
        [NativeDisableParallelForRestriction] private NativeArray<ReadyPiece> _pieces;

        internal ClayScratch(int entries, int workers, Allocator allocator)
        {
            _entries = entries;
            _points = new NativeArray<float4x3>(entries * workers, allocator, NativeArrayOptions.UninitializedMemory);
            _distances = new NativeArray<float4>(2 * entries * workers, allocator, NativeArrayOptions.UninitializedMemory);
            _pieces = new NativeArray<ReadyPiece>(ClayField.MaxPieces * workers, allocator, NativeArrayOptions.UninitializedMemory);
        }

        internal readonly long Bytes =>
            (long)_points.Length * UnsafeUtility.SizeOf<float4x3>() + (long)_distances.Length * UnsafeUtility.SizeOf<float4>() +
            (long)_pieces.Length * UnsafeUtility.SizeOf<ReadyPiece>();

        // Takes the place of the worker's last run.
        internal readonly ClayRun Run(in ClayField field, int entries, int worker)
        {
            var first = worker * _entries;
            return new ClayRun(field, _points.GetSubArray(first, entries), _distances.GetSubArray(2 * first, entries),
                _distances.GetSubArray(2 * first + _entries, entries), _pieces.GetSubArray(worker * ClayField.MaxPieces, field.Pieces.Length));
        }

        public void Dispose()
        {
            _points.Dispose();
            _distances.Dispose();
            _pieces.Dispose();
        }
    }

    // Measures a field at many points, four in each entry, with the room for it kept from one run to the next. The same as
    // the field itself does, bit for bit. Goes piece by piece, so what kind of part a piece is gets decided once for a run.
    // Its room is lent by a ClayScratch, so only one run at a time can use it.
    internal readonly struct ClayRun
    {
        internal readonly NativeArray<float4x3> Points;
        internal readonly NativeArray<float4> Distances;
        private readonly NativeArray<float4> _hard;
        private readonly NativeArray<ReadyPiece> _pieces;
        private readonly ReadyPiece _hull;
        private readonly bool _clearOfHull;
        private readonly float _blend;

        internal ClayRun(in ClayField field, NativeArray<float4x3> points, NativeArray<float4> distances, NativeArray<float4> hard, NativeArray<ReadyPiece> pieces)
        {
            (Points, Distances, _hard, _pieces) = (points, distances, hard, pieces);
            _hull = new ReadyPiece(new ClayPiece { Part = PartTable.Hull, Rotation = quaternion.identity });
            _clearOfHull = field.ClearOfHull || !field.HasHull;
            _blend = field.Blend;
            for (var i = 0; i < pieces.Length; i++)
            {
                pieces[i] = new ReadyPiece(field.Pieces[i]);
            }
        }

        // Fills Distances for all Points.
        internal void Measure()
        {
            var points = Points;
            var distances = Distances;
            var hard = _hard;
            for (var i = 0; i < points.Length; i++)
            {
                hard[i] = float.MaxValue;
                distances[i] = _clearOfHull ? float.MaxValue : PartLanes.Distance(_hull, points[i]);
            }
            for (var piece = 0; piece < _pieces.Length; piece++)
            {
                Add(_pieces[piece], points, distances, hard);
            }
            for (var i = 0; i < points.Length; i++)
            {
                distances[i] = math.min(distances[i], hard[i]);
            }
        }

        // Which way the surface faces at a point, with room for two entries. The six points around it fill one and a half,
        // the last two count twice.
        internal float3 Normal(float3 point)
        {
            const float step = ClayField.NormalStep;
            var points = Points;
            points[0] = new float4x3(point.x + new float4(step, 0, 0, -step), point.y + new float4(0, step, 0, 0), point.z + new float4(0, 0, step, 0));
            points[1] = new float4x3(point.x, point.y + new float4(-step, 0, -step, 0), point.z + new float4(0, -step, 0, -step));
            Measure();
            var (up, down) = (Distances[0], Distances[1]);
            return math.normalizesafe(new float3(up.x - up.w, up.y - down.x, up.z - down.y), new float3(0, 1, 0));
        }

        private void Add(in ReadyPiece piece, NativeArray<float4x3> points, NativeArray<float4> distances, NativeArray<float4> hard)
        {
            var near = piece.Bound + ClayField.Rounding;
            for (var i = 0; i < points.Length; i++)
            {
                var p = PartLanes.Less(points[i], piece.Center);
                var limit = piece.Hard ? math.min(hard[i], distances[i]) : distances[i] + _blend;
                // Measuring a point that did not need it changes nothing, so one of the four is reason enough.
                if (!math.any(PartLanes.Length(p) - near < limit))
                {
                    continue;
                }
                var away = PartLanes.Distance(piece, PartLanes.Turned(p, piece.Turn));
                if (piece.Hard)
                {
                    hard[i] = math.min(hard[i], away);
                }
                else
                {
                    distances[i] = PartLanes.Melt(distances[i], away, _blend);
                }
            }
        }
    }
}
