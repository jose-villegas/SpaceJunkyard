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

        // Goes on from a saved game. The speed is never saved: whoever comes back sees the game at its normal one.
        internal void Resume(double elapsed)
        {
            RequestedSpeed = Speed = 1;
            DeltaTime = 0;
            ElapsedTime = elapsed;
        }
    }
}
