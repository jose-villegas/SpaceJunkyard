using SpaceJunkyard.World.Dynamics.Orbiting;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation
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
        private const float SideThreshold = 0.17364818f; // sin(10 degrees)
        private int _side;
        private float2 _direction;

        internal int Side => _side;
        internal float2 Mark { get; private set; }
        internal float2 Seat { get; private set; }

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

        // A round orbit has no ends. Its two numbers stay where the last ones were, or lie level with the planet.
        internal void Stay(float2 level, float halfHeight, float extent, float2 halfBead)
        {
            Place(_side == 0 ? level : _direction, halfHeight, extent, halfBead);
        }

        // The other end has its own side, which this one leaves to it when it first comes.
        internal void Place(float2 mark, float halfHeight, float extent, float2 halfBead, int other = 0)
        {
            Mark = mark;
            var direction = math.normalizesafe(mark);
            _direction = direction;
            var clear = extent + 8;
            var seat = direction * (clear + math.dot(math.abs(direction), halfBead));
            // A little room above, under the clocks, and some below to the edge of the panel.
            var y = math.clamp(seat.y, -halfHeight - 4 + halfBead.y, halfHeight - 2 - halfBead.y);
            if (_side == 0 && other != 0)
            {
                _side = -other;
            }
            else if (_side == 0 || math.abs(direction.x) > SideThreshold)
            {
                _side = direction.x < 0 ? -1 : 1;
            }
            if (y != seat.y)
            {
                // Slide sideways until even the near corner clears the largest orbit.
                var near = math.max(0, math.abs(y) - halfBead.y);
                var x = math.sqrt(math.max(0, clear * clear - near * near)) + halfBead.x;
                seat = new float2(_side * math.max(math.abs(seat.x), x), y);
            }
            Seat = seat;
        }
    }
}
