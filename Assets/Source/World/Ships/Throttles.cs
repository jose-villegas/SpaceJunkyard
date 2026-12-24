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
    // passes the centre of mass within Miss on each axis.
    //
    // That is a linear program. Its dual has one price for each of the five balances, however many engines there are:
    // two for the push to the side, three for the turn. The prices are found with Newton's method on a rounded copy of
    // the problem, which gets sharper stage by stage. Everything lives in the caller's spans.
    internal ref struct Throttles
    {
        // In yard units. Fuel, cargo and sculpting move the centre of mass, and a well built ship must not mind.
        internal const double Miss = 0.4;
        private const int Prices = 5;
        private const int MostSteps = 40;
        // An engine this far against forward stays off, so that rounding does not turn off one that stands across.
        private const double Against = -0.01;

        private readonly ReadOnlySpan<Engine> _engines;
        private readonly Span<double> _throttles;
        private readonly double3 _centre;
        private readonly double3 _forward;
        private readonly double3 _side;
        private readonly double3 _up;
        private readonly double _miss;
        // For a first guess at forward: the push may go to the side.
        private readonly bool _drift;
        private double _soft;

        // What one engine adds to each balance at full throttle.
        private struct Column
        {
            public double2 Aside;
            public double3 Turn;
            public double Gain;
            // The rounding is measured against the engine, so a weak one is judged as sharply as a strong one.
            public double Strength;
            public bool Off;

            public readonly double Balance(int price)
            {
                return price < 2 ? Aside[price] : Turn[price - 2];
            }
        }

        private Throttles(ReadOnlySpan<Engine> engines, double3 centre, double3 forward, Span<double> throttles, double miss, bool drift)
        {
            _engines = engines;
            _throttles = throttles;
            _centre = centre;
            _forward = forward;
            _side = math.normalize(math.cross(forward, math.abs(forward.y) > 0.9 ? new double3(1, 0, 0) : new double3(0, 1, 0)));
            _up = math.cross(forward, _side);
            _miss = miss;
            _drift = drift;
            _soft = 1;
        }

        // Fills the throttles and returns the push along forward, in strongest engines.
        internal static double Solve(ReadOnlySpan<Engine> engines, double3 centre, double3 forward, Span<double> throttles,
            double miss = Miss, bool drift = false)
        {
            return new Throttles(engines, centre, forward, throttles, miss, drift).Solve();
        }

        private double Solve()
        {
            Span<double> prices = stackalloc double[Prices];
            Span<double> slope = stackalloc double[Prices];
            Span<double> bend = stackalloc double[Prices * Prices];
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
            for (var i = 0; i < _engines.Length; i++)
            {
                push += _throttles[i] * Weigh(i).Gain;
            }
            return push;
        }

        private readonly Column Weigh(int index)
        {
            var engine = _engines[index];
            var gain = math.dot(engine.Push, _forward);
            var strength = math.length(engine.Push);
            return new Column
            {
                Aside = _drift ? 0 : new double2(math.dot(engine.Push, _side), math.dot(engine.Push, _up)),
                Turn = math.cross(engine.Place - _centre, engine.Push),
                Gain = math.max(gain, 0), Strength = strength, Off = gain < Against * strength
            };
        }

        // Prices of the turn also pay for the room that the tolerance gives.
        private readonly double Room(ReadOnlySpan<double> prices)
        {
            return 1 + _miss * (Near(prices[2]) + Near(prices[3]) + Near(prices[4]));
        }

        private readonly double Near(double price)
        {
            return math.sqrt(price * price + _soft * _soft) - _soft;
        }

        // What an engine is worth at these prices. Above zero it runs, above its rounding at full throttle.
        private static double Worth(in Column column, ReadOnlySpan<double> prices, double room)
        {
            var worth = column.Gain * room;
            for (var i = 0; i < Prices; i++)
            {
                worth -= prices[i] * column.Balance(i);
            }
            return worth;
        }

        private readonly double Value(ReadOnlySpan<double> prices)
        {
            var room = Room(prices);
            var value = 0.0;
            foreach (var price in prices)
            {
                value += 1e-9 * price * price;
            }
            for (var i = 0; i < _engines.Length; i++)
            {
                var column = Weigh(i);
                if (column.Off)
                {
                    continue;
                }
                var worth = Worth(column, prices, room);
                var soft = _soft * column.Strength;
                value += worth <= 0 ? 0 : worth >= soft ? worth - soft / 2 : worth * worth / 2 / soft;
            }
            return value;
        }

        // The throttles at these prices, with the slope and the bend of Value.
        private readonly void Measure(ReadOnlySpan<double> prices, Span<double> slope, Span<double> bend)
        {
            var room = Room(prices);
            var push = 0.0;
            Span<double> give = stackalloc double[Prices];
            Span<double> change = stackalloc double[Prices];
            bend.Clear();
            for (var i = 0; i < Prices; i++)
            {
                give[i] = i < 2 ? 0 : _miss * prices[i] / math.sqrt(prices[i] * prices[i] + _soft * _soft);
                slope[i] = 2e-9 * prices[i];
                bend[i * Prices + i] = 1e-7;
            }
            for (var n = 0; n < _engines.Length; n++)
            {
                var column = Weigh(n);
                _throttles[n] = 0;
                if (column.Off)
                {
                    continue;
                }
                var worth = Worth(column, prices, room);
                var soft = _soft * column.Strength;
                _throttles[n] = math.saturate(worth / soft);
                push += _throttles[n] * column.Gain;
                for (var i = 0; i < Prices; i++)
                {
                    change[i] = column.Gain * give[i] - column.Balance(i);
                    slope[i] += _throttles[n] * change[i];
                }
                for (var i = 0; worth > 0 && worth < soft && i < Prices * Prices; i++)
                {
                    bend[i] += change[i / Prices] * change[i % Prices] / soft;
                }
            }
            for (var i = 2; i < Prices; i++)
            {
                bend[i * Prices + i] += push * _miss * _soft * _soft / math.pow(prices[i] * prices[i] + _soft * _soft, 1.5);
            }
        }

        // One step of Newton's method. More and more damping, then shorter steps, so that it always goes down.
        private readonly bool Descend(Span<double> prices, ReadOnlySpan<double> slope, ReadOnlySpan<double> bend, ref double value)
        {
            Span<double> way = stackalloc double[Prices];
            Span<double> next = stackalloc double[Prices];
            for (var damp = 1e-7; damp < 1e6; damp *= 30)
            {
                Eliminate(bend, slope, damp, way);
                var fall = 0.0;
                for (var i = 0; i < Prices; i++)
                {
                    fall += way[i] * slope[i];
                }
                for (var length = 1.0; length > 0.02; length /= 2)
                {
                    for (var i = 0; i < Prices; i++)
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

        // Solves (bend + damp) way = slope. The bend is never negative, so no rows need to change places.
        private static void Eliminate(ReadOnlySpan<double> bend, ReadOnlySpan<double> slope, double damp, Span<double> way)
        {
            Span<double> rows = stackalloc double[Prices * Prices];
            bend.CopyTo(rows);
            slope.CopyTo(way);
            for (var i = 0; i < Prices; i++)
            {
                rows[i * Prices + i] += damp;
            }
            for (var i = 0; i < Prices; i++)
            {
                for (var k = i + 1; k < Prices; k++)
                {
                    var share = rows[k * Prices + i] / rows[i * Prices + i];
                    for (var j = i; j < Prices; j++)
                    {
                        rows[k * Prices + j] -= share * rows[i * Prices + j];
                    }
                    way[k] -= share * way[i];
                }
            }
            for (var i = Prices - 1; i >= 0; i--)
            {
                for (var j = i + 1; j < Prices; j++)
                {
                    way[i] -= rows[i * Prices + j] * way[j];
                }
                way[i] /= rows[i * Prices + i];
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
