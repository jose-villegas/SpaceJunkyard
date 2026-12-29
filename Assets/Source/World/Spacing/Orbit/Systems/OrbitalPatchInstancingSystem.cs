using SpaceJunkyard.Assets.Spawning;
using SpaceJunkyard.World.Astronomical;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage.Spawning;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace SpaceJunkyard.World.Spacing
{
    /// <summary>
    /// Takes cares of instancing orbital patch prefabs if requested by an <see cref="AstronomicalBody"/>
    /// </summary>
    [UpdateBefore(typeof(TransformSystemGroup))]
    public partial struct OrbitalPatchInstancingSystem : ISystem
    {
        private ComponentLookup<GarbagePatchesSpawnerConfiguration> _garbageSpawnerLookup;

        public void OnCreate(ref SystemState state)
        {
            var configuration = SystemAPI.QueryBuilder()
                .WithAll<AstronomicalBody, LocalTransform, PatchedOrbitAreaConfigurationEntry>().Build();
            _garbageSpawnerLookup = state.GetComponentLookup<GarbagePatchesSpawnerConfiguration>(true);

            state.RequireForUpdate<GameAssetReference>();
            state.RequireForUpdate(configuration);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            _garbageSpawnerLookup.Update(ref state);
            var assetReference = SystemAPI.GetSingleton<GameAssetReference>();
            using var entityCommandBuffer = new EntityCommandBuffer(Unity.Collections.Allocator.Temp);

            foreach (var (request, transform, body, entity) in SystemAPI
                         .Query<DynamicBuffer<PatchedOrbitAreaConfigurationEntry>, RefRO<LocalTransform>, RefRO<AstronomicalBody>>()
                         .WithEntityAccess())
            {
                for (int i = 0; i < request.Length; i++)
                {
                    var entry = request[i];
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                    entry = SystemAPI.TryGetSingleton<Crowd.CrowdSpec>(out var crowd) ? crowd.Ring(entry) : entry;
#endif

                    if (entry.OrbitableAreaType == OrbitableAreaType.Gargabe)
                    {
                        InstanceGarbagePatches(assetReference, entityCommandBuffer, transform.ValueRO.Position, entity,
                            entry, _garbageSpawnerLookup.GetRefRO(entity), new StationId { Body = body.ValueRO.Name, Ring = i });
                    }
                }

                // remove request
                entityCommandBuffer.RemoveComponent<PatchedOrbitAreaConfigurationEntry>(entity);
                // create data structures for garbage patch activation
                entityCommandBuffer.AddComponent<RequestGarbagePatchActivatorCheck>(entity);
            }

            entityCommandBuffer.Playback(state.EntityManager);
        }

        private void InstanceGarbagePatches
        (
            GameAssetReference assetReference,
            EntityCommandBuffer entityCommandBuffer,
            float3 center,
            Entity bodyEntity,
            PatchedOrbitAreaConfigurationEntry patchConfigurationEntry,
            RefRO<GarbagePatchesSpawnerConfiguration> spawnerConfiguration,
            StationId id
        )
        {
            var orbitRadius = patchConfigurationEntry.CenterHeight;
            var orbitDiameter = 2f * orbitRadius;

            // calculate each patch radius
            var patchSize = math.PI * (orbitDiameter / patchConfigurationEntry.PatchCount);
            var angleSeparation = 2 * math.PI_DBL / patchConfigurationEntry.PatchCount;

            // create garbage patches circling the center height orbit
            for (var i = 0; i < patchConfigurationEntry.PatchCount; i++)
            {
                // cycle unit circle coordinates
                var newPatch = entityCommandBuffer.Instantiate(assetReference.OrbitalPatchPrefab);

                // add orbiting properties
                var orbiter = new Orbiter(orbitRadius, angleSeparation * i, true);
                entityCommandBuffer.AddComponent(newPatch, orbiter);
                entityCommandBuffer.AddComponent(newPatch, new OrbiterPoint(bodyEntity));

                // calculate initial position
                var position = orbiter.CalculateCurrentEllipticalPosition(center);
                entityCommandBuffer.SetComponent(newPatch,
                    LocalTransform.FromPositionRotationScale(position, quaternion.identity, 1f));

                // add parent
                entityCommandBuffer.AddComponent<Parent>(newPatch);
                entityCommandBuffer.SetComponent(newPatch, new Parent {Value = patchConfigurationEntry.Container});

                // identify as orbital patch entity
                entityCommandBuffer.AddComponent(newPatch,
                    new GarbagePatch(bodyEntity, spawnerConfiguration.ValueRO, patchConfigurationEntry,
                        patchSize, i));
                id.Slot = i;
                entityCommandBuffer.AddComponent(newPatch, id);
                entityCommandBuffer.AddBuffer<GarbageInstanceEntry>(newPatch);
                
                // save reference to the astronomical body
                entityCommandBuffer.AppendToBuffer(bodyEntity, new OrbitalAreaBufferEntry(OrbitableAreaType.Gargabe, newPatch));
            }
        }
    }
}
