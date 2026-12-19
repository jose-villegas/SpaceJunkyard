using Unity.Entities;

namespace SpaceJunkyard.World.Dynamics.Orbiting
{
    public readonly struct OrbiterPoint : IComponentData
    {
        public readonly Entity Body;

        public OrbiterPoint(Entity body)
        {
            Body = body;
        }

        internal bool TryResolve(ComponentLookup<Orbitable> bodies, out Orbitable body)
        {
            return bodies.TryGetComponent(Body, out body) && body.Available;
        }
    }
}
