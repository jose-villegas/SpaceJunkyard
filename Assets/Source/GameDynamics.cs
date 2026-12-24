using Unity.Entities;

namespace SpaceJunkyard
{
    public struct GameDynamics : IComponentData
    {
        // Every speed the player can choose, slowest first. A game starts with the first, and the controls show them all.
        // Three fit the strip on phones. More need a wider one.
        internal static readonly int[] Speeds = { 1, 20, 120 };

        public int RequestedSpeed;
        // The world stands still and keeps its speed for when it goes on.
        public bool Paused;
        public int Speed { get; private set; }
        public double DeltaTime { get; private set; }
        public double ElapsedTime { get; private set; }

        internal void Tick(float seconds)
        {
            Speed = Speeds[0];
            for (var i = 0; i < Speeds.Length; i++)
            {
                if (Speeds[i] == RequestedSpeed)
                {
                    Speed = RequestedSpeed;
                }
            }
            DeltaTime = (double)seconds * Speed;
            ElapsedTime += DeltaTime;
        }

        // Goes on from a saved game. Speed and pause are never saved: whoever comes back sees the game run at its normal speed.
        internal void Resume(double elapsed)
        {
            RequestedSpeed = Speed = Speeds[0];
            Paused = false;
            DeltaTime = 0;
            ElapsedTime = elapsed;
        }
    }
}
