using System;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.World.Ships
{
    // Tells whether a ship has a balanced push with one more part, or with copies of it, in a certain place.
    internal struct PushKeeper
    {
        private CentreOfMass _mass;
        private PartLoad _part;
        // Empty if there is nothing to keep: the ship has none yet, or the part is one itself.
        private FixedList4096Bytes<Engine> _engines;

        // Expects a design that TryDerive accepts.
        internal static PushKeeper Of(ShipBlueprint ship, ShipCatalog catalog, in ShipModule part)
        {
            var keeper = new PushKeeper { _mass = CentreOfMass.Of(ship, catalog), _part = new PartLoad(part) };
            Span<Engine> engines = stackalloc Engine[ShipBlueprint.MaxParts];
            var count = part.BurnSeconds > 0 ? 0 : ShipBalanceJob.Collect(ship, catalog, engines, out _);
            // One part does not tip a ship with more engines than fit in here.
            for (var i = 0; i < count && count <= keeper._engines.Capacity; i++)
            {
                keeper._engines.Add(engines[i]);
            }
            return keeper;
        }

        internal readonly bool Keeps(Pose place, in FixedList512Bytes<Pose> copies)
        {
            if (_engines.Length == 0)
            {
                return true;
            }
            var mass = _mass;
            mass.Add(_part, (float3)place.position);
            for (var i = 0; i < copies.Length; i++)
            {
                mass.Add(_part, (float3)copies[i].position);
            }
            return Flies(mass);
        }

        private readonly bool Flies(in CentreOfMass mass)
        {
            Span<double3> centres = stackalloc double3[CentreOfMass.Loads];
            mass.Fill(centres);
            Span<Engine> engines = stackalloc Engine[_engines.Length];
            for (var i = 0; i < engines.Length; i++)
            {
                engines[i] = _engines[i];
            }
            return ShipBalance.FliesAtOnce(engines, centres);
        }
    }
}
