using System;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Ships
{
    // An engine for the balance. Its push is a direction, as long as its share of the strongest engine's push.
    internal struct Engine
    {
        public double3 Place;
        public double3 Push;
    }

    // Finds the throttles from 0 to 1 with the largest push along forward, no push to the side, and a line of push that
    // passes every one of the centres of mass within Miss on each axis. An engine that points back may run too, if the
    // balance it brings is worth more than the push it costs.
    //
    // That is a linear program. Its dual has one price for each balance, however many engines there are: two for the push
    // to the side, three for the turn about each centre. The prices are found with Newton's method on a rounded copy of
    // the problem, which gets sharper stage by stage. Everything lives in the caller's spans or on the stack.
    //
    // Engines may also lean their push. At given prices the best push within a cone around the engine follows directly, so
    // that adds no price.
    internal ref struct Throttles
    {
        // In yard units. Fuel, cargo and sculpting move the centre of mass, and a well built ship must not mind.
        internal const double Miss = 0.4;
        private const int MostSteps = 40;
        // Rounding, as a share of the push.
        private const double Loose = 0.01;
        // Closer to the engine's own line than this there is no side to lean to.
        private const double Tiny = 1e-12;

        private readonly ReadOnlySpan<Engine> _engines;
        // With a lean, their push is the one that is best at the prices measured last.
        private readonly Span<Column> _columns;
        private readonly ReadOnlySpan<double3> _centres;
        private readonly Span<double> _throttles;
        private readonly double3 _forward;
        private readonly double3 _side;
        private readonly double3 _up;
        private readonly int _prices;
        private readonly bool _leans;
        private readonly double _sin;
        private readonly double _cos;
        private double _soft;

        // One engine at full throttle.
        private struct Column
        {
            public double3 Push;
            // About the command hull. A centre of mass elsewhere takes its cross product with the push from it.
            public double3 Turn;
            public double Gain;
            // The rounding is measured against the engine, so a weak one is judged as sharply as a strong one.
            public double Strength;
        }

        private Throttles(ReadOnlySpan<Engine> engines, Span<Column> columns, ReadOnlySpan<double3> centres, double3 forward,
            Span<double> throttles, bool drift, double lean)
        {
            _engines = engines;
            _columns = columns;
            _leans = lean > 0;
            math.sincos(lean, out _sin, out _cos);
            _centres = centres;
            _throttles = throttles;
            _forward = forward;
            // Without these the push may go to the side.
            _side = drift ? 0 : math.normalize(math.cross(forward, math.abs(forward.y) > 0.9 ? new double3(1, 0, 0) : new double3(0, 1, 0)));
            _up = math.cross(forward, _side);
            _prices = 2 + 3 * centres.Length;
            _soft = 1;
        }

        // Fills the throttles and returns the push along forward, in strongest engines. With drift, the push may also go to
        // the side. Each engine may lean its push by so many radians, and then ways takes the directions.
        internal static double Solve(ReadOnlySpan<Engine> engines, ReadOnlySpan<double3> centres, double3 forward,
            Span<double> throttles, bool drift = false, double lean = 0, Span<double3> ways = default)
        {
            Span<Column> columns = stackalloc Column[engines.Length];
            for (var i = 0; i < engines.Length; i++)
            {
                columns[i] = Full(engines[i], engines[i].Push, forward);
            }
            var solver = new Throttles(engines, columns, centres, forward, throttles, drift, lean);
            var found = solver.Solve();
            for (var i = 0; i < engines.Length && !ways.IsEmpty; i++)
            {
                ways[i] = math.normalize(columns[i].Push);
            }
            // Rarely the prices run away before they settle. With drift that is only a step on the way to a direction.
            if (drift || solver.Balanced(found))
            {
                return found;
            }
            throttles.Clear();
            return 0;
        }

        private static Column Full(in Engine engine, double3 push, double3 forward)
        {
            return new Column
            {
                Push = push, Turn = math.cross(engine.Place, push), Gain = math.dot(push, forward), Strength = math.length(push)
            };
        }

        private double Solve()
        {
            Span<double> prices = stackalloc double[_prices];
            Span<double> slope = stackalloc double[_prices];
            Span<double> bend = stackalloc double[_prices * _prices];
            prices.Clear();
            // From soft to sharp. Each stage starts where the last one ended.
            foreach (var soft in stackalloc double[] { 1, 0.3, 0.1, 0.03 })
            {
                _soft = soft;
                var value = Value(prices);
                for (var step = 0; step < MostSteps; step++)
                {
                    Measure(prices, slope, bend);
                    if (Largest(slope) < 1e-6 || !Descend(prices, slope, bend, ref value))
                    {
                        break;
                    }
                }
            }
            var push = 0.0;
            for (var i = 0; i < _columns.Length; i++)
            {
                push += _throttles[i] * _columns[i].Gain;
            }
            return push;
        }

        private readonly bool Balanced(double push)
        {
            Span<double> sum = stackalloc double[_prices];
            Span<double> change = stackalloc double[_prices];
            sum.Clear();
            for (var n = 0; n < _columns.Length; n++)
            {
                Balances(_columns[n], change);
                for (var i = 0; i < _prices; i++)
                {
                    sum[i] += _throttles[n] * change[i];
                }
            }
            return Largest(sum[..2]) <= Loose * push && Largest(sum[2..]) <= (Miss + Loose) * push;
        }

        // What an engine is worth at these prices is Pull along its push less Twist along its turn, whatever the number of
        // centres.
        private readonly void Sum(ReadOnlySpan<double> prices, out double3 pull, out double3 twist)
        {
            var room = 1.0;
            pull = -prices[0] * _side - prices[1] * _up;
            twist = 0;
            for (var i = 0; i < _centres.Length; i++)
            {
                var turn = new double3(prices[2 + 3 * i], prices[3 + 3 * i], prices[4 + 3 * i]);
                pull += math.cross(turn, _centres[i]);
                twist += turn;
                // Prices of the turn also pay for the room that the tolerance gives.
                room += Miss * (Near(turn.x) + Near(turn.y) + Near(turn.z));
            }
            pull += room * _forward;
        }

        private readonly double Near(double price)
        {
            return math.sqrt(price * price + _soft * _soft) - _soft;
        }

        private readonly double Value(ReadOnlySpan<double> prices)
        {
            Sum(prices, out var pull, out var twist);
            var value = 0.0;
            foreach (var price in prices)
            {
                value += 1e-9 * price * price;
            }
            // Asked once and not for each engine, as most ships never lean and this runs the most.
            if (_leans)
            {
                return value + Leaning(pull, twist);
            }
            foreach (ref readonly var column in _columns)
            {
                value += Rounded(math.dot(column.Push, pull) - math.dot(column.Turn, twist), _soft * column.Strength);
            }
            return value;
        }

        private readonly double Leaning(double3 pull, double3 twist)
        {
            var value = 0.0;
            for (var n = 0; n < _columns.Length; n++)
            {
                value += Rounded(math.dot(Lean(n, pull, twist, out var way), way), _soft * _columns[n].Strength);
            }
            return value;
        }

        // Above zero an engine runs, above its rounding at full throttle.
        private static double Rounded(double worth, double soft)
        {
            return worth <= 0 ? 0 : worth >= soft ? worth - soft / 2 : worth * worth / 2 / soft;
        }

        // The best push of an engine at these prices. Along way it is worth the most.
        private readonly double3 Lean(int engine, double3 pull, double3 twist, out double3 way)
        {
            var push = _engines[engine].Push;
            way = pull - math.cross(twist, _engines[engine].Place);
            var strength = _columns[engine].Strength;
            var axis = push / strength;
            var along = math.dot(axis, way);
            var side = way - along * axis;
            var aside = math.length(side);
            if (aside < Tiny)
            {
                return push;
            }
            return along * _sin >= aside * _cos ? way * (strength / math.length(way))
                : (_cos * axis + _sin / aside * side) * strength;
        }

        // The throttles at these prices, with the slope and the bend of Value.
        private readonly void Measure(ReadOnlySpan<double> prices, Span<double> slope, Span<double> bend)
        {
            Sum(prices, out var pull, out var twist);
            Span<double> give = stackalloc double[_prices];
            Span<double> change = stackalloc double[_prices];
            var push = 0.0;
            bend.Clear();
            for (var i = 0; i < _prices; i++)
            {
                give[i] = i < 2 ? 0 : Miss * prices[i] / math.sqrt(prices[i] * prices[i] + _soft * _soft);
                slope[i] = 2e-9 * prices[i];
                bend[i * _prices + i] = 1e-7;
            }
            for (var n = 0; _leans && n < _columns.Length; n++)
            {
                _columns[n] = Full(_engines[n], Lean(n, pull, twist, out _), _forward);
            }
            for (var n = 0; n < _columns.Length; n++)
            {
                ref readonly var column = ref _columns[n];
                _throttles[n] = 0;
                var worth = math.dot(column.Push, pull) - math.dot(column.Turn, twist);
                var soft = _soft * column.Strength;
                if (worth <= 0)
                {
                    continue;
                }
                _throttles[n] = math.min(1, worth / soft);
                push += _throttles[n] * column.Gain;
                Balances(column, change);
                for (var i = 0; i < _prices; i++)
                {
                    change[i] = column.Gain * give[i] - change[i];
                    slope[i] += _throttles[n] * change[i];
                }
                if (worth < soft)
                {
                    Curve(change, soft, bend);
                }
            }
            for (var n = 0; _leans && n < _columns.Length; n++)
            {
                if (_throttles[n] > 0)
                {
                    Turn(n, pull, twist, give, bend);
                }
            }
            for (var i = 2; i < _prices; i++)
            {
                bend[i * _prices + i] += push * Miss * _soft * _soft / math.pow(prices[i] * prices[i] + _soft * _soft, 1.5);
            }
        }

        private readonly void Curve(ReadOnlySpan<double> change, double soft, Span<double> bend)
        {
            for (var i = 0; i < _prices; i++)
            {
                for (var j = 0; j < _prices; j++)
                {
                    bend[i * _prices + j] += change[i] * change[j] / soft;
                }
            }
        }

        // The best push turns with the prices: every way across itself, or only around the engine at the edge of the cone.
        private readonly void Turn(int engine, double3 pull, double3 twist, ReadOnlySpan<double> give, Span<double> bend)
        {
            var strength = _columns[engine].Strength;
            var axis = _engines[engine].Push / strength;
            var way = pull - math.cross(twist, _engines[engine].Place);
            var along = math.dot(axis, way);
            var side = way - along * axis;
            var aside = math.length(side);
            if (aside < Tiny)
            {
                return;
            }
            var around = math.cross(axis, side / aside);
            var inside = along * _sin >= aside * _cos;
            var stiff = strength / _throttles[engine] * (inside ? math.length(way) : aside / _sin);
            TurnTowards(engine, around * strength, give, stiff, bend);
            if (inside)
            {
                TurnTowards(engine, math.cross(_columns[engine].Push, around), give, stiff, bend);
            }
        }

        private readonly void TurnTowards(int engine, double3 push, ReadOnlySpan<double> give, double stiff, Span<double> bend)
        {
            Span<double> change = stackalloc double[_prices];
            var column = Full(_engines[engine], push, _forward);
            Balances(column, change);
            for (var i = 0; i < _prices; i++)
            {
                change[i] = column.Gain * give[i] - change[i];
            }
            Curve(change, stiff, bend);
        }

        // What one engine adds to each balance.
        private readonly void Balances(in Column column, Span<double> balances)
        {
            balances[0] = math.dot(column.Push, _side);
            balances[1] = math.dot(column.Push, _up);
            for (var i = 0; i < _centres.Length; i++)
            {
                var turn = column.Turn - math.cross(_centres[i], column.Push);
                balances[2 + 3 * i] = turn.x;
                balances[3 + 3 * i] = turn.y;
                balances[4 + 3 * i] = turn.z;
            }
        }

        // One step of Newton's method. More and more damping, then shorter steps, so that it always goes down.
        private readonly bool Descend(Span<double> prices, ReadOnlySpan<double> slope, ReadOnlySpan<double> bend, ref double value)
        {
            Span<double> way = stackalloc double[_prices];
            Span<double> next = stackalloc double[_prices];
            Span<double> rows = stackalloc double[_prices * _prices];
            for (var damp = 1e-7; damp < 1e6; damp *= 30)
            {
                bend.CopyTo(rows);
                slope.CopyTo(way);
                Eliminate(rows, damp, way);
                var fall = 0.0;
                for (var i = 0; i < _prices; i++)
                {
                    fall += way[i] * slope[i];
                }
                for (var length = 1.0; length > 0.02; length /= 2)
                {
                    for (var i = 0; i < _prices; i++)
                    {
                        next[i] = prices[i] - length * way[i];
                    }
                    var there = Value(next);
                    if (there < value - 0.1 * length * fall)
                    {
                        next.CopyTo(prices);
                        value = there;
                        return true;
                    }
                }
            }
            return false;
        }

        // Solves (rows + damp) x = way in place. The bend is never negative, so no rows need to change places.
        private static void Eliminate(Span<double> rows, double damp, Span<double> way)
        {
            var count = way.Length;
            for (var i = 0; i < count; i++)
            {
                rows[i * count + i] += damp;
            }
            for (var i = 0; i < count; i++)
            {
                for (var k = i + 1; k < count; k++)
                {
                    var share = rows[k * count + i] / rows[i * count + i];
                    for (var j = i; j < count; j++)
                    {
                        rows[k * count + j] -= share * rows[i * count + j];
                    }
                    way[k] -= share * way[i];
                }
            }
            for (var i = count - 1; i >= 0; i--)
            {
                for (var j = i + 1; j < count; j++)
                {
                    way[i] -= rows[i * count + j] * way[j];
                }
                way[i] /= rows[i * count + i];
            }
        }

        private static double Largest(ReadOnlySpan<double> values)
        {
            var largest = 0.0;
            foreach (var value in values)
            {
                largest = math.max(largest, math.abs(value));
            }
            return largest;
        }
    }
}
