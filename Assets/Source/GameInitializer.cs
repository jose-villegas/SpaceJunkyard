using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Entities;

namespace SpaceJunkyard
{
    public struct GameResources : IComponentData
    {
        public long Cash;
    }

    [UpdateInGroup(typeof(SimulationSystemGroup), OrderFirst = true)]
    public partial struct GameInitializer : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.EntityManager.CreateSingleton(new GameDynamics { RequestedSpeed = GameDynamics.Speeds[0] });
            state.EntityManager.CreateSingleton<GameResources>();
            state.EntityManager.AddBuffer<SettledDeal>(state.EntityManager.CreateSingleton<Ledger>());
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            // Nothing moves, ages or restocks while the player pauses or refits a ship. The chosen speed stays.
            ref var clock = ref SystemAPI.GetSingletonRW<GameDynamics>().ValueRW;
            clock.Tick(clock.Paused || SystemAPI.HasSingleton<RefitBay>() ? 0 : SystemAPI.Time.DeltaTime);
        }
    }
}
