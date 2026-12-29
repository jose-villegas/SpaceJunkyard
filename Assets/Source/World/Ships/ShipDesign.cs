using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Ships
{
    // The design a ship was built from, kept aboard so a habitat can change it. Its name is in ShipName.
    internal struct ShipDesign : IComponentData
    {
        // The same for every ship built from it, so that they can share one entry in a saved game. Zero until paid.
        public int Number;
        public float Blend;
        // For parts added in a refit.
        public ClayJoin Join;
        // What its parts cost, which counts towards the next design.
        public int Price;
        // How far its clay reaches from its centre in orbit. Larger ships berth farther from a station.
        public float Reach;
        // The burn time its engines were balanced to. Zero if nobody has worked it out. A grounded ship flies with another.
        public float BurnSeconds;

        internal static void Store(EntityManager manager, Entity entity, ShipBlueprint blueprint, int price, float reach = 0,
            int number = 0, float burnSeconds = 0)
        {
            manager.AddComponentData(entity, new ShipDesign
            {
                Number = number, Blend = blueprint.Blend, Join = blueprint.Join, Price = price, Reach = reach,
                BurnSeconds = burnSeconds
            });
            var parts = manager.AddBuffer<DesignPart>(entity);
            parts.Clear();
            foreach (var part in blueprint.Parts)
            {
                parts.Add(new DesignPart
                {
                    Id = part.Id, Position = part.Position, Rotation = part.Rotation, Join = part.Join,
                    Group = part.Group, Ring = part.Ring, Slot = part.Slot
                });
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
            var design = manager.GetComponentData<ShipDesign>(ship);
            var blueprint = new ShipBlueprint
            {
                Version = ShipBlueprint.CurrentVersion, Name = name,
                Blend = design.Blend, Join = design.Join
            };
            foreach (var part in manager.GetBuffer<DesignPart>(ship))
            {
                blueprint.Parts.Add(new ShipPart
                {
                    Id = part.Id.ToString(), Position = part.Position, Rotation = part.Rotation, Join = part.Join,
                    Group = part.Group, Ring = part.Ring, Slot = part.Slot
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
        public ClayJoin Join;
        public int Group;
        public int Ring;
        public int Slot;
    }
}
