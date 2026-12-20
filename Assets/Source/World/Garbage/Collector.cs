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
        PausedRefill
    }

    public struct Collector : IComponentData
    {
        public Entity Target;
        public int Price;
        public float SecondsPerPiece;
        public float BurnSeconds;
        public CollectionPhase Phase;
        internal double PickupCutoff;
        internal double NextAction;

        public readonly bool VisitingDepot =>
            Phase is CollectionPhase.FlyingToDepot or CollectionPhase.Refueling or CollectionPhase.PausedRefill;
        internal readonly bool HasPickup => Phase is CollectionPhase.Collecting or CollectionPhase.PausedPickup;
    }

    public struct CollectRequest : IComponentData
    {
        public bool Pending;
    }
}
