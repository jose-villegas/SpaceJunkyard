using System;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.World.Saves
{
    // One whole game as it is stored: money, clocks, ships and cells always belong together. Settings and ship drafts are the
    // player's and stay out of it. Until the game is out, a save need not survive an update of it: raise GameSaves.Version
    // whenever a field, the numbers of an enum or a limit change. Then a game of the version before is refused instead of
    // loaded halfway, and an older build says that this one is newer, and leaves it alone.
    [Serializable]
    internal sealed class GameSave
    {
        // Tells the states of one game from those of another.
        public long Game;
        public bool Cheated;
        // The player's save that this game was last saved to or loaded from, see OwnSaves. Zero without one.
        public int OwnSave;
        public Exact Elapsed;
        public long Cash;
        public long LastDeal;
        public int LastShip;
        public int LastDesign;
        // The number of the ship on the screen.
        public int Chosen;
        // Oldest first.
        public SavedDeal[] Deals = Array.Empty<SavedDeal>();
        public SavedDesign[] Designs = Array.Empty<SavedDesign>();
        public SavedShip[] Ships = Array.Empty<SavedShip>();
        public SavedAge[] Ages = Array.Empty<SavedAge>();
        public SavedPocket[] Pockets = Array.Empty<SavedPocket>();

        internal GameSave ForOwnSlot(int number)
        {
            var copy = (GameSave)MemberwiseClone();
            copy.OwnSave = number;
            return copy;
        }
    }

    // A double that comes back bit for bit. JSON changes the last digits of some.
    [Serializable]
    internal struct Exact
    {
        public long Bits;

        public static implicit operator double(Exact value)
        {
            return math.asdouble(value.Bits);
        }

        public static implicit operator Exact(double value)
        {
            return new Exact { Bits = math.aslong(value) };
        }
    }

    // An answer of the ledger, so that asking again after a load pays nothing.
    [Serializable]
    internal struct SavedDeal
    {
        public long Id;
        public DealState State;
        public Refusal Reason;
    }

    // Shared by every ship that was built from it. What the ship can do, and its size, are worked out from the parts of today.
    // Part IDs stay forever: without a part that was removed or renamed, the whole game does not load. Nothing is dropped in
    // silence, and the stored game must stay as it is, for a version that knows the part again.
    [Serializable]
    internal sealed class SavedDesign
    {
        public int Number;
        // See ShipDesign. Zero means not known.
        public float BurnSeconds;
        public ShipBlueprint Blueprint = new();
    }

    // Names a station and its pocket as StationId does. Nowhere if the body has no name.
    [Serializable]
    internal struct SavedStation
    {
        public string Body;
        public int Ring;
        public int Slot;

        internal readonly bool Nowhere => string.IsNullOrEmpty(Body);

        public override readonly string ToString()
        {
            return $"{Body}/{Ring}/{Slot}";
        }
    }

    [Serializable]
    internal struct SavedOrbit
    {
        public Exact Radius;
        public Exact Start;
        public Exact Angle;
        public Exact Time;
    }

    [Serializable]
    internal struct SavedShape
    {
        public Exact Axis;
        public Exact Eccentricity;
        public Exact Angle;
    }

    // An OrbitTransfer. Without one the duration is zero.
    [Serializable]
    internal struct SavedFlight
    {
        public Exact HalfBurn;
        public Exact Duration;
        public Exact Elapsed;
        public Exact Departure;
        public Exact Axis;
        public Exact Eccentricity;
        public Exact Sweep;
        public Exact FirstImpulse;
        public Exact SecondImpulse;
        public bool Ignited;
        public SavedOrbit Arrival;
        public SavedShape Shape;
        public Exact Speed;
        public Exact Heading;
        public Exact TurnFrom;
        public Exact TurnTrim;
    }

    [Serializable]
    internal struct SavedOrder
    {
        public CollectionPhase Phase;
        public OrderAction Action;
        public Exact PickupIn;
        public SavedStation Target;
        // Fuel that is paid for and not in the tank yet.
        public Exact FuelDue;
        // A tap that the ship has yet to follow.
        public bool Pending;
        public OrderAction Asked;
        public SavedStation Place;
    }

    [Serializable]
    internal struct SavedSale
    {
        public int Number;
        public int Cells;
        public long Paid;
        public SavedStation Buyer;
    }

    [Serializable]
    internal sealed class SavedShip
    {
        public int Number;
        public string Name;
        public int Design;
        // What was paid, whatever the parts cost today.
        public int Price;
        public SavedOrbit Orbit;
        public SavedFlight Flight;
        public Exact Fuel;
        public Exact Charge;
        // The part of the charge that is set aside for the second burn of the trip under way.
        public Exact Kept;
        public Exact OpenSeconds;
        public bool Recovering;
        public int Cells;
        public SavedOrder Order;
        public SavedSale LastSale;
        // Waiting in the berth of its last buyer. Where that berth is depends on the size of the ship.
        public bool Berthed;
        public bool Refitted;
        // The latest sale when it was refitted.
        public int RefitSale;
    }

    // How long a planet, or a ring of stations around it, has gone round. All of a ring share one time.
    [Serializable]
    internal struct SavedAge
    {
        internal const int NoRing = -1;

        public string Body;
        public int Ring;
        public Exact Time;
    }

    [Serializable]
    internal struct SavedCell
    {
        public Exact Release;
        public Vector3 Destination;
        public Quaternion Rotation;
        public float Scale;
    }

    [Serializable]
    internal sealed class SavedPocket
    {
        public SavedStation Station;
        public uint Random;
        public Exact Interval;
        // Zero for a pocket that has yet to start.
        public Exact NextSpawnTime;
        public Exact NextReleaseTime;
        public Exact LastActiveTime;
        // In the order in which they settle.
        public SavedCell[] Cells = Array.Empty<SavedCell>();
    }
}
