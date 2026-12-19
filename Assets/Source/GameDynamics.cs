using Unity.Entities;

namespace SpaceJunkyard
{
    public struct GameDynamics : IComponentData
    {
        public int RequestedSpeed;
        public int Speed { get; private set; }
        public double DeltaTime { get; private set; }
        public double ElapsedTime { get; private set; }

        internal void Tick(float seconds)
        {
            Speed = RequestedSpeed switch
            {
                10 or 30 or 120 => RequestedSpeed,
                _ => 1
            };
            DeltaTime = (double)seconds * Speed;
            ElapsedTime += DeltaTime;
        }
    }
}
