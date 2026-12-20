using Unity.Entities;

namespace SpaceJunkyard.World.Garbage
{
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

    public struct CollectRequest : IComponentData
    {
        public bool Pending;
        public bool Sell;
    }
}
