using System;
using System.Collections.Generic;
using SpaceJunkyard.World.Ships;
using Unity.Jobs;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation
{
    internal sealed class YardBalancePreview : IDisposable
    {
        private const double SearchDistance = 0.02;

        private readonly ShipCatalog _catalog;
        private readonly ShipBlueprint _sample = new();
        private readonly Engine[] _engines = new Engine[ShipBlueprint.MaxParts];
        private readonly int[] _engineParts = new int[ShipBlueprint.MaxParts];
        private readonly float3[] _engineNoses = new float3[ShipBlueprint.MaxParts];
        private readonly float[] _throttles = new float[ShipBlueprint.MaxParts];
        private readonly List<Engine> _searchedEngines = new();
        private int _engineCount;
        private CentreOfMass _mass;
        private CentreOfMass _searchedMass;
        private (int Revision, PartSet Excluded) _sampled = (-1, default);
        private bool _baseline;
        private bool _running;
        private int _searchSample;
        private int _throttleSample = -1;
        private int _settledSample = -1;
        private ShipBalanceJob _search;
        private JobHandle _worker;

        internal CentreOfMass Mass => _mass;
        internal ShipBalance Balance { get; private set; }
        internal bool HasAnswer { get; private set; }
        internal int SampleNumber { get; private set; }
        internal int ThrottleVersion { get; private set; }
        internal YardThrustFault Fault { get; private set; }
        internal ReadOnlySpan<Engine> Engines => _engines.AsSpan(0, _engineCount);
        internal ReadOnlySpan<float3> EngineNoses => _engineNoses.AsSpan(0, _engineCount);
        internal ReadOnlySpan<float> Throttles => _throttleSample == SampleNumber ? _throttles.AsSpan(0, _engineCount) : default;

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
            _baseline = false;
            return _worker;
        }

        internal void Show(ShipDraft draft, in PartSet excluded, bool live, bool canSearch, ShipBalance? settled,
            ReadOnlySpan<float> settledThrottles = default)
        {
            Sample(draft, excluded);
            if (settled.HasValue)
            {
                if (_running)
                {
                    Stop();
                }
                Balance = settled.Value;
                HasAnswer = true;
                if (_settledSample != SampleNumber)
                {
                    ReadThrottles(settledThrottles);
                    _settledSample = SampleNumber;
                }
                if (!_baseline)
                {
                    Remember();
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
            if (!_running && _worker.IsCompleted && canSearch && Changed())
            {
                Search();
            }
        }

        private void Sample(ShipDraft draft, in PartSet excluded)
        {
            var key = (draft.Revision, excluded);
            if (_sampled == key)
            {
                return;
            }
            _sampled = key;
            var before = SampleNumber;
            SampleNumber++;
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
            if (_baseline && _throttleSample == before && SameEngines())
            {
                _throttleSample = SampleNumber;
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
            if (byPart.IsEmpty)
            {
                return;
            }
            for (var i = 0; i < _engineCount; i++)
            {
                _throttles[i] = byPart[_engineParts[i]];
            }
            _throttleSample = SampleNumber;
            ThrottleVersion++;
        }

        private bool Changed()
        {
            return !_baseline || _mass.ShiftedFrom(_searchedMass, SearchDistance) || !SameEngines();
        }

        private bool SameEngines()
        {
            if (_engineCount != _searchedEngines.Count)
            {
                return false;
            }
            for (var i = 0; i < _engineCount; i++)
            {
                var previous = _searchedEngines[i];
                if (!_engines[i].Place.Equals(previous.Place) || !_engines[i].Push.Equals(previous.Push))
                {
                    return false;
                }
            }
            return true;
        }

        private void Remember()
        {
            _baseline = true;
            _searchedMass = _mass;
            _searchedEngines.Clear();
            foreach (ref readonly var engine in Engines)
            {
                _searchedEngines.Add(engine);
            }
        }

        private void Search()
        {
            Remember();
            _search = new ShipBalanceJob(_sample, _catalog, _mass);
            _worker = _search.Schedule();
            _running = true;
            _throttleSample = -1;
            _searchSample = SampleNumber;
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
            Balance = _search.Result;
            HasAnswer = true;
            if (_searchSample == SampleNumber || SameEngines())
            {
                _search.CopyEngineThrottles(_throttles);
                _throttleSample = SampleNumber;
                ThrottleVersion++;
            }
            _search.Dispose(default);
            _worker = default;
            _running = false;
        }
    }
}
