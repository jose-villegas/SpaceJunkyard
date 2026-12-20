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
            public bool EnablesPickup;
        }

        private readonly Orbiter _ship;
        private readonly double _mass;
        private readonly double _burnSeconds;
        private readonly double _preparation;
        private readonly ShipFuel _fuel;
        private NativeList<Dock> _docks;
        private double _earliest;
        private Entity _target;
        private OrbitTransfer _flight;
        private bool _stocked;

        internal CollectionRoute(Orbiter ship, double mass, double burnSeconds, ShipFuel fuel, NativeList<Dock> docks,
            double preparation)
        {
            this = default;
            _ship = ship;
            _mass = mass;
            _burnSeconds = burnSeconds;
            _preparation = preparation;
            _fuel = fuel;
            _docks = docks;
            _earliest = double.MaxValue;
        }

        internal void Consider(Entity anchor, Orbiter pocket, double readyIn)
        {
            _stocked = true;
            var candidate = OrbitTransfer.Plan(_ship, pocket, _mass, _burnSeconds, _preparation);
            var ready = math.max(math.max(candidate.Remaining, _preparation), readyIn);
            if (ready >= _earliest)
            {
                return;
            }
            var reserve = candidate.Remaining > 0 ? Reserve(pocket) : 0;
            if (!_fuel.CanSpend(candidate.TotalDeltaV + reserve))
            {
                if (_target == Entity.Null && _fuel.Remaining >= _fuel.Capacity)
                {
                    CheckReposition(pocket, reserve);
                }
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

        private readonly double Reserve(Orbiter pocket)
        {
            // Same-ring phase gaps are constant. Between rings the window changes, but the cost does not.
            var minimum = double.MaxValue;
            foreach (var dock in _docks)
            {
                var reserve = OrbitTransfer.Plan(pocket, dock.Orbit, _mass, _burnSeconds);
                minimum = math.min(minimum, reserve.TotalDeltaV);
            }
            return minimum;
        }

        private void CheckReposition(Orbiter pocket, double reserve)
        {
            // A full tank can still benefit from changing rings. Only divert if a pickup becomes possible.
            for (var i = 0; i < _docks.Length; i++)
            {
                var dock = _docks[i];
                if (dock.EnablesPickup)
                {
                    continue;
                }
                var pickup = OrbitTransfer.Plan(dock.Orbit, pocket, _mass, _burnSeconds);
                if (_fuel.CanSpend(pickup.TotalDeltaV + reserve))
                {
                    dock.EnablesPickup = true;
                    _docks[i] = dock;
                }
            }
        }

        private void FindRefill()
        {
            foreach (var dock in _docks)
            {
                var candidate = OrbitTransfer.Plan(_ship, dock.Orbit, _mass, _burnSeconds, _preparation);
                if (_fuel.Remaining >= _fuel.Capacity && (!dock.EnablesPickup || candidate.Remaining == 0))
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
        }
    }
}
