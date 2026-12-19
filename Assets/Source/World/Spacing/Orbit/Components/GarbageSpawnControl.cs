using Unity.Entities;

namespace SpaceJunkyard.World.Spacing
{
    public struct GarbageSpawnControl : IComponentData
    {
        public Entity Station;
        public Unity.Mathematics.Random Random;
        public double Interval;
        public double NextSpawnTime;
        public double NextReleaseTime;
        public double LastActiveTime;
    }
}
