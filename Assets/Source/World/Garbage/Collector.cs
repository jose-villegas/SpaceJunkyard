using Unity.Entities;

namespace SpaceJunkyard.World.Garbage
{
    public enum CollectionPhase : byte
    {
        Idle,
        Searching,
        WaitingForBurn,
        Transferring,
        Collecting
    }

    public struct Collector : IComponentData
    {
        public Entity Body;
        public Entity Target;
        public int Price;
        public float SecondsPerPiece;
        public float TransferSpeed;
        public int Cash;
        public CollectionPhase Phase;
        internal int PiecesLeft;
        internal double NextPickup;
    }

    public struct CollectRequest : IComponentData
    {
        public bool Pending;
    }
}
