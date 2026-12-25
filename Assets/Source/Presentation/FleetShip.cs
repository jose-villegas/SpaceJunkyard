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
        internal readonly string Doing;

        internal FleetShip(Entity ship, int number, Texture2D picture, (MessageLevel Level, string Doing) state)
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

        // The sign on a ship's icon and on its picture. Being stuck comes before an empty battery, which charges by itself.
        // While all is well it tells what the ship is doing, by a class in Signs.uss.
        internal static (MessageLevel Level, string Doing) State(CollectionPhase phase, bool lowBattery, int charge, bool flying)
        {
            if (phase is CollectionPhase.NoFuelRoute or CollectionPhase.NoBuyer)
            {
                return (MessageLevel.Error, null);
            }
            if (lowBattery || charge <= FlightSounds.LowCharge)
            {
                return (MessageLevel.Warning, null);
            }
            return (MessageLevel.Info, phase switch
            {
                CollectionPhase.FlyingToBuyer => "selling",
                _ when flying => "flying",
                CollectionPhase.FlyingToDepot => "flying",
                CollectionPhase.Collecting => "collecting",
                CollectionPhase.Refueling => "refueling",
                _ => "idle"
            });
        }
    }
}
