using Unity.Burst;
using Unity.Entities;

namespace SpaceJunkyard
{
    [UpdateInGroup(typeof(SimulationSystemGroup), OrderFirst = true)]
    public partial struct GameInitializer : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.EntityManager.CreateSingleton(new GameDynamics { RequestedSpeed = 1 });
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            SystemAPI.GetSingletonRW<GameDynamics>().ValueRW.Tick(SystemAPI.Time.DeltaTime);
        }
    }
}
