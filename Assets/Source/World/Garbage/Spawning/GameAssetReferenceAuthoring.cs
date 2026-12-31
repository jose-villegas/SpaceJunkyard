using Unity.Entities;
using UnityEngine;

namespace SpaceJunkyard.World.Garbage.Spawning
{
    public class GameAssetReferenceAuthoring : MonoBehaviour
    {
        [SerializeField] private GameObject _garbagePrefab;
        [SerializeField] private GameObject _orbitalPatchPrefab;
        [SerializeField] private GameObject[] _stations = System.Array.Empty<GameObject>();

        public GameObject GarbagePrefab => _garbagePrefab;
        public GameObject OrbitalPatchPrefab => _orbitalPatchPrefab;

        public class Baker : Baker<GameAssetReferenceAuthoring>
        {
            public override void Bake(GameAssetReferenceAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.None);
                var garbagePrefab = GetEntity(authoring.GarbagePrefab, TransformUsageFlags.Dynamic);
                var orbitalPatchPrefab = GetEntity(authoring.OrbitalPatchPrefab, TransformUsageFlags.Dynamic);
                AddComponent(entity, new GameAssetReference(garbagePrefab, orbitalPatchPrefab));
                var stations = AddBuffer<StationPrefab>(entity);
                foreach (var station in authoring._stations)
                {
                    if (station != null)
                    {
                        stations.Add(new StationPrefab { Value = GetEntity(station, TransformUsageFlags.Dynamic) });
                    }
                }
            }
        }
    }
}
