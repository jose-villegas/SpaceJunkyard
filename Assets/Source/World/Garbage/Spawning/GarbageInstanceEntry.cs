using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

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

        // Puts a cell into this pocket's local frame. The ejection takes it to where it belongs by now.
        internal static void Add(EntityCommandBuffer commands, Entity prefab, Entity anchor, float scale, in DebrisEjection path)
        {
            var cell = commands.Instantiate(prefab);
            commands.SetComponent(cell, LocalTransform.FromPositionRotationScale(path.Origin, path.Rotation, scale));
            commands.AddComponent(cell, new Parent { Value = anchor });
            commands.AddComponent(cell, path);
            commands.AppendToBuffer(anchor, new GarbageInstanceEntry(cell, path.Release + path.Duration));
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
