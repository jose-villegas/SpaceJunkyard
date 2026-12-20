using SpaceJunkyard.World.Dynamics.Orbiting;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Garbage
{
    internal struct CollectionRoute
    {
        internal struct Dock
        {
            public Entity Anchor;
            public Orbiter Orbit;
            public int Stops;
        }

        private readonly Orbiter _ship;
        private readonly double _mass;
        private readonly double _burnSeconds;
        private readonly double _preparation;
        private readonly ShipFuel _fuel;
        private readonly bool _requireOnwardTrip;
        private NativeList<Dock> _docks;
        private double _earliest;
        private Entity _target;
        private OrbitTransfer _flight;
        private bool _hasDestination;

        internal CollectionRoute(Orbiter ship, double mass, double burnSeconds, ShipFuel fuel, NativeList<Dock> docks,
            double preparation, bool fixedOrder)
        {
            this = default;
            _ship = ship;
            _mass = mass;
            _burnSeconds = burnSeconds;
            _preparation = preparation;
            _fuel = fuel;
            _requireOnwardTrip = fixedOrder || fuel.Remaining >= fuel.Capacity;
            _docks = docks;
            _earliest = double.MaxValue;
        }

        internal void Consider(Entity anchor, Orbiter destination, double readyIn = 0)
        {
            _hasDestination = true;
            var candidate = OrbitTransfer.Plan(_ship, destination, _mass, _burnSeconds, _preparation);
            var ready = math.max(math.max(candidate.Remaining, _preparation), readyIn);
            if (ready >= _earliest)
            {
                return;
            }
            var reserve = candidate.Remaining > 0 ? Reserve(destination) : 0;
            if (!_fuel.CanSpend(candidate.TotalDeltaV + reserve))
            {
                if (_requireOnwardTrip && _target == Entity.Null)
                {
                    MarkPredecessors(destination, reserve, 1);
                }
                return;
            }
            _earliest = ready;
            _target = anchor;
            _flight = candidate;
        }

        internal void Assign(ref Collector order, ref OrbitTransfer flight)
        {
            if (!_hasDestination)
            {
                if (order.Selling)
                {
                    order.Phase = CollectionPhase.NoBuyer;
                }
                else if (order.ReturnPocket != Entity.Null)
                {
                    order.Finish();
                }
                return;
            }
            if (_target == Entity.Null)
            {
                FindRefill();
                order.Phase = _target == Entity.Null ? CollectionPhase.NoFuelRoute : CollectionPhase.FlyingToDepot;
            }
            else if (order.Selling)
            {
                order.Phase = CollectionPhase.FlyingToBuyer;
            }
            order.Target = _target;
            flight = _flight;
        }

        private readonly double Reserve(Orbiter destination)
        {
            // Same-ring phase gaps are constant. Between rings the window changes, but the cost does not.
            var minimum = double.MaxValue;
            foreach (var dock in _docks)
            {
                var reserve = OrbitTransfer.Plan(destination, dock.Orbit, _mass, _burnSeconds);
                minimum = math.min(minimum, reserve.TotalDeltaV);
            }
            return minimum;
        }

        private void MarkPredecessors(Orbiter destination, double reserve, int stops)
        {
            var full = new ShipFuel(_fuel.Capacity);
            for (var i = 0; i < _docks.Length; i++)
            {
                var dock = _docks[i];
                if (dock.Stops != 0)
                {
                    continue;
                }
                var trip = OrbitTransfer.Plan(dock.Orbit, destination, _mass, _burnSeconds);
                if (full.CanSpend(trip.TotalDeltaV + reserve))
                {
                    dock.Stops = stops;
                    _docks[i] = dock;
                }
            }
        }

        private void FindRefill()
        {
            // Search backwards one refill at a time. After refueling, the next leg must need fewer stops.
            for (var stops = _requireOnwardTrip ? 1 : 0; stops <= _docks.Length; stops++)
            {
                var hasDocks = ConsiderRefills(stops);
                if (!hasDocks || _target != Entity.Null || stops == 0)
                {
                    return;
                }
                for (var i = 0; i < _docks.Length; i++)
                {
                    var dock = _docks[i];
                    if (dock.Stops == stops)
                    {
                        MarkPredecessors(dock.Orbit, 0, stops + 1);
                    }
                }
            }
        }

        private bool ConsiderRefills(int stops)
        {
            var found = false;
            foreach (var dock in _docks)
            {
                if (dock.Stops != stops)
                {
                    continue;
                }
                found = true;
                var candidate = OrbitTransfer.Plan(_ship, dock.Orbit, _mass, _burnSeconds, _preparation);
                var full = _fuel.Remaining >= _fuel.Capacity;
                if (full && candidate.Remaining == 0)
                {
                    continue;
                }
                if (candidate.Remaining < _earliest && _fuel.CanSpend(candidate.TotalDeltaV))
                {
                    _earliest = candidate.Remaining;
                    _target = dock.Anchor;
                    _flight = candidate;
                }
            }
            return found;
        }
    }
}
