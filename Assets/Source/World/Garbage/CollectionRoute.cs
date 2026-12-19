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
        }

        private readonly Orbiter _ship;
        private readonly double _mass;
        private readonly double _burnSeconds;
        private readonly ShipFuel _fuel;
        private readonly NativeList<Dock> _docks;
        private double _earliest;
        private Entity _target;
        private OrbitTransfer _flight;
        private bool _stocked;

        internal CollectionRoute(Orbiter ship, double mass, double burnSeconds, ShipFuel fuel, NativeList<Dock> docks)
        {
            this = default;
            _ship = ship;
            _mass = mass;
            _burnSeconds = burnSeconds;
            _fuel = fuel;
            _docks = docks;
            _earliest = double.MaxValue;
        }

        internal void Consider(Entity anchor, Orbiter pocket, double readyIn)
        {
            _stocked = true;
            var candidate = OrbitTransfer.Plan(_ship, pocket, _mass, _burnSeconds);
            var ready = math.max(candidate.Remaining, readyIn);
            if (ready >= _earliest || !Safe(candidate, pocket))
            {
                return;
            }
            _earliest = ready;
            _target = anchor;
            _flight = candidate;
        }

        internal void Assign(ref Collector order, ref OrbitTransfer flight)
        {
            if (!_stocked)
            {
                return;
            }
            if (_target == Entity.Null)
            {
                FindRefill();
                order.Phase = _target == Entity.Null ? CollectionPhase.NoFuelRoute : CollectionPhase.FlyingToDepot;
            }
            order.Target = _target;
            flight = _flight;
        }

        private readonly bool Safe(in OrbitTransfer candidate, Orbiter pocket)
        {
            if (candidate.Remaining == 0)
            {
                return true;
            }
            // Same-ring phase gaps are constant. Between rings the window changes, but the cost does not.
            foreach (var dock in _docks)
            {
                var reserve = OrbitTransfer.Plan(pocket, dock.Orbit, _mass, _burnSeconds);
                if (_fuel.CanSpend(candidate.TotalDeltaV + reserve.TotalDeltaV))
                {
                    return true;
                }
            }
            return false;
        }

        private void FindRefill()
        {
            if (_fuel.Remaining >= _fuel.Capacity)
            {
                return;
            }
            foreach (var dock in _docks)
            {
                var candidate = OrbitTransfer.Plan(_ship, dock.Orbit, _mass, _burnSeconds);
                if (candidate.Remaining < _earliest && _fuel.CanSpend(candidate.TotalDeltaV))
                {
                    _earliest = candidate.Remaining;
                    _target = dock.Anchor;
                    _flight = candidate;
                }
            }
        }
    }
}
