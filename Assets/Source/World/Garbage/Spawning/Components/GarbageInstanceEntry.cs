using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Garbage.Spawning
{
    public struct GarbageInstanceEntry : IBufferElementData
    {
        public Entity Entity { get; }

        internal double ReadyAt { get; }

        internal GarbageInstanceEntry(Entity entity, double readyAt)
        {
            Entity = entity;
            ReadyAt = readyAt;
        }
    }

    internal struct DebrisEjection : IComponentData, IEnableableComponent
    {
        public double Release;
        public float Duration;
        public float3 Origin;
        public float3 Destination;
        public quaternion Rotation;
    }
}
