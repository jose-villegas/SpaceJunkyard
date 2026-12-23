using Unity.Collections;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation
{
    // Measures a field at many points, four in each entry, with the room for it kept from one run to the next. The same as
    // the field itself does, bit for bit. Goes piece by piece, so what kind of part a piece is gets decided once for a run.
    // Its memory is temporary: it lives no longer than the job that made it.
    internal readonly struct ClayRun
    {
        internal readonly NativeArray<float4x3> Points;
        internal readonly NativeArray<float4> Distances;
        private readonly NativeArray<float4> _hard;
        private readonly NativeArray<ReadyPiece> _pieces;
        private readonly ReadyPiece _hull;
        private readonly bool _clearOfHull;
        private readonly float _blend;

        internal ClayRun(in ClayField field, int entries)
        {
            const NativeArrayOptions raw = NativeArrayOptions.UninitializedMemory;
            Points = new NativeArray<float4x3>(entries, Allocator.Temp, raw);
            Distances = new NativeArray<float4>(entries, Allocator.Temp, raw);
            _hard = new NativeArray<float4>(entries, Allocator.Temp, raw);
            _pieces = new NativeArray<ReadyPiece>(field.Pieces.Length, Allocator.Temp, raw);
            _hull = new ReadyPiece(new ClayPiece { Part = PartTable.Hull, Rotation = quaternion.identity });
            _clearOfHull = field.ClearOfHull || !field.HasHull;
            _blend = field.Blend;
            var pieces = _pieces;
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
