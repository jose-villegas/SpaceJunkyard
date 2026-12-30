using System;
using System.Collections.Generic;
using SpaceJunkyard.World.Ships;
using Unity.Jobs;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    internal sealed class YardBalancePreview : IDisposable
    {
        private const double SearchDistance = 0.02;

        private readonly ShipCatalog _catalog;
        private readonly ShipBlueprint _sample = new();
        private readonly List<(string Id, Vector3 Position, Quaternion Rotation)> _engines = new();
        private readonly List<(string Id, Vector3 Position, Quaternion Rotation)> _searchedEngines = new();
        private CentreOfMass _mass;
        private CentreOfMass _searchedMass;
        private (int Revision, PartSet Excluded) _sampled = (-1, default);
        private bool _baseline;
        private bool _running;
        private bool _stopped;
        private ShipBalanceJob _search;
        private JobHandle _worker;

        internal CentreOfMass Mass => _mass;
        internal ShipBalance Balance { get; private set; }

        internal YardBalancePreview(ShipCatalog catalog)
        {
            _catalog = catalog;
        }

        public void Dispose()
        {
            Stop();
            if (_running)
            {
                _search.Dispose(_worker);
                _running = false;
            }
        }

        internal JobHandle Stop()
        {
            if (_running && !_stopped)
            {
                _search.Stop();
                _stopped = true;
            }
            _baseline = false;
            return _worker;
        }

        internal void Show(ShipDraft draft, in PartSet excluded, bool live, bool canSearch, ShipBalance? settled)
        {
            Sample(draft, excluded);
            if (!live || settled.HasValue)
            {
                if (_running && !_stopped)
                {
                    Stop();
                }
                Finish();
                Balance = settled.GetValueOrDefault();
                if (settled.HasValue && !_baseline)
                {
                    Remember();
                }
                return;
            }
            Finish();
            if (!_running && canSearch && Changed())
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
            _sample.Parts.Clear();
            _engines.Clear();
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
                    _engines.Add((part.Id, part.Position, part.Rotation));
                }
            }
            _mass = CentreOfMass.Of(_sample, _catalog);
        }

        private bool Changed()
        {
            if (!_baseline || _mass.ShiftedFrom(_searchedMass, SearchDistance) || _engines.Count != _searchedEngines.Count)
            {
                return true;
            }
            for (var i = 0; i < _engines.Count; i++)
            {
                if (!_engines[i].Equals(_searchedEngines[i]))
                {
                    return true;
                }
            }
            return false;
        }

        private void Remember()
        {
            _baseline = true;
            _searchedMass = _mass;
            _searchedEngines.Clear();
            _searchedEngines.AddRange(_engines);
        }

        private void Search()
        {
            Remember();
            _search = new ShipBalanceJob(_sample, _catalog, _mass);
            _worker = _search.Schedule();
            _running = true;
            _stopped = false;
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
            if (!_stopped)
            {
                Balance = _search.Result;
            }
            _search.Dispose(default);
            _worker = default;
            _running = false;
        }
    }
}
