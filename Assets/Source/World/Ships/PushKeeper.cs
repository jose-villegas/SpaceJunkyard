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
        private FixedList4096Bytes<SmallEngine> _engines;
        // The ship needs its engines to lean.
        private bool _leans;

        // So small that the list has room for as many as a ship may have parts.
        private struct SmallEngine
        {
            internal float3 Place;
            internal float3 Push;
        }

        // Expects a design that TryDerive accepts.
        internal static PushKeeper Of(ShipBlueprint ship, ShipCatalog catalog, in ShipModule part)
        {
            var keeper = new PushKeeper { _mass = CentreOfMass.Of(ship, catalog), _part = new PartLoad(part) };
            Span<Engine> engines = stackalloc Engine[ShipBlueprint.MaxParts];
            var count = part.BurnSeconds > 0 ? 0 : ShipBalanceJob.Collect(ship, catalog, engines, out _);
            foreach (ref readonly var engine in engines[..count])
            {
                keeper._engines.Add(new SmallEngine { Place = (float3)engine.Place, Push = (float3)engine.Push });
            }
            return keeper;
        }

        // Leans only count where the quick look finds no push without them. It can miss one that the full search finds, and then
        // a tap may leave the ship in need of a lean.
        internal void AllowLean()
        {
            _leans = false;
            if (_engines.Length > 0 && !Flies(_mass))
            {
                _leans = true;
                _leans = Flies(_mass);
            }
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
                engines[i] = new Engine { Place = _engines[i].Place, Push = _engines[i].Push };
            }
            return _leans ? ShipBalance.FliesLeaningAtOnce(engines, centres) : ShipBalance.FliesAtOnce(engines, centres);
        }
    }
}
