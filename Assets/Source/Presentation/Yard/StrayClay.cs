using System;
using System.Collections.Generic;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.World.Ships;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Yard
{
    // The see-through clay of all parts that stand where they may not, but for those in hand. After a change it is built anew out
    // of sight, and then takes the place of the last one at once.
    internal sealed class StrayClay : IDisposable
    {
        // As they stood when their clay was built: what shows, and what is to show.
        private readonly List<ShipPart> _parts = new();
        private readonly List<ShipPart> _next = new();
        private readonly List<int> _wanted = new();
        private HandClay _clay;
        private HandClay _coming;
        private PartSet _shown;
        // The design that these places are in, and how many parts it had.
        private ShipBlueprint _ship;
        private int _count;

        internal IEnumerable<GameObject> Roots => new[] { _clay.Root, _coming.Root };
        // What shows is not yet what was asked for.
        internal bool Waits { get; private set; }
        internal bool Ready => _next.Count == 0 || _coming.Ready;

        internal StrayClay(Func<HandClay> make)
        {
            (_clay, _coming) = (make(), make());
        }

        public void Dispose()
        {
            _clay.Dispose();
            _coming.Dispose();
        }

        internal void Update()
        {
            _clay.Update();
            _coming.Update();
        }

        // The parts of this design that show here. One that was moved is still the same one, as long as none came or went.
        internal PartSet Shown(ShipBlueprint ship)
        {
            if (_ship == ship && _count == ship.Parts.Count)
            {
                return _shown;
            }
            var (found, count) = (new PartSet(), 0);
            for (var i = 0; i < ship.Parts.Count && _parts.Count > 0; i++)
            {
                var part = ship.Parts[i];
                if (_parts.Exists(other => other.StandsLike(part)))
                {
                    found.Add(i);
                    count++;
                }
            }
            // Another design may have the same parts in another order. An undone move also makes a new one, but in the same.
            _shown = _count != ship.Parts.Count || count == _parts.Count ? found : _shown;
            (_ship, _count) = (ship, ship.Parts.Count);
            return _shown;
        }

        internal void Want(ShipBlueprint ship, in PartSet parts)
        {
            _wanted.Clear();
            for (var i = parts.Next(-1); i < ship.Parts.Count; i = parts.Next(i))
            {
                _wanted.Add(i);
            }
            var same = _wanted.Count == _next.Count;
            for (var i = 0; i < _wanted.Count && same; i++)
            {
                var part = ship.Parts[_wanted[i]];
                same = _next[i].StandsLike(part) && _next[i].Join == part.Join;
            }
            if (same)
            {
                return;
            }
            _next.Clear();
            foreach (var index in _wanted)
            {
                _next.Add(ship.Parts[index].Copy());
            }
            if (_wanted.Count > 0)
            {
                _coming.Take(ship, _wanted);
            }
            Waits = true;
        }

        // What was asked for last is there now. Expects the same design.
        internal void Swap(ShipBlueprint ship)
        {
            (_clay, _coming) = (_coming, _clay);
            _coming.Hide();
            if (_next.Count > 0)
            {
                _clay.Show(HandLook.Clear);
            }
            _parts.Clear();
            _parts.AddRange(_next);
            (_ship, _count, _shown, Waits) = (ship, ship.Parts.Count, default, false);
            foreach (var index in _wanted)
            {
                _shown.Add(index);
            }
        }
    }
}
