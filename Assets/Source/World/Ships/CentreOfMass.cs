using SpaceJunkyard.World.Dynamics.Orbiting;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Ships
{
    // Where a design balances, measured from the command hull. Fuel sits in the tanks and cargo in the holds, each
    // filled alike, so both move it.
    internal struct CentreOfMass
    {
        private ShipWeight _weight;
        private double _tanks;
        private int _holds;
        // Sums of weight times place. The last two are for full tanks and full holds.
        private double3 _dry;
        private double3 _fuel;
        private double3 _cargo;

        // Expects a design that TryDerive accepts.
        internal static CentreOfMass Of(ShipBlueprint blueprint, ShipCatalog catalog)
        {
            var centre = new CentreOfMass { _weight = catalog.Weight };
            foreach (var part in blueprint.Parts)
            {
                if (catalog.TryFind(part.Id, out var module))
                {
                    centre.Add(module, (float3)part.Position);
                }
            }
            return centre;
        }

        internal readonly double3 At(int cells, double fuel)
        {
            var moment = _dry;
            var weight = _weight.Dry;
            if (_tanks > 0)
            {
                moment += _fuel * (fuel / _tanks);
                weight += fuel * _weight.PerFuel;
            }
            if (_holds > 0)
            {
                moment += _cargo * ((double)cells / _holds);
                weight += cells * _weight.PerCell;
            }
            return moment / weight;
        }

        // A part's own middle counts as its centre.
        private void Add(in ShipModule module, double3 place)
        {
            _weight.Dry += module.Weight;
            _tanks += module.FuelCapacity;
            _holds += module.CargoCapacity;
            _dry += place * module.Weight;
            _fuel += place * (module.FuelCapacity * _weight.PerFuel);
            _cargo += place * (module.CargoCapacity * _weight.PerCell);
        }
    }
}
