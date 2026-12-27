using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Entities;

namespace SpaceJunkyard.World.Garbage
{
    // The numbers are in player saves: add new ones at the end.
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
        NoFuelRoute,
        PausedPickup,
        PausedRefill,
        FlyingToBuyer,
        NoBuyer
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

    public struct Collector : IComponentData
    {
        public Entity Target;
        internal Entity ReturnPocket;
        internal bool Selling;
        public float SecondsPerPiece;
        public float BurnSeconds;
        public CollectionPhase Phase;
        internal double PickupCutoff;
        internal double NextAction;
        internal CargoOffer Offer;
        internal CargoSale LastSale;
        // Whether the ship was waiting in a berth at the last collection tick. Payments check again.
        internal bool Berthed;

        public readonly bool VisitingDepot =>
            Phase is CollectionPhase.FlyingToDepot or CollectionPhase.Refueling or CollectionPhase.PausedRefill;
        internal readonly bool HasPickup => Phase is CollectionPhase.Collecting or CollectionPhase.PausedPickup;

        internal void Finish()
        {
            Phase = CollectionPhase.Idle;
            Target = ReturnPocket = Entity.Null;
            Selling = false;
        }
    }

    internal enum OrderAction : byte
    {
        Collect,
        Sell,
        Refit
    }

    internal enum OrderBlock : byte
    {
        None,
        Busy,
        NoEnergy,
        Empty
    }

    public struct CollectRequest : IComponentData
    {
        public bool Pending;
        public bool Sell;

        internal static OrderBlock Check(OrderAction action, CollectionPhase phase, bool powered, ShipCargo cargo,
            bool pending, bool committed)
        {
            if (!powered && phase is (CollectionPhase.Collecting or CollectionPhase.PausedPickup or
                CollectionPhase.WaitingForDebris or CollectionPhase.Refueling or CollectionPhase.PausedRefill))
            {
                return OrderBlock.NoEnergy;
            }
            if (pending || phase != CollectionPhase.Idle || cargo.Full && committed)
            {
                return OrderBlock.Busy;
            }
            if (!powered)
            {
                return OrderBlock.NoEnergy;
            }
            return action switch
            {
                OrderAction.Collect when cargo.Full => OrderBlock.Busy,
                OrderAction.Sell when cargo.Count == 0 => OrderBlock.Empty,
                _ => OrderBlock.None
            };
        }
    }
}
