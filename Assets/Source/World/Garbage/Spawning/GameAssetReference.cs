using Unity.Entities;

namespace SpaceJunkyard.World.Garbage.Spawning
{
    public struct StationPrefab : IBufferElementData
    {
        public Entity Value;
    }

    public struct GameAssetReference : IComponentData
    {
        public Entity GarbagePrefab { get; }
        public Entity OrbitalPatchPrefab { get; }

        public GameAssetReference(Entity garbagePrefab, Entity orbitalPatchPrefab)
        {
            GarbagePrefab = garbagePrefab;
            OrbitalPatchPrefab = orbitalPatchPrefab;
        }
    }
}
