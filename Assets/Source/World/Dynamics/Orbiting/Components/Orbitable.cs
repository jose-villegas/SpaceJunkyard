using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Dynamics.Orbiting
{
    // Shared by all orbiters of this body. Zero mass suspends motion and collection.
    public struct Orbitable : IComponentData
    {
        internal float Mass;
        internal float3 Center;
        internal int Depth;

        internal readonly bool Available => Mass > 0;
    }
}
