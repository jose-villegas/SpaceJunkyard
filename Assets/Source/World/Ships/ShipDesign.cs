using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Ships
{
    // The design a ship was built from, kept aboard so a habitat can change it. Its name is in ShipName.
    internal struct ShipDesign : IComponentData
    {
        public float Blend;
        // What its parts cost, which counts towards the next design.
        public int Price;

        internal static void Store(EntityManager manager, Entity entity, ShipBlueprint blueprint, int price)
        {
            manager.AddComponentData(entity, new ShipDesign { Blend = blueprint.Blend, Price = price });
            var parts = manager.AddBuffer<DesignPart>(entity);
            parts.Clear();
            foreach (var part in blueprint.Parts)
            {
                parts.Add(new DesignPart { Id = part.Id, Position = part.Position, Rotation = part.Rotation });
            }
        }

        internal static void Copy(EntityManager manager, Entity from, Entity to)
        {
            using var parts = manager.GetBuffer<DesignPart>(from).ToNativeArray(Allocator.Temp);
            manager.AddComponentData(to, manager.GetComponentData<ShipDesign>(from));
            manager.AddBuffer<DesignPart>(to).CopyFrom(parts);
        }

        internal static ShipBlueprint Read(EntityManager manager, Entity ship, string name)
        {
            var blueprint = new ShipBlueprint
            {
                Version = ShipBlueprint.CurrentVersion, Name = name,
                Blend = manager.GetComponentData<ShipDesign>(ship).Blend
            };
            foreach (var part in manager.GetBuffer<DesignPart>(ship))
            {
                blueprint.Parts.Add(new ShipPart
                {
                    Id = part.Id.ToString(), Position = part.Position, Rotation = part.Rotation
                });
            }
            return blueprint;
        }
    }

    [InternalBufferCapacity(0)]
    internal struct DesignPart : IBufferElementData
    {
        public FixedString64Bytes Id;
        public float3 Position;
        public quaternion Rotation;
    }
}
