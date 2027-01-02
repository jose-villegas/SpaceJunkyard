using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace SpaceJunkyard.Presentation.Models
{
    internal struct EngineExhaust : IComponentData
    {
        private const float MinimumBurn = 0.35f;
        private const float ReachSeconds = 0.5f;
        private const float CutSeconds = 0.2f;
        private const float FirstReach = 0.08f;

        // The existing sound tail and the visual have separate lifetimes.
        public float Duration;
        public float Remaining;
        public bool Retrograde;
        internal bool Lit;
        private float _age;
        private float _cut;

        internal bool Visible => Lit && _cut < CutSeconds;

        // A loaded ship already in a burn has a fully grown flame.
        internal void Relight(in ShipFlight flight)
        {
            Lit = flight.Burning;
            _age = Lit ? ReachSeconds : 0;
            _cut = 0;
            Remaining = Lit ? Duration : 0;
            Retrograde = Lit && flight.Push < 0;
        }

        internal void Advance(float seconds, double impulse, bool burning, bool stowing)
        {
            if (seconds <= 0)
            {
                return;
            }
            Remaining = math.max(0, Remaining - seconds);
            if (impulse != 0)
            {
                Lit = true;
                _age = _cut = 0;
                Remaining = Duration;
                Retrograde = impulse < 0;
            }
            else if (Visible)
            {
                // A step at 120x can cross the entire burn; still show one real-time puff.
                var previous = _age;
                _age += seconds;
                if (!burning)
                {
                    _cut += math.clamp(_age - MinimumBurn, 0, _age - previous);
                }
            }
            if (!burning && stowing)
            {
                Remaining = 0;
            }
        }

        internal void EndTail(bool burning, double trim, bool working)
        {
            // A long step can already have turned away, even if it also contained ignition.
            if (!burning && (working || trim != ShipTurn.ForImpulse(Retrograde ? -1 : 1)))
            {
                Lit = false;
            }
        }

        internal readonly float4 Shape(bool reduced)
        {
            if (!Visible || (reduced && _cut > 0))
            {
                return default;
            }
            if (reduced)
            {
                return new float4(0, 1, 1, 0);
            }
            var grow = math.lerp(FirstReach, 1, math.smoothstep(0, ReachSeconds, _age));
            var cut = math.saturate(_cut / CutSeconds);
            // Start, span, brightness, and motion phase. A cut travels down the stream and cools it.
            return new float4(cut * grow, (1 - cut) * grow, 1 - cut, _age);
        }
    }

    [UpdateInGroup(typeof(TransformSystemGroup))]
    [UpdateAfter(typeof(OrbitingSystem))]
    [UpdateBefore(typeof(CollectionSystem))]
    [UpdateBefore(typeof(LocalToWorldSystem))]
    internal partial struct EngineExhaustSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<EngineExhaust>();
            state.RequireForUpdate<GameDynamics>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (SystemAPI.GetSingleton<GameDynamics>().Paused || SystemAPI.HasSingleton<RefitBay>())
            {
                return;
            }
            new ExhaustJob
            {
                Seconds = SystemAPI.Time.DeltaTime,
                Batteries = SystemAPI.GetComponentLookup<ShipEnergy>(true)
            }.ScheduleParallel();
        }

        [BurstCompile]
        private partial struct ExhaustJob : IJobEntity
        {
            public float Seconds;
            [ReadOnly] public ComponentLookup<ShipEnergy> Batteries;

            public void Execute(Entity entity, ref EngineExhaust engine, in OrbitTransfer flight)
            {
                var powered = Batteries.TryGetComponent(entity, out var battery);
                var stowing = powered && (battery.OpenSeconds > 0 || battery.Interval.StowOnArrival);
                var stage = ShipFlight.Of(flight, battery);
                engine.Advance(Seconds, flight.BurnDeltaV, stage.Burning, stowing);
                var working = stage.Stage == FlightStage.Orbit && battery.Interval.StowOnArrival && battery.Interval.WorkSeconds > 0;
                engine.EndTail(stage.Burning, flight.Trim, working);
            }
        }
    }
}
