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
    internal ref struct Throttles
    {
        // In yard units. Fuel, cargo and sculpting move the centre of mass, and a well built ship must not mind.
        internal const double Miss = 0.4;
        private const int MostSteps = 40;
        // Rounding, as a share of the push.
        private const double Loose = 0.01;

        private readonly ReadOnlySpan<Column> _columns;
        private readonly ReadOnlySpan<double3> _centres;
        private readonly Span<double> _throttles;
        private readonly double3 _forward;
        private readonly double3 _side;
        private readonly double3 _up;
        private readonly int _prices;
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

        private Throttles(ReadOnlySpan<Column> columns, ReadOnlySpan<double3> centres, double3 forward, Span<double> throttles, bool drift)
        {
            _columns = columns;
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
        // the side.
        internal static double Solve(ReadOnlySpan<Engine> engines, ReadOnlySpan<double3> centres, double3 forward,
            Span<double> throttles, bool drift = false)
        {
            Span<Column> columns = stackalloc Column[engines.Length];
            for (var i = 0; i < engines.Length; i++)
            {
                var push = engines[i].Push;
                columns[i] = new Column
                {
                    Push = push, Turn = math.cross(engines[i].Place, push), Gain = math.dot(push, forward), Strength = math.length(push)
                };
            }
            var solver = new Throttles(columns, centres, forward, throttles, drift);
            var found = solver.Solve();
            // Rarely the prices run away before they settle. With drift that is only a step on the way to a direction.
            if (drift || solver.Balanced(found))
            {
                return found;
            }
            throttles.Clear();
            return 0;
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
            foreach (ref readonly var column in _columns)
            {
                // Above zero an engine runs, above its rounding at full throttle.
                var worth = math.dot(column.Push, pull) - math.dot(column.Turn, twist);
                var soft = _soft * column.Strength;
                value += worth <= 0 ? 0 : worth >= soft ? worth - soft / 2 : worth * worth / 2 / soft;
            }
            return value;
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
                for (var i = 0; worth < soft && i < _prices; i++)
                {
                    for (var j = 0; j < _prices; j++)
                    {
                        bend[i * _prices + j] += change[i] * change[j] / soft;
                    }
                }
            }
            for (var i = 2; i < _prices; i++)
            {
                bend[i * _prices + i] += push * Miss * _soft * _soft / math.pow(prices[i] * prices[i] + _soft * _soft, 1.5);
            }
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
