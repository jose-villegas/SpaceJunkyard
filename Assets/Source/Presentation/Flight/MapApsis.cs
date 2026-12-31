using SpaceJunkyard.Presentation.Labels;
using SpaceJunkyard.Presentation.UI.Controls;
using Vector2 = System.Numerics.Vector2;
using SpaceJunkyard.World.Dynamics.Orbiting;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Flight
{
    // An open path can have just one end. Round before deciding whether two signs would say the same thing.
    internal readonly struct MapEnds
    {
        internal readonly int? Low;
        internal readonly int? High;

        internal bool MarkLow => Low.HasValue && Low != High;
        internal bool MarkHigh => High.HasValue && Low != High;
        internal bool Round => Low.HasValue && Low == High;

        internal MapEnds(double? low, double? high)
        {
            Low = Readable(low);
            High = Readable(high);
        }

        private static int? Readable(double? radius)
        {
            // Check before rounding: neither infinity nor NaN can become a digit index.
            return radius is double value && value >= 0 && value <= int.MaxValue / 10.0
                ? MapApsis.Tenths(value) : null;
        }
    }

    // The point on the orbit and the place beside it, in map points from the centre.
    internal struct MapApsis
    {
        private const float BeadHeight = 21;
        private const float DistanceWeight = 0.02f;
        private LabelCircle _circle;
        private float2 _direction;
        private LabelFold _fold;
        private bool _round;

        internal int Side => _fold.Left ? -1 : 1;
        internal float Fold { get; private set; }
        internal float2 Mark { get; private set; }
        internal float2 Seat { get; private set; }
        internal float Opacity => _circle.Opacity;
        internal bool Moving => _circle.Moving || _fold.Moving;

        internal static int Tenths(double radius)
        {
            return (int)math.floor(radius * 10 + 0.5);
        }

        internal static (float2 Low, float2 High) Ends(OrbitShape shape)
        {
            // On the way down, anomaly zero is the high end.
            var first = shape.Point(0).xz * new float2(1, -1);
            var second = shape.Point(math.PI_DBL).xz * new float2(1, -1);
            return math.lengthsq(first) < math.lengthsq(second) ? (first, second) : (second, first);
        }

        // A round orbit has no ends. Remember their direction, but fit the numbers to the current panel.
        internal void Stay(float2 level, float halfHeight, float extent, float2 halfBead, float seconds = 0,
            float halfWidth = float.PositiveInfinity, float tail = 0)
        {
            var wish = math.normalizesafe(_direction, level);
            Anchor(default, round: true);
            Fit(default, wish, halfHeight, extent, halfBead, seconds, halfWidth, tail);
        }

        internal void Place(float2 mark, float halfHeight, float extent, float2 halfBead, int other = 0,
            float seconds = 0, float halfWidth = float.PositiveInfinity, float tail = 0)
        {
            Anchor(mark, round: false);
            _direction = math.normalizesafe(mark, new float2(other == 1 ? -1 : 1, 0));
            Fit(mark, _direction, halfHeight, extent, halfBead, seconds, halfWidth, tail);
        }

        private void Anchor(float2 mark, bool round)
        {
            if (_round != round)
            {
                var shift = Mark - mark;
                _circle.Rebase(new Vector2(shift.x, shift.y));
            }
            (_round, Mark) = (round, mark);
        }

        private void Fit(float2 mark, float2 direction, float halfHeight, float extent, float2 halfBead,
            float seconds, float halfWidth, float tail)
        {
            var wish = LabelCircle.Direction(new Vector2(direction.x, direction.y));
            var scale = halfBead.y * 2 / BeadHeight;
            var reach = (LabelCircle.Tip + LabelCircle.Line) * scale + 1;
            var ray = direction;
            var distance = reach;
            var score = float.PositiveInfinity;
            for (var i = 0; i < LabelCircle.Angles; i++)
            {
                var angle = LabelCircle.At(wish, i);
                var way = new float2(math.cos(angle), math.sin(angle));
                var clear = extent + math.dot(math.abs(way), halfBead) + LabelCircle.Gap;
                var along = math.dot(mark, way);
                var radius = math.max(reach, math.sqrt(math.max(0, clear * clear - math.lengthsq(mark) + along * along)) - along);
                var at = mark + way * radius;
                var cost = _circle.Cost(angle, wish, 1) + radius * DistanceWeight;
                if (cost < score && math.abs(at.y) + halfBead.y <= halfHeight &&
                    math.abs(at.x) + halfBead.x + tail <= halfWidth)
                {
                    (ray, distance, score) = (way, radius, cost);
                }
            }
            if (float.IsPositiveInfinity(score))
            {
                // The compact map has more horizontal room than vertical room.
                var left = direction.x < 0 || direction.x == 0 && Side < 0;
                ray = new float2(left ? -1 : 1, 0);
                distance = math.max(reach, extent + halfBead.x + LabelCircle.Gap - ray.x * mark.x);
            }
            var offset = _circle.Follow(LabelCircle.Direction(new Vector2(ray.x, ray.y)), distance, seconds, UiMotion.Reduced,
                stayVisible: _round);
            Seat = mark + new float2(offset.X, offset.Y);
            Fold = _fold.Follow(Seat.x < 0, seconds, _round || UiMotion.Reduced);
        }
    }
}
