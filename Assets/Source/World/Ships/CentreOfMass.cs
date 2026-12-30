using System;
using SpaceJunkyard.World.Dynamics.Orbiting;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Ships
{
    // What one part weighs, wherever it is.
    internal readonly struct PartLoad
    {
        internal readonly double Dry;
        internal readonly double Fuel;
        internal readonly int Cells;

        internal PartLoad(in ShipModule module)
        {
            (Dry, Fuel, Cells) = (module.Weight, module.FuelCapacity, module.CargoCapacity);
        }
    }

    // Where a design balances, measured from the command hull. Fuel sits in the tanks and cargo in the holds, each
    // filled alike, so both move it.
    internal struct CentreOfMass
    {
        internal const int Loads = 4;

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
                    centre.Add(new PartLoad(module), (float3)part.Position);
                }
            }
            return centre;
        }

        // At each of the loads that a balance has to hold for: tanks full or empty, and holds full or empty.
        internal readonly void Fill(Span<double3> centres)
        {
            for (var i = 0; i < Loads; i++)
            {
                centres[i] = Filled(i / 2, i % 2);
            }
        }

        internal readonly double3 At(int cells, double fuel)
        {
            return Filled(_holds > 0 ? (double)cells / _holds : 0, _tanks > 0 ? fuel / _tanks : 0);
        }

        // Shares from 0 to 1 of all holds and of all tanks.
        internal readonly double3 Filled(double holds, double tanks)
        {
            return (_dry + _cargo * holds + _fuel * tanks) / _weight.Total(holds * _holds, tanks * _tanks);
        }

        internal readonly bool ShiftedFrom(in CentreOfMass other, double distance)
        {
            var squared = distance * distance;
            return math.distancesq(Filled(0, 0), other.Filled(0, 0)) >= squared ||
                math.distancesq(Filled(0, 1), other.Filled(0, 1)) >= squared ||
                math.distancesq(Filled(1, 0), other.Filled(1, 0)) >= squared ||
                math.distancesq(Filled(1, 1), other.Filled(1, 1)) >= squared;
        }

        // A part's own middle counts as its centre.
        internal void Add(in PartLoad part, double3 place)
        {
            _weight.Dry += part.Dry;
            _tanks += part.Fuel;
            _holds += part.Cells;
            _dry += place * part.Dry;
            _fuel += place * (part.Fuel * _weight.PerFuel);
            _cargo += place * (part.Cells * _weight.PerCell);
        }
    }
}
