using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using Unity.Entities;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // One of the player's ships as the fleet shows it.
    internal readonly struct FleetShip
    {
        internal readonly Entity Ship;
        internal readonly int Number;
        // Null for a ship that never was in the yard, or where none could be taken.
        internal readonly Texture2D Picture;
        internal readonly MessageLevel Level;
        internal readonly BadgeSign Doing;

        internal FleetShip(Entity ship, int number, Texture2D picture, (MessageLevel Level, BadgeSign Doing) state)
        {
            Ship = ship;
            Number = number;
            Picture = picture;
            (Level, Doing) = state;
        }

        internal bool Same(in FleetShip other)
        {
            return Ship == other.Ship && Number == other.Number && ReferenceEquals(Picture, other.Picture) &&
                Level == other.Level && Doing == other.Doing;
        }

        // Whether an empty battery stops the ship. The energy for a trip is set aside only as its first burn begins, so one that
        // still waits for that burn is stopped, and one under way is not.
        internal static bool Empty(bool powered, OrbitTransfer flight)
        {
            return !powered && (flight.Remaining <= 0 || flight.Coasting);
        }

        // The sign on a ship's icon and on its picture. Being stuck comes before what runs low, and energy, which stops the
        // work at once, before fuel. An empty ship takes no orders, even if none waits. While all is well it tells what the
        // ship is doing.
        internal static (MessageLevel Level, BadgeSign Doing) State(CollectionPhase phase, bool lowEnergy, bool lowFuel, bool flying,
            bool empty)
        {
            if (phase is CollectionPhase.NoFuelRoute or CollectionPhase.NoBuyer)
            {
                return (MessageLevel.Error, BadgeSign.Level);
            }
            if (lowEnergy)
            {
                return (MessageLevel.Warning, BadgeSign.Energy);
            }
            if (empty)
            {
                return (MessageLevel.Warning, BadgeSign.Empty);
            }
            if (lowFuel)
            {
                return (MessageLevel.Warning, BadgeSign.Fuel);
            }
            return (MessageLevel.Info, phase switch
            {
                CollectionPhase.FlyingToBuyer => BadgeSign.Selling,
                _ when flying => BadgeSign.Flying,
                CollectionPhase.FlyingToDepot => BadgeSign.Flying,
                CollectionPhase.Collecting => BadgeSign.Collecting,
                CollectionPhase.Refueling => BadgeSign.Refueling,
                _ => BadgeSign.Idle
            });
        }
    }
}
