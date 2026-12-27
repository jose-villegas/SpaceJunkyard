using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Entities;

namespace SpaceJunkyard.World.Garbage
{
    // The numbers are in player saves: add new ones at the end. 8 is free, a phase that is no more.
    public enum CollectionPhase : byte
    {
        Idle,
        Searching,
        WaitingForBurn,
        Transferring,
        Collecting,
        WaitingForDebris,
        FlyingToDepot,
        Refueling,
        PausedPickup = 9,
        PausedRefill,
        FlyingToBuyer
    }

    public struct ShipCargo : IComponentData
    {
        public int Capacity;
        public int Count;

        public readonly bool Full => Count >= Capacity;
    }

    // What a habitat last paid this ship.
    internal struct CargoSale
    {
        // Counts this ship's sales. Zero until the first one.
        public int Number;
        public int Cells;
        public long Paid;
        public Entity Buyer;
    }

    // Cells held out to a buyer. They stay aboard until the answer.
    internal struct CargoOffer
    {
        public Deal Deal;
        public int Cells;
        public StationId Station;
    }

    // Fuel bought from a depot. It is paid for at once and then flows in.
    internal struct FuelPurchase
    {
        public Deal Deal;
        public StationId Station;
        // Paid for, but not in the tank yet.
        public double Due;
    }

    public struct Collector : IComponentData
    {
        // The place of the order, from the moment it is given until it is done.
        public Entity Target;
        internal OrderAction Action;
        public float SecondsPerPiece;
        public float BurnSeconds;
        public CollectionPhase Phase;
        internal double PickupCutoff;
        internal double NextAction;
        internal CargoOffer Offer;
        internal FuelPurchase Refill;
        internal CargoSale LastSale;
        // Whether the ship was waiting in a berth at the last collection tick. Payments check again.
        internal bool Berthed;

        public readonly bool VisitingDepot =>
            Phase is CollectionPhase.FlyingToDepot or CollectionPhase.Refueling or CollectionPhase.PausedRefill;
        // Its place is the station's berth rather than the pocket.
        internal readonly bool ToBerth => Phase != CollectionPhase.Idle && Action != OrderAction.Collect;
        internal readonly bool HasPickup => Phase is CollectionPhase.Collecting or CollectionPhase.PausedPickup;

        internal void Finish()
        {
            Phase = CollectionPhase.Idle;
            Target = Entity.Null;
            Action = default;
            Refill.Due = 0;
        }

        internal void Begin(OrderAction action, Entity place)
        {
            Finish();
            Phase = CollectionPhase.Searching;
            Action = action;
            Target = place;
        }
    }

    // The numbers are in player saves: add new ones at the end.
    internal enum OrderAction : byte
    {
        Collect,
        Sell,
        Refit,
        Refuel,
        // No order yet: just looking around.
        None
    }

    internal enum OrderBlock : byte
    {
        None,
        Busy,
        NoEnergy,
        Empty,
        HoldFull,
        TankFull
    }

    public struct CollectRequest : IComponentData
    {
        public bool Pending;
        internal OrderAction Action;
        // A station. The action tells whether its pocket or its berth is meant. Without one the ship takes the soonest.
        internal Entity Place;

        // What is against an order whatever its place is. PlaceList has the rest.
        internal static OrderBlock Check(OrderAction action, CollectionPhase phase, bool powered, ShipCargo cargo, ShipFuel fuel,
            bool pending, bool empty)
        {
            if (empty)
            {
                return OrderBlock.NoEnergy;
            }
            if (pending || phase != CollectionPhase.Idle || !powered)
            {
                return OrderBlock.Busy;
            }
            return action switch
            {
                OrderAction.Collect when cargo.Full => OrderBlock.HoldFull,
                OrderAction.Sell when cargo.Count == 0 => OrderBlock.Empty,
                OrderAction.Refuel when fuel.Full => OrderBlock.TankFull,
                _ => OrderBlock.None
            };
        }
    }
}
