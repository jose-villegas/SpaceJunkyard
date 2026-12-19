using Unity.Entities;

namespace SpaceJunkyard.World.Spacing
{
    public struct GarbageSpawnControl : IComponentData
    {
        public double Interval;
        public double NextSpawnTime;
    }
}
