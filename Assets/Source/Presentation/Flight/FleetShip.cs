using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.World.Garbage;
using Unity.Entities;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Flight
{
    // One of the player's ships as the fleet shows it.
    internal readonly struct FleetShip
    {
        private const string Buyer = "hud.buyer";
        private const string Depot = "hud.depot";
        private const string Matching = "hud.matching";
        private const string Searching = "hud.search";
        private const string Collecting = "hud.collecting";
        private const string Refueling = "hud.refueling";
        private const string Waiting = "hud.wait";
        private const string Selling = "hud.selling";
        private const string Preparing = "hud.preparing";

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

        // The sign on a ship's icon and on its picture. Energy comes before fuel, as it stops the work at once. An empty ship
        // takes no orders, even if none waits. While all is well it tells what the ship is doing.
        internal static (MessageLevel Level, BadgeSign Doing) State(CollectionPhase phase, bool lowEnergy, bool lowFuel, bool flying,
            bool empty)
        {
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
            return (MessageLevel.Info, Work(phase, flying).Badge);
        }

        internal static (string Word, BadgeSign Badge) Work(CollectionPhase phase, bool flying,
            (bool Selling, bool Preparing) detail = default)
        {
            return (phase, flying) switch
            {
                (CollectionPhase.FlyingToBuyer, _) => (detail.Selling ? Selling : Buyer, BadgeSign.Selling),
                (CollectionPhase.FlyingToDepot, _) => (Depot, BadgeSign.Flying),
                (_, true) => (Matching, BadgeSign.Flying),
                (CollectionPhase.Searching, _) => (Searching, BadgeSign.Idle),
                (CollectionPhase.Collecting, _) => (Collecting, BadgeSign.Collecting),
                (CollectionPhase.Refueling, _) => (Refueling, BadgeSign.Refueling),
                (CollectionPhase.WaitingForDebris or CollectionPhase.PausedPickup or CollectionPhase.PausedRefill, _) =>
                    (detail.Preparing ? Preparing : Waiting, BadgeSign.Idle),
                _ => (null, BadgeSign.Idle)
            };
        }
    }
}
