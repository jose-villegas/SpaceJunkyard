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
            // Nothing moves, ages or restocks while a ship is being refitted. The chosen speed stays.
            var seconds = SystemAPI.HasSingleton<RefitBay>() ? 0 : SystemAPI.Time.DeltaTime;
            SystemAPI.GetSingletonRW<GameDynamics>().ValueRW.Tick(seconds);
        }
    }
}
