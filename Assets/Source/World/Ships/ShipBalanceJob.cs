using System;
using System.Threading;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Ships
{
    // The balance of a design, worked out away from the main thread. Everything it needs is copied out of the design first,
    // so the design may change meanwhile.
    [BurstCompile]
    internal struct ShipBalanceJob : IJob
    {
        [ReadOnly] private NativeArray<Engine> _engines;
        [ReadOnly] private NativeArray<double3> _centres;
        private NativeReference<ShipBalance> _result;
        // The main thread writes it while the job runs.
        [NativeDisableContainerSafetyRestriction] private NativeArray<int> _stop;
        // The burn of the strongest engine alone.
        private double _fastest;

        internal ShipBalance Result => _result.Value;
        // In the order of the design.
        internal int Engines { get; private set; }

        // Expects a design that TryDerive accepts. A hard one can keep a phone busy for many frames, so the memory has to last.
        internal ShipBalanceJob(ShipBlueprint blueprint, ShipCatalog catalog)
        {
            _engines = new NativeArray<Engine>(ShipBlueprint.MaxParts, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            _centres = new NativeArray<double3>(CentreOfMass.Loads, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            _result = new NativeReference<ShipBalance>(Allocator.Persistent);
            _stop = new NativeArray<int>(1, Allocator.Persistent);
            CentreOfMass.Of(blueprint, catalog).Fill(_centres.AsSpan());
            Engines = Collect(blueprint, catalog, _engines.AsSpan(), out _fastest);
        }

        // The result is worth nothing after this.
        internal void Stop()
        {
            Volatile.Write(ref _stop.AsSpan()[0], 1);
        }

        internal void Dispose(JobHandle after)
        {
            _engines.Dispose(after);
            _centres.Dispose(after);
            _result.Dispose(after);
            _stop.Dispose(after);
        }

        public void Execute()
        {
            _result.Value = Find(stackalloc double[Engines]);
        }

        // Fills the throttles of all engines.
        internal readonly ShipBalance Find(Span<double> throttles)
        {
            return ShipBalance.Find(_engines.AsReadOnlySpan()[..Engines], _centres.AsReadOnlySpan(), _fastest, throttles, _stop.AsSpan());
        }

        // Returns how many engines there are, in the order of the design. Fastest is the burn of the strongest one alone.
        internal static int Collect(ShipBlueprint blueprint, ShipCatalog catalog, Span<Engine> engines, out double fastest)
        {
            var count = 0;
            fastest = double.MaxValue;
            foreach (var part in blueprint.Parts)
            {
                if (catalog.TryFind(part.Id, out var module) && module.BurnSeconds > 0)
                {
                    fastest = math.min(fastest, module.BurnSeconds);
                    // The flame leaves along the part's own x, so the push goes the other way.
                    var way = -math.mul((quaternion)part.Rotation, math.right());
                    engines[count++] = new Engine { Place = (float3)part.Position, Push = math.normalize((double3)way) / module.BurnSeconds };
                }
            }
            foreach (ref var engine in engines[..count])
            {
                engine.Push *= fastest;
            }
            return count;
        }
    }
}
