using Unity.Entities;

namespace SpaceJunkyard.World.Spacing
{
    public interface IEntityBufferElement : IBufferElementData
    {
        public Entity Entity { get; }
    }
}