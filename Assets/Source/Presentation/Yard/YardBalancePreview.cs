using System;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Yard.Checks;
using SpaceJunkyard.World.Ships;
using Unity.Jobs;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Yard
{
    // The exact answer for the design as it is now, or none while it is worked out. What is drawn trails it in YardBalanceTrail.
    internal sealed class YardBalancePreview : IDisposable
    {
        private const double SearchDistance = 0.02;

        private readonly ShipCatalog _catalog;
        private readonly ShipBlueprint _sample = new();
        private readonly Engine[] _engines = new Engine[ShipBlueprint.MaxParts];
        private readonly int[] _engineParts = new int[ShipBlueprint.MaxParts];
        private readonly float3[] _engineNoses = new float3[ShipBlueprint.MaxParts];
        private readonly float[] _throttles = new float[ShipBlueprint.MaxParts];
        private readonly float3[] _ways = new float3[ShipBlueprint.MaxParts];
        private int _engineCount;
        private CentreOfMass _mass;
        private PoseSample _answer = new();
        private PoseSample _pending = new();
        private (int Revision, PartSet Excluded) _sampled = (-1, default);
        private ShipBlueprint _design;
        private bool _running;
        private int _settledSample = -1;
        private ShipBalanceJob _search;
        private JobHandle _worker;

        internal CentreOfMass Mass => _mass;
        internal ShipBalance Balance { get; private set; }
        internal bool HasAnswer { get; private set; }
        // The answer is that of the finished ship check, not of a part on its way.
        internal bool Settled { get; private set; }
        internal int SampleNumber { get; private set; }
        // Goes up when another ship takes the place of this one, not with its edits or their undoing.
        internal int DesignNumber { get; private set; }
        internal int ThrottleVersion { get; private set; }
        internal YardThrustFault Fault { get; private set; }
        internal ReadOnlySpan<Engine> Engines => _engines.AsSpan(0, _engineCount);
        internal ReadOnlySpan<float3> EngineNoses => _engineNoses.AsSpan(0, _engineCount);
        internal ReadOnlySpan<float> Throttles => HasAnswer ? _throttles.AsSpan(0, _engineCount) : default;

        // The direction in which each engine pushes, leaned if it has to be. Without an answer there is none.
        internal ReadOnlySpan<float3> Ways => HasAnswer ? _ways.AsSpan(0, _engineCount) : default;

        internal YardBalancePreview(ShipCatalog catalog)
        {
            _catalog = catalog;
        }

        public void Dispose()
        {
            Stop();
        }

        internal JobHandle Stop()
        {
            if (_running)
            {
                _search.Stop();
                _search.Dispose(_worker);
                _running = false;
            }
            return _worker;
        }

        internal void Show(ShipDraft draft, in PartSet excluded, bool live, bool canSearch, ShipBalance? settled,
            ReadOnlySpan<float> settledThrottles = default, ReadOnlySpan<ShipEngine> settledEngines = default)
        {
            Sample(draft, excluded);
            Settled = settled.HasValue;
            if (settled.HasValue)
            {
                if (_running)
                {
                    Stop();
                }
                if (_settledSample != SampleNumber)
                {
                    Accept(settled.Value);
                    _answer.Copy(Engines, _mass);
                    ReadThrottles(settledThrottles);
                    ReadWays(settledEngines);
                    _settledSample = SampleNumber;
                }
                return;
            }
            if (!live)
            {
                if (_running)
                {
                    Stop();
                }
                return;
            }
            Finish();
            if (!_running && _worker.IsCompleted && canSearch && !HasAnswer)
            {
                Search();
            }
        }

        internal ShipPart EnginePart(int engine)
        {
            return _sample.Parts[_engineParts[engine]];
        }

        private void Sample(ShipDraft draft, in PartSet excluded)
        {
            var key = (draft.Revision, excluded);
            if (_sampled == key)
            {
                return;
            }
            _sampled = key;
            SampleNumber++;
            if (_design != draft.Blueprint)
            {
                // Undo brings a new blueprint too, but only another ship comes without a balance.
                DesignNumber += draft.Balanced ? 0 : 1;
                _design = draft.Blueprint;
            }
            _sample.Parts.Clear();
            _engineCount = 0;
            for (var i = 0; i < draft.Blueprint.Parts.Count; i++)
            {
                if (excluded.Contains(i))
                {
                    continue;
                }
                var part = draft.Blueprint.Parts[i];
                _sample.Parts.Add(part);
                if (_catalog.TryFind(part.Id, out var module) && module.BurnSeconds > 0)
                {
                    AddEngine(part, module.BurnSeconds);
                }
            }
            _mass = CentreOfMass.Of(_sample, _catalog);
            Fault = YardThrustFault.Of(_mass.Filled(1, 1), Engines);
            if (HasAnswer && !_answer.Fits(Engines, _mass))
            {
                HasAnswer = false;
                Balance = default;
                _settledSample = -1;
            }
        }

        private void AddEngine(ShipPart part, float burnSeconds)
        {
            var engine = ShipBalanceJob.FullThrust(part, burnSeconds);
            var direction = (float3)math.normalizesafe(engine.Push);
            var nose = ShipClay.Span(part, direction).y;
            var centre = (float3)engine.Place;
            _engines[_engineCount] = engine;
            _engineParts[_engineCount] = _sample.Parts.Count - 1;
            _engineNoses[_engineCount] = centre + direction * (nose - math.dot(centre, direction));
            _engineCount++;
        }

        private void ReadThrottles(ReadOnlySpan<float> byPart)
        {
            for (var i = 0; i < _engineCount; i++)
            {
                _throttles[i] = byPart.IsEmpty ? 0 : byPart[_engineParts[i]];
            }
        }

        // They are in the order of the design, as the engines here.
        private void ReadWays(ReadOnlySpan<ShipEngine> engines)
        {
            for (var i = 0; i < _engineCount; i++)
            {
                _ways[i] = engines.IsEmpty ? (float3)math.normalizesafe(_engines[i].Push) : engines[i].Direction;
            }
        }

        private void Accept(in ShipBalance balance)
        {
            Balance = balance;
            HasAnswer = true;
            ThrottleVersion++;
        }

        private void Search()
        {
            _pending.Copy(Engines, _mass);
            _search = new ShipBalanceJob(_sample, _catalog, _mass);
            _worker = _search.Schedule();
            _running = true;
            JobHandle.ScheduleBatchedJobs();
        }

        private void Finish()
        {
            if (!_running || !_worker.IsCompleted)
            {
                return;
            }
            // Return ownership of the result to the main thread once the worker has already finished.
            _worker.Complete();
            if (_pending.Fits(Engines, _mass))
            {
                Accept(_search.Result);
                (_pending, _answer) = (_answer, _pending);
                _search.CopyEngines(_throttles, _ways);
            }
            _search.Dispose(default);
            _worker = default;
            _running = false;
        }

        private sealed class PoseSample
        {
            private readonly Engine[] _engines = new Engine[ShipBlueprint.MaxParts];
            private CentreOfMass _mass;
            private int _count;

            internal void Copy(ReadOnlySpan<Engine> engines, in CentreOfMass mass)
            {
                engines.CopyTo(_engines);
                (_count, _mass) = (engines.Length, mass);
            }

            internal bool Fits(ReadOnlySpan<Engine> engines, in CentreOfMass mass)
            {
                if (_count != engines.Length || mass.ShiftedFrom(_mass, SearchDistance))
                {
                    return false;
                }
                for (var i = 0; i < _count; i++)
                {
                    if (!_engines[i].Place.Equals(engines[i].Place) || !_engines[i].Push.Equals(engines[i].Push))
                    {
                        return false;
                    }
                }
                return true;
            }
        }
    }
}
