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
        NoFuelRoute
    }

    public struct Collector : IComponentData
    {
        public Entity Target;
        public int Price;
        public float SecondsPerPiece;
        public float BurnSeconds;
        public int Cash;
        public CollectionPhase Phase;
        internal double PickupCutoff;
        internal double NextAction;

        public readonly bool VisitingDepot => Phase is CollectionPhase.FlyingToDepot or CollectionPhase.Refueling;
    }

    public struct CollectRequest : IComponentData
    {
        public bool Pending;
    }
}
