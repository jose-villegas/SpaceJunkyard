using System;
using System.Collections.Generic;
using SpaceJunkyard.World.Garbage;
using Unity.Collections;
using Unity.Entities;

namespace SpaceJunkyard.Presentation.Flight
{
    internal enum PlaceSort : byte
    {
        Time,
        Fuel,
        // As they lie around their body, which is how they come.
        Ring
    }

    // The figures of one station, as they stand in its row.
    internal readonly struct PlaceRow : IEquatable<PlaceRow>
    {
        internal readonly Entity Station;
        internal readonly PlaceBlock Block;
        // The same on the side of the ship.
        internal readonly OrderBlock Order;
        internal readonly double Seconds;
        private readonly double _trip;
        // Of a full tank, rounded up, so that a row never asks for less than the trip takes.
        internal readonly int Fuel;
        // What the order costs or brings. Null while there is nothing to say.
        internal readonly long? Money;
        // What one percent of a full tank costs there.
        internal readonly double Rate;
        // What the station does and has, whatever the row is for.
        internal readonly StationRoles Roles;
        internal readonly long CellPrice;
        internal readonly int Cells;
        // Until its empty pocket has something again. Null if it has, or if nothing is on its way.
        internal readonly double? Wait;

        // No trip leads there, so there is neither a time nor a fuel figure.
        internal bool Routed => Block is not (PlaceBlock.NoRoute or PlaceBlock.Closed);
        internal bool Ready => Block == PlaceBlock.None && Order == OrderBlock.None;

        internal PlaceRow(in PlaceOffer offer, OrderAction purpose, double tank)
        {
            Station = offer.Station;
            Block = offer.Block;
            Order = offer.Order;
            Seconds = offer.Seconds;
            _trip = offer.Trip.Remaining;
            // Only an order needs the way on to a depot as well.
            var fuel = purpose == OrderAction.None ? offer.Fuel : offer.Needed;
            Fuel = Percent(fuel, tank);
            Rate = offer.FuelPrice * tank / 100;
            (Roles, CellPrice, Cells) = (offer.Roles, offer.CellPrice, offer.Cells);
            Wait = offer.PocketReadyIn > 0 && !double.IsPositiveInfinity(offer.PocketReadyIn) ? offer.PocketReadyIn : null;
            Money = purpose switch
            {
                // Out of reach nobody knows what would be left in the tank.
                OrderAction.Refuel when offer.Block == PlaceBlock.None => offer.Price,
                OrderAction.Sell when offer.Block is not (PlaceBlock.NoRoute or PlaceBlock.Closed) => offer.Income,
                _ => null
            };
        }

        private static int Percent(double fuel, double tank)
        {
            // What is left of a sum that comes out even must not make it one more.
            const double rounding = 1e-6;
            return tank > 0 ? (int)Math.Ceiling(Math.Min(100 * fuel / tank, 9999) - rounding) : 0;
        }

        // While no pocket has anything on its way, all of them take forever, and the nearest is the one to wait at.
        internal int CompareTime(in PlaceRow other)
        {
            var time = Seconds.CompareTo(other.Seconds);
            return time != 0 ? time : _trip.CompareTo(other._trip);
        }

        // The same offer. The time runs on by itself and does not count.
        public bool Equals(PlaceRow other)
        {
            return Station == other.Station && Block == other.Block && Order == other.Order && Fuel == other.Fuel && Money == other.Money;
        }

        public override bool Equals(object other)
        {
            return other is PlaceRow row && Equals(row);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(Station, Block, Order, Fuel, Money);
        }
    }

    // The stations of a list in the order they are shown. While the list is open its figures follow the ship, but no row moves
    // under a finger: only another sort puts them in a new order, and a station that comes later stands last.
    internal sealed class PlaceRows
    {
        private readonly List<PlaceRow> _rows = new();
        private readonly HashSet<Entity> _known = new();

        // What the rows are for. Without an order the list is only for looking around.
        internal OrderAction Purpose { get; private set; } = OrderAction.None;
        internal bool Orders => Purpose != OrderAction.None;
        internal PlaceSort Sort { get; private set; }
        // The station whose route is shown.
        internal Entity Chosen { get; private set; }
        internal IReadOnlyList<PlaceRow> Rows => _rows;

        internal void Open(OrderAction purpose, in NativeArray<PlaceOffer> offers, double tank, PlaceSort sort = PlaceSort.Time)
        {
            Purpose = purpose;
            _rows.Clear();
            foreach (var offer in offers)
            {
                _rows.Add(new PlaceRow(offer, purpose, tank));
            }
            SortBy(sort);
            var first = _rows.FindIndex(row => row.Ready);
            Chosen = _rows.Count == 0 ? Entity.Null : _rows[Math.Max(0, first)].Station;
        }

        internal void Update(in NativeArray<PlaceOffer> offers, double tank)
        {
            _known.Clear();
            foreach (var offer in offers)
            {
                var row = new PlaceRow(offer, Purpose, tank);
                _known.Add(row.Station);
                var place = Find(row.Station);
                if (place < 0)
                {
                    _rows.Add(row);
                }
                else
                {
                    _rows[place] = row;
                }
            }
            // One that is gone keeps its place, so that the others keep theirs.
            for (var i = 0; i < _rows.Count; i++)
            {
                if (!_known.Contains(_rows[i].Station))
                {
                    _rows[i] = new PlaceRow(new PlaceOffer { Station = _rows[i].Station, Block = PlaceBlock.Closed }, Purpose, tank);
                }
            }
        }

        // Rows that are equal keep the order they had.
        internal void SortBy(PlaceSort sort)
        {
            Sort = sort;
            for (var i = 1; i < _rows.Count; i++)
            {
                var row = _rows[i];
                var place = i;
                while (place > 0 && Compare(_rows[place - 1], row) > 0)
                {
                    _rows[place] = _rows[place - 1];
                    place--;
                }
                _rows[place] = row;
            }
        }

        internal void Choose(Entity station)
        {
            if (Find(station) >= 0)
            {
                Chosen = station;
            }
        }

        // -1 if this station is not on the list.
        internal int Find(Entity station)
        {
            return _rows.FindIndex(row => row.Station == station);
        }

        // Whether the ship may leave on what the player saw as the finger came down. Anything else needs another tap.
        internal bool Agrees(in PlaceRow seen)
        {
            var place = Find(seen.Station);
            return Orders && place >= 0 && _rows[place].Ready && _rows[place].Equals(seen);
        }

        private int Compare(in PlaceRow a, in PlaceRow b)
        {
            if (Sort == PlaceSort.Ring)
            {
                return 0;
            }
            if (a.Routed != b.Routed)
            {
                return a.Routed ? -1 : 1;
            }
            var (time, fuel) = (a.CompareTime(b), a.Fuel.CompareTo(b.Fuel));
            var (first, second) = Sort == PlaceSort.Fuel ? (fuel, time) : (time, fuel);
            return first != 0 ? first : second;
        }
    }
}