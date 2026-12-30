using System;
using System.Collections.Generic;
using Shared.Persistence;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Saves
{
    // What makes a saved game one that can be loaded.
    internal static class GameSaves
    {
        internal const int Version = 3;

        internal static SaveType<GameSave> Named(string name)
        {
            return new SaveType<GameSave>(name, Version).Check(FindProblem);
        }

        // Whether this version of the game has all that the ships are made of. A game with a fault is not damaged: another
        // version may load it. It stays until the player starts a new game in its place.
        internal static ShipFault FindFault(GameSave save, ShipCatalog catalog)
        {
            foreach (var design in save.Designs)
            {
                var blueprint = design.Blueprint;
                if (blueprint.Version > ShipBlueprint.CurrentVersion)
                {
                    return ShipFault.Newer;
                }
                if (blueprint.Parts.Exists(part => !catalog.TryFind(part.Id, out _)))
                {
                    return ShipFault.UnknownPart;
                }
                if (!blueprint.TryDerive(catalog, out _, out _))
                {
                    return ShipFault.Damaged;
                }
            }
            return ShipFault.None;
        }

        // Null, or what no game can have stored. Runs on a worker, so it looks at nothing but the document.
        internal static string FindProblem(GameSave save)
        {
            return CheckLedger(save) ?? CheckDesigns(save) ?? CheckShips(save) ?? CheckPlaces(save);
        }

        private static string CheckLedger(GameSave save)
        {
            // Money can be below zero: a player may have spent what a cheat only lent.
            if (save.Game == 0)
            {
                return "No game.";
            }
            if (save.OwnSave < 0)
            {
                return "Impossible number of a save.";
            }
            if (!NotNegative(save.Elapsed))
            {
                return "Impossible time.";
            }
            if (save.Deals.Length > LedgerSystem.Remembered)
            {
                return "Too many answers.";
            }
            // Not always ascending: what is asked for within one step is answered by kind.
            var answered = new HashSet<long>();
            foreach (var deal in save.Deals)
            {
                if (deal.Id < 1 || deal.Id > save.LastDeal || !answered.Add(deal.Id) ||
                    deal.State is not (DealState.Accepted or DealState.Refused))
                {
                    return $"Impossible answer {deal.Id}.";
                }
            }
            return null;
        }

        private static string CheckDesigns(GameSave save)
        {
            var numbers = new HashSet<int>();
            foreach (var design in save.Designs)
            {
                if (design.Number < 1 || design.Number > save.LastDesign || !numbers.Add(design.Number) ||
                    !NotNegative(design.BurnSeconds) || design.Blueprint?.Parts == null || design.Blueprint.Parts.Contains(null))
                {
                    return $"Impossible design {design.Number}.";
                }
            }
            return null;
        }

        private static string CheckShips(GameSave save)
        {
            var numbers = new HashSet<int>();
            foreach (var ship in save.Ships)
            {
                if (ship.Number < 1 || ship.Number > save.LastShip || !numbers.Add(ship.Number) ||
                    string.IsNullOrWhiteSpace(ship.Name) || !Array.Exists(save.Designs, design => design.Number == ship.Design))
                {
                    return $"Impossible ship {ship.Number}.";
                }
                if (!IsSound(ship) || !IsSound(ship.Orbit) || !IsSound(ship.Flight))
                {
                    return $"Impossible state of ship {ship.Number}.";
                }
            }
            return save.Ships.Length == 0 ? "No ships." : null;
        }

        private static bool IsSound(SavedShip ship)
        {
            return ship.Price >= 0 && ship.Cells >= 0 && NotNegative(ship.Fuel, ship.Charge, ship.Kept, ship.OpenSeconds) &&
                ship.Kept <= ship.Charge &&
                IsSound(ship.Order);
        }

        private static bool IsSound(in SavedOrder order)
        {
            var known = order.Phase switch
            {
                CollectionPhase.Idle or CollectionPhase.Searching => true,
                CollectionPhase.FlyingToDepot or CollectionPhase.Refueling or CollectionPhase.PausedRefill =>
                    order.Action == OrderAction.Refuel,
                CollectionPhase.FlyingToBuyer => order.Action == OrderAction.Sell,
                (CollectionPhase)8 or > CollectionPhase.FlyingToBuyer => false,
                _ => order.Action == OrderAction.Collect
            };
            return known && order.Action < OrderAction.None && order.Asked < OrderAction.None &&
                NotNegative(order.FuelDue, order.PickupIn);
        }

        private static bool IsSound(in SavedOrbit orbit)
        {
            return orbit.Radius > 0 && Finite(orbit.Radius, orbit.Start, orbit.Angle, orbit.Time);
        }

        private static bool IsSound(in SavedFlight flight)
        {
            if (!Finite(flight.Speed, flight.Heading, flight.Shape.Axis, flight.Shape.Eccentricity, flight.Shape.Angle) ||
                !AttitudeAngle(flight.TurnFrom) || !AttitudeAngle(flight.TurnTrim))
            {
                return false;
            }
            return flight.Duration == 0 || (IsSound(flight.Arrival) && flight.Axis > 0 && math.abs(flight.Eccentricity) < 1 &&
                NotNegative(flight.Duration, flight.HalfBurn) && Finite(flight.Elapsed, flight.Departure, flight.Axis,
                    flight.Sweep, flight.FirstImpulse, flight.SecondImpulse));
        }

        private static bool AttitudeAngle(double angle)
        {
            return angle >= 0 && angle <= math.PI_DBL;
        }

        private static string CheckPlaces(GameSave save)
        {
            foreach (var age in save.Ages)
            {
                if (string.IsNullOrEmpty(age.Body) || !NotNegative(age.Time))
                {
                    return $"Impossible orbit around {age.Body}.";
                }
            }
            var stations = new HashSet<string>();
            foreach (var pocket in save.Pockets)
            {
                // A random generator never has the state zero. Overdue batches can date from before the game began.
                if (pocket.Station.Nowhere || !stations.Add(pocket.Station.ToString()) || pocket.Random == 0 ||
                    !NotNegative(pocket.Interval, pocket.LastActiveTime) ||
                    !Finite(pocket.NextSpawnTime, pocket.NextReleaseTime) || !Array.TrueForAll(pocket.Cells, IsSound))
                {
                    return $"Impossible pocket {pocket.Station}.";
                }
            }
            return null;
        }

        private static bool IsSound(SavedCell cell)
        {
            // The comparison is false for NaN as well.
            return Finite(cell.Release, cell.Scale) && math.all(math.isfinite((float3)cell.Destination)) && cell.Scale > 0 &&
                math.abs(math.lengthsq(((quaternion)cell.Rotation).value) - 1) < 0.001f;
        }

        private static bool Finite(params Exact[] values)
        {
            return Array.TrueForAll(values, value => math.isfinite(value));
        }

        private static bool NotNegative(params Exact[] values)
        {
            return Array.TrueForAll(values, value => value >= 0 && math.isfinite(value));
        }
    }
}
