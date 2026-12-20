using SpaceJunkyard.World.Garbage;
using Unity.Entities;

namespace SpaceJunkyard.World.Ships
{
    // A paid design on its way to orbit. It waits in the ECS world, which outlives the scene change.
    internal struct ShipLaunch : IComponentData
    {
        public ShipName Name;
        public ShipSpecs Specs;
        // What is left after paying for the ship.
        public long Cash;
        public bool Paid;
        // Set once the design has taken over the scene's starting ship.
        public Entity Ship;

        // Only the latest accepted launch counts.
        internal static Entity Request(EntityManager manager, in ShipLaunch launch)
        {
            using var waiting = manager.CreateEntityQuery(typeof(ShipLaunch));
            manager.DestroyEntity(waiting);
            // A refit that was still open belongs to the game being left.
            RefitBay.Close(manager);
            using var refits = manager.CreateEntityQuery(typeof(ShipRefit));
            manager.DestroyEntity(refits);
            var request = manager.CreateEntity();
            manager.AddComponentData(request, launch);
            return request;
        }
    }

    [UpdateInGroup(typeof(SimulationSystemGroup), OrderFirst = true)]
    [UpdateAfter(typeof(GameInitializer))]
    internal partial struct ShipLaunchSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<ShipLaunch>();
        }

        public void OnUpdate(ref SystemState state)
        {
            var request = SystemAPI.GetSingletonEntity<ShipLaunch>();
            var launch = SystemAPI.GetComponent<ShipLaunch>(request);
            if (!launch.Paid)
            {
                // Replace the balance and speed, which may be left over from an earlier game.
                SystemAPI.SetSingleton(new GameResources { Cash = launch.Cash });
                SystemAPI.GetSingletonRW<GameDynamics>().ValueRW.RequestedSpeed = 1;
                launch.Paid = true;
                SystemAPI.SetComponent(request, launch);
            }
            // WorldSubScene can finish loading several frames after SampleScene opens.
            if (launch.Ship != Entity.Null || !SystemAPI.TryGetSingleton<ShipSelection>(out var selection))
            {
                return;
            }
            launch.Ship = selection.Resolve(state.EntityManager);
            if (launch.Ship != Entity.Null)
            {
                SystemAPI.SetComponent(request, launch);
                launch.Specs.Outfit(state.EntityManager, launch.Ship, launch.Name.Value.ToString());
                if (SystemAPI.HasComponent<ShipDesign>(request))
                {
                    ShipDesign.Copy(state.EntityManager, request, launch.Ship);
                }
            }
        }
    }
}
