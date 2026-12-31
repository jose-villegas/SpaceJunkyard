using System;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Yard.Checks
{
    // The full-throttle forces the builder can change. They do not affect the balance search or the launch verdict.
    internal readonly struct YardThrustFault
    {
        private const double CancelledShare = 0.1;
        private const double UsefulGap = 0.04;
        private const double TwistShare = 0.5;
        private const double ClearMiss = 0.4;

        internal enum Reason { None, Miss, Opposed }
        internal readonly Vector3 Centre;
        internal readonly Vector3 Way;
        internal readonly Vector3 Miss;
        internal readonly bool Individual;
        internal readonly Reason Diagnosis;

        private YardThrustFault(Vector3 centre, Vector3 way, Vector3 miss, bool individual, Reason diagnosis)
        {
            (Centre, Way, Miss, Individual, Diagnosis) = (centre, way, miss, individual, diagnosis);
        }

        internal static YardThrustFault Of(double3 centre, ReadOnlySpan<Engine> engines)
        {
            var force = double3.zero;
            var torque = double3.zero;
            var total = 0.0;
            foreach (ref readonly var engine in engines)
            {
                force += engine.Push;
                torque += math.cross(engine.Place - centre, engine.Push);
                total += math.length(engine.Push);
            }
            if (math.length(force) <= CancelledShare * total)
            {
                var oneWay = engines.IsEmpty ? default : (float3)math.normalizesafe(engines[0].Push);
                return new YardThrustFault((float3)centre, oneWay, default, true, engines.IsEmpty ? Reason.None : Reason.Opposed);
            }

            var way = math.normalize(force);
            // F × torque gives the perpendicular from the centre of mass to the central axis of the force.
            // Any torque along that axis would still twist the ship and cannot be fixed by closing this gap.
            var offset = math.cross(force, torque) / math.lengthsq(force);
            var twist = math.abs(math.dot(way, torque));
            var individual = math.lengthsq(offset) < UsefulGap * UsefulGap || twist > TwistShare * math.length(torque);
            var diagnosis = individual || math.cmax(math.abs(offset)) <= ClearMiss ? Reason.None : Reason.Miss;
            return new YardThrustFault((float3)centre, (float3)way, (float3)offset, individual, diagnosis);
        }

        internal static Reason Diagnose(ShipBlueprint ship, ShipCatalog catalog)
        {
            Span<Engine> engines = stackalloc Engine[ship.Parts.Count];
            var count = 0;
            foreach (var part in ship.Parts)
            {
                if (catalog.TryFind(part.Id, out var module) && module.BurnSeconds > 0)
                {
                    engines[count++] = ShipBalanceJob.FullThrust(part, module.BurnSeconds);
                }
            }
            return Of(CentreOfMass.Of(ship, catalog).Filled(1, 1), engines[..count]).Diagnosis;
        }
    }
}
