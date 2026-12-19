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
            state.EntityManager.CreateSingleton(new GameDynamics { RequestedSpeed = 1 });
            state.EntityManager.CreateSingleton<GameResources>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            SystemAPI.GetSingletonRW<GameDynamics>().ValueRW.Tick(SystemAPI.Time.DeltaTime);
        }
    }
}
