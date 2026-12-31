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
        [ReadOnly] private NativeArray<int> _partIndices;
        private NativeReference<ShipBalance> _result;
        private NativeArray<double> _throttles;
        // Which way each engine pushes, leaned if it has to be.
        private NativeArray<double3> _ways;
        // The main thread writes it while the job runs.
        [NativeDisableContainerSafetyRestriction] private NativeArray<int> _stop;
        // The burn of the strongest engine alone.
        private double _fastest;
        private CentreOfMass _mass;

        internal ShipBalance Result => _result.Value;
        // In the order of the design.
        internal int Engines { get; private set; }

        // Expects a design that TryDerive accepts. A hard one can keep a phone busy for many frames, so the memory has to last.
        internal ShipBalanceJob(ShipBlueprint blueprint, ShipCatalog catalog) : this(blueprint, catalog, CentreOfMass.Of(blueprint, catalog))
        {
        }

        internal ShipBalanceJob(ShipBlueprint blueprint, ShipCatalog catalog, in CentreOfMass mass)
        {
            _engines = new NativeArray<Engine>(ShipBlueprint.MaxParts, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            _centres = new NativeArray<double3>(CentreOfMass.Loads, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            _partIndices = new NativeArray<int>(blueprint.Parts.Count, Allocator.Persistent);
            _result = new NativeReference<ShipBalance>(Allocator.Persistent);
            _stop = new NativeArray<int>(1, Allocator.Persistent);
            _mass = mass;
            mass.Fill(_centres.AsSpan());
            Engines = Collect(blueprint, catalog, _engines.AsSpan(), out _fastest, _partIndices.AsSpan());
            _throttles = new NativeArray<double>(Engines, Allocator.Persistent);
            _ways = new NativeArray<double3>(Engines, Allocator.Persistent);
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
            _partIndices.Dispose(after);
            _throttles.Dispose(after);
            _ways.Dispose(after);
            _stop.Dispose(after);
        }

        public void Execute()
        {
            _result.Value = Find(_throttles.AsSpan(), _ways.AsSpan());
        }

        // Not balanced, every engine pushes straight and at full.
        internal readonly DriveSetup Drive(bool balanced = true)
        {
            var engines = new ShipEngine[Engines];
            for (var i = 0; i < Engines; i++)
            {
                var engine = _engines[i];
                engines[i] = new ShipEngine
                {
                    Part = _partIndices[i], Place = (float3)engine.Place,
                    Direction = (float3)(balanced ? _ways[i] : math.normalize(engine.Push)),
                    FullPush = (float)(math.length(engine.Push) / _fastest), Throttle = balanced ? (float)_throttles[i] : 1
                };
            }
            var balance = Result;
            return new DriveSetup(new ShipDrive { Forward = (float3)balance.Forward, Mass = _mass }, engines, balance);
        }

        internal readonly float[] ThrottlesByPart()
        {
            var parts = new float[_partIndices.Length];
            CopyThrottles(parts);
            return parts;
        }

        internal readonly void CopyThrottles(Span<float> parts)
        {
            for (var i = 0; i < Engines; i++)
            {
                parts[_partIndices[i]] = (float)_throttles[i];
            }
        }

        internal readonly void CopyEngines(Span<float> throttles, Span<float3> ways)
        {
            for (var i = 0; i < Engines; i++)
            {
                (throttles[i], ways[i]) = ((float)_throttles[i], (float3)_ways[i]);
            }
        }

        // Fills the throttles of all engines and the ways they push.
        internal readonly ShipBalance Find(Span<double> throttles, Span<double3> ways)
        {
            return ShipBalance.Find(_engines.AsReadOnlySpan()[..Engines], _centres.AsReadOnlySpan(), _fastest, throttles, ways,
                _stop.AsSpan());
        }

        // Returns how many engines there are, in the order of the design. Fastest is the burn of the strongest one alone.
        internal static int Collect(ShipBlueprint blueprint, ShipCatalog catalog, Span<Engine> engines, out double fastest,
            Span<int> partIndices = default)
        {
            var count = 0;
            fastest = double.MaxValue;
            for (var i = 0; i < blueprint.Parts.Count; i++)
            {
                var part = blueprint.Parts[i];
                if (catalog.TryFind(part.Id, out var module) && module.BurnSeconds > 0)
                {
                    fastest = math.min(fastest, module.BurnSeconds);
                    if (!partIndices.IsEmpty)
                    {
                        partIndices[count] = i;
                    }
                    engines[count++] = FullThrust(part, module.BurnSeconds);
                }
            }
            foreach (ref var engine in engines[..count])
            {
                engine.Push *= fastest;
            }
            return count;
        }

        internal static Engine FullThrust(ShipPart part, float burnSeconds)
        {
            // The flame leaves along the part's own x, so the push goes the other way.
            var way = -math.mul((quaternion)part.Rotation, math.right());
            return new Engine { Place = (float3)part.Position, Push = math.normalize((double3)way) / burnSeconds };
        }
    }
}
