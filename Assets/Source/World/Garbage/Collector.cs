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
        WaitingForDebris
    }

    public struct Collector : IComponentData
    {
        public Entity Body;
        public Entity Target;
        public int Price;
        public float SecondsPerPiece;
        public float BurnSeconds;
        public int Cash;
        public CollectionPhase Phase;
        internal double PickupCutoff;
        internal double NextPickup;
    }

    public struct CollectRequest : IComponentData
    {
        public bool Pending;
    }
}
